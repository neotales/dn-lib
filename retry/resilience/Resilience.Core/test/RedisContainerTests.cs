using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Neotales.Resilience.Core.Tests
{


    public sealed class RedisContainerTests
    {
        [Fact]
        public async Task Redis_container_starts_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new ContainerBuilder("redis:7.4.2-alpine")
                .WithPortBinding(6379, true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379))
                .Build();

            await container.StartAsync(TestContext.Current.CancellationToken);

            Assert.True(container.State is TestcontainersStates.Running);
            Assert.Equal(0, (await container.ExecAsync(["redis-cli", "ping"], TestContext.Current.CancellationToken)).ExitCode);
        }

        [Fact]
        public async Task Redis_container_can_restart_when_docker_is_available()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available.");
            await using var container = new ContainerBuilder("redis:7.4.2-alpine")
                .WithPortBinding(6379, true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379))
                .Build();

            await container.StartAsync(TestContext.Current.CancellationToken);
            await container.StopAsync(TestContext.Current.CancellationToken);
            await container.StartAsync(TestContext.Current.CancellationToken);

            Assert.True(container.State is TestcontainersStates.Running);
            Assert.Equal(0, (await container.ExecAsync(["redis-cli", "ping"], TestContext.Current.CancellationToken)).ExitCode);
        }

    }
}
