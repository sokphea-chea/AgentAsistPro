using Dapper;
using System.Reflection;

namespace InsuranceAgentBot.Repositories.Sql;

public interface IDatabaseInitializer
{
    Task InitializeAsync();
    Task<bool> IsDatabaseInitializedAsync();
    Task RunMigrationsAsync();
    Task<bool> DatabaseExistsAsync();
    Task<int> GetDatabaseVersionAsync();
}

public class DatabaseInitializer : IDatabaseInitializer
{
    private readonly IDatabaseConnectionFactory _connectionFactory;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(IDatabaseConnectionFactory connectionFactory, ILogger<DatabaseInitializer> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    public async Task InitializeAsync()
    {
        try
        {
            _logger.LogInformation("Initializing database...");

            if (!await IsDatabaseInitializedAsync())
            {
                await RunMigrationsAsync();
                _logger.LogInformation("Database initialization completed successfully");
            }
            else
            {
                _logger.LogInformation("Database is already initialized");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during database initialization");
            throw;
        }
    }

    public async Task<bool> IsDatabaseInitializedAsync()
    {
        try
        {
            using var connection = await _connectionFactory.CreateConnectionAsync();
            
            var tableCheckSql = _connectionFactory.GetProvider() switch
            {
                DatabaseProvider.SQLite => "SELECT name FROM sqlite_master WHERE type='table' AND name='Clients'",
                DatabaseProvider.SqlServer => "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Clients'",
                _ => throw new NotSupportedException($"Provider {_connectionFactory.GetProvider()} not supported")
            };

            var result = await connection.QuerySingleOrDefaultAsync<string>(tableCheckSql);
            return !string.IsNullOrEmpty(result);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to check database initialization status");
            return false;
        }
    }

    public async Task RunMigrationsAsync()
    {
        var scriptFiles = new[]
        {
            "001_schema.sql",
            "002_seed.sql", 
            "003_indexes.sql"
        };

        using var connection = await _connectionFactory.CreateConnectionAsync();

        foreach (var scriptFile in scriptFiles)
        {
            try
            {
                _logger.LogInformation("Executing script: {ScriptFile}", scriptFile);
                
                var script = await LoadScriptAsync(scriptFile);
                if (string.IsNullOrEmpty(script))
                {
                    _logger.LogWarning("Script {ScriptFile} is empty or not found", scriptFile);
                    continue;
                }

                // Execute script in batches (split by GO or semicolon)
                var batches = SplitScript(script);
                
                foreach (var batch in batches)
                {
                    if (!string.IsNullOrWhiteSpace(batch))
                    {
                        await connection.ExecuteAsync(batch);
                    }
                }

                _logger.LogInformation("Successfully executed script: {ScriptFile}", scriptFile);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error executing script {ScriptFile}", scriptFile);
                throw;
            }
        }
    }

    private async Task<string> LoadScriptAsync(string scriptFileName)
    {
        try
        {
            // Try to load from embedded resources first
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = $"InsuranceAgentBot.Repositories.Sql.Scripts.{scriptFileName}";
            
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                return await reader.ReadToEndAsync();
            }

            // Fallback to file system
            var scriptPath = Path.Combine(
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "",
                "Repositories", "Sql", "Scripts", scriptFileName);

            if (File.Exists(scriptPath))
            {
                return await File.ReadAllTextAsync(scriptPath);
            }

            _logger.LogWarning("Script file not found: {ScriptFileName}", scriptFileName);
            return string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading script {ScriptFileName}", scriptFileName);
            return string.Empty;
        }
    }

    private static IEnumerable<string> SplitScript(string script)
    {
        // Split by GO (SQL Server) or semicolon
        var separators = new[] { "\nGO\n", "\ngo\n", ";\n" };
        
        var batches = script.Split(separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(batch => batch.Trim())
            .Where(batch => !string.IsNullOrWhiteSpace(batch) && 
                           !batch.StartsWith("--") && 
                           !batch.StartsWith("/*"));

        return batches;
    }

    public async Task<bool> DatabaseExistsAsync()
    {
        try
        {
            using var connection = await _connectionFactory.CreateConnectionAsync();
            // Try a simple query to check if database is accessible
            await connection.QueryAsync("SELECT 1");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<int> GetDatabaseVersionAsync()
    {
        try
        {
            using var connection = await _connectionFactory.CreateConnectionAsync();
            var version = await connection.QuerySingleOrDefaultAsync<int?>(
                "SELECT Version FROM SchemaVersions ORDER BY AppliedDate DESC LIMIT 1");
            return version ?? 0;
        }
        catch
        {
            return 0;
        }
    }
}