using System.Net;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker.Tests
{
    public sealed class ImageAttestationTests
    {
        [Fact]
        public async Task Engine_attestation_inspect_surfaces_descriptor_predicate_and_statement()
        {
            using var handler = new AttestationHandler(HttpStatusCode.OK, """
                [{
                  "Descriptor": {
                    "mediaType": "application/vnd.in-toto+json",
                    "digest": "sha256:133ae3f9bcc385295b66c2d83b28c25a9f294ce20954d5cf922dda860429734a",
                    "size": 1234,
                    "annotations": { "in-toto.io/predicate-type": "https://spdx.dev/Document" }
                  },
                  "PredicateType": "https://spdx.dev/Document",
                  "Statement": {
                    "_type": "https://in-toto.io/Statement/v1",
                    "subject": [{ "name": "_", "digest": { "sha256": "image" } }],
                    "predicateType": "https://spdx.dev/Document",
                    "predicate": { "SPDXID": "SPDXRef-DOCUMENT", "futureField": [1,2] }
                  }
                }]
                """);
            using var client = Client(handler);
            var options = new ImageAttestationParameters
            {
                Platform = JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["os"] = "linux", ["architecture"] = "amd64" }),
                PredicateTypes = ["https://spdx.dev/Document", "https://slsa.dev/provenance/v0.2"],
                IncludeStatement = true,
            };
            var statements = await client.Images.GetImageAttestationsAsync("team/app:latest", options, TestContext.Current.CancellationToken);
            var statement = Assert.Single(statements);
            Assert.Equal("https://spdx.dev/Document", statement.PredicateType);
            Assert.Equal("application/vnd.in-toto+json", statement.Descriptor.MediaType);
            Assert.Equal(1234, statement.Descriptor.Size);
            Assert.Equal(statement.PredicateType, statement.Descriptor.Annotations!["in-toto.io/predicate-type"]);
            Assert.Equal("SPDXRef-DOCUMENT", statement.Statement!.Value.GetProperty("predicate").GetProperty("SPDXID").GetString());
            Assert.Equal(2, statement.Statement.Value.GetProperty("predicate").GetProperty("futureField").GetArrayLength());
            Assert.Equal("/v1.56/images/team%2Fapp%3Alatest/attestations", handler.Request!.AbsolutePath);
            var query = Uri.UnescapeDataString(handler.Request.Query);
            Assert.Contains("platform={\"os\":\"linux\",\"architecture\":\"amd64\"}", query, StringComparison.Ordinal);
            Assert.Contains("type=https://spdx.dev/Document&type=https://slsa.dev/provenance/v0.2", query, StringComparison.Ordinal);
            Assert.Contains("statement=true", query, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("[]", 0)]
        [InlineData("[{\"Descriptor\":{},\"PredicateType\":\"https://spdx.dev/Document\"}]", 1)]
        public async Task Engine_metadata_only_and_empty_results_are_preserved(string body, int count)
        {
            using var handler = new AttestationHandler(HttpStatusCode.OK, body);
            using var client = Client(handler);
            var statements = await client.Images.GetImageAttestationsAsync("app", cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(count, statements.Count);
            Assert.All(statements, statement => Assert.Null(statement.Statement));
            Assert.Equal("?statement=false", handler.Request!.Query);
        }

        [Fact]
        public async Task Unsupported_engine_store_is_an_error_not_an_empty_attestation_list()
        {
            using var handler = new AttestationHandler(HttpStatusCode.NotImplemented, "{\"message\":\"attestations require containerd\"}");
            using var client = Client(handler);
            await Assert.ThrowsAsync<DockerApiException>(() => client.Images.GetImageAttestationsAsync("app", cancellationToken: TestContext.Current.CancellationToken));
        }

        private static DockerClient Client(HttpMessageHandler handler)
            => new(new DockerClientOptions { Endpoint = new Uri("http://engine.example"), ApiVersion = new Version(1, 56) }, handler);

        private sealed class AttestationHandler(HttpStatusCode status, string body) : HttpMessageHandler
        {
            internal Uri? Request
            {
                get; private set;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                this.Request = request.RequestUri;
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
            }
        }
    }
}
