using Dapper;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Neotales.Database.ContractTests;

public sealed class SampleStoreContractTests
{
    public static TheoryData<SqliteFixtureMode, StoreAdapterKind> StoreAdapters =>
        new()
        {
            { SqliteFixtureMode.InMemory, StoreAdapterKind.EntityFramework },
            { SqliteFixtureMode.InMemory, StoreAdapterKind.Dapper },
            { SqliteFixtureMode.File, StoreAdapterKind.EntityFramework },
            { SqliteFixtureMode.File, StoreAdapterKind.Dapper },
        };

    [Theory]
    [MemberData(nameof(StoreAdapters))]
    public async Task StoreRoundTripsTheSharedContract(
        SqliteFixtureMode mode,
        StoreAdapterKind adapterKind)
    {
        await using var database = await SqliteContractDatabase.CreateAsync(mode, TestContext.Current.CancellationToken);
        var clock = new ContractTestClock(DateTimeOffset.UnixEpoch);
        var ids = new ContractTestIds();
        var store = CreateStore(adapterKind, database);
        var note = new ContractNote(ids.Next(), "first note", clock.UtcNow);

        await database.ResetAsync(TestContext.Current.CancellationToken);
        await store.InitializeAsync(TestContext.Current.CancellationToken);
        await store.AddAsync(note, TestContext.Current.CancellationToken);

        var found = await store.FindAsync(note.Id, TestContext.Current.CancellationToken);

        Assert.Equal(note, found);
        Assert.Null(await store.FindAsync(ids.Next(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task FixturesDoNotShareStateWhenTestsRunInParallel()
    {
        await using var first = await SqliteContractDatabase.CreateAsync(SqliteFixtureMode.InMemory, TestContext.Current.CancellationToken);
        await using var second = await SqliteContractDatabase.CreateAsync(SqliteFixtureMode.InMemory, TestContext.Current.CancellationToken);
        var firstStore = new DapperContractNoteStore(first);
        var secondStore = new DapperContractNoteStore(second);
        var firstNote = new ContractNote("first", "first database", DateTimeOffset.UnixEpoch);
        var secondNote = new ContractNote("second", "second database", DateTimeOffset.UnixEpoch);

        await firstStore.InitializeAsync(TestContext.Current.CancellationToken);
        await secondStore.InitializeAsync(TestContext.Current.CancellationToken);
        await Task.WhenAll(
            firstStore.AddAsync(firstNote, TestContext.Current.CancellationToken),
            secondStore.AddAsync(secondNote, TestContext.Current.CancellationToken));

        Assert.Equal(firstNote, await firstStore.FindAsync(firstNote.Id, TestContext.Current.CancellationToken));
        Assert.Equal(secondNote, await secondStore.FindAsync(secondNote.Id, TestContext.Current.CancellationToken));
        Assert.Null(await firstStore.FindAsync(secondNote.Id, TestContext.Current.CancellationToken));
        Assert.Null(await secondStore.FindAsync(firstNote.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DeterministicHelpersAdvancePredictably()
    {
        var clock = new ContractTestClock(DateTimeOffset.UnixEpoch);
        var ids = new ContractTestIds();

        Assert.Equal("contract-00000001", ids.Next());
        Assert.Equal("contract-00000002", ids.Next());
        Assert.Equal(DateTimeOffset.UnixEpoch.AddMinutes(5), clock.Advance(TimeSpan.FromMinutes(5)));
    }

    private static IContractNoteStore CreateStore(StoreAdapterKind kind, SqliteContractDatabase database) =>
        kind switch
        {
            StoreAdapterKind.EntityFramework => new EntityFrameworkContractNoteStore(database),
            StoreAdapterKind.Dapper => new DapperContractNoteStore(database),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown store adapter."),
        };
}

public enum StoreAdapterKind
{
    EntityFramework,
    Dapper,
}

internal sealed record ContractNote(string Id, string Body, DateTimeOffset CreatedAt);

internal interface IContractNoteStore
{
    Task AddAsync(ContractNote note, CancellationToken cancellationToken);

    Task<ContractNote?> FindAsync(string id, CancellationToken cancellationToken);

    Task InitializeAsync(CancellationToken cancellationToken);
}

internal sealed class DapperContractNoteStore(SqliteContractDatabase database) : IContractNoteStore
{
    public async Task AddAsync(ContractNote note, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var command = new CommandDefinition(
            """
            INSERT INTO contract_notes (id, body, created_at)
            VALUES (@Id, @Body, @CreatedAt);
            """,
            note,
            cancellationToken: cancellationToken);
        await connection.ExecuteAsync(command);
    }

    public async Task<ContractNote?> FindAsync(string id, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var command = new CommandDefinition(
            """
            SELECT id AS Id, body AS Body, created_at AS CreatedAt
            FROM contract_notes
            WHERE id = @Id;
            """,
            new
            {
                Id = id
            },
            cancellationToken: cancellationToken);
        var storedNote = await connection.QuerySingleOrDefaultAsync<StoredContractNote>(command);
        return storedNote is null
            ? null
            : new ContractNote(
                storedNote.Id,
                storedNote.Body,
                DateTimeOffset.Parse(storedNote.CreatedAt, System.Globalization.CultureInfo.InvariantCulture));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var command = new CommandDefinition(
            """
            CREATE TABLE IF NOT EXISTS contract_notes (
                id TEXT NOT NULL PRIMARY KEY,
                body TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            """,
            cancellationToken: cancellationToken);
        await connection.ExecuteAsync(command);
    }

    private sealed record StoredContractNote(string Id, string Body, string CreatedAt);
}

internal sealed class EntityFrameworkContractNoteStore(SqliteContractDatabase database) : IContractNoteStore
{
    public async Task AddAsync(ContractNote note, CancellationToken cancellationToken)
    {
        await using var context = this.CreateContext();
        await context.Notes.AddAsync(note, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<ContractNote?> FindAsync(string id, CancellationToken cancellationToken)
    {
        await using var context = this.CreateContext();
        return await context.Notes.SingleOrDefaultAsync(note => note.Id == id, cancellationToken);
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var context = this.CreateContext();
        await context.Database.EnsureCreatedAsync(cancellationToken);
    }

    private ContractNotesContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ContractNotesContext>()
            .UseSqlite(database.ConnectionString)
            .Options;
        return new ContractNotesContext(options);
    }
}

internal sealed class ContractNotesContext(DbContextOptions<ContractNotesContext> options) : DbContext(options)
{
    public DbSet<ContractNote> Notes => this.Set<ContractNote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ContractNote>(builder =>
        {
            builder.ToTable("contract_notes");
            builder.HasKey(note => note.Id);
            builder.Property(note => note.Id).HasColumnName("id");
            builder.Property(note => note.Body).HasColumnName("body");
            builder.Property(note => note.CreatedAt).HasColumnName("created_at");
        });
    }
}
