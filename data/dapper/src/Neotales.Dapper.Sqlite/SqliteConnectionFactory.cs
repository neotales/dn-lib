using Microsoft.Data.Sqlite;

using Neotales.Dapper;

namespace Neotales.Dapper.Sqlite;

/// <summary>Creates fresh SQLite connections for Dapper operations.</summary>
public sealed class SqliteConnectionFactory : IDapperConnectionFactory
{
    private readonly DapperConnectionFactory innerFactory;

    /// <summary>Initializes a new instance of the <see cref="SqliteConnectionFactory"/> class.Initializes the factory with a SQLite connection string.</summary>
    /// <param name="connectionString">The nonempty SQLite connection string used for each fresh connection.</param>
    public SqliteConnectionFactory(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        this.innerFactory = new DapperConnectionFactory(() => new SqliteConnection(connectionString));
    }

    /// <inheritdoc />
    public ValueTask<System.Data.Common.DbConnection> OpenConnectionAsync(
        CancellationToken cancellationToken = default) =>
        this.innerFactory.OpenConnectionAsync(cancellationToken);
}
