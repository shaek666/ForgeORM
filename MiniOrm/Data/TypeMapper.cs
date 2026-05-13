using System.Collections.Concurrent;
using System.Reflection;
using MiniOrm.Attributes;

namespace MiniOrm.Data;

public static class TypeMapper
{
    private static readonly ConcurrentDictionary<Type, EntityMetadata> Cache = new();

    public static EntityMetadata GetMetadata<T>() where T : class =>
        Cache.GetOrAdd(typeof(T), BuildMetadata);

    public static EntityMetadata GetMetadata(Type type) =>
        Cache.GetOrAdd(type, BuildMetadata);

    public static string MapToPostgresType(Type type, bool isPrimaryKey, bool isNullable)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        Type actualType = underlying ?? type;

        if (isPrimaryKey && actualType == typeof(int))
            return "SERIAL";

        var nonNullType = actualType switch
        {
            not null when actualType == typeof(int) => "INTEGER",
            not null when actualType == typeof(long) => "BIGINT",
            not null when actualType == typeof(float) => "REAL",
            not null when actualType == typeof(double) => "DOUBLE PRECISION",
            not null when actualType == typeof(decimal) => "NUMERIC",
            not null when actualType == typeof(bool) => "BOOLEAN",
            not null when actualType == typeof(DateTime) => "TIMESTAMP",
            not null when actualType == typeof(Guid) => "UUID",
            not null when actualType == typeof(string) => "TEXT",
            _ => throw new NotSupportedException($"Type {actualType!.Name} is not mapped")
        };

        string? constraints = type switch
        {
            not null when actualType == typeof(string) && !isNullable => "NOT NULL",
            not null when actualType == typeof(string) && isNullable => "NULL",
            not null when actualType != typeof(string) => isNullable ? "NULL" : "NOT NULL",
            _ => null
        };

        return constraints is null ? nonNullType : $"{nonNullType} {constraints}";
    }

    private static EntityMetadata BuildMetadata(Type type)
    {
        var tableAttr = type.GetCustomAttribute<TableAttribute>()
            ?? throw new InvalidOperationException($"Type {type.Name} is missing [Table] attribute");

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var pkProperty = properties.FirstOrDefault(p => p.GetCustomAttribute<PrimaryKeyAttribute>() is not null)
            ?? throw new InvalidOperationException($"Type {type.Name} has no [PrimaryKey] property");

        var columns = new List<ColumnMetadata>();

        foreach (var prop in properties)
        {
            var colAttr = prop.GetCustomAttribute<ColumnAttribute>();
            var pkAttr = prop.GetCustomAttribute<PrimaryKeyAttribute>();

            if (colAttr is null && pkAttr is null)
                continue; // Skip navigation properties

            string columnName;
            if (colAttr is not null)
                columnName = colAttr.Name;
            else
                columnName = ToSnakeCase(prop.Name);

            bool isPk = pkAttr is not null;
            var underlying = Nullable.GetUnderlyingType(prop.PropertyType);
            bool isNullable = underlying is not null
                || (prop.PropertyType == typeof(string) &&
                    new NullabilityInfoContext().Create(prop).WriteState is NullabilityState.Nullable);
            string pgType = MapToPostgresType(prop.PropertyType, isPk, isNullable);

            columns.Add(new ColumnMetadata
            {
                ColumnName = columnName,
                Property = prop,
                PostgresType = pgType,
                IsNullable = isNullable,
                IsPrimaryKey = isPk
            });
        }

        return new EntityMetadata
        {
            TableName = tableAttr.Name,
            PrimaryKey = pkProperty,
            Columns = columns
        };
    }

    public static string ToSnakeCase(string input) =>
        string.Concat(
            input.Select((c, i) =>
                i > 0 && char.IsUpper(c)
                    ? "_" + char.ToLowerInvariant(c)
                    : char.ToLowerInvariant(c).ToString())
        );
}
