using System.Net;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker.Tests
{
    public sealed class SingleContainerFlagTests
    {
        [Theory]
        [InlineData("CpuShares", "512")]
        [InlineData("Memory", "268435456")]
        [InlineData("NanoCpus", "1500000000")]
        [InlineData("CpuPeriod", "100000")]
        [InlineData("CpuQuota", "50000")]
        [InlineData("CpuRealtimePeriod", "1000000")]
        [InlineData("CpuRealtimeRuntime", "10000")]
        [InlineData("CpusetCpus", "\"0,1\"")]
        [InlineData("CpusetMems", "\"0\"")]
        [InlineData("MemoryReservation", "134217728")]
        [InlineData("MemorySwap", "-1")]
        [InlineData("PidsLimit", "-1")]
        [InlineData("BlkioWeight", "300")]
        public async Task Update_resource_flag_is_a_top_level_engine_body_field(string field, string expectedJson)
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Containers.UpdateContainerAsync("container/id", new ContainerUpdateParameters
            {
                CpuShares = 512,
                Memory = 268435456,
                NanoCpus = 1500000000,
                CpuPeriod = 100000,
                CpuQuota = 50000,
                CpuRealtimePeriod = 1000000,
                CpuRealtimeRuntime = 10000,
                CpusetCpus = "0,1",
                CpusetMems = "0",
                MemoryReservation = 134217728,
                MemorySwap = -1,
                PidsLimit = -1,
                BlkioWeight = 300,
            }, TestContext.Current.CancellationToken);
            Assert.Equal("/v1.56/containers/container%2Fid/update", handler.Request!.AbsolutePath);
            Assert.Equal(expectedJson, handler.Body.GetProperty(field).GetRawText());
            Assert.False(handler.Body.TryGetProperty("HostConfig", out _));
        }

        [Theory]
        [InlineData("BlkioWeightDevice", "Weight", 200)]
        [InlineData("BlkioDeviceReadBps", "Rate", 1048576)]
        [InlineData("BlkioDeviceWriteBps", "Rate", 2097152)]
        [InlineData("BlkioDeviceReadIOps", "Rate", 100)]
        [InlineData("BlkioDeviceWriteIOps", "Rate", 200)]
        public async Task Update_per_device_io_flag_is_a_typed_engine_body_field(string field, string rateKey, long expected)
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Containers.UpdateContainerAsync("container", new ContainerUpdateParameters
            {
                BlkioWeightDevice = [new() { Path = "/dev/fixture", Weight = 200 }],
                BlkioDeviceReadBps = [new() { Path = "/dev/fixture", Rate = 1048576 }],
                BlkioDeviceWriteBps = [new() { Path = "/dev/fixture", Rate = 2097152 }],
                BlkioDeviceReadIOps = [new() { Path = "/dev/fixture", Rate = 100 }],
                BlkioDeviceWriteIOps = [new() { Path = "/dev/fixture", Rate = 200 }],
            }, TestContext.Current.CancellationToken);
            var device = Assert.Single(handler.Body.GetProperty(field).EnumerateArray());
            Assert.Equal("/dev/fixture", device.GetProperty("Path").GetString());
            Assert.Equal(expected, device.GetProperty(rateKey).GetInt64());
        }

        [Fact]
        public async Task Update_restart_flag_is_sent_as_a_restart_policy()
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Containers.UpdateContainerAsync("container", new ContainerUpdateParameters
            {
                RestartPolicy = new ContainerRestartPolicy { Name = "on-failure", MaximumRetryCount = 4 },
            }, TestContext.Current.CancellationToken);
            var restart = handler.Body.GetProperty("RestartPolicy");
            Assert.Equal("on-failure", restart.GetProperty("Name").GetString());
            Assert.Equal(4, restart.GetProperty("MaximumRetryCount").GetInt32());
        }

        [Fact]
        public async Task Exec_environment_flag_is_sent_in_env_not_command_arguments()
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Exec.CreateExecAsync("container/id", new ExecCreateParameters
            {
                Command = ["env"],
                Environment = ["NAME=value=with=equals", "EMPTY=", "UNSET"],
            }, TestContext.Current.CancellationToken);
            Assert.Equal("/v1.56/containers/container%2Fid/exec", handler.Request!.AbsolutePath);
            Assert.Equal(new[] { "NAME=value=with=equals", "EMPTY=", "UNSET" }, handler.Body.GetProperty("Env").EnumerateArray().Select(item => item.GetString()));
            Assert.Equal("env", Assert.Single(handler.Body.GetProperty("Cmd").EnumerateArray()).GetString());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Exec_privileged_flag_is_sent_as_a_boolean(bool privileged)
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Exec.CreateExecAsync("container", new ExecCreateParameters { Command = ["true"], Privileged = privileged }, TestContext.Current.CancellationToken);
            Assert.Equal(privileged, handler.Body.GetProperty("Privileged").GetBoolean());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Run_rm_flag_is_sent_as_host_config_auto_remove(bool autoRemove)
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Containers.CreateContainerAsync(new CreateContainerParameters { Image = "fixture:local", HostConfig = new ContainerHostConfig { AutoRemove = autoRemove } }, TestContext.Current.CancellationToken);
            Assert.Equal(autoRemove, handler.Body.GetProperty("HostConfig").GetProperty("AutoRemove").GetBoolean());
            Assert.False(handler.Body.TryGetProperty("AutoRemove", out _));
        }

        [Fact]
        public async Task Run_mount_flag_sends_structured_bind_volume_tmpfs_and_image_options()
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Containers.CreateContainerAsync(new CreateContainerParameters
            {
                Image = "fixture:local",
                HostConfig = new ContainerHostConfig
                {
                    Mounts =
                    [
                        new() { Type = "bind", Source = "/source,with=punctuation", Target = "/bind", ReadOnly = true, Consistency = "consistent", BindOptions = new() { Propagation = "rprivate", NonRecursive = true, CreateMountpoint = false, ReadOnlyNonRecursive = true, ReadOnlyForceRecursive = false } },
                        new() { Type = "volume", Source = "data", Target = "/volume", VolumeOptions = new() { NoCopy = true, Subpath = "subdir", Labels = new Dictionary<string, string> { ["purpose"] = "fixture" }, DriverConfiguration = new() { Name = "local", Options = new Dictionary<string, string> { ["type"] = "tmpfs" } } } },
                        new() { Type = "tmpfs", Target = "/tmpfs", TmpfsOptions = new() { SizeBytes = 1048576, Mode = 448, Options = [["noexec"], ["uid", "1000"]] } },
                        new() { Type = "image", Source = "assets:local", Target = "/image", ImageOptions = new() { Subpath = "assets" } },
                    ],
                },
            }, TestContext.Current.CancellationToken);
            var host = handler.Body.GetProperty("HostConfig");
            Assert.False(host.TryGetProperty("Binds", out _));
            var mounts = host.GetProperty("Mounts");
            Assert.Equal(4, mounts.GetArrayLength());
            Assert.Equal("bind", mounts[0].GetProperty("Type").GetString());
            Assert.Equal("/source,with=punctuation", mounts[0].GetProperty("Source").GetString());
            Assert.Equal("/bind", mounts[0].GetProperty("Target").GetString());
            Assert.True(mounts[0].GetProperty("ReadOnly").GetBoolean());
            var bind = mounts[0].GetProperty("BindOptions");
            Assert.Equal("rprivate", bind.GetProperty("Propagation").GetString());
            Assert.True(bind.GetProperty("NonRecursive").GetBoolean());
            Assert.False(bind.GetProperty("CreateMountpoint").GetBoolean());
            Assert.True(bind.GetProperty("ReadOnlyNonRecursive").GetBoolean());
            Assert.False(bind.GetProperty("ReadOnlyForceRecursive").GetBoolean());
            var volume = mounts[1].GetProperty("VolumeOptions");
            Assert.True(volume.GetProperty("NoCopy").GetBoolean());
            Assert.Equal("subdir", volume.GetProperty("Subpath").GetString());
            Assert.Equal("fixture", volume.GetProperty("Labels").GetProperty("purpose").GetString());
            Assert.Equal("local", volume.GetProperty("DriverConfig").GetProperty("Name").GetString());
            Assert.Equal("tmpfs", volume.GetProperty("DriverConfig").GetProperty("Options").GetProperty("type").GetString());
            var tmpfs = mounts[2].GetProperty("TmpfsOptions");
            Assert.Equal(1048576, tmpfs.GetProperty("SizeBytes").GetInt64());
            Assert.Equal(448u, tmpfs.GetProperty("Mode").GetUInt32());
            Assert.Equal("1000", tmpfs.GetProperty("Options")[1][1].GetString());
            Assert.False(mounts[2].TryGetProperty("Source", out _));
            Assert.Equal("assets", mounts[3].GetProperty("ImageOptions").GetProperty("Subpath").GetString());
        }

        [Fact]
        public async Task Run_mac_address_is_sent_on_the_engine_29_endpoint_not_config()
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Containers.CreateContainerAsync(new CreateContainerParameters
            {
                Image = "fixture:local",
                MacAddress = "02:42:ac:11:00:02",
            }, TestContext.Current.CancellationToken);
            Assert.False(handler.Body.TryGetProperty("MacAddress", out _));
            Assert.Equal("02:42:ac:11:00:02", handler.Body.GetProperty("NetworkingConfig").GetProperty("EndpointsConfig").GetProperty("bridge").GetProperty("MacAddress").GetString());
        }

        [Fact]
        public async Task Run_mac_address_preserves_explicit_endpoint_settings_without_mutating_the_caller()
        {
            var endpoint = new NetworkEndpointConfiguration { Aliases = ["alias"] };
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Containers.CreateContainerAsync(new CreateContainerParameters
            {
                Image = "fixture:local",
                MacAddress = "02:42:ac:11:00:03",
                HostConfig = new ContainerHostConfig { NetworkMode = "selected" },
                NetworkingConfiguration = new ContainerNetworkingConfiguration
                {
                    Endpoints = new Dictionary<string, NetworkEndpointConfiguration> { ["selected"] = endpoint, ["other"] = new() { MacAddress = "02:42:ac:11:00:04" } },
                },
            }, TestContext.Current.CancellationToken);
            var endpoints = handler.Body.GetProperty("NetworkingConfig").GetProperty("EndpointsConfig");
            Assert.Equal("02:42:ac:11:00:03", endpoints.GetProperty("selected").GetProperty("MacAddress").GetString());
            Assert.Equal("alias", endpoints.GetProperty("selected").GetProperty("Aliases")[0].GetString());
            Assert.Equal("02:42:ac:11:00:04", endpoints.GetProperty("other").GetProperty("MacAddress").GetString());
            Assert.Null(endpoint.MacAddress);
        }

        [Fact]
        public async Task Omitted_new_flags_are_not_serialized_as_defaults()
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await client.Exec.CreateExecAsync("container", new ExecCreateParameters { Command = ["true"] }, TestContext.Current.CancellationToken);
            Assert.False(handler.Body.TryGetProperty("Env", out _));
            Assert.False(handler.Body.TryGetProperty("Privileged", out _));
            await client.Containers.CreateContainerAsync(new CreateContainerParameters { Image = "fixture:local", HostConfig = new ContainerHostConfig() }, TestContext.Current.CancellationToken);
            Assert.False(handler.Body.GetProperty("HostConfig").TryGetProperty("AutoRemove", out _));
            Assert.False(handler.Body.GetProperty("HostConfig").TryGetProperty("Mounts", out _));
            await client.Containers.UpdateContainerAsync("container", new ContainerUpdateParameters(), TestContext.Current.CancellationToken);
            Assert.False(handler.Body.TryGetProperty("MemorySwap", out _));
            Assert.False(handler.Body.TryGetProperty("PidsLimit", out _));
            Assert.False(handler.Body.TryGetProperty("RestartPolicy", out _));
        }

        [Theory]
        [InlineData("host")]
        [InlineData("none")]
        [InlineData("container:other")]
        public async Task Mac_address_cannot_be_applied_to_a_shared_or_missing_endpoint(string networkMode)
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            await Assert.ThrowsAsync<DockerConfigurationException>(() => client.Containers.CreateContainerAsync(new CreateContainerParameters
            {
                Image = "fixture:local",
                MacAddress = "02:42:ac:11:00:02",
                HostConfig = new ContainerHostConfig { NetworkMode = networkMode },
            }, TestContext.Current.CancellationToken));
            Assert.Null(handler.Request);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Mac_address_rejects_ambiguous_or_conflicting_endpoint_configuration(bool conflicting)
        {
            using var handler = new RequestHandler();
            using var client = Client(handler);
            var endpoints = new Dictionary<string, NetworkEndpointConfiguration>
            {
                ["one"] = new() { MacAddress = "02:42:ac:11:00:03" },
            };
            if (!conflicting)
                endpoints["two"] = new();
            await Assert.ThrowsAsync<DockerConfigurationException>(() => client.Containers.CreateContainerAsync(new CreateContainerParameters
            {
                Image = "fixture:local",
                MacAddress = "02:42:ac:11:00:02",
                NetworkingConfiguration = new ContainerNetworkingConfiguration { Endpoints = endpoints },
            }, TestContext.Current.CancellationToken));
            Assert.Null(handler.Request);
        }

        private static DockerClient Client(HttpMessageHandler handler)
            => new(new DockerClientOptions { Endpoint = new Uri("http://engine.example"), ApiVersion = new Version(1, 56) }, handler);

        private sealed class RequestHandler : HttpMessageHandler
        {
            internal JsonElement Body
            {
                get; private set;
            }

            internal Uri? Request
            {
                get; private set;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                this.Request = request.RequestUri;
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                this.Body = body.RootElement.Clone();
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"Id\":\"created\",\"Warnings\":[]}", Encoding.UTF8, "application/json") };
            }
        }
    }
}
