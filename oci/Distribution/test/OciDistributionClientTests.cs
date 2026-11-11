using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace Neotales.Oci.Distribution.Tests
{

    [Trait(OciDistributionTestTraits.Kind, OciDistributionTestTraits.Unit)]
    public sealed class OciDistributionClientTests
    {
        [Fact]
        public static async Task Upload_manifest_and_blob_use_distribution_paths_and_scoped_credentials()
        {
            var handler = new RecordingHandler(
                new(HttpStatusCode.Accepted)
                {
                    Headers = { Location = new Uri("/upload/42", UriKind.Relative) },
                },
                new(HttpStatusCode.Created),
                new(HttpStatusCode.Created));

            using var client = new OciDistributionClient(
                new Uri("https://registry.example"),
                new StaticCredentials(),
                handler);

            var updates = new List<OciTransferProgress>();

            var digest = await client.UploadBlobAsync(
                "team/app",
                Encoding.UTF8.GetBytes("blob"),
                cancellationToken: TestContext.Current.CancellationToken,
                progress: new InlineProgress<OciTransferProgress>(updates.Add));

            await client.PutManifestAsync(
                "team/app",
                "stable",
                Encoding.UTF8.GetBytes("{}"),
                "application/vnd.oci.artifact.manifest.v1+json",
                TestContext.Current.CancellationToken);

            Assert.Equal(
                "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("blob"))).ToLowerInvariant(),
                digest);

            Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
            Assert.Equal("/v2/team/app/blobs/uploads/", handler.Requests[0].Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Put, handler.Requests[1].Method);
            Assert.Equal("/upload/42", handler.Requests[1].Uri.AbsolutePath);
            Assert.Contains("digest=sha256%3A", handler.Requests[1].Uri.Query, StringComparison.Ordinal);
            Assert.Equal("Bearer token-value", handler.Requests[2].Authorization);
            Assert.Equal("/v2/team/app/manifests/stable", handler.Requests[2].Uri.AbsolutePath);
            Assert.Contains(updates, update => update.Completed && update.TransferredBytes == 4 && update.TotalBytes == 4);
        }

        [Fact]
        public static async Task Get_blob_rejects_digest_mismatch()
        {
            var handler = new RecordingHandler(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(Encoding.UTF8.GetBytes("wrong")),
                });

            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: handler);

            await Assert.ThrowsAsync<OciDistributionException>(
                () => client.GetBlobAsync(
                    "team/app",
                    "sha256:deadbeef",
                    cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        public static async Task Upload_rejects_foreign_location_before_sending_credentials()
        {
            var accepted = new HttpResponseMessage(HttpStatusCode.Accepted);
            accepted.Headers.Location = new Uri("https://attacker.example/upload", UriKind.Absolute);

            var handler = new RecordingHandler(accepted);

            using var client = new OciDistributionClient(
                new Uri("https://registry.example"),
                new StaticCredentials(),
                handler);

            await Assert.ThrowsAsync<OciDistributionException>(
                () => client.UploadBlobAsync(
                    "team/app",
                    "blob"u8.ToArray(),
                    cancellationToken: TestContext.Current.CancellationToken));

            Assert.Single(handler.Requests);
            Assert.Equal(new Uri("https://registry.example/v2/team/app/blobs/uploads/"), handler.Requests[0].Uri);
        }

        [Fact]
        public static async Task Manifest_digest_header_and_repository_name_are_verified()
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent("{}"u8.ToArray()),
            };

            response.Headers.Add("Docker-Content-Digest", "sha256:deadbeef");

            var handler = new RecordingHandler(response);

            using var client = new OciDistributionClient(
                new Uri("https://registry.example/registry/"),
                handler: handler);

            await Assert.ThrowsAsync<OciDistributionException>(
                () => client.GetManifestAsync(
                    "team/app",
                    "stable",
                    cancellationToken: TestContext.Current.CancellationToken));

            Assert.Equal("/registry/v2/team/app/manifests/stable", handler.Requests[0].Uri.AbsolutePath);

            await Assert.ThrowsAsync<ArgumentException>(
                () => client.GetBlobAsync(
                    "team/../app",
                    "sha256:deadbeef",
                    cancellationToken: TestContext.Current.CancellationToken));
        }

        [Fact]
        public static async Task Bearer_challenge_fetches_token_with_scoped_credentials_then_retries()
        {
            var unauthorized = new HttpResponseMessage(HttpStatusCode.Unauthorized);
            unauthorized.Headers.WwwAuthenticate.Add(new AuthenticationHeaderValue(
                "Bearer",
                "realm=\"https://auth.example/token\",service=\"registry.example\",scope=\"repository:team/app:pull\""));

            var token = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"token\":\"issued-token\"}"),
            };

            var manifest = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent("{}"u8.ToArray()),
            };

            manifest.Content.Headers.ContentType =
                MediaTypeHeaderValue.Parse("application/vnd.oci.artifact.manifest.v1+json");

            var handler = new RecordingHandler(unauthorized, token, manifest);

            using var client = new OciDistributionClient(
                new Uri("https://registry.example"),
                new TokenCredentials(),
                handler);

            var result = await client.GetManifestAsync(
                "team/app",
                "stable",
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal("{}", Encoding.UTF8.GetString(result.content));
            Assert.Equal("Basic dXNlcjpwYXNz", handler.Requests[0].Authorization);
            Assert.Equal(
                new Uri("https://auth.example/token?service=registry.example&scope=repository%3Ateam%2Fapp%3Apull"),
                handler.Requests[1].Uri);
            Assert.Equal("Basic dXNlcjpwYXNz", handler.Requests[1].Authorization);
            Assert.Equal("Bearer issued-token", handler.Requests[2].Authorization);
        }

        private sealed class StaticCredentials : IOciRegistryCredentialProvider
        {
            public ValueTask<OciRegistryCredential?> GetCredentialAsync(
                Uri requestUri,
                CancellationToken cancellationToken = default)
            {
                return ValueTask.FromResult<OciRegistryCredential?>(
                    OciRegistryCredential.Bearer("token-value"));
            }
        }

        private sealed class TokenCredentials : IOciRegistryCredentialProvider
        {
            public ValueTask<OciRegistryCredential?> GetCredentialAsync(
                Uri requestUri,
                CancellationToken cancellationToken = default)
            {
                return ValueTask.FromResult<OciRegistryCredential?>(
                    OciRegistryCredential.Basic("user", "pass"));
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly Queue<HttpResponseMessage> responses;

            internal RecordingHandler(params HttpResponseMessage[] responses)
            {
                this.responses = new(responses);
            }

            /// <summary>
            /// Gets the requests the handler saw, as the method, the absolute URI and the
            /// <c>Authorization</c> header as it was sent.
            /// </summary>
            public List<(HttpMethod Method, Uri Uri, string? Authorization)> Requests { get; } = [];

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                this.Requests.Add((request.Method, request.RequestUri!, request.Headers.Authorization?.ToString()));
                return Task.FromResult(this.responses.Dequeue());
            }
        }

        private sealed class InlineProgress<T> : IProgress<T>
        {
            private readonly Action<T> report;

            internal InlineProgress(Action<T> report)
            {
                this.report = report;
            }

            public void Report(T value)
            {
                this.report(value);
            }
        }
    }
}
