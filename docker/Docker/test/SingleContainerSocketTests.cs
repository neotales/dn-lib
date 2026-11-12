using System.Formats.Tar;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker.Tests
{
    public sealed class SingleContainerSocketTests
    {
        [Fact]
        public async Task Create_round_trips_structured_mount_and_mac_address_through_the_existing_engine()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available: /var/run/docker.sock is absent.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            using var engine = new DockerClient(new DockerClientOptions { Endpoint = new Uri("unix:///var/run/docker.sock") });
            var suffix = Guid.NewGuid().ToString("N");
            var tag = "neotales-docker6-fixture:" + suffix;
            var volume = "neotales-docker6-volume-" + suffix;
            var networkName = "neotales-docker6-network-" + suffix;
            string? containerId = null;
            string? networkId = null;
            var loaded = false;
            var volumeCreated = false;
            try
            {
                // A local scratch image archive makes this independent of cached images and
                // registries. The container is created, not started; no executable is needed.
                using var archive = ScratchImageArchive(tag, suffix);
                await foreach (var progress in engine.Images.LoadImageAsync(archive, new ImageLoadParameters { Quiet = true }, timeout.Token))
                    Assert.Null(progress.Error);
                loaded = true;
                await engine.Volumes.CreateVolumeAsync(new VolumeCreateParameters { Name = volume }, timeout.Token);
                volumeCreated = true;
                var network = await engine.Networks.CreateNetworkAsync(new NetworkCreateParameters { Name = networkName, Driver = "bridge" }, timeout.Token);
                networkId = network.Id;
                const string mac = "02:42:ac:11:00:66";
                var created = await engine.Containers.CreateContainerAsync(new CreateContainerParameters
                {
                    Image = tag,
                    Name = "neotales-docker6-container-" + suffix,
                    MacAddress = mac,
                    HostConfig = new ContainerHostConfig
                    {
                        NetworkMode = networkName,
                        Mounts = [new ContainerMount { Type = "volume", Source = volume, Target = "/data", ReadOnly = true, VolumeOptions = new ContainerVolumeOptions { NoCopy = true } }],
                    },
                }, timeout.Token);
                containerId = created.Id;
                var inspected = await engine.Inspect.InspectAsync(containerId, DockerInspectObjectType.Container, cancellationToken: timeout.Token);
                var value = inspected.Value;
                var mount = Assert.Single(value.GetProperty("Mounts").EnumerateArray());
                Assert.Equal("volume", mount.GetProperty("Type").GetString());
                Assert.Equal(volume, mount.GetProperty("Name").GetString());
                Assert.Equal("/data", mount.GetProperty("Destination").GetString());
                Assert.False(mount.GetProperty("RW").GetBoolean());
                Assert.Equal(mac, value.GetProperty("NetworkSettings").GetProperty("Networks").GetProperty(networkName).GetProperty("MacAddress").GetString());
                var requestMount = Assert.Single(value.GetProperty("HostConfig").GetProperty("Mounts").EnumerateArray());
                Assert.True(requestMount.GetProperty("VolumeOptions").GetProperty("NoCopy").GetBoolean());
            }
            finally
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                try
                {
                    if (containerId is not null)
                        await engine.Containers.RemoveContainerAsync(containerId, new ContainerRemoveParameters { Force = true }, cleanup.Token);
                }
                finally
                {
                    try
                    {
                        if (networkId is not null)
                            await engine.Networks.RemoveNetworkAsync(networkId, cleanup.Token);
                    }
                    finally
                    {
                        try
                        {
                            if (volumeCreated)
                                await engine.Volumes.RemoveVolumeAsync(volume, cancellationToken: cleanup.Token);
                        }
                        finally
                        {
                            if (loaded)
                                await engine.Images.DeleteImageAsync(tag, new ImageDeleteParameters { Force = true, NoPrune = true }, cleanup.Token);
                        }
                    }
                }
            }
        }

        private static MemoryStream ScratchImageArchive(string tag, string fixtureId)
        {
            var architecture = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "amd64",
                Architecture.Arm64 => "arm64",
                _ => throw new InvalidOperationException("The local scratch-image fixture requires an amd64 or arm64 host."),
            };
            var config = JsonSerializer.SerializeToUtf8Bytes(new
            {
                architecture,
                os = "linux",
                config = new
                {
                    Cmd = new[] { "/not-started" },
                    Labels = new Dictionary<string, string> { ["neotales.fixture"] = fixtureId }
                },
                rootfs = new
                {
                    type = "layers",
                    diff_ids = Array.Empty<string>()
                },
            });
            var configName = Convert.ToHexString(SHA256.HashData(config)).ToLowerInvariant() + ".json";
            var manifest = JsonSerializer.SerializeToUtf8Bytes(new[] { new { Config = configName, RepoTags = new[] { tag }, Layers = Array.Empty<string>() } });
            var archive = new MemoryStream();
            using (var writer = new TarWriter(archive, TarEntryFormat.Pax, leaveOpen: true))
            {
                Write(writer, configName, config);
                Write(writer, "manifest.json", manifest);
            }

            archive.Position = 0;
            return archive;

            static void Write(TarWriter writer, string name, byte[] bytes)
            {
                using var content = new MemoryStream(bytes, writable: false);
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = content, ModificationTime = DateTimeOffset.UnixEpoch });
            }
        }
    }
}
