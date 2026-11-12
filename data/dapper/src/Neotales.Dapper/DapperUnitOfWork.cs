using System.Data;
using System.Data.Common;

namespace Neotales.Dapper;

/// <summary>Owns one connection and transaction for a multi-repository operation.</summary>
public sealed class DapperUnitOfWork : IAsyncDisposable
{
    private readonly int commandTimeoutSeconds;
    private bool completed;
    private bool disposed;

    private DapperUnitOfWork(
        DbConnection connection,
        DbTransaction transaction,
        int commandTimeoutSeconds)
    {
        this.Connection = connection;
        this.Transaction = transaction;
        this.commandTimeoutSeconds = commandTimeoutSeconds;
    }

    /// <summary>Gets the connection owned by this unit of work.</summary>
    public DbConnection Connection
    {
        get;
    }

    /// <summary>Gets the transaction owned by this unit of work.</summary>
    public DbTransaction Transaction
    {
        get;
    }

    /// <summary>Begins a transaction on a fresh connection.</summary>
    /// <param name="connectionFactory">Opens a new connection owned by the unit of work.</param>
    /// <param name="options">Command settings, or null to use a 30-second timeout.</param>
    /// <param name="isolationLevel">The isolation level supported by the provider.</param>
    /// <param name="cancellationToken">Cancels connection opening and transaction creation.</param>
    /// <returns>A unit of work the caller must asynchronously dispose; disposal rolls back uncommitted work.</returns>
    public static async Task<DapperUnitOfWork> BeginAsync(
        IDapperConnectionFactory connectionFactory,
        DapperUnitOfWorkOptions? options = null,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        var commandTimeoutSeconds = (options ?? new DapperUnitOfWorkOptions()).GetCommandTimeoutSeconds();
        var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(isolationLevel, cancellationToken);
            return new DapperUnitOfWork(connection, transaction, commandTimeoutSeconds);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Creates a Dapper command bound to this unit of work's transaction.</summary>
    /// <param name="commandText">The nonempty SQL statement to execute.</param>
    /// <param name="parameters">Named parameter values, or null for no parameters.</param>
    /// <param name="cancellationToken">Cancels execution of the returned command.</param>
    /// <returns>A command using the owned transaction and configured timeout.</returns>
    public global::Dapper.CommandDefinition CreateCommand(
        string commandText,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(commandText);
        return new global::Dapper.CommandDefinition(
            commandText,
            parameters,
            this.Transaction,
            this.commandTimeoutSeconds,
            cancellationToken: cancellationToken);
    }

    /// <summary>Commits the transaction. A unit of work can be completed only once.</summary>
    /// <param name="cancellationToken">Cancels the commit request; cancellation does not guarantee rollback.</param>
    /// <returns>A task completing when the provider commits the transaction.</returns>
    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();
        this.ThrowIfCompleted();
        await this.Transaction.CommitAsync(cancellationToken);
        this.completed = true;
    }

    /// <summary>Rolls back the transaction. A unit of work can be completed only once.</summary>
    /// <param name="cancellationToken">Cancels the rollback request.</param>
    /// <returns>A task completing when the provider rolls back the transaction.</returns>
    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();
        this.ThrowIfCompleted();
        await this.Transaction.RollbackAsync(cancellationToken);
        this.completed = true;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (this.disposed)
            return;

        this.disposed = true;
        try
        {
            if (!this.completed)
                await this.Transaction.RollbackAsync();
        }
        finally
        {
            await this.Transaction.DisposeAsync();
            await this.Connection.DisposeAsync();
        }
    }

    private void ThrowIfCompleted()
    {
        if (this.completed)
            throw new InvalidOperationException("The unit of work is already complete.");
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(this.disposed, this);
    }
}
