using Npgsql;

namespace MiniOrm.Data;

public class DbSet<T> where T : class
{
    private readonly DbContext _context;
    private readonly EntityMetadata _meta;

    public DbSet(DbContext context)
    {
        _context = context;
        _meta = TypeMapper.GetMetadata<T>();
    }

    public int Insert(T entity)
    {
        var nonPkCols = _meta.NonPkColumns;
        var colNames = string.Join(", ", nonPkCols.Select(c => c.ColumnName));
        var paramNames = string.Join(", ", nonPkCols.Select((_, i) => $"@p{i}"));

        var sql = $"INSERT INTO {_meta.TableName} ({colNames}) VALUES ({paramNames}) RETURNING {_meta.PrimaryKeyColumn.ColumnName}";

        using var cmd = new NpgsqlCommand(sql, _context.Connection);
        _context.Open();

        for (int i = 0; i < nonPkCols.Count; i++)
        {
            cmd.Parameters.AddWithValue($"@p{i}", DbValue(nonPkCols[i], entity));
        }

        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public T? FindById(int id)
    {
        var sql = $"SELECT * FROM {_meta.TableName} WHERE {_meta.PrimaryKeyColumn.ColumnName} = @id";

        using var cmd = new NpgsqlCommand(sql, _context.Connection);
        _context.Open();
        cmd.Parameters.AddWithValue("@id", id);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        return MapEntity(reader);
    }

    public List<T> GetAll()
    {
        var sql = $"SELECT * FROM {_meta.TableName}";

        using var cmd = new NpgsqlCommand(sql, _context.Connection);
        _context.Open();

        using var reader = cmd.ExecuteReader();
        var results = new List<T>();
        while (reader.Read())
            results.Add(MapEntity(reader));
        return results;
    }

    public void Update(T entity)
    {
        var nonPkCols = _meta.NonPkColumns;
        var setClauses = nonPkCols
            .Select((c, i) => $"{c.ColumnName} = @p{i}");
        var setSql = string.Join(", ", setClauses);

        var sql = $"UPDATE {_meta.TableName} SET {setSql} WHERE {_meta.PrimaryKeyColumn.ColumnName} = @pk";

        using var cmd = new NpgsqlCommand(sql, _context.Connection);
        _context.Open();

        for (int i = 0; i < nonPkCols.Count; i++)
        {
            cmd.Parameters.AddWithValue($"@p{i}", DbValue(nonPkCols[i], entity));
        }

        var pkVal = _meta.PrimaryKey.GetValue(entity)
            ?? throw new InvalidOperationException("Primary key value is null");
        cmd.Parameters.AddWithValue("@pk", pkVal);

        cmd.ExecuteNonQuery();
    }

    public void Delete(int id)
    {
        var sql = $"DELETE FROM {_meta.TableName} WHERE {_meta.PrimaryKeyColumn.ColumnName} = @id";

        using var cmd = new NpgsqlCommand(sql, _context.Connection);
        _context.Open();
        cmd.Parameters.AddWithValue("@id", id);

        cmd.ExecuteNonQuery();
    }

    private T MapEntity(NpgsqlDataReader reader)
    {
        var entity = Activator.CreateInstance<T>();

        foreach (var col in _meta.Columns)
        {
            var ordinal = reader.GetOrdinal(col.ColumnName);
            if (reader.IsDBNull(ordinal))
            {
                col.Property.SetValue(entity, null);
                continue;
            }

            var value = reader.GetValue(ordinal);
            var targetType = Nullable.GetUnderlyingType(col.Property.PropertyType) ?? col.Property.PropertyType;
            col.Property.SetValue(entity, Convert.ChangeType(value, targetType));
        }

        return entity;
    }

    private static object DbValue(ColumnMetadata col, T entity)
    {
        var val = col.Property.GetValue(entity);
        return val ?? DBNull.Value;
    }
}
