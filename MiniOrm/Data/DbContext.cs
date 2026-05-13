using Npgsql;

namespace MiniOrm.Data;

public abstract class DbContext : IDisposable
{
    private readonly string _connectionString;
    private NpgsqlConnection? _connection;
    private readonly Dictionary<Type, object> _sets = new();

    protected DbContext(string connStr)
    {
        _connectionString = connStr;
    } 

    public NpgsqlConnection Connection
    {
        get
        {
            if (_connection == null) _connection = new NpgsqlConnection(_connectionString);
            return _connection;
        }
    }

    public DbSet<T> Set<T>() where T : class
    {
        var type = typeof(T);
        if (!_sets.TryGetValue(type, out var set))
        {
            set = new DbSet<T>(this);
            _sets[type] = set;
        }
        return (DbSet<T>)set;
    }

    public void Open()
    {
        if (Connection.State != System.Data.ConnectionState.Open) Connection.Open();
    }

    public void Close()
    {
        if (_connection?.State == System.Data.ConnectionState.Open) _connection.Close();
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
    }
}
