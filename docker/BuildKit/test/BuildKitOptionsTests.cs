using System.Text;

namespace Neotales.Docker.BuildKit.Tests
{

    [Trait(BuildKitTestTraits.Kind, BuildKitTestTraits.Unit)]
    public sealed class BuildKitOptionsTests
    {
        [Fact]
        public void Secret_does_not_retain_or_reveal_the_value()
        {
            var secret = new BuildKitSecret("token", "do-not-log"u8);

            Assert.Equal("token", secret.ToString());
            Assert.Equal("do-not-log"u8.ToArray(), secret.Value.ToArray());
            Assert.DoesNotContain("do-not-log", secret.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void Secret_provider_returns_the_requested_value_without_exposing_other_secrets()
        {
            var provider = new BuildKitSecretSync([
                new BuildKitSecret("wanted", "value"u8),
                new BuildKitSecret("other", "not-this"u8),
            ]);
            var request = GrpcFrames.EncodeMessage(Protobuf.BytesField(1, "wanted"u8));

            var replies = provider.Accept(request, out var status);

            Assert.Equal("0", status);
            var response = GrpcFrames.DecodeMessage(Assert.Single(replies));
            Assert.Equal("value"u8.ToArray(), Protobuf.ReadBytesField(response, 1));
        }

        [Fact]
        public void Secret_provider_does_not_find_an_unknown_id()
        {
            var provider = new BuildKitSecretSync([]);

            var replies = provider.Accept(
                GrpcFrames.EncodeMessage(Protobuf.BytesField(1, "missing"u8)),
                out var status);

            Assert.Empty(replies);
            Assert.Equal("5", status);
        }

        [Fact]
        public void Cache_export_is_encoded_as_a_buildkit_cache_entry()
        {
            var options = new BuildKitSolveOptions
            {
                CacheExports =
                [
                    new BuildKitCacheExport(
                        "registry",
                        new Dictionary<string, string>
                        {
                            ["ref"] = "example.invalid/cache",
                            ["mode"] = "max",
                        }),
                ],
            };

            var payload = BuildKitSolve.Dockerfile("reference", "session", options);
            var cache = Protobuf.ReadBytesField(payload, 8);
            var entry = Protobuf.ReadBytesField(cache, 4);
            var attributes = Protobuf.ReadBytesField(entry, 2);

            Assert.Equal("registry", Protobuf.ReadStringField(entry, 1));
            Assert.Contains(
                "example.invalid/cache",
                Encoding.UTF8.GetString(entry),
                StringComparison.Ordinal);
            Assert.Equal("mode", Protobuf.ReadStringField(attributes, 1));
        }

        [Fact]
        public async Task SSH_mounts_are_relayed_instead_of_rejected()
        {
            await using var server = await FakeBuildKit.StartAsync(
                answerHealth: false,
                TestContext.Current.CancellationToken);
            server.SshId = "default";
            using var client = BuildKitClient.Connect(server.Endpoint);
            var options = new BuildKitSessionOptions
            {
                SshMounts = [new BuildKitSshMount("default", ["/tmp/agent.sock"])],
            };

            await using var session = await client.OpenSessionAsync(
                options,
                TestContext.Current.CancellationToken);

            Assert.False(session.Completion.IsCompleted);
            Assert.Null(server.Failure);
        }

        [Fact]
        public async Task Every_session_method_arrives_as_its_own_header()
        {
            await using var server = await FakeBuildKit.StartAsync(
                answerHealth: false,
                TestContext.Current.CancellationToken);
            using var client = BuildKitClient.Connect(server.Endpoint);
            var options = new BuildKitSessionOptions
            {
                Files = BuildKitLocalFiles.Dockerfile("FROM scratch\n"),
                ExportCapture = new BuildKitExportCapture(),
                SshMounts = [new BuildKitSshMount("default", ["/tmp/agent.sock"])],
            };

            await using var session = await client.OpenSessionAsync(
                options,
                TestContext.Current.CancellationToken);

            Assert.Equal(4, server.AdvertisedMethods.Count);
            Assert.Contains(GrpcFrames.FileSyncDiffCopyPath, server.AdvertisedMethods);
            Assert.Contains(GrpcFrames.FileSendDiffCopyPath, server.AdvertisedMethods);
            Assert.Contains(GrpcFrames.SshCheckAgentPath, server.AdvertisedMethods);
            Assert.Contains(GrpcFrames.SshForwardAgentPath, server.AdvertisedMethods);
            Assert.False(session.Completion.IsCompleted);
        }
    }
}
