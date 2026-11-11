namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class DockerComposeSwarmExecutorTests
    {
        [Fact]
        public async Task Apply_creates_explicit_services_and_down_removes_only_returned_ids()
        {
            var engine = new RecordingEngine();
            var executor = new DockerComposeSwarmExecutor(engine);
            var plan = new ComposeSwarmPlan(
                "demo",
                "digest",
                [
                new("app", new SwarmServiceCreateParameters { Name = "demo_app" }),
                new("worker", new SwarmServiceCreateParameters { Name = "demo_worker" }),
            ]);

            var created = await executor.ApplyAsync(plan, TestContext.Current.CancellationToken);
            await executor.DownAsync(created, TestContext.Current.CancellationToken);

            Assert.Equal(["demo_app", "demo_worker"], engine.Created);
            Assert.Equal(["service-2", "service-1"], engine.Removed);
        }

        [Fact]
        public async Task Apply_cleans_only_services_created_by_this_call_when_later_create_fails()
        {
            var engine = new RecordingEngine { FailOn = "demo_worker" };
            var plan = new ComposeSwarmPlan(
                "demo",
                "digest",
                [
                new("app", new SwarmServiceCreateParameters { Name = "demo_app" }),
                new("worker", new SwarmServiceCreateParameters { Name = "demo_worker" }),
            ]);

            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => new DockerComposeSwarmExecutor(engine).ApplyAsync(plan, TestContext.Current.CancellationToken));

            Assert.Equal(["service-1"], engine.Removed);
        }

        [Fact]
        public async Task Update_uses_inspected_resource_version_and_explicit_service_identity()
        {
            var engine = new RecordingEngine { Version = 42 };
            var executor = new DockerComposeSwarmExecutor(engine);
            var result = await executor.UpdateAsync(
                new ComposeSwarmServiceResult("app", "service-1"),
                new ComposeSwarmServicePlan("app", new SwarmServiceCreateParameters { Name = "demo_app" }),
                TestContext.Current.CancellationToken);

            Assert.Equal(42, engine.UpdatedVersion);
            Assert.Equal("service-1", engine.UpdatedId);
            Assert.NotNull(result);
            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => executor.UpdateAsync(
                    new ComposeSwarmServiceResult("app", "service-1"),
                    new ComposeSwarmServicePlan("worker", new SwarmServiceCreateParameters()),
                    TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Get_logs_retains_explicit_compose_and_engine_service_identity()
        {
            var engine = new RecordingEngine();
            var frames = new List<ComposeSwarmLogFrame>();

            await foreach (var frame in new DockerComposeSwarmExecutor(engine)
                .GetLogsAsync(
                    new ComposeSwarmServiceResult("app", "service-1"),
                    cancellationToken: TestContext.Current.CancellationToken))
            {
                frames.Add(frame);
            }

            var result = Assert.Single(frames);
            Assert.Equal("app", result.Service);
            Assert.Equal("service-1", result.ServiceId);
            Assert.Equal("service-1", System.Text.Encoding.UTF8.GetString(result.Frame.Payload.Span));
        }

        private sealed class RecordingEngine : IComposeSwarmEngine
        {
            public List<string> Created { get; } = [];

            public List<string> Removed { get; } = [];

            public string? FailOn
            {
                get; init;
            }

            public long Version { get; init; } = 1;

            public string? UpdatedId
            {
                get; private set;
            }

            public long? UpdatedVersion
            {
                get; private set;
            }

            public Task<IList<NetworkResponse>> ListNetworksAsync(NetworkListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<NetworkResponse>>([]);

            public Task<NetworkCreateResponse> CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken = default)
                => Task.FromResult(new NetworkCreateResponse { Id = parameters.Name });

            public Task<IList<ConfigResponse>> ListConfigsAsync(ConfigListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<ConfigResponse>>([]);

            public Task<ConfigCreateResponse> CreateConfigAsync(ConfigCreateParameters parameters, CancellationToken cancellationToken = default)
                => Task.FromResult(new ConfigCreateResponse { Id = parameters.Name });

            public Task<IList<SecretResponse>> ListSecretsAsync(SecretListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<SecretResponse>>([]);

            public Task<SecretCreateResponse> CreateSecretAsync(SecretCreateParameters parameters, CancellationToken cancellationToken = default)
                => Task.FromResult(new SecretCreateResponse { Id = parameters.Name });

            public Task<SwarmServiceCreateResponse> CreateServiceAsync(SwarmServiceCreateParameters parameters, CancellationToken cancellationToken = default)
            {
                if (parameters.Name == this.FailOn)
                    throw new DockerConfigurationException("create failed");
                this.Created.Add(parameters.Name);
                return Task.FromResult(new SwarmServiceCreateResponse { Id = $"service-{this.Created.Count}" });
            }

            public Task<SwarmServiceResponse> InspectServiceAsync(string id, CancellationToken cancellationToken = default)
                => Task.FromResult(new SwarmServiceResponse { Id = id, Version = new DockerResourceVersion { Index = this.Version } });

            public Task<IList<SwarmServiceResponse>> ListServicesAsync(SwarmServiceListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<SwarmServiceResponse>>([]);

            public Task<SwarmServiceUpdateResponse> UpdateServiceAsync(
                string id,
                long version,
                SwarmServiceCreateParameters parameters,
                CancellationToken cancellationToken = default)
            {
                this.UpdatedId = id;
                this.UpdatedVersion = version;
                return Task.FromResult(new SwarmServiceUpdateResponse());
            }

            public async IAsyncEnumerable<ContainerLogFrame> GetServiceLogsAsync(
                string id,
                ContainerLogsParameters parameters,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                await Task.CompletedTask;
                yield return new ContainerLogFrame { Stream = ContainerLogSource.StandardOutput, Payload = System.Text.Encoding.UTF8.GetBytes(id) };
            }

            public Task RemoveServiceAsync(string id, CancellationToken cancellationToken = default)
            {
                this.Removed.Add(id);
                return Task.CompletedTask;
            }
        }
    }
}
