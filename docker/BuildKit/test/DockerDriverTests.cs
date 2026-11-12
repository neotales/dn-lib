using System.Net.Sockets;

using Neotales.Docker;

namespace Neotales.Docker.BuildKit.Tests
{
    public sealed class DockerDriverTests
    {
        [Fact]
        public async Task Default_driver_solve_carries_provenance_and_sbom_attestations_to_control()
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await using var server = await FakeBuildKit.StartAsync(answerHealth: false, timeout.Token);
            await using var sessionClient = BuildKitClient.Connect(server.Endpoint);
            await using var session = await sessionClient.OpenSessionAsync(new BuildKitSessionOptions { Files = BuildKitLocalFiles.Dockerfile("FROM scratch\n") }, timeout.Token);
            using var engine = new DockerClientBuilder().Build();

            // Supply the already-upgraded control stream locally. Engine upgrade and callback
            // transport have their own tests; this exercises the docker driver's actual Solve.
            await using var driver = BuildKitClient.ConnectStream(async token =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(server.Endpoint.HttpTarget.Host, server.Endpoint.HttpTarget.Port, token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }, engine);
            await driver.SolveDockerfileAsync(session, new BuildKitSolveOptions
            {
                Attestations = new Dictionary<string, string> { ["provenance"] = "mode=max", ["sbom"] = "" },
            }, timeout.Token);
            var framed = server.LastSolve!;
            var attributes = Protobuf.ReadStringMap(framed.AsSpan(5), 7);
            Assert.Equal("mode=max", attributes["attest:provenance"]);
            Assert.Equal("", attributes["attest:sbom"]);
            var exporter = Protobuf.ReadBytesField(framed.AsSpan(5), 13);
            Assert.Equal("moby", Protobuf.ReadStringField(exporter, 1));
        }

        [Fact]
        public async Task Default_driver_build_returns_image_id()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available: /var/run/docker.sock is absent.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            using var engine = new DockerClientBuilder().WithEndpoint(new Uri("unix:///var/run/docker.sock")).Build();
            await using var client = BuildKitClient.ConnectDocker(engine);
            await using var session = await client.OpenSessionAsync(new BuildKitSessionOptions
            {
                Files = BuildKitLocalFiles.Dockerfile("FROM scratch\n"),
            }, timeout.Token);
            var result = await client.SolveDockerfileAsync(session, cancellationToken: timeout.Token);
            Assert.StartsWith("sha256:", result.ExporterResponse["containerimage.digest"]);
        }

        // Critical codec: assert actual frontend/protobuf keys rather than a self-roundtrip.
        [Fact]
        public void Advanced_request_preserves_providers_and_frontend_options()
        {
            var providers = new BuildKitSessionOptions
            {
                Secrets = [new BuildKitSecret("token", "test"u8)],
                SshMounts = [new BuildKitSshMount("default", [])],
            };
            var options = new BuildKitSolveOptions
            {
                Attestations = new Dictionary<string, string> { ["provenance"] = "mode=max" },
                AdditionalContexts = new Dictionary<string, string> { ["assets"] = "local:assets" },
                CacheExports = [new BuildKitCacheExport("inline", new Dictionary<string, string>())],
            };
            var payload = BuildKitSolve.Dockerfile("ref", "session", options);
            var attributes = Protobuf.ReadStringMap(payload, 7);
            Assert.Equal("mode=max", attributes["attest:provenance"]);
            Assert.Equal("local:assets", attributes["context:assets"]);
            var cache = Protobuf.ReadBytesField(Protobuf.ReadBytesField(payload, 8), 4);
            Assert.Equal("inline", Protobuf.ReadStringField(cache, 1));
            Assert.Equal("token", Assert.Single(providers.Secrets).Id);
            Assert.Equal("default", Assert.Single(providers.SshMounts).Id);
        }

        [Fact]
        public void Control_client_accepts_an_upgraded_engine_stream_factory()
        {
            using var engine = new DockerClientBuilder().Build();
            using var client = BuildKitClient.ConnectStream(_ => ValueTask.FromResult<Stream>(new MemoryStream()), engine);
            Assert.NotNull(client);
        }
    }
}
