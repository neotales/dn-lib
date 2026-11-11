using System.Text;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;

namespace Neotales.Docker.Compose.Tests
{

    public sealed partial class DockerComposeSwarmE2ETests
    {
        [Fact]
        public async Task Disposable_dind_manager_and_worker_runs_the_compose_service_on_the_worker()
        {
            if (!string.Equals(
                Environment.GetEnvironmentVariable("DOCKER_COMPOSE_SWARM_E2E_TESTS"),
                "1",
                StringComparison.Ordinal))
            {
                Assert.Skip(
                    "Set DOCKER_COMPOSE_SWARM_E2E_TESTS=1 to run the isolated nested-Docker Swarm fixture.");
            }

            Assert.SkipWhen(!OperatingSystem.IsLinux(), "The nested Docker-in-Docker Swarm fixture requires Linux.");

            await using var cluster = await SwarmClusterFixture.StartAsync(
                TestContext.Current.CancellationToken);
            using var manager = await cluster.ConnectManagerAsync(
                TestContext.Current.CancellationToken);
            using var worker = await cluster.ConnectWorkerAsync(
                TestContext.Current.CancellationToken);

            await manager.Swarm.InitializeAsync(
                new SwarmInitializeParameters
                {
                    ListenAddress = "0.0.0.0:2377",
                    AdvertiseAddress = cluster.ManagerAddress,
                },
                TestContext.Current.CancellationToken);
            var tokens = await WaitForJoinTokensAsync(manager, TestContext.Current.CancellationToken);
            await JoinUntilReadyAsync(
                worker,
                new SwarmJoinParameters
                {
                    JoinToken = tokens.Worker,
                    ListenAddress = "0.0.0.0:2377",
                    AdvertiseAddress = cluster.WorkerAddress,
                    RemoteAddresses = ["manager:2377"],
                },
                TestContext.Current.CancellationToken);
            await WaitForNodeCountAsync(manager, 2, TestContext.Current.CancellationToken);
            await foreach (var _ in worker.Images.PullImageAsync(
                new ImagePullParameters { FromImage = "alpine", Tag = "3.22" },
                TestContext.Current.CancellationToken))
            {
            }

            var capabilities = await WaitForManagerAsync(manager, TestContext.Current.CancellationToken);
            var workerInfo = await worker.System.GetSystemInfoAsync(
                TestContext.Current.CancellationToken);
            Assert.False(string.IsNullOrWhiteSpace(workerInfo.Swarm?.NodeId));

            var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "swarm", "worker.yaml");
            var options = new ComposeResolveOptions
            {
                EnableSwarmDeploy = true,
                ValidationMode = ComposeValidationMode.Strict,
                ProjectName = $"swarmwrk{Guid.NewGuid():N}",
            };
            var source = await File.ReadAllTextAsync(fixturePath, TestContext.Current.CancellationToken);
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(source, fixturePath)], options), options);
            var plan = ComposeSwarmPlanner.Create(project, capabilities, new ComposeSwarmExecutionOptions { Enabled = true });
            var executor = new DockerComposeSwarmExecutor(
                new DockerClientComposeSwarmEngine(manager));
            IReadOnlyList<ComposeSwarmServiceResult> created = [];
            try
            {
                created = await executor.ApplyAsync(plan, TestContext.Current.CancellationToken);
                var service = Assert.Single(created);
                var specification = (await manager.Swarm.InspectServiceAsync(service.Id, TestContext.Current.CancellationToken)).Specification;
                Assert.Equal(
                    "node.role == worker",
                    specification.GetProperty("TaskTemplate")
                        .GetProperty("Placement")
                        .GetProperty("Constraints")[0]
                        .GetString());
                var task = await WaitForRunningTaskAsync(manager, service.Id, TestContext.Current.CancellationToken);
                Assert.Equal(workerInfo.Swarm!.NodeId, task.NodeId);

                var logs = new List<string>();
                await foreach (var frame in executor.GetLogsAsync(
                    service,
                    new ContainerLogsParameters { StandardOutput = true, Tail = 10 },
                    TestContext.Current.CancellationToken))
                {
                    logs.Add(Encoding.UTF8.GetString(frame.Frame.Payload.Span));
                }

                Assert.Contains(logs, log => log.Contains("swarm-e2e", StringComparison.Ordinal));
            }
            finally
            {
                await executor.DownAsync(created, TestContext.Current.CancellationToken);
                await LeaveUntilReadyAsync(worker, parameters: null, TestContext.Current.CancellationToken);
                await LeaveUntilReadyAsync(
                    manager,
                    new SwarmLeaveParameters { Force = true },
                    TestContext.Current.CancellationToken);
            }
        }

        private static async Task<SwarmJoinTokens> WaitForJoinTokensAsync(DockerClient manager, CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 50; attempt++)
            {
                var swarm = await manager.Swarm.InspectAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(swarm.JoinTokens?.Worker))
                    return swarm.JoinTokens;

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken)
                    .ConfigureAwait(false);
            }

            throw new TimeoutException(
                "Nested Swarm manager did not publish join tokens.");
        }

        private static async Task JoinUntilReadyAsync(DockerClient worker, SwarmJoinParameters parameters, CancellationToken cancellationToken)
        {
            Exception? last = null;
            for (var attempt = 0; attempt < 50; attempt++)
            {
                try
                {
                    await worker.Swarm.JoinAsync(parameters, cancellationToken)
                        .ConfigureAwait(false);
                    return;
                }
                catch (DockerApiException exception)
                {
                    last = exception;
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (HttpRequestException exception)
                {
                    last = exception;
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken)
                        .ConfigureAwait(false);
                }
            }

            throw new TimeoutException(
                $"Worker could not join the nested Swarm. {last?.Message}");
        }

        private static async Task WaitForNodeCountAsync(DockerClient manager, int expected, CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 50; attempt++)
            {
                var nodes = await manager.Swarm.ListNodesAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (nodes.Count == expected)
                    return;

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken)
                    .ConfigureAwait(false);
            }

            throw new TimeoutException(
                $"Nested Swarm did not reach {expected} nodes.");
        }

        private static async Task<ComposeDockerCapabilities> WaitForManagerAsync(DockerClient manager, CancellationToken cancellationToken)
        {
            var probe = new DockerComposeCapabilityProbe(manager);
            for (var attempt = 0; attempt < 50; attempt++)
            {
                var result = await probe.ProbeAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (result.SwarmManager)
                    return result;

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken)
                    .ConfigureAwait(false);
            }

            throw new TimeoutException(
                "Nested Docker daemon did not become a Swarm manager.");
        }

        private static async Task<TaskResponse> WaitForRunningTaskAsync(DockerClient manager, string serviceId, CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                var tasks = await manager.Tasks.ListTasksAsync(
                    new TaskListParameters
                    {
                        Filters = new Dictionary<string, IReadOnlyList<string>>
                        {
                            ["service"] = [serviceId],
                        },
                    },
                    cancellationToken).ConfigureAwait(false);
                var running = tasks.FirstOrDefault(task =>
                    string.Equals(task.Status?.State, "running", StringComparison.OrdinalIgnoreCase));
                if (running is not null)
                    return running;

                await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken)
                    .ConfigureAwait(false);
            }

            var finalTasks = await manager.Tasks.ListTasksAsync(
                new TaskListParameters
                {
                    Filters = new Dictionary<string, IReadOnlyList<string>>
                    {
                        ["service"] = [serviceId],
                    },
                },
                cancellationToken).ConfigureAwait(false);
            var diagnostics = string.Join(
                "; ",
                finalTasks.Select(task =>
                    $"{task.Id}: {task.Status?.State} {task.Status?.Message} {task.Status?.Error}"));
            throw new TimeoutException(
                $"Nested Swarm service did not reach running state. Tasks: {diagnostics}");
        }

        private static async Task LeaveUntilReadyAsync(DockerClient client, SwarmLeaveParameters? parameters, CancellationToken cancellationToken)
        {
            Exception? last = null;
            for (var attempt = 0; attempt < 50; attempt++)
            {
                try
                {
                    await client.Swarm.LeaveAsync(parameters, cancellationToken)
                        .ConfigureAwait(false);
                    return;
                }
                catch (DockerApiException exception)
                {
                    last = exception;
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken)
                        .ConfigureAwait(false);
                }
            }

            throw new TimeoutException(
                $"Nested Swarm node could not leave. {last?.Message}");
        }

        private sealed class SwarmClusterFixture : IAsyncDisposable
        {
            private readonly INetwork network;
            private readonly DindNode manager;
            private readonly DindNode worker;

            internal SwarmClusterFixture(INetwork network, DindNode manager, DindNode worker)
            {
                this.network = network;
                this.manager = manager;
                this.worker = worker;
            }

            public string ManagerAddress
                => this.manager.Address;

            public string WorkerAddress
                => this.worker.Address;

            public static async Task<SwarmClusterFixture> StartAsync(
                CancellationToken cancellationToken)
            {
                var network = new NetworkBuilder().Build();
                await network.CreateAsync(cancellationToken).ConfigureAwait(false);
                DindNode? manager = null;
                DindNode? worker = null;
                try
                {
                    manager = await DindNode.StartAsync(network, "manager", cancellationToken).ConfigureAwait(false);
                    worker = await DindNode.StartAsync(network, "worker", cancellationToken).ConfigureAwait(false);
                    return new(network, manager, worker);
                }
                catch
                {
                    if (worker is not null)
                        await worker.DisposeAsync().ConfigureAwait(false);
                    if (manager is not null)
                        await manager.DisposeAsync().ConfigureAwait(false);
                    await network.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }

            public Task<DockerClient> ConnectManagerAsync(
                CancellationToken cancellationToken)
            {
                return this.manager.ConnectAsync(cancellationToken);
            }

            public Task<DockerClient> ConnectWorkerAsync(
                CancellationToken cancellationToken)
            {
                return this.worker.ConnectAsync(cancellationToken);
            }

            public async ValueTask DisposeAsync()
            {
                await this.worker.DisposeAsync().ConfigureAwait(false);
                await this.manager.DisposeAsync().ConfigureAwait(false);
                await this.network.DisposeAsync().ConfigureAwait(false);
            }
        }

        private sealed class DindNode : IAsyncDisposable
        {
            private readonly IContainer container;
            private readonly string directory;
            private readonly string address;

            internal DindNode(IContainer container, string directory, string address)
            {
                this.container = container;
                this.directory = directory;
                this.address = address;
            }

            public string Address
                => this.address;

            private string SocketPath
                => Path.Combine(this.directory, "docker.sock");

            public static async Task<DindNode> StartAsync(INetwork network, string alias, CancellationToken cancellationToken)
            {
                var directory = Path.Combine(Path.GetTempPath(), $"neotales-compose-swarm-{alias}-{Guid.NewGuid():N}");
                Directory.CreateDirectory(directory);
                var container = new ContainerBuilder("docker:29-dind")
                    .WithPrivileged(true)
                    .WithNetwork(network)
                    .WithNetworkAliases(alias)
                    .WithBindMount(directory, "/export", AccessMode.ReadWrite)
                    .WithEntrypoint("dockerd")
                    .WithCommand("--host=unix:///export/docker.sock", "--tls=false")
                    .Build();
                try
                {
                    await container.StartAsync(cancellationToken).ConfigureAwait(false);
                    for (var attempt = 0;
                        attempt < 100
                        && !File.Exists(Path.Combine(directory, "docker.sock"));
                        attempt++)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                    }

                    var permissions = await container.ExecAsync(["sh", "-c", "chmod a+rw /export/docker.sock"], cancellationToken).ConfigureAwait(false);
                    if (permissions.ExitCode != 0
                        || !File.Exists(Path.Combine(directory, "docker.sock")))
                    {
                        throw new TimeoutException(
                            "Nested Docker daemon did not create its exported Unix socket.");
                    }

                    var address = await ReadAddressAsync(container, cancellationToken)
                        .ConfigureAwait(false);
                    return new(container, directory, address);
                }
                catch
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                    if (Directory.Exists(directory))
                        Directory.Delete(directory, true);
                    throw;
                }
            }

            public async Task<DockerClient> ConnectAsync(
                CancellationToken cancellationToken)
            {
                var client = new DockerClient(
                    new DockerClientOptions
                    {
                        Endpoint = new Uri($"unix://{this.SocketPath}"),
                    });
                try
                {
                    for (var attempt = 0; attempt < 100; attempt++)
                    {
                        try
                        {
                            await client.System.PingAsync(cancellationToken)
                                .ConfigureAwait(false);
                            return client;
                        }
                        catch (HttpRequestException)
                        {
                            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                        }
                    }

                    throw new TimeoutException(
                        "Nested Docker daemon did not accept requests through its exported Unix socket.");
                }
                catch
                {
                    client.Dispose();
                    throw;
                }
            }

            public async ValueTask DisposeAsync()
            {
                await this.container.DisposeAsync().ConfigureAwait(false);
                if (Directory.Exists(this.directory))
                    Directory.Delete(this.directory, true);
            }

            private static async Task<string> ReadAddressAsync(IContainer container, CancellationToken cancellationToken)
            {
                for (var attempt = 0; attempt < 50; attempt++)
                {
                    var result = await container.ExecAsync(
                        [
                            "sh",
                            "-c",
                            "ip -4 -o addr show eth0 | awk '{print $4}' | cut -d/ -f1",
                        ],
                        cancellationToken).ConfigureAwait(false);
                    var address = result.Stdout.Trim();
                    if (result.ExitCode == 0 && address.Length > 0)
                        return address;

                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                }

                throw new TimeoutException(
                    "Nested Docker daemon did not report an IPv4 address.");
            }
        }
    }
}
