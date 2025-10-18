using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;
using System.Data;

namespace InsuranceAgentBot.Repositories.Sql;

public interface IDatabaseConnectionFactory
{
    Task<IDbConnection> CreateConnectionAsync();
    string GetConnectionString();
    DatabaseProvider GetProvider();
    string ProviderName { get; }
}

public enum DatabaseProvider
{
    SQLite,
    SqlServer
}

public class DatabaseConnectionFactory : IDatabaseConnectionFactory
{
    private readonly string _connectionString;
    private readonly DatabaseProvider _provider;

    public DatabaseConnectionFactory(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection") 
            ?? throw new InvalidOperationException("DefaultConnection string not found");
        
        // Detect provider based on connection string
        _provider = DetectProvider(_connectionString);
    }

    public async Task<IDbConnection> CreateConnectionAsync()
    {
        IDbConnection connection;
        
        switch (_provider)
        {
            case DatabaseProvider.SQLite:
                connection = new SqliteConnection(_connectionString);
                await ((SqliteConnection)connection).OpenAsync();
                break;
            case DatabaseProvider.SqlServer:
                connection = new SqlConnection(_connectionString);
                await ((SqlConnection)connection).OpenAsync();
                break;
            default:
                throw new NotSupportedException($"Database provider {_provider} is not supported");
        }
        
        return connection;
    }

    public string GetConnectionString() => _connectionString;

    public DatabaseProvider GetProvider() => _provider;

    public string ProviderName => _provider.ToString();

    private static DatabaseProvider DetectProvider(string connectionString)
    {
        var lowerConnectionString = connectionString.ToLowerInvariant();
        
        if (lowerConnectionString.Contains("data source") && 
            (lowerConnectionString.Contains(".db") || lowerConnectionString.Contains(":memory:")))
        {
            return DatabaseProvider.SQLite;
        }
        
        if (lowerConnectionString.Contains("server") || lowerConnectionString.Contains("data source") && 
            lowerConnectionString.Contains("database"))
        {
            return DatabaseProvider.SqlServer;
        }
        
        // Default to SQLite for development
        return DatabaseProvider.SQLite;
    }
}