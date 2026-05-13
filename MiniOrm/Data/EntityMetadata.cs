using System.Reflection;

namespace MiniOrm.Data;

public class ColumnMetadata
{
    public required string ColumnName { get; init; }
    public required PropertyInfo Property { get; init; }
    public required string PostgresType { get; init; }
    public bool IsNullable { get; init; }
    public bool IsPrimaryKey { get; init; }
}

public class EntityMetadata
{
    public required string TableName { get; init; }
    public required PropertyInfo PrimaryKey { get; init; }
    public required List<ColumnMetadata> Columns { get; init; }

    public ColumnMetadata PrimaryKeyColumn =>
        Columns.First(c => c.Property == PrimaryKey);

    public List<ColumnMetadata> NonPkColumns =>
        Columns.Where(c => c.Property != PrimaryKey).ToList();
}
