using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Unit)]
    public sealed class DockerEndpointResolverTests
    {
        private static readonly Lock environmentLock = new();

        [Fact]
        public void Resolve_uses_docker_host_and_tls_environment()
        {
            lock (environmentLock)
            {
                using (new EnvironmentScope(("DOCKER_HOST", "tcp://docker.example:2376"), ("DOCKER_TLS_VERIFY", "1"), ("DOCKER_CERT_PATH", "/certs"), ("DOCKER_CONTEXT", "default")))
                {
                    var resolved = DockerEndpointResolver.Resolve();

                    Assert.Equal(new Uri("tcp://docker.example:2376"), resolved.Endpoint);
                    Assert.True(resolved.UseTls);
                    Assert.Equal("/certs", resolved.CertificatePath);
                }
            }
        }

        [Fact]
        public void Resolve_context_overrides_docker_host()
        {
            var config = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var meta = Path.Combine(
                config,
                "contexts",
                "meta",
                ContextHash("remote"));
            Directory.CreateDirectory(meta);
            File.WriteAllText(Path.Combine(meta, "meta.json"), "{\"Name\":\"remote\",\"Endpoints\":{\"docker\":{\"Host\":\"ssh://alice@docker.example:2222\"}}}");

            try
            {
                lock (environmentLock)
                {
                    using (new EnvironmentScope(("DOCKER_CONFIG", config), ("DOCKER_CONTEXT", "remote"), ("DOCKER_HOST", "unix:///ignored.sock")))
                    {
                        var resolved = DockerEndpointResolver.Resolve();
                        Assert.Equal(new Uri("ssh://alice@docker.example:2222"), resolved.Endpoint);

                        using var client = new DockerClientBuilder().WithContext("remote", config).Build();
                        Assert.Equal(resolved.Endpoint, client.Options.Endpoint);
                    }
                }
            }
            finally
            {
                Directory.Delete(config, recursive: true);
            }
        }

        [Fact]
        public void Public_resolver_lists_contexts_and_uses_context_tls_material_without_environment()
        {
            var config = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var hash = ContextHash("remote");
            var meta = Path.Combine(config, "contexts", "meta", hash);
            var tls = Path.Combine(config, "contexts", "tls", hash, "docker");
            Directory.CreateDirectory(meta);
            Directory.CreateDirectory(tls);
            File.WriteAllText(Path.Combine(meta, "meta.json"), "{\"Name\":\"remote\",\"Metadata\":{\"Description\":\"test daemon\"},\"Endpoints\":{\"docker\":{\"Host\":\"tcp://docker.example:2376\"}}}");

            try
            {
                var options = new DockerContextResolverOptions { ConfigDirectory = config, ContextName = "remote", UseEnvironment = false };
                var context = Assert.Single(DockerContextResolver.List(options));
                var resolved = DockerContextResolver.Resolve(options);

                Assert.Equal("test daemon", context.Description);
                Assert.True(context.UseTls);
                Assert.Equal(tls, context.CertificatePath);
                Assert.Equal(DockerEndpointSource.Context, resolved.Source);
                Assert.Equal(new Uri("tcp://docker.example:2376"), resolved.Endpoint);
                Assert.True(resolved.UseTls);
                Assert.Equal(tls, resolved.CertificatePath);
            }
            finally
            {
                Directory.Delete(config, recursive: true);
            }
        }

        [Fact]
        public void Named_lookup_and_resolution_do_not_scan_unrelated_metadata()
        {
            var config = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var remoteMeta = Path.Combine(
                config,
                "contexts",
                "meta",
                ContextHash("remote"),
                "meta.json");
            var invalidMeta = Path.Combine(
                config,
                "contexts",
                "meta",
                "invalid",
                "meta.json");
            Directory.CreateDirectory(Path.GetDirectoryName(remoteMeta)!);
            Directory.CreateDirectory(Path.GetDirectoryName(invalidMeta)!);
            string metadata =
                "{\"Name\":\"remote\",\"Metadata\":{\"Description\":\"direct\"},"
                + "\"Endpoints\":{\"docker\":{\"Host\":\"tcp://direct.example:2376\"}}}";
            File.WriteAllText(remoteMeta, metadata);
            File.WriteAllText(invalidMeta, "{not-json");

            try
            {
                var options = new DockerContextResolverOptions
                {
                    ConfigDirectory = config,
                    ContextName = "remote",
                    UseEnvironment = false,
                };

                var context = DockerContextResolver.Get("remote", options);
                var resolved = DockerContextResolver.Resolve(options);

                Assert.NotNull(context);
                Assert.Equal("direct", context.Description);
                Assert.Equal("remote", resolved.ContextName);
                Assert.Equal(new Uri("tcp://direct.example:2376"), resolved.Endpoint);
                Assert.ThrowsAny<JsonException>(
                    () => DockerContextResolver.List(options));
                var missing = Assert.Throws<DockerConfigurationException>(() =>
                    DockerContextResolver.Resolve(
                        options with
                        {
                            ContextName = "missing"
                        }));
                Assert.Equal(
                    "Docker context 'missing' was not found or has no Docker endpoint.",
                    missing.Message);
            }
            finally
            {
                Directory.Delete(config, recursive: true);
            }
        }

        [Fact]
        public void Public_resolver_rejects_contexts_that_disable_tls_verification()
        {
            var config = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var meta = Path.Combine(
                config,
                "contexts",
                "meta",
                ContextHash("unsafe"));
            Directory.CreateDirectory(meta);
            File.WriteAllText(Path.Combine(meta, "meta.json"), "{\"Name\":\"unsafe\",\"Endpoints\":{\"docker\":{\"Host\":\"tcp://docker.example:2376\",\"SkipTLSVerify\":true}}}");

            try
            {
                var options = new DockerContextResolverOptions { ConfigDirectory = config, ContextName = "unsafe", UseEnvironment = false };
                Assert.Throws<DockerConfigurationException>(() => DockerContextResolver.Resolve(options));
            }
            finally
            {
                Directory.Delete(config, recursive: true);
            }
        }

        [Fact]
        public void Unix_default_prefers_an_existing_docker_desktop_socket()
        {
            var home = "/srv/neotales-home";
            var desktop = Path.Combine(home, ".docker", "run", "docker.sock");

            var resolved = DockerContextResolver.ResolveUnixDefaultEndpoint(home, path => path == desktop);

            Assert.Equal(new Uri("unix://" + desktop), resolved);
        }

        [Fact]
        public void Unix_default_keeps_the_engine_cli_socket_when_none_exist()
        {
            var resolved = DockerContextResolver.ResolveUnixDefaultEndpoint("/srv/neotales-home", _ => false);

            Assert.Equal(new Uri("unix:///var/run/docker.sock"), resolved);
        }

        [Fact]
        public void Unix_default_prefers_var_run_when_it_exists()
        {
            var home = "/srv/neotales-home";
            var desktop = Path.Combine(home, ".docker", "run", "docker.sock");

            var resolved = DockerContextResolver.ResolveUnixDefaultEndpoint(home, path => path is "/var/run/docker.sock" || path == desktop);

            Assert.Equal(new Uri("unix:///var/run/docker.sock"), resolved);
        }

        [Fact]
        public void Request_base_addresses_translate_docker_schemes()
        {
            Assert.Equal("http://docker/", DockerTransport.GetRequestBaseAddress(new DockerClientOptions { Endpoint = new Uri("unix:///tmp/docker.sock") }).AbsoluteUri);
            Assert.Equal("https://docker.example:2376/", DockerTransport.GetRequestBaseAddress(new DockerClientOptions { Endpoint = new Uri("tcp://docker.example:2376"), UseTls = true }).AbsoluteUri);
        }

        [Fact]
        public void Transport_rejects_unsupported_endpoint()
        {
            var options = new DockerClientOptions { Endpoint = new Uri("ftp://docker.example") };
            Assert.ThrowsAny<Exception>(() => DockerTransport.CreateHandler(options).Dispose());
        }

        private static string ContextHash(string name)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private sealed class EnvironmentScope : IDisposable
        {
            private readonly Dictionary<string, string?> original;

            public EnvironmentScope(params (string name, string? value)[] values)
            {
                this.original = values.ToDictionary(value => value.name, value => Environment.GetEnvironmentVariable(value.name));
                foreach (var (name, value) in values)
                    Environment.SetEnvironmentVariable(name, value);
            }

            public void Dispose()
            {
                foreach (var (name, value) in this.original)
                    Environment.SetEnvironmentVariable(name, value);
            }
        }
    }
}
