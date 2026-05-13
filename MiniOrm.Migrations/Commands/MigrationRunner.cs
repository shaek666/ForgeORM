using System.Reflection;
using System.Text.RegularExpressions;
using MiniOrm.Attributes;
using MiniOrm.Data;
using Npgsql;

namespace MiniOrm.Migrations.Commands;

public class MigrationRunner
{
    private readonly string _connectionString;
    private readonly Assembly _entityAssembly;
    private static readonly string MigrationsDir = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "Migrations");

    static MigrationRunner()
    {
        Directory.CreateDirectory(MigrationsDir);
    }

    public MigrationRunner(string connectionString, Assembly entityAssembly)
    {
        _connectionString = connectionString;
        _entityAssembly = entityAssembly;
    }

    public void Add(string name)
    {
        var entities = DiscoverEntities();
        if (entities.Count == 0)
        {
            Console.WriteLine("No entities with [Table] attribute found.");
            return;
        }

        var existingSchema = GetExistingSchema();
        var newTables = FindNewTables(entities, existingSchema);
        var newColumns = FindNewColumns(entities, existingSchema);

        if (newTables.Count == 0 && newColumns.Count == 0)
        {
            Console.WriteLine("Schema is up to date. No changes to migrate.");
            return;
        }

        var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        var safeName = Regex.Replace(name, @"[^a-zA-Z0-9_]", "");
        var fileName = $"{timestamp}_{safeName}.sql";
        var filePath = Path.Combine(MigrationsDir, fileName);

        using var writer = new StreamWriter(filePath);

        writer.WriteLine("-- up");
        writer.WriteLine();

        foreach (var entity in newTables)
        {
            var meta = TypeMapper.GetMetadata(entity);
            writer.WriteLine(GenerateCreateTable(meta));
            writer.WriteLine();
        }

        foreach (var (entity, cols) in newColumns)
        {
            var tableName = entity.GetCustomAttribute<TableAttribute>()!.Name;
            foreach (var col in cols)
            {
                var pkSuffix = col.IsPrimaryKey ? " PRIMARY KEY" : "";
                writer.WriteLine($"ALTER TABLE {tableName} ADD COLUMN {col.ColumnName} {col.PostgresType}{pkSuffix};");
            }
            writer.WriteLine();
        }

        writer.WriteLine("-- down");
        writer.WriteLine();

        foreach (var entity in newTables)
        {
            var meta = TypeMapper.GetMetadata(entity);
            writer.WriteLine($"DROP TABLE IF EXISTS {meta.TableName};");
        }

        foreach (var (entity, cols) in newColumns)
        {
            var tableName = entity.GetCustomAttribute<TableAttribute>()!.Name;
            foreach (var col in cols)
            {
                writer.WriteLine($"ALTER TABLE {tableName} DROP COLUMN IF EXISTS {col.ColumnName};");
            }
        }

        Console.WriteLine($"Created: {fileName}");
    }

    public void Apply()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        conn.Open();

        EnsureMigrationTable(conn);

        var pending = GetPendingMigrations(conn);
        if (pending.Count == 0)
        {
            Console.WriteLine("No pending migrations.");
            return;
        }

        foreach (var file in pending)
        {
            var sql = File.ReadAllText(file.FullName);
            var upSql = ExtractSection(sql, "-- up", "-- down");

            if (string.IsNullOrWhiteSpace(upSql))
            {
                Console.WriteLine($"Skipping {file.Name}: no -- up section found.");
                continue;
            }

            using var cmd = new NpgsqlCommand(upSql, conn);
            cmd.ExecuteNonQuery();

            using var insert = new NpgsqlCommand(
                "INSERT INTO __migrations (name) VALUES (@name)", conn);
            insert.Parameters.AddWithValue("@name", Path.GetFileNameWithoutExtension(file.Name));
            insert.ExecuteNonQuery();

            Console.WriteLine($"Applied: {file.Name}");
        }
    }

    public void List()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        conn.Open();

        var applied = new HashSet<string>();
        try
        {
            using var cmd = new NpgsqlCommand("SELECT name FROM __migrations", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                applied.Add(reader.GetString(0));
        }
        catch (NpgsqlException)
        {
            // __migrations table doesn't exist yet — all are pending
        }

        var files = GetMigrationFiles();

        if (files.Count == 0)
        {
            Console.WriteLine("No migration files found.");
            return;
        }

        Console.WriteLine("Migrations:");
        foreach (var file in files)
        {
            var name = Path.GetFileNameWithoutExtension(file.Name);
            var status = applied.Contains(name) ? "[applied]" : "[pending]";
            Console.WriteLine($"  {status} {file.Name}");
        }
    }

    public void Rollback()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        conn.Open();

        EnsureMigrationTable(conn);

        using var lastCmd = new NpgsqlCommand(
            "SELECT name FROM __migrations ORDER BY applied_at DESC LIMIT 1", conn);
        var lastName = lastCmd.ExecuteScalar() as string;

        if (lastName is null)
        {
            Console.WriteLine("No migrations to rollback.");
            return;
        }

        var file = GetMigrationFiles()
            .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f.Name) == lastName);

        if (file is null)
        {
            Console.WriteLine($"Migration file for '{lastName}' not found.");
            return;
        }

        var sql = File.ReadAllText(file.FullName);
        var downSql = ExtractSection(sql, "-- down", null, isDown: true);

        if (string.IsNullOrWhiteSpace(downSql))
        {
            Console.WriteLine($"No -- down section found in {file.Name}.");
            return;
        }

        using var downCmd = new NpgsqlCommand(downSql, conn);
        downCmd.ExecuteNonQuery();

        using var deleteCmd = new NpgsqlCommand(
            "DELETE FROM __migrations WHERE name = @name", conn);
        deleteCmd.Parameters.AddWithValue("@name", lastName);
        deleteCmd.ExecuteNonQuery();

        Console.WriteLine($"Rolled back: {file.Name}");
    }

    private List<FileInfo> GetMigrationFiles()
    {
        var dir = new DirectoryInfo(MigrationsDir);
        if (!dir.Exists)
            return new List<FileInfo>();

        return dir.GetFiles("*.sql")
            .OrderBy(f => f.Name)
            .ToList();
    }

    private Dictionary<string, List<string>> GetExistingSchema()
    {
        var schema = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var files = GetMigrationFiles();

        foreach (var file in files)
        {
            var sql = File.ReadAllText(file.FullName);
            var upSql = ExtractSection(sql, "-- up", "-- down");
            if (string.IsNullOrWhiteSpace(upSql))
                continue;

            // Parse CREATE TABLE statements
            var createMatches = Regex.Matches(upSql,
                @"CREATE TABLE IF NOT EXISTS (\w+)\s*\(([^;]+)\)",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);

            foreach (Match match in createMatches)
            {
                var tableName = match.Groups[1].Value;
                var body = match.Groups[2].Value;

                if (!schema.ContainsKey(tableName))
                    schema[tableName] = new List<string>();

                // Extract column names from the CREATE body
                var colMatches = Regex.Matches(body, @"^\s+(\w+)\s", RegexOptions.Multiline);
                foreach (Match col in colMatches)
                {
                    var colName = col.Groups[1].Value;
                    if (!schema[tableName].Contains(colName))
                        schema[tableName].Add(colName);
                }
            }

            // Parse ADD COLUMN statements
            var addMatches = Regex.Matches(upSql,
                @"ALTER TABLE (\w+)\s+ADD COLUMN (\w+)",
                RegexOptions.IgnoreCase);

            foreach (Match match in addMatches)
            {
                var tableName = match.Groups[1].Value;
                var colName = match.Groups[2].Value;

                if (!schema.ContainsKey(tableName))
                    schema[tableName] = new List<string>();
                if (!schema[tableName].Contains(colName))
                    schema[tableName].Add(colName);
            }
        }

        return schema;
    }

    private List<Type> FindNewTables(List<Type> entities, Dictionary<string, List<string>> existingSchema)
    {
        return entities
            .Where(e =>
            {
                var attr = e.GetCustomAttribute<TableAttribute>();
                return attr is not null && !existingSchema.ContainsKey(attr.Name);
            })
            .ToList();
    }

    private List<(Type entity, List<ColumnMetadata> newCols)> FindNewColumns(
        List<Type> entities, Dictionary<string, List<string>> existingSchema)
    {
        var result = new List<(Type, List<ColumnMetadata>)>();

        foreach (var entity in entities)
        {
            var attr = entity.GetCustomAttribute<TableAttribute>();
            if (attr is null) continue;

            if (!existingSchema.TryGetValue(attr.Name, out var existingCols))
                continue; // New table — handled by FindNewTables

            var meta = TypeMapper.GetMetadata(entity);
            var newCols = meta.Columns
                .Where(c => !existingCols.Contains(c.ColumnName, StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (newCols.Count > 0)
                result.Add((entity, newCols));
        }

        return result;
    }

    private List<Type> DiscoverEntities()
    {
        return _entityAssembly.GetTypes()
            .Where(t => t.GetCustomAttribute<TableAttribute>() is not null)
            .ToList();
    }

    private static string GenerateCreateTable(EntityMetadata meta)
    {
        var lines = new List<string>
        {
            $"CREATE TABLE IF NOT EXISTS {meta.TableName} ("
        };

        for (int i = 0; i < meta.Columns.Count; i++)
        {
            var col = meta.Columns[i];
            var comma = i < meta.Columns.Count - 1 ? "," : "";
            var pkSuffix = col.IsPrimaryKey ? " PRIMARY KEY" : "";
            lines.Add($"  {col.ColumnName} {col.PostgresType}{pkSuffix}{comma}");
        }

        lines.Add(");");
        return string.Join(Environment.NewLine, lines);
    }

    private static string? ExtractSection(string sql, string startMarker, string? endMarker, bool isDown = false)
    {
        var startIdx = sql.IndexOf(startMarker, StringComparison.Ordinal);
        if (startIdx < 0)
            return null;

        startIdx = sql.IndexOf('\n', startIdx);
        if (startIdx < 0)
            return null;

        if (isDown)
        {
            var downSection = sql[(startIdx + 1)..].Trim();
            return string.IsNullOrWhiteSpace(downSection) ? null : downSection;
        }

        if (endMarker is null)
            return sql[(startIdx + 1)..].Trim();

        var endIdx = sql.IndexOf(endMarker, startIdx, StringComparison.Ordinal);
        if (endIdx < 0)
            return sql[(startIdx + 1)..].Trim();

        return sql[(startIdx + 1)..endIdx].Trim();
    }

    private List<FileInfo> GetPendingMigrations(NpgsqlConnection conn)
    {
        var applied = new HashSet<string>();
        using var cmd = new NpgsqlCommand("SELECT name FROM __migrations ORDER BY applied_at", conn);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            applied.Add(reader.GetString(0));

        return GetMigrationFiles()
            .Where(f => !applied.Contains(Path.GetFileNameWithoutExtension(f.Name)))
            .ToList();
    }

    private static void EnsureMigrationTable(NpgsqlConnection conn)
    {
        using var cmd = new NpgsqlCommand(
            """
            CREATE TABLE IF NOT EXISTS __migrations (
                id SERIAL PRIMARY KEY,
                name VARCHAR(255) NOT NULL,
                applied_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
            )
            """, conn);
        cmd.ExecuteNonQuery();
    }
}
