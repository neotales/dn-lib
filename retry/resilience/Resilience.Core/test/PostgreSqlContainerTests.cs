using Testcontainers.PostgreSql;

namespace Neotales.Resilience.Core.Tests
{


    public sealed class PostgreSqlContainerTests
    {
        [Fact]
        public async Task Postgre_sql_container_starts_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new PostgreSqlBuilder("postgres:17.4-alpine")
                .Build();

            await container.StartAsync(TestContext.Current.CancellationToken);

            Assert.NotEmpty(container.GetConnectionString());
            Assert.Equal(0, (await container.ExecAsync(["pg_isready"], TestContext.Current.CancellationToken)).ExitCode);
        }

        [Fact]
        public async Task Postgre_sql_container_can_restart_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new PostgreSqlBuilder("postgres:17.4-alpine")
                .Build();

            await container.StartAsync(TestContext.Current.CancellationToken);
            await container.StopAsync(TestContext.Current.CancellationToken);
            await container.StartAsync(TestContext.Current.CancellationToken);

            Assert.NotEmpty(container.GetConnectionString());
            Assert.Equal(0, (await container.ExecAsync(["pg_isready"], TestContext.Current.CancellationToken)).ExitCode);
        }

        [Fact]
        public async Task Bulkhead_rejects_concurrent_postgre_sql_operation_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new PostgreSqlBuilder("postgres:17.4-alpine").Build();
            await container.StartAsync(TestContext.Current.CancellationToken);
            var bulkhead = new Bulkhead(options: new BulkheadOptions { MaxConcurrency = 1, MaxQueue = 0 });
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var running = bulkhead.ExecuteAsync(async context =>
            {
                entered.SetResult();
                await release.Task.WaitAsync(context.CancellationToken);
                return await container.ExecAsync(["pg_isready"], context.CancellationToken);
            });

            await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
            var rejected = await bulkhead.ExecuteAsync(_ => ValueTask.FromResult(1));
            release.SetResult();
            await running;

            Assert.Equal(OutcomeType.Rejected, rejected.Type);
        }

    }
}
