using System.Data.Common;

namespace Neotales.Dapper;

/// <summary>Opens a new database connection for each requested operation.</summary>
public interface IDapperConnectionFactory
{
    /// <summary>Creates and opens a fresh connection.</summary>
    /// <param name="cancellationToken">Cancels opening the connection.</param>
    /// <returns>An open connection that the caller must dispose.</returns>
    ValueTask<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);
}

/// <summary>Creates fresh ADO.NET connections from an application-provided factory.</summary>
/// <param name="createConnection">Creates a closed, fresh connection whose ownership transfers to the caller on open.</param>
public sealed class DapperConnectionFactory(Func<DbConnection> createConnection) : IDapperConnectionFactory
{
    private readonly Func<DbConnection> createConnection =
        createConnection ?? throw new ArgumentNullException(nameof(createConnection));

    /// <inheritdoc />
    public async ValueTask<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = this.createConnection()
            ?? throw new InvalidOperationException("The connection factory returned null.");
        try
        {
            if (connection.State != System.Data.ConnectionState.Closed)
                throw new InvalidOperationException("The connection factory must return a closed, fresh connection.");

            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
