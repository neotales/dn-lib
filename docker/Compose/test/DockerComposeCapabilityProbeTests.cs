namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class DockerComposeCapabilityProbeTests
    {
        [Fact]
        public async Task Probe_reports_api_and_active_swarm_without_mutating_source()
        {
            var source = new FakeSource
            {
                Version = new DockerVersionResponse
                {
                    Version = "29.0.0",
                    ApiVersion = "1.56",
                    MinimumApiVersion = "1.41",
                },
                Swarm = new SwarmInspectResponse { Id = "swarm-id" },
            };

            var result = await new DockerComposeCapabilityProbe(source)
                .ProbeAsync(TestContext.Current.CancellationToken);

            Assert.Equal(new Version(1, 56), result.ApiVersion);
            Assert.Equal(new Version(1, 41), result.MinimumApiVersion);
            Assert.Equal("29.0.0", result.EngineVersion);
            Assert.True(result.SwarmAvailable);
            Assert.True(result.SwarmManager);
            Assert.Equal("swarm-id", result.SwarmId);
            Assert.Equal(1, source.VersionCalls);
            Assert.Equal(1, source.InfoCalls);
            Assert.Equal(1, source.SwarmInspectCalls);
        }

        [Fact]
        public async Task Probe_reports_local_engine_when_swarm_inspect_is_unavailable()
        {
            var source = new FakeSource
            {
                Version = new DockerVersionResponse { Version = "28.0.0", ApiVersion = "1.55" },
            };

            var result = await new DockerComposeCapabilityProbe(source)
                .ProbeAsync(TestContext.Current.CancellationToken);

            Assert.False(result.SwarmAvailable);
            Assert.False(result.SwarmManager);
            Assert.Null(result.SwarmId);
            Assert.Equal(new Version(1, 55), result.ApiVersion);
        }

        [Fact]
        public async Task Probe_reports_a_worker_node_without_manager_control()
        {
            var source = new FakeSource
            {
                Version = new DockerVersionResponse
                {
                    Version = "29.0.0",
                    ApiVersion = "1.56",
                },
                Info = new DockerSystemInfoResponse
                {
                    Swarm = new DockerSwarmInfo
                    {
                        LocalNodeState = "active",
                        ControlAvailable = false,
                        NodeId = "worker-node",
                    },
                },
            };

            var result = await new DockerComposeCapabilityProbe(source)
                .ProbeAsync(TestContext.Current.CancellationToken);

            Assert.True(result.SwarmAvailable);
            Assert.False(result.SwarmManager);
            Assert.Equal("active", result.LocalNodeState);
            Assert.Null(result.SwarmId);
        }

        [Fact]
        public async Task Probe_rejects_malformed_engine_versions()
        {
            var source = new FakeSource
            {
                Version = new DockerVersionResponse { ApiVersion = "not-a-version" },
            };

            await Assert.ThrowsAsync<DockerConfigurationException>(
                () => new DockerComposeCapabilityProbe(source)
                    .ProbeAsync(TestContext.Current.CancellationToken));
            Assert.Equal(0, source.SwarmInspectCalls);
        }

        private sealed class FakeSource : IComposeCapabilitySource
        {
            public DockerVersionResponse Version { get; init; } = new() { ApiVersion = "1.56" };

            public DockerSystemInfoResponse Info { get; init; } = new();

            public SwarmInspectResponse? Swarm
            {
                get; init;
            }

            public int VersionCalls
            {
                get; private set;
            }

            public int InfoCalls
            {
                get; private set;
            }

            public int SwarmInspectCalls
            {
                get; private set;
            }

            public Task<DockerVersionResponse> GetVersionAsync(
                CancellationToken cancellationToken = default)
            {
                this.VersionCalls++;
                return Task.FromResult(this.Version);
            }

            public Task<DockerSystemInfoResponse> GetSystemInfoAsync(
                CancellationToken cancellationToken = default)
            {
                this.InfoCalls++;
                return Task.FromResult(this.Info);
            }

            public Task<SwarmInspectResponse?> TryInspectSwarmAsync(
                CancellationToken cancellationToken = default)
            {
                this.SwarmInspectCalls++;
                return Task.FromResult(this.Swarm);
            }
        }
    }
}
