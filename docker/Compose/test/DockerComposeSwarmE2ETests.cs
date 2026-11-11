using System.Net;
using System.Text;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.E2E)]
    [Trait(ComposeTestTraits.LongRunning, "true")]
    [Trait(ComposeTestTraits.Platform, ComposeTestTraits.Linux)]
    [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
    public sealed partial class DockerComposeSwarmE2ETests
    {
        [Fact]
        public async Task Disposable_dind_swarm_applies_updates_logs_and_removes_the_explicit_compose_service()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_SWARM_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_SWARM_E2E_TESTS=1 to run the isolated nested-Docker Swarm fixture.");
            Assert.SkipWhen(!OperatingSystem.IsLinux(), "The nested Docker-in-Docker Swarm fixture requires Linux.");

            await using var fixture = await SwarmDockerFixture.StartAsync(TestContext.Current.CancellationToken);
            using var client = await fixture.ConnectAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            await client.Swarm.InitializeAsync(new SwarmInitializeParameters { ListenAddress = "0.0.0.0:2377", AdvertiseAddress = "127.0.0.1" }, TestContext.Current.CancellationToken);
            var capabilities = await SwarmDockerFixture.WaitForSwarmAsync(client, TestContext.Current.CancellationToken);

            var config = await client.Configs.CreateConfigAsync(
                new ConfigCreateParameters
                {
                    Name = "swarm-e2e-config",
                    Data = Encoding.UTF8.GetBytes("fixture-config"),
                },
                TestContext.Current.CancellationToken);
            var secret = await client.Secrets.CreateSecretAsync(
                new SecretCreateParameters
                {
                    Name = "swarm-e2e-secret",
                    Data = Encoding.UTF8.GetBytes("fixture-secret"),
                },
                TestContext.Current.CancellationToken);

            var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "swarm", "compose.yaml");
            var options = new ComposeResolveOptions { EnableSwarmDeploy = true, ValidationMode = ComposeValidationMode.Strict, ProjectName = $"swarme2e{Guid.NewGuid():N}" };
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(await File.ReadAllTextAsync(fixturePath, TestContext.Current.CancellationToken), fixturePath)], options), options);
            var plan = ComposeSwarmPlanner.Create(
                project,
                capabilities,
                new ComposeSwarmExecutionOptions
                {
                    Enabled = true,
                    AllowPublishedPorts = true,
                    ExternalConfigIds = new Dictionary<string, string> { ["swarm-e2e-config"] = config.Id },
                    ExternalSecretIds = new Dictionary<string, string> { ["swarm-e2e-secret"] = secret.Id },
                });
            var executor = new DockerComposeSwarmExecutor(new DockerClientComposeSwarmEngine(client));
            IReadOnlyList<ComposeSwarmServiceResult> created = [];
            try
            {
                created = await executor.ApplyAsync(plan, TestContext.Current.CancellationToken);
                var service = Assert.Single(created);
                var specification = (await client.Swarm.InspectServiceAsync(service.Id, TestContext.Current.CancellationToken)).Specification;
                Assert.Equal("vip", specification.GetProperty("EndpointSpec").GetProperty("Mode").GetString());
                Assert.Equal(18080, specification.GetProperty("EndpointSpec").GetProperty("Ports")[0].GetProperty("PublishedPort").GetInt32());
                var container = specification.GetProperty("TaskTemplate").GetProperty("ContainerSpec");
                Assert.Equal("swarm-e2e-config", container.GetProperty("Configs")[0].GetProperty("ConfigName").GetString());
                Assert.Equal("swarm-e2e-secret", container.GetProperty("Secrets")[0].GetProperty("SecretName").GetString());
                Assert.Equal("node.role == manager", specification.GetProperty("TaskTemplate").GetProperty("Placement").GetProperty("Constraints")[0].GetString());
                await SwarmDockerFixture.WaitForRunningTaskAsync(client, service.Id, TestContext.Current.CancellationToken);
                var logs = new List<string>();
                await foreach (var frame in executor.GetLogsAsync(service, new ContainerLogsParameters { StandardOutput = true, Tail = 10 }, TestContext.Current.CancellationToken))
                    logs.Add(Encoding.UTF8.GetString(frame.Frame.Payload.Span));
                Assert.Contains(logs, log => log.Contains("swarm-e2e", StringComparison.Ordinal));
                await executor.UpdateAsync(service, Assert.Single(plan.Services), TestContext.Current.CancellationToken);
            }
            finally
            {
                await executor.DownAsync(created, TestContext.Current.CancellationToken);
                await SwarmDockerFixture.RemoveMaterialAsync(client, config.Id, secret.Id, TestContext.Current.CancellationToken);
            }
        }

        [Fact]
        public async Task Disposable_dind_swarm_stack_deploys_material_network_service_and_logs()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_SWARM_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_SWARM_E2E_TESTS=1 to run the isolated nested-Docker Swarm fixture.");
            Assert.SkipWhen(!OperatingSystem.IsLinux(), "The nested Docker-in-Docker Swarm fixture requires Linux.");

            await using var fixture = await SwarmDockerFixture.StartAsync(TestContext.Current.CancellationToken);
            using var client = await fixture.ConnectAsync(TestContext.Current.CancellationToken);
            await foreach (var _ in client.Images.PullImageAsync(new ImagePullParameters { FromImage = "alpine", Tag = "3.22" }, TestContext.Current.CancellationToken))
            {
            }

            await client.Swarm.InitializeAsync(new SwarmInitializeParameters { ListenAddress = "0.0.0.0:2377", AdvertiseAddress = "127.0.0.1" }, TestContext.Current.CancellationToken);
            var capabilities = await SwarmDockerFixture.WaitForSwarmAsync(client, TestContext.Current.CancellationToken);
            var projectName = $"stacke2e{Guid.NewGuid():N}";
            var yaml = """
                version: "3.8"
                configs:
                  app-config:
                    content: fixture-config
                secrets:
                  app-secret:
                    environment: STACK_SECRET
                services:
                  app:
                    image: alpine:3.22
                    command: [sh, -c, "cat /etc/stack/config; cat /run/secrets/stack/secret; echo stack-e2e; sleep 30"]
                    configs:
                      - source: app-config
                        target: /etc/stack/config
                    secrets:
                      - source: app-secret
                        target: /run/secrets/stack/secret
                    deploy:
                      replicas: 1
                      placement:
                        constraints: [node.role == manager]
                """;
            var document = ComposeDocument.Parse(yaml, "stack.yaml");
            var options = new ComposeResolveOptions { EnableSwarmDeploy = true, ValidationMode = ComposeValidationMode.Strict, ProjectName = projectName };
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([document], options), options);
            var stack = new DockerComposeStackExecutor(new DockerClientComposeSwarmEngine(client));
            var swarm = new DockerComposeSwarmExecutor(new DockerClientComposeSwarmEngine(client));
            IReadOnlyList<ComposeSwarmServiceResult> created = [];
            try
            {
                created = await stack.DeployAsync(
                    document,
                    project,
                    capabilities,
                    new ComposeSwarmExecutionOptions { Enabled = true },
                    new ComposeMaterializationPolicy
                    {
                        Environment = new Dictionary<string, string?> { ["STACK_SECRET"] = "fixture-secret" },
                        AllowLocalSecrets = true,
                    },
                    cancellationToken: TestContext.Current.CancellationToken);
                var service = Assert.Single(created);
                var specification = (await client.Swarm.InspectServiceAsync(service.Id, TestContext.Current.CancellationToken)).Specification;
                Assert.Equal(projectName, specification.GetProperty("Labels").GetProperty("com.docker.stack.namespace").GetString());
                Assert.Equal($"{projectName}_app-config", specification.GetProperty("TaskTemplate").GetProperty("ContainerSpec").GetProperty("Configs")[0].GetProperty("ConfigName").GetString());
                Assert.Equal($"{projectName}_app-secret", specification.GetProperty("TaskTemplate").GetProperty("ContainerSpec").GetProperty("Secrets")[0].GetProperty("SecretName").GetString());
                Assert.False(string.IsNullOrWhiteSpace(specification.GetProperty("TaskTemplate").GetProperty("Networks")[0].GetProperty("Target").GetString()));
                var networks = await client.Networks.ListNetworksAsync(cancellationToken: TestContext.Current.CancellationToken);
                Assert.Contains(networks, network => network.Name == $"{projectName}_default");
                await SwarmDockerFixture.WaitForRunningTaskAsync(client, service.Id, TestContext.Current.CancellationToken);
                var logs = new List<string>();
                await foreach (var frame in swarm.GetLogsAsync(service, new ContainerLogsParameters { StandardOutput = true, Tail = 20 }, TestContext.Current.CancellationToken))
                    logs.Add(Encoding.UTF8.GetString(frame.Frame.Payload.Span));
                var text = string.Concat(logs);
                Assert.Contains("fixture-config", text, StringComparison.Ordinal);
                Assert.Contains("fixture-secret", text, StringComparison.Ordinal);
                Assert.Contains("stack-e2e", text, StringComparison.Ordinal);
            }
            finally
            {
                await swarm.DownAsync(created, TestContext.Current.CancellationToken);
                await SwarmDockerFixture.RemoveStackMaterialAsync(client, projectName, TestContext.Current.CancellationToken);
            }
        }

        private sealed class SwarmDockerFixture : IAsyncDisposable
        {
            private readonly IContainer container;
            private readonly string directory;

            internal SwarmDockerFixture(IContainer container, string directory)
            {
                this.container = container;
                this.directory = directory;
            }

            private string SocketPath
                => Path.Combine(this.directory, "docker.sock");

            public static async Task<SwarmDockerFixture> StartAsync(CancellationToken cancellationToken)
            {
                var directory = Path.Combine(Path.GetTempPath(), $"neotales-swarm-socket-{Guid.NewGuid():N}");
                Directory.CreateDirectory(directory);
                var container = new ContainerBuilder("docker:29-dind")
                    .WithPrivileged(true)
                    .WithBindMount(directory, "/export", AccessMode.ReadWrite)

                    // Bypass docker:dind's entrypoint: it adds an unauthenticated TCP
                    // listener even when this fixture supplies a Unix host argument.
                    .WithEntrypoint("dockerd")
                    .WithCommand("--host=unix:///export/docker.sock", "--tls=false")
                    .Build();
                try
                {
                    await container.StartAsync(cancellationToken).ConfigureAwait(false);
                    for (var attempt = 0; attempt < 100 && !File.Exists(Path.Combine(directory, "docker.sock")); attempt++)
                        await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                    var permissions = await container.ExecAsync(["sh", "-c", "chmod a+rw /export/docker.sock"], cancellationToken).ConfigureAwait(false);
                    if (permissions.ExitCode != 0 || !File.Exists(Path.Combine(directory, "docker.sock")))
                        throw new TimeoutException("Nested Docker daemon did not create its exported Unix socket.");
                    return new(container, directory);
                }
                catch
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                    if (Directory.Exists(directory))
                        Directory.Delete(directory, true);
                    throw;
                }
            }

            public async Task<DockerClient> ConnectAsync(CancellationToken cancellationToken)
            {
                var client = new DockerClient(new DockerClientOptions { Endpoint = new Uri($"unix://{this.SocketPath}") });
                try
                {
                    for (var attempt = 0; attempt < 100; attempt++)
                    {
                        try
                        {
                            await client.System.PingAsync(cancellationToken).ConfigureAwait(false);
                            return client;
                        }
                        catch (HttpRequestException)
                        {
                            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                        }
                    }

                    throw new TimeoutException("Nested Docker daemon did not accept requests through its exported Unix socket.");
                }
                catch
                {
                    client.Dispose();
                    throw;
                }
            }

            public static async Task<ComposeDockerCapabilities> WaitForSwarmAsync(DockerClient client, CancellationToken cancellationToken)
            {
                var probe = new DockerComposeCapabilityProbe(client);
                for (var attempt = 0; attempt < 50; attempt++)
                {
                    var result = await probe.ProbeAsync(cancellationToken).ConfigureAwait(false);
                    if (result.SwarmAvailable)
                        return result;
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                }

                throw new TimeoutException("Nested Docker daemon did not become a Swarm manager.");
            }

            public static async Task WaitForRunningTaskAsync(DockerClient client, string serviceId, CancellationToken cancellationToken)
            {
                for (var attempt = 0; attempt < 100; attempt++)
                {
                    var tasks = await client.Tasks.ListTasksAsync(new TaskListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["service"] = [serviceId] } }, cancellationToken).ConfigureAwait(false);
                    if (tasks.Any(task => string.Equals(task.Status?.State, "running", StringComparison.OrdinalIgnoreCase)))
                        return;
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                }

                var finalTasks = await client.Tasks.ListTasksAsync(new TaskListParameters { Filters = new Dictionary<string, IReadOnlyList<string>> { ["service"] = [serviceId] } }, cancellationToken).ConfigureAwait(false);
                var diagnostics = string.Join("; ", finalTasks.Select(task => $"{task.Id}: {task.Status?.State} {task.Status?.Message} {task.Status?.Error}"));
                throw new TimeoutException($"Nested Swarm service did not reach running state. Tasks: {diagnostics}");
            }

            public static async Task RemoveMaterialAsync(DockerClient client, string configId, string secretId, CancellationToken cancellationToken)
            {
                for (var attempt = 0; attempt < 100; attempt++)
                {
                    try
                    {
                        await client.Configs.RemoveConfigAsync(configId, cancellationToken).ConfigureAwait(false);
                        await client.Secrets.RemoveSecretAsync(secretId, cancellationToken).ConfigureAwait(false);
                        return;
                    }
                    catch (HttpRequestException) when (attempt < 99)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                    }
                }

                throw new TimeoutException("Nested Swarm fixture could not remove its config and secret.");
            }

            public static async Task RemoveStackMaterialAsync(DockerClient client, string projectName, CancellationToken cancellationToken)
            {
                for (var attempt = 0; attempt < 100; attempt++)
                {
                    try
                    {
                        await RemoveIfExistsAsync(
                            () => client.Configs.RemoveConfigAsync($"{projectName}_app-config", cancellationToken)).ConfigureAwait(false);
                        await RemoveIfExistsAsync(
                            () => client.Secrets.RemoveSecretAsync($"{projectName}_app-secret", cancellationToken)).ConfigureAwait(false);
                        await RemoveIfExistsAsync(
                            () => client.Networks.RemoveNetworkAsync($"{projectName}_default", cancellationToken)).ConfigureAwait(false);
                        return;
                    }
                    catch (DockerApiException) when (attempt < 99)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                    }
                }

                throw new TimeoutException("Nested Swarm fixture could not remove its stack material.");

                static async Task RemoveIfExistsAsync(Func<Task> remove)
                {
                    try
                    {
                        await remove().ConfigureAwait(false);
                    }
                    catch (DockerApiException error) when (error.StatusCode == HttpStatusCode.NotFound)
                    {
                    }
                }
            }

            public async ValueTask DisposeAsync()
            {
                await this.container.DisposeAsync().ConfigureAwait(false);
                if (Directory.Exists(this.directory))
                    Directory.Delete(this.directory, true);
            }
        }
    }
}
