using System.Text.Json;

namespace Neotales.Docker.Compose.Tests
{
    public sealed partial class DockerComposeExecutorTests
    {
        [Fact]
        public async Task Extends_merges_parent_fields_before_service_selection_and_apply()
        {
            var options = new ComposeResolveOptions { Services = new HashSet<string>(["app"], StringComparer.Ordinal) };
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse("""
                name: fieldtest
                services:
                  base:
                    image: alpine:3.22
                    environment: { BASE: inherited, SHARED: parent }
                    command: [echo, parent]
                  app:
                    extends: { service: base }
                    environment: { CHILD: retained, SHARED: child }
                    command: [echo, child]
                """)], options), options);
            var engine = new RecordingEngine();
            await new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            var request = Assert.Single(engine.Created);
            Assert.Equal("alpine:3.22", request.Image);
            Assert.Contains("BASE=inherited", request.Environment!);
            Assert.Contains("SHARED=child", request.Environment!);
            Assert.Equal(["echo", "child"], request.Command);
        }

        [Fact]
        public async Task Local_file_secrets_and_configs_survive_in_readonly_mount_requests()
        {
            var root = Path.Combine(Path.GetTempPath(), "compose-material-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                await File.WriteAllTextAsync(Path.Combine(root, "token.txt"), "synthetic-secret", TestContext.Current.CancellationToken);
                await File.WriteAllTextAsync(Path.Combine(root, "app.conf"), "enabled=true", TestContext.Current.CancellationToken);
                var project = Project("""
                    name: materialtest
                    services:
                      app:
                        image: alpine:3.22
                        secrets: [token]
                        configs:
                          - source: settings
                            target: /etc/app.conf
                    secrets:
                      token: { file: ./token.txt }
                    configs:
                      settings: { file: ./app.conf }
                    """, Path.Combine(root, "compose.yaml"));
                var engine = new RecordingEngine();
                await new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                var request = Assert.Single(engine.Created);
                Assert.Contains($"{Path.Combine(root, "token.txt")}:/run/secrets/token:ro", request.HostConfig!.Binds!);
                Assert.Contains($"{Path.Combine(root, "app.conf")}:/etc/app.conf:ro", request.HostConfig.Binds!);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task Deploy_resource_limits_and_reservations_reach_host_config()
        {
            var project = Project("""
                name: resourcetest
                services:
                  app:
                    image: alpine:3.22
                    deploy:
                      resources:
                        limits: { cpus: '0.5', memory: 64m, pids: 32 }
                        reservations:
                          cpus: '0.25'
                          memory: 32m
                          devices:
                            - driver: nvidia
                              count: 1
                              capabilities: [gpu]
                """);
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Path.Contains("deploy", StringComparison.Ordinal));
            var engine = new RecordingEngine();
            await new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            var host = Assert.Single(engine.Created).HostConfig!;
            Assert.Equal(500_000_000, host.NanoCpus);
            Assert.Equal(67_108_864, host.Memory);
            Assert.Equal(33_554_432, host.MemoryReservation);
            Assert.Equal(32, host.PidsLimit);
            Assert.Equal("nvidia", Assert.Single(host.DeviceRequests!).Driver);
            Assert.Equal(0.25m, project.Services["app"].Deploy!.Resources!.CpuReservation);
        }

        [Fact]
        public async Task Generated_materials_use_the_policy_and_are_removed_only_after_down()
        {
            var root = Path.Combine(Path.GetTempPath(), "compose-staged-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var project = Project("""
                    name: stagedtest
                    services:
                      app:
                        image: alpine:3.22
                        secrets: [token]
                        configs: [settings]
                    secrets:
                      token: { environment: TEST_TOKEN }
                    configs:
                      settings: { content: 'enabled=true' }
                    """, Path.Combine(root, "compose.yaml"));
                var engine = new RecordingEngine();
                var executor = new DockerComposeExecutor(engine)
                {
                    ExecutionOptions = new ComposeExecutionOptions
                    {
                        MaterialDirectory = Path.Combine(root, "materials"),
                        MaterializationPolicy = new ComposeMaterializationPolicy
                        {
                            Environment = new Dictionary<string, string?> { ["TEST_TOKEN"] = "synthetic-env-value" },
                        },
                    },
                };
                await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                var binds = Assert.Single(engine.Created).HostConfig!.Binds!;
                const string suffix = ":/run/secrets/token:ro";
                var bind = binds.Single(value => value.EndsWith(suffix, StringComparison.Ordinal));
                var source = bind[..^suffix.Length];
                Assert.True(File.Exists(source));
                Assert.Equal("synthetic-env-value", await File.ReadAllTextAsync(source, TestContext.Current.CancellationToken));
                Assert.DoesNotContain("synthetic-env-value", string.Join(',', binds), StringComparison.Ordinal);
                await executor.DownAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                Assert.False(File.Exists(source));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Theory]
        [InlineData("services: { a: { extends: b }, b: { extends: a } }")]
        [InlineData("services: { app: { extends: missing } }")]
        public void Invalid_extends_cannot_be_applied_as_a_partial_child(string source)
        {
            var project = Project(source);
            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Severity == ComposeDiagnosticSeverity.Error && diagnostic.Path.EndsWith("extends", StringComparison.Ordinal));
            Assert.Throws<DockerConfigurationException>(() => ComposePlanner.Create(project));
        }

        [Fact]
        public void Deploy_resources_retain_unlimited_values_and_reject_conflicting_limits()
        {
            var unlimited = Project("""
                services:
                  app:
                    image: alpine:3.22
                    deploy:
                      resources:
                        limits: { cpus: '0', pids: -1 }
                """);
            Assert.Equal(0, unlimited.Services["app"].Cpus);
            Assert.Equal(-1, unlimited.Services["app"].PidsLimit);
            Assert.DoesNotContain(unlimited.Diagnostics, diagnostic => diagnostic.Severity == ComposeDiagnosticSeverity.Error);
            var conflict = Project("""
                services:
                  app:
                    image: alpine:3.22
                    mem_limit: 32m
                    deploy:
                      resources:
                        limits: { memory: 64m }
                """);
            Assert.Contains(conflict.Diagnostics, diagnostic => diagnostic.Code == "CP3116");
        }

        [Fact]
        public void Inherited_build_secrets_and_ssh_reach_the_default_driver_request()
        {
            var project = Project("""
                services:
                  base:
                    build:
                      context: .
                      secrets:
                        - source: token
                          target: api_token
                      ssh: [default]
                  app:
                    extends: base
                    image: example/app:test
                secrets:
                  token: { environment: BUILD_TOKEN }
                """);
            var request = DockerComposeBuilder.CreateRequest(project, "app");
            Assert.Equal("BUILD_TOKEN", request.BuildSecrets["api_token"].Environment);
            Assert.Equal(string.Empty, request.BuildKitSettings!.Ssh["default"]);
            using var engine = new DockerClientBuilder().Build();
            Assert.Null(new DockerComposeBuildKitBuilder(engine).Endpoint);
        }

        [Fact]
        public async Task Use_api_socket_survives_apply_and_remains_a_policy_controlled_host_mount()
        {
            var project = Project("""
                name: sockettest
                services:
                  app:
                    image: alpine:3.22
                    use_api_socket: true
                """);
            var engine = new RecordingEngine();
            var socketPath = Path.Combine(AppContext.BaseDirectory, "engine.sock");
            var executor = new DockerComposeExecutor(engine)
            {
                ExecutionOptions = new ComposeExecutionOptions { ApiSocketPath = socketPath },
            };
            await executor.ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Contains($"{socketPath}:/var/run/docker.sock:rw", Assert.Single(engine.Created).HostConfig!.Binds!);
            Assert.Throws<DockerConfigurationException>(() => ComposePlanner.Create(project, new ComposePlanOptions { PullImages = false, Policy = new ComposePlanPolicy() }));
        }

        [Fact]
        public async Task Mac_address_is_on_the_priority_network_endpoint_not_removed_engine_config_field()
        {
            var project = Project("""
                name: mactest
                services:
                  app:
                    image: alpine:3.22
                    mac_address: '02:42:ac:11:00:03'
                    networks:
                      secondary: { priority: 0 }
                      primary: { priority: 100, aliases: [app.internal] }
                networks:
                  secondary: {}
                  primary: {}
                """);
            var engine = new RecordingEngine();
            await new DockerComposeExecutor(engine).ApplyAsync(project, cancellationToken: TestContext.Current.CancellationToken);
            var request = Assert.Single(engine.Created);
            Assert.Null(request.MacAddress);
            Assert.Equal("02:42:ac:11:00:03", request.NetworkingConfiguration!.Endpoints["mactest_primary"].MacAddress);
            Assert.Null(request.NetworkingConfiguration.Endpoints["mactest_secondary"].MacAddress);
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(request));
            Assert.False(json.RootElement.TryGetProperty("MacAddress", out _));
            Assert.Equal("02:42:ac:11:00:03", json.RootElement.GetProperty("NetworkingConfig").GetProperty("EndpointsConfig").GetProperty("mactest_primary").GetProperty("MacAddress").GetString());
        }

        [Fact]
        public async Task Socket_apply_keeps_external_extends_and_local_secret_in_the_container_shape()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available: /var/run/docker.sock is absent.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            var token = timeout.Token;
            var root = Path.Combine(Path.GetTempPath(), "compose-fields-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var name = "composefields" + Guid.NewGuid().ToString("N");
            ComposeProject? project = null;
            using var client = new DockerClientBuilder().WithEndpoint(new Uri("unix:///var/run/docker.sock")).Build();
            var executor = new DockerComposeExecutor(client);
            try
            {
                await File.WriteAllTextAsync(Path.Combine(root, "base.yaml"), """
                    services:
                      base:
                        image: alpine:3.22
                        command: [sh, -c, 'test -f /run/secrets/token && exec sleep 30']
                        stop_grace_period: 1s
                        environment: { INHERITED: retained }
                        secrets: [token]
                    """, token);
                await File.WriteAllTextAsync(Path.Combine(root, "token.txt"), "synthetic-only", token);
                var source = $$"""
                    name: {{name}}
                    services:
                      app:
                        extends: { file: base.yaml, service: base }
                        use_api_socket: true
                        mac_address: '02:42:ac:11:00:04'
                        networks: [appnet]
                        deploy:
                          resources:
                            limits: { memory: 64m, cpus: '0.5' }
                    networks:
                      appnet: {}
                    secrets:
                      token: { file: ./token.txt }
                    """;
                project = Project(source, Path.Combine(root, "compose.yaml"));
                await executor.ApplyAsync(project, cancellationToken: token);
                var inspected = await client.Inspect.InspectAsync($"{name}-app-1", DockerInspectObjectType.Container, cancellationToken: token);
                var config = inspected.Value.GetProperty("Config");
                Assert.Contains(config.GetProperty("Env").EnumerateArray(), value => value.GetString() == "INHERITED=retained");
                var secret = inspected.Value.GetProperty("Mounts").EnumerateArray().Single(value => value.GetProperty("Destination").GetString() == "/run/secrets/token");
                Assert.Equal(Path.Combine(root, "token.txt"), secret.GetProperty("Source").GetString());
                Assert.False(secret.GetProperty("RW").GetBoolean());
                Assert.Contains(inspected.Value.GetProperty("Mounts").EnumerateArray(), value => value.GetProperty("Destination").GetString() == "/var/run/docker.sock");
                Assert.Equal(67_108_864, inspected.Value.GetProperty("HostConfig").GetProperty("Memory").GetInt64());
                Assert.Equal("02:42:ac:11:00:04", inspected.Value.GetProperty("NetworkSettings").GetProperty("Networks").GetProperty($"{name}_appnet").GetProperty("MacAddress").GetString());
                Assert.True(inspected.Value.GetProperty("State").GetProperty("Running").GetBoolean());
            }
            finally
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                if (project is not null)
                    await executor.DownAsync(project, cancellationToken: cleanup.Token);
                Directory.Delete(root, true);
            }
        }
    }
}
