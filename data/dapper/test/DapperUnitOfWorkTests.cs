using System.Data.Common;

using Dapper;

using Neotales.Dapper;
using Neotales.Dapper.Sqlite;

namespace Neotales.Database.ContractTests;

public sealed class DapperUnitOfWorkTests
{
    [Fact]
    public async Task RepositoriesCommitTogetherOnOneTransaction()
    {
        await using var database = await SqliteContractDatabase.CreateAsync(
            SqliteFixtureMode.InMemory,
            TestContext.Current.CancellationToken);
        var factory = new SqliteConnectionFactory(database.ConnectionString);
        await CreateSchemaAsync(factory);

        await using (var unitOfWork = await DapperUnitOfWork.BeginAsync(
                         factory,
                         cancellationToken: TestContext.Current.CancellationToken))
        {
            await new FirstRepository(unitOfWork).AddAsync("one", TestContext.Current.CancellationToken);
            await new SecondRepository(unitOfWork).AddAsync("two", TestContext.Current.CancellationToken);
            await unitOfWork.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using var connection = await factory.OpenConnectionAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM contract_values;"));
    }

    [Fact]
    public async Task DisposalRollsBackAnUncommittedTransaction()
    {
        await using var database = await SqliteContractDatabase.CreateAsync(
            SqliteFixtureMode.InMemory,
            TestContext.Current.CancellationToken);
        var factory = new SqliteConnectionFactory(database.ConnectionString);
        await CreateSchemaAsync(factory);

        await using (var unitOfWork = await DapperUnitOfWork.BeginAsync(
                         factory,
                         cancellationToken: TestContext.Current.CancellationToken))
        {
            await new FirstRepository(unitOfWork).AddAsync("discarded", TestContext.Current.CancellationToken);
        }

        await using var connection = await factory.OpenConnectionAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM contract_values;"));
    }

    [Fact]
    public async Task UnitsOfWorkNeverShareConnections()
    {
        await using var database = await SqliteContractDatabase.CreateAsync(
            SqliteFixtureMode.InMemory,
            TestContext.Current.CancellationToken);
        var factory = new SqliteConnectionFactory(database.ConnectionString);

        DbConnection firstConnection;
        await using (var first = await DapperUnitOfWork.BeginAsync(
                         factory,
                         cancellationToken: TestContext.Current.CancellationToken))
        {
            firstConnection = first.Connection;
        }

        await using var second = await DapperUnitOfWork.BeginAsync(
            factory,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotSame(firstConnection, second.Connection);
    }

    [Fact]
    public async Task CommandsUseTheConfiguredTimeoutAndCancellationToken()
    {
        await using var database = await SqliteContractDatabase.CreateAsync(
            SqliteFixtureMode.InMemory,
            TestContext.Current.CancellationToken);
        var factory = new SqliteConnectionFactory(database.ConnectionString);
        using var cancellation = new CancellationTokenSource();
        await using var unitOfWork = await DapperUnitOfWork.BeginAsync(
            factory,
            new DapperUnitOfWorkOptions
            {
                CommandTimeout = TimeSpan.FromMilliseconds(1)
            },
            cancellationToken: cancellation.Token);

        var command = unitOfWork.CreateCommand("SELECT 1;", cancellationToken: cancellation.Token);

        Assert.Equal(1, command.CommandTimeout);
        Assert.Equal(cancellation.Token, command.CancellationToken);
    }

    [Fact]
    public async Task CancelledConnectionOpenIsNotAttempted()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var factory = new DapperConnectionFactory(
            () => throw new InvalidOperationException("The connection factory should not run."));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await factory.OpenConnectionAsync(cancellation.Token));
    }

    private static async Task CreateSchemaAsync(
        SqliteConnectionFactory factory)
    {
        await using var connection = await factory.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await connection.ExecuteAsync(
            """
            CREATE TABLE contract_values (
                value TEXT NOT NULL PRIMARY KEY
            );
            """);
    }

    private sealed class FirstRepository(DapperUnitOfWork unitOfWork)
    {
        public Task<int> AddAsync(
            string value,
            CancellationToken cancellationToken) =>
            unitOfWork.Connection.ExecuteAsync(
                unitOfWork.CreateCommand(
                    "INSERT INTO contract_values (value) VALUES (@Value);",
                    new
                    {
                        Value = value
                    },
                    cancellationToken));
    }

    private sealed class SecondRepository(DapperUnitOfWork unitOfWork)
    {
        public Task<int> AddAsync(
            string value,
            CancellationToken cancellationToken) =>
            unitOfWork.Connection.ExecuteAsync(
                unitOfWork.CreateCommand(
                    "INSERT INTO contract_values (value) VALUES (@Value);",
                    new
                    {
                        Value = value
                    },
                    cancellationToken));
    }
}
