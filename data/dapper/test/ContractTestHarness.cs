using Microsoft.Data.Sqlite;

namespace Neotales.Database.ContractTests;

public enum SqliteFixtureMode
{
    InMemory,
    File,
}

internal sealed class SqliteContractDatabase : IAsyncDisposable
{
    private readonly SqliteConnection? anchorConnection;
    private readonly string? filePath;

    private SqliteContractDatabase(
        SqliteFixtureMode mode,
        string connectionString,
        SqliteConnection? anchorConnection,
        string? filePath)
    {
        this.Mode = mode;
        this.ConnectionString = connectionString;
        this.anchorConnection = anchorConnection;
        this.filePath = filePath;
    }

    public string ConnectionString
    {
        get;
    }

    public SqliteFixtureMode Mode
    {
        get;
    }

    public static async Task<SqliteContractDatabase> CreateAsync(
        SqliteFixtureMode mode,
        CancellationToken cancellationToken = default)
    {
        var databaseId = $"neotales-contract-{Guid.NewGuid():N}";
        if (mode == SqliteFixtureMode.InMemory)
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = $"file:{databaseId}",
                Mode = SqliteOpenMode.Memory,
                Cache = SqliteCacheMode.Shared,
            }.ToString();

            var anchorConnection = new SqliteConnection(connectionString);
            await anchorConnection.OpenAsync(cancellationToken);
            return new SqliteContractDatabase(mode, connectionString, anchorConnection, null);
        }

        var directory = Path.Combine(Path.GetTempPath(), "neotales-contract-tests");
        Directory.CreateDirectory(directory);
        var filePath = Path.Combine(directory, $"{databaseId}.db");
        var fileConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = filePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            Pooling = false,
        }.ToString();

        return new SqliteContractDatabase(mode, fileConnectionString, null, filePath);
    }

    public async Task<SqliteConnection> OpenConnectionAsync(
        CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(this.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await this.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA foreign_keys = OFF;
            DROP TABLE IF EXISTS contract_notes;
            PRAGMA foreign_keys = ON;
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (this.anchorConnection is not null)
            await this.anchorConnection.DisposeAsync();

        if (this.filePath is not null && File.Exists(this.filePath))
            await DeleteFileWhenReleasedAsync(this.filePath);
    }

    private static async Task DeleteFileWhenReleasedAsync(string path)
    {
        const int attempts = 10;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException) when (attempt < attempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }
        }

        File.Delete(path);
    }
}

internal sealed class ContractTestClock(DateTimeOffset initialValue)
{
    private DateTimeOffset current = initialValue;

    public DateTimeOffset UtcNow => this.current;

    public DateTimeOffset Advance(TimeSpan duration)
    {
        this.current = this.current.Add(duration);
        return this.current;
    }
}

internal sealed class ContractTestIds
{
    private int value;

    public string Next() => $"contract-{Interlocked.Increment(ref this.value):D8}";
}
