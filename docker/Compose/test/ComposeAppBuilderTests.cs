namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeAppBuilderTests
    {
        [Fact]
        public void BuildDocument_merges_files_streams_documents_dotenv_and_expansion()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "compose-options-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var composePath = Path.Combine(directory, "compose.yaml");
            var dotEnvPath = Path.Combine(directory, ".env");
            try
            {
                var composeYaml = """
                    services:
                      app:
                        image: ${IMAGE_TOKEN}
                        environment:
                          DOTENV: ${DOTENV}
                          OVERRIDE: ${OVERRIDE}
                    """;
                File.WriteAllText(composePath, composeYaml);
                File.WriteAllText(
                    dotEnvPath,
                    "IMAGE_TOKEN=alpine:3.22\nDOTENV=dotenv\nOVERRIDE=dotenv\n");
                var streamYaml = """
                    services:
                      app:
                        environment:
                          DOTENV: stream
                    """;
                using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(streamYaml));
                var documentYaml = """
                    services:
                      app:
                        environment:
                          FROM: document
                    """;
                var document = ComposeDocument.Parse(documentYaml, "document.yaml");

                var builder = new ComposeAppBuilder()
                    .WithProjectDirectory(directory)
                    .AddFile("compose.yaml")
                    .AddDotEnv(".env")
                    .AddStream(stream, "stream.yaml")
                    .AddDocument(document)
                    .AddEnv("OVERRIDE", "explicit")
                    .WithEnvExpansion(new ComposeEnvExpansionOptions
                    {
                        ResolveVariable = key => key == "IMAGE_TOKEN"
                            ? "resolved/image:latest"
                            : null,
                    });
                var app = builder.BuildLocal(new QuietEngine());

                Assert.Equal("resolved/image:latest", app.Project.Services["app"].Image);
                Assert.Equal("stream", app.Project.Services["app"].Environment["DOTENV"]);
                Assert.Equal("explicit", app.Project.Services["app"].Environment["OVERRIDE"]);
                Assert.Equal("document", app.Project.Services["app"].Environment["FROM"]);
                Assert.Contains("resolved/image:latest", builder.BuildYaml(), StringComparison.Ordinal);
                Assert.Contains("resolved/image:latest", builder.BuildJson(), StringComparison.Ordinal);
                Assert.True(stream.CanRead);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Paths_expand_home_environment_and_relative_project_directories()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "compose-path-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var composeYaml = """
                    services:
                      app:
                        image: alpine
                    """;
                File.WriteAllText(Path.Combine(directory, "compose.yaml"), composeYaml);
                var memoryYaml = """
                    services:
                      app:
                        environment:
                          SOURCE: memory
                    """;
                var app = new ComposeAppBuilder()
                    .AddEnv("PROJECT_DIRECTORY", directory)
                    .AddEnv("COMPOSE_FILE", "compose.yaml")
                    .WithProjectDirectory("$PROJECT_DIRECTORY")
                    .AddFile("$COMPOSE_FILE")
                    .AddYaml(memoryYaml, "~/compose-memory.yaml")
                    .BuildLocal(new QuietEngine());

                Assert.Equal("memory", app.Project.Services["app"].Environment["SOURCE"]);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Env_expansion_command_substitution_is_explicit()
        {
            Assert.SkipWhen(OperatingSystem.IsWindows(), "The fixture command uses a POSIX shell.");

            var yaml = """
                services:
                  app:
                    image: $(echo resolved/image:latest)
                    pull_policy: never
                """;
            var app = new ComposeAppBuilder()
                .AddYaml(yaml)
                .WithEnvExpansion(new ComposeEnvExpansionOptions
                {
                    CommandSubstitution = true,
                    Shell = "/bin/sh",
                })
                .BuildLocal(new QuietEngine());

            Assert.Equal("resolved/image:latest", app.Project.Services["app"].Image);
        }

        [Fact]
        public void BuildLocal_merges_files_env_and_profiles()
        {
            var directory = Path.Combine(Path.GetTempPath(), "compose-app-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "compose.yaml");
            try
            {
                var yaml = """
                    services:
                      app:
                        image: alpine:${TAG}
                        pull_policy: never
                      extra:
                        image: alpine
                        profiles: [debug]
                        pull_policy: never
                    """;
                File.WriteAllText(path, yaml);
                var app = new ComposeAppBuilder()
                    .WithFile(path)
                    .WithYaml(
                        """
                        services:
                          app:
                            environment:
                              FROM: second
                        """,
                        Path.Combine(directory, "compose.override.yaml"))
                    .WithProjectName("demo")
                    .WithEnvironment(new Dictionary<string, string?> { ["TAG"] = "1" })
                    .BuildLocal(new QuietEngine());

                Assert.Equal("demo", app.Project.Name);
                Assert.Equal("alpine:1", app.Project.Services["app"].Image);
                Assert.Equal("second", app.Project.Services["app"].Environment["FROM"]);
                Assert.False(app.Project.Services.ContainsKey("extra"));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void BuildLocal_rejects_unknown_keys_in_strict_mode_and_keeps_extensions()
        {
            const string yaml = """
                name: demo
                x-owner: platform
                custom: true
                services:
                  app:
                    image: alpine
                    pull_policy: never
                """;

            var loose = new ComposeAppBuilder()
                .WithYaml(yaml)
                .WithValidationMode(ComposeValidationMode.Loose)
                .BuildLocal(new QuietEngine());
            Assert.Empty(loose.Project.Diagnostics);
            Assert.True(loose.Project.Extensions.ContainsKey("x-owner"));

            var strict = new ComposeAppBuilder()
                .WithYaml(yaml)
                .WithValidationMode(ComposeValidationMode.Strict);
            var error = Assert.Throws<DockerConfigurationException>(() => strict.BuildLocal(new QuietEngine()));
            Assert.Contains("CP3023", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void BuildDocument_ignore_removes_unknown_top_level_keys_and_keeps_extensions()
        {
            var builder = new ComposeAppBuilder()
                .WithYaml("""
                    x-owner: platform
                    custom: value
                    services:
                      app:
                        image: alpine
                    """)
                .WithParseMode(ComposeParseMode.Ignore);

            var document = builder.BuildDocument();
            var root = Assert.IsType<ComposeMappingNode>(document.Root);

            Assert.DoesNotContain(root.Entries, entry => entry.Key.Value == "custom");
            Assert.True(document.Extensions.ContainsKey("x-owner"));
            Assert.Contains("x-owner", document.ToJson(), StringComparison.Ordinal);
            Assert.DoesNotContain("custom", document.ToJson(), StringComparison.Ordinal);
        }

        [Fact]
        public async Task Local_up_stop_and_down_do_not_take_a_project()
        {
            var engine = new QuietEngine();
            var app = new ComposeAppBuilder()
                .WithYaml(
                    """
                    name: demo
                    services:
                      app:
                        image: alpine
                        pull_policy: never
                    """)
                .BuildLocal(engine);

            await app.ApplyAsync(TestContext.Current.CancellationToken);
            await app.StopAsync(cancellationToken: TestContext.Current.CancellationToken);
            await app.DownAsync(TestContext.Current.CancellationToken);

            Assert.Contains("create:demo-app-1", engine.Calls);
            Assert.Contains("start:demo-app-1", engine.Calls);
            Assert.Contains("stop:demo-app-1", engine.Calls);
            Assert.Contains("remove:demo-app-1", engine.Calls);
        }

        [Fact]
        public void BuildStack_rejects_a_specification_file()
        {
            var builder = new ComposeAppBuilder()
                .WithYaml(
                    """
                    name: demo
                    services:
                      app:
                        image: alpine
                    """);
            var error = Assert.Throws<DockerConfigurationException>(
                () => builder.BuildStack(
                    new QuietSwarm(),
                    Manager(),
                    new ComposeSwarmExecutionOptions { Enabled = true }));
            Assert.Contains("LocalSpecification", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task BuildSwarm_and_stack_carry_the_resolved_project()
        {
            const string yaml = """
                version: "3.8"
                services:
                  app:
                    image: alpine
                """;
            var capabilities = Manager();
            var options = new ComposeSwarmExecutionOptions { Enabled = true };
            var swarmEngine = new QuietSwarm();
            var swarm = new ComposeAppBuilder()
                .WithProjectName("demo")
                .WithYaml(yaml)
                .BuildSwarm(swarmEngine, capabilities, options);
            var created = await swarm.ApplyAsync(TestContext.Current.CancellationToken);
            Assert.Equal("app", Assert.Single(swarm.Plan.Services).Service);
            Assert.Equal("svc-1", Assert.Single(created).Id);

            var stackEngine = new QuietSwarm();
            var stack = new ComposeAppBuilder()
                .WithProjectName("demo")
                .WithYaml(yaml)
                .BuildStack(stackEngine, capabilities, options);
            var deployed = await stack.DeployAsync(cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal("app", stack.Project.Services["app"].Name);
            Assert.Equal("svc-1", Assert.Single(deployed).Id);
            Assert.Contains(stackEngine.Networks, name => name == "demo_default");
        }

        private static ComposeDockerCapabilities Manager()
            => new(new Version(1, 44), new Version(1, 24), "test", true, "swarm", SwarmManager: true);

        private sealed class QuietEngine : IComposeDockerEngine
        {
            internal List<string> Calls { get; } = [];

            private readonly List<ContainerListResponse> containers = [];

            public Task PullAsync(string image, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<ImageInspectResponse?> TryInspectImageAsync(string image, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public IAsyncEnumerable<ImagePullResponse> PullWithProgressAsync(string image, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public IAsyncEnumerable<ImagePullResponse> PushAsync(
                string image,
                ImagePushParameters? parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<ImageCommitResponse> CommitContainerAsync(
                ImageCommitParameters parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<IList<ContainerListResponse>> ListContainersAsync(CancellationToken cancellationToken)
                => Task.FromResult<IList<ContainerListResponse>>(this.containers.ToArray());

            public Task<ContainerInspectResponse> InspectContainerAsync(string name, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<DockerAttachment> AttachContainerAsync(
                string name,
                ContainerAttachParameters parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<ContainerProcessesResponse> ListProcessesAsync(
                string name,
                ContainerProcessesParameters? parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public IAsyncEnumerable<ContainerLogFrame> GetLogsAsync(
                string name,
                ContainerLogsParameters parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public IAsyncEnumerable<ContainerStatsResponse> GetStatsAsync(
                string name,
                ContainerStatsParameters? parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public IAsyncEnumerable<DockerEventResponse> GetEventsAsync(
                DockerEventsParameters? parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<ContainerWaitResponse> WaitContainerAsync(string name, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<IList<NetworkResponse>> ListNetworksAsync(CancellationToken cancellationToken)
                => Task.FromResult<IList<NetworkResponse>>([]);

            public Task<VolumeListResponse> ListVolumesAsync(CancellationToken cancellationToken)
                => Task.FromResult(new VolumeListResponse { Volumes = [] });

            public Task CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken)
            {
                this.Calls.Add("network:" + parameters.Name);
                return Task.CompletedTask;
            }

            public Task CreateVolumeAsync(VolumeCreateParameters parameters, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task CreateContainerAsync(CreateContainerParameters parameters, CancellationToken cancellationToken)
            {
                this.Calls.Add("create:" + parameters.Name);
                this.containers.Add(new ContainerListResponse
                {
                    Names = ["/" + parameters.Name],
                    Labels = parameters.Labels ?? new Dictionary<string, string>(),
                    Image = parameters.Image,
                });
                return Task.CompletedTask;
            }

            public Task ConnectNetworkAsync(
                string network,
                string container,
                IReadOnlyList<string> aliases,
                CancellationToken cancellationToken)
                => Task.CompletedTask;

            public Task StartContainerAsync(string name, CancellationToken cancellationToken)
            {
                this.Calls.Add("start:" + name);
                return Task.CompletedTask;
            }

            public Task StopContainerAsync(string name, CancellationToken cancellationToken)
            {
                this.Calls.Add("stop:" + name);
                return Task.CompletedTask;
            }

            public Task RestartContainerAsync(string name, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task KillContainerAsync(string name, string? signal, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task PauseContainerAsync(string name, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task UnpauseContainerAsync(string name, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<ExecCreateResponse> CreateExecAsync(
                string container,
                ExecCreateParameters parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public IAsyncEnumerable<ContainerLogFrame> StartExecAsync(
                string id,
                ExecStartParameters parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<ContainerArchiveResponse> GetArchiveAsync(
                string container,
                ContainerArchiveParameters parameters,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task ExtractArchiveAsync(
                string container,
                ContainerArchiveExtractParameters parameters,
                Stream archive,
                CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task<Stream> ExportContainerAsync(string container, CancellationToken cancellationToken)
                => throw new NotImplementedException();

            public Task RemoveContainerAsync(
                string name,
                ContainerRemoveParameters parameters,
                CancellationToken cancellationToken)
            {
                this.Calls.Add("remove:" + name);
                this.containers.RemoveAll(container => container.Names.Contains("/" + name));
                return Task.CompletedTask;
            }

            public Task RemoveNetworkAsync(string name, CancellationToken cancellationToken)
                => Task.CompletedTask;

            public Task RemoveVolumeAsync(string name, CancellationToken cancellationToken)
                => throw new NotImplementedException();
        }

        private sealed class QuietSwarm : IComposeSwarmEngine
        {
            internal List<string> Networks { get; } = [];

            public Task<IList<NetworkResponse>> ListNetworksAsync(
                NetworkListParameters? parameters = null,
                CancellationToken cancellationToken = default)
                => Task.FromResult<IList<NetworkResponse>>([]);

            public Task<NetworkCreateResponse> CreateNetworkAsync(
                NetworkCreateParameters parameters,
                CancellationToken cancellationToken = default)
            {
                this.Networks.Add(parameters.Name!);
                return Task.FromResult(new NetworkCreateResponse { Id = "net-1" });
            }

            public Task<IList<ConfigResponse>> ListConfigsAsync(
                ConfigListParameters? parameters = null,
                CancellationToken cancellationToken = default)
                => Task.FromResult<IList<ConfigResponse>>([]);

            public Task<ConfigCreateResponse> CreateConfigAsync(
                ConfigCreateParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotImplementedException();

            public Task<IList<SecretResponse>> ListSecretsAsync(
                SecretListParameters? parameters = null,
                CancellationToken cancellationToken = default)
                => Task.FromResult<IList<SecretResponse>>([]);

            public Task<SecretCreateResponse> CreateSecretAsync(
                SecretCreateParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotImplementedException();

            public Task<SwarmServiceCreateResponse> CreateServiceAsync(
                SwarmServiceCreateParameters parameters,
                CancellationToken cancellationToken = default)
                => Task.FromResult(new SwarmServiceCreateResponse { Id = "svc-1" });

            public Task<SwarmServiceResponse> InspectServiceAsync(
                string id,
                CancellationToken cancellationToken = default)
                => throw new NotImplementedException();

            public Task<IList<SwarmServiceResponse>> ListServicesAsync(
                SwarmServiceListParameters? parameters = null,
                CancellationToken cancellationToken = default)
                => Task.FromResult<IList<SwarmServiceResponse>>([]);

            public Task<SwarmServiceUpdateResponse> UpdateServiceAsync(
                string id,
                long version,
                SwarmServiceCreateParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotImplementedException();

            public async IAsyncEnumerable<ContainerLogFrame> GetServiceLogsAsync(
                string id,
                ContainerLogsParameters parameters,
                [System.Runtime.CompilerServices.EnumeratorCancellation]
                CancellationToken cancellationToken = default)
            {
                await Task.CompletedTask;
                yield break;
            }

            public Task RemoveServiceAsync(string id, CancellationToken cancellationToken = default)
                => Task.CompletedTask;
        }
    }
}
