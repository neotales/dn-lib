using System.Formats.Tar;

using Neotales.Docker;

namespace Neotales.Docker.Bake.Tests
{
    public sealed class BakeExecutionTests
    {
        [Fact]
        public void Hcl_compiles_without_contacting_docker()
        {
            var plan = BakePlanParser.Parse("target \"app\" { context = \".\" }");
            var request = BakeExecutor.CreateRequest(Assert.Single(plan.Targets), AppContext.BaseDirectory);
            Assert.Equal("app", request.Name);
        }

        // Exact translation boundary: a wrong frontend/exporter key still serializes successfully.
        [Fact]
        public void Json_compiles_cache_secrets_ssh_attestations_and_outputs_without_reading_sources()
        {
            var plan = BakePlanParser.Parse("""
                {"target":{"app":{
                  "context":".","tags":["app:test"],"args":{"VERSION":"1"},
                  "cache-from":["example/cache:latest",{"type":"registry","ref":"example/other:cache"}],
                  "cache-to":[{"type":"registry","ref":"example/cache:next","mode":"max"}],
                  "secret":["id=token,type=env,src=BUILD_TOKEN",{"id":"file","src":"not-read.txt"}],
                  "ssh":["default",{"id":"git","paths":["agent.sock"]}],
                  "attest":["type=provenance,mode=max",{"type":"sbom","generator":"example/sbom:latest"}],
                  "output":["type=docker",{"type":"oci","dest":"result.oci.tar","compression":"gzip"}],
                  "contexts":{"assets":"./assets"}
                }}}
                """);
            var root = AppContext.BaseDirectory;
            var request = BakeExecutor.CreateRequest(Assert.Single(plan.Targets), root);

            Assert.Equal("1", request.SolveOptions.FrontendAttributes["build-arg:VERSION"]);
            Assert.Equal("example/cache:latest", request.SolveOptions.CacheImports[0].Attributes["ref"]);
            Assert.Equal("example/other:cache", request.SolveOptions.CacheImports[1].Attributes["ref"]);
            Assert.Equal("max", Assert.Single(request.SolveOptions.CacheExports).Attributes["mode"]);
            Assert.Equal("BUILD_TOKEN", request.Secrets[0].Environment);
            Assert.Equal(Path.Combine(root, "not-read.txt"), request.Secrets[1].File);
            Assert.Equal("default", request.SshMounts[0].Id);
            Assert.Equal(Path.Combine(root, "agent.sock"), Assert.Single(request.SshMounts[1].Paths));
            Assert.Equal("mode=max", request.SolveOptions.Attestations["provenance"]);
            Assert.Equal("generator=example/sbom:latest", request.SolveOptions.Attestations["sbom"]);
            Assert.Equal("moby", request.SolveOptions.ImageExports[0].Type);
            Assert.Equal("app:test", request.SolveOptions.ImageExports[0].Attributes["name"]);
            Assert.Equal("oci", request.SolveOptions.ImageExports[1].Type);
            Assert.Equal("gzip", request.SolveOptions.ImageExports[1].Attributes["compression"]);
            Assert.Equal(Path.Combine(root, "result.oci.tar"), request.Outputs[1].Destination);
            Assert.Equal("local:" + Path.Combine(root, "assets"), request.SolveOptions.AdditionalContexts["assets"]);
        }

        [Fact]
        public void Inherited_advanced_fields_merge_ids_and_replace_outputs()
        {
            var plan = BakePlanParser.Parse("""
                {"target":{
                  "base":{"secret":["id=a,src=a","id=b,src=b"],"attest":["type=provenance,mode=min"],"ssh":["default"],"contexts":{"assets":"one"},"output":["type=tar,dest=base.tar"]},
                  "app":{"inherits":["base"],"secret":["id=a,type=env,env=TOKEN"],"attest":["type=provenance,mode=max"],"contexts":{"extra":"two"},"output":["type=docker"]}
                }}
                """);
            var request = BakeExecutor.CreateRequest(plan.Targets.Single(target => target.Name == "app"), AppContext.BaseDirectory);
            Assert.Equal(2, request.Secrets.Count);
            Assert.Equal("TOKEN", request.Secrets.Single(secret => secret.Id == "a").Environment);
            Assert.Equal("mode=max", request.SolveOptions.Attestations["provenance"]);
            Assert.Equal(2, request.SolveOptions.AdditionalContexts.Count);
            Assert.Equal("default", Assert.Single(request.SshMounts).Id);
            Assert.Equal("docker", Assert.Single(request.Outputs).Type);
        }

        [Theory]
        [InlineData("{\"target\":{\"app\":{\"output\":[\"type=oci\"]}}}")]
        [InlineData("{\"target\":{\"app\":{\"cache-to\":[\"type=local,dest=cache\"]}}}")]
        [InlineData("{\"target\":{\"app\":{\"network\":\"host\"}}}")]
        [InlineData("{\"target\":{\"app\":{\"secret\":[\"src=missing-id\"]}}}")]
        public void Unsupported_or_invalid_requests_fail_before_building(string json)
        {
            var target = Assert.Single(BakePlanParser.Parse(json).Targets);
            Assert.Throws<BakeException>(() => BakeExecutor.CreateRequest(target, AppContext.BaseDirectory));
        }

        [Fact]
        public void Cacheonly_does_not_accidentally_load_an_image()
        {
            var target = Assert.Single(BakePlanParser.Parse("""{"target":{"app":{"output":[{"type":"cacheonly"}]}}}""").Targets);
            var request = BakeExecutor.CreateRequest(target, AppContext.BaseDirectory);
            Assert.Empty(request.SolveOptions.ImageExports);
            Assert.False(request.SolveOptions.UseDefaultExporter);
        }

        [Fact]
        public async Task Output_outside_approved_roots_is_refused_before_contacting_docker()
        {
            var target = Assert.Single(BakePlanParser.Parse("""{"target":{"app":{"output":["type=tar,dest=../outside.tar"]}}}""").Targets);
            var request = BakeExecutor.CreateRequest(target, AppContext.BaseDirectory);
            using var engine = new DockerClientBuilder().WithEndpoint(new Uri("http://docker.invalid/")).WithApiVersion(new Version(1, 56)).Build();
            var error = await Assert.ThrowsAsync<BakeException>(() => new BakeExecutor(engine).BuildAsync(request, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Contains("approved roots", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Unsupported_hcl_file_is_read_and_refused_without_contacting_docker()
        {
            using var engine = new DockerClientBuilder().WithEndpoint(new Uri("http://docker.invalid/")).WithApiVersion(new Version(1, 56)).Build();
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".hcl");
            try
            {
                await File.WriteAllTextAsync(path, "module \"unsupported\" {}", TestContext.Current.CancellationToken);
                var error = await Assert.ThrowsAsync<BakeException>(() => new BakeExecutor(engine).ExecuteFileAsync(path, cancellationToken: TestContext.Current.CancellationToken));
                Assert.Contains("module", error.Message, StringComparison.Ordinal);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public async Task Supported_hcl_file_evaluates_without_building_an_empty_group()
        {
            using var engine = new DockerClientBuilder().WithEndpoint(new Uri("http://docker.invalid/")).WithApiVersion(new Version(1, 56)).Build();
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".hcl");
            try
            {
                await File.WriteAllTextAsync(path, """
                    variable "TAG" { default = "v1" }
                    target "app" { tags = ["app:${TAG}"] }
                    group "default" { targets = [] }
                    """, TestContext.Current.CancellationToken);
                var results = await new BakeExecutor(engine).ExecuteFileAsync(path, cancellationToken: TestContext.Current.CancellationToken);
                Assert.Empty(results);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public async Task Default_docker_driver_executes_a_bake_json_target_and_writes_outputs()
        {
            Assert.True(File.Exists("/var/run/docker.sock"), "The docker driver was not available: /var/run/docker.sock is absent.");
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            cancellation.CancelAfter(TimeSpan.FromSeconds(90));
            var token = cancellation.Token;
            var root = Path.Combine(Path.GetTempPath(), "bake-driver-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            var tag = "bake-driver-test:" + Guid.NewGuid().ToString("N");
            using var engine = new DockerClientBuilder().WithEndpoint(new Uri("unix:///var/run/docker.sock")).Build();
            try
            {
                await File.WriteAllTextAsync(Path.Combine(root, "Dockerfile"), "FROM scratch\nCOPY --from=assets /payload /payload\n", token);
                await File.WriteAllTextAsync(Path.Combine(root, "assets", "payload"), "bake-payload", token);
                var json = $$$"""
                    {
                      "group":{"default":{"targets":["app","app"]}},
                      "target":{"app":{
                        "context":".","tags":["{{{tag}}}"],
                        "cache-to":["type=inline"],
                        "secret":["id=test,type=env,env=TEST_VALUE"],"ssh":["default"],
                        "attest":["type=provenance,mode=max"],"contexts":{"assets":"./assets"},
                        "output":["type=docker","type=tar,dest=result.tar","type=local,dest=out"]
                      }}
                    }
                    """;
                var path = Path.Combine(root, "docker-bake.json");
                await File.WriteAllTextAsync(path, json, token);
                var results = await new BakeExecutor(engine).ExecuteFileAsync(path, new BakeExecutionOptions
                {
                    Environment = new Dictionary<string, string> { ["TEST_VALUE"] = "synthetic-test-value" },
                }, token);
                var result = Assert.Single(results).Value;
                Assert.StartsWith("sha256:", result.ExporterResponse["containerimage.digest"]);
                var image = await engine.Images.InspectImageAsync(tag, token);
                Assert.StartsWith("sha256:", image.Id);
                Assert.Equal("bake-payload", await File.ReadAllTextAsync(Path.Combine(root, "out", "payload"), token));
                await using var archive = File.OpenRead(Path.Combine(root, "result.tar"));
                await using var reader = new TarReader(archive);
                var found = false;
                while (await reader.GetNextEntryAsync(cancellationToken: token) is { } entry)
                    found |= entry.Name.TrimStart('.', '/') == "payload";
                Assert.True(found, "Bake tar output must contain the built payload.");
            }
            finally
            {
                Directory.Delete(root, recursive: true);
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    await engine.Images.DeleteImageAsync(tag, new ImageDeleteParameters(), cleanup.Token);
                }
                catch (DockerApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                }
            }
        }
    }
}
