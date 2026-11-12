using System.CommandLine;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using Neotales.Docker;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ContextWriteCommandTests
    {
        private static readonly Lock environmentGate = new();

        [Fact]
        public void AddTo_attaches_write_commands_to_the_existing_context_command()
        {
            RootCommand root = CreateRoot();
            Command context = Assert.Single(
                root.Subcommands,
                command => command.Name == "context");
            Assert.Contains(
                context.Subcommands,
                command => command.Name == "ls");
            Assert.Contains(
                context.Subcommands,
                command => command.Name == "create");
            Assert.Contains(
                context.Subcommands,
                command => command.Name == "update");
            Assert.Contains(
                context.Subcommands,
                command => command.Name == "rm");
            Assert.Contains(
                context.Subcommands,
                command => command.Name == "use");
            Assert.Contains(
                context.Subcommands,
                command => command.Name == "export");
            Assert.Contains(
                context.Subcommands,
                command => command.Name == "import");
            Assert.Equal(1, root.Subcommands.Count(
                command => command.Name == "context"));
        }

        [Fact]
        public void Create_and_use_print_docker_text_and_keep_config_keys()
        {
            WithConfig(directory =>
            {
                string configJson = """
                    {
                      "auths": { "https://index.docker.io/v1/": { "auth": "abc" } },
                      "custom": { "keep": true }
                    }
                    """;
                File.WriteAllText(
                    Path.Combine(directory, "config.json"),
                    configJson);
                RootCommand root = CreateRoot();
                string[] createArgs =
                [
                    "context",
                    "create",
                    "remote",
                    "--description",
                    "lab",
                    "--docker",
                    "host=tcp://1.2.3.4:2376",
                ];
                (int code, string output, string error) created = Invoke(
                    root,
                    createArgs);
                Assert.Equal(0, created.code);
                Assert.Equal("remote" + Environment.NewLine, created.output);
                Assert.Equal(string.Empty, created.error);

                DockerContextResolverOptions options = new()
                {
                    ConfigDirectory = directory,
                    UseEnvironment = false,
                };
                DockerContext context = Assert.Single(
                    DockerContextResolver.List(options));
                Assert.Equal("lab", context.Description);
                Assert.Equal(new Uri("tcp://1.2.3.4:2376"), context.Endpoint);

                (int code, string output, string error) used = Invoke(
                    root,
                    ["context", "use", "remote"]);
                Assert.Equal(0, used.code);
                Assert.Equal(
                    "Current context is now \"remote\"" + Environment.NewLine,
                    used.output);
                JsonObject document = JsonNode.Parse(File.ReadAllText(
                    Path.Combine(directory, "config.json")))!.AsObject();
                Assert.Equal(
                    "remote",
                    document["currentContext"]!.GetValue<string>());
                Assert.Equal(
                    "abc",
                    document["auths"]!["https://index.docker.io/v1/"]!["auth"]!
                        .GetValue<string>());
                Assert.True(document["custom"]!["keep"]!.GetValue<bool>());

                string[] endpointArgs =
                [
                    "context",
                    "create",
                    "other",
                    "--docker",
                    "endpoint=tcp://192.0.2.8:2375",
                ];
                (int code, string output, string error) endpoint = Invoke(
                    root,
                    endpointArgs);
                Assert.Equal(0, endpoint.code);
                Assert.Contains(
                    DockerContextResolver.List(options),
                    item => item.Endpoint == new Uri("tcp://192.0.2.8:2375"));
            });
        }

        [Fact]
        public void Remove_default_fails_without_touching_config()
        {
            WithConfig(directory =>
            {
                string path = Path.Combine(directory, "config.json");
                File.WriteAllText(path, """{"auths":{"x":{"auth":"stay"}}}""");
                (int code, string output, string error) result = Invoke(
                    CreateRoot(),
                    ["context", "rm", "default"]);

                Assert.Equal(1, result.code);
                Assert.Equal(string.Empty, result.output);
                Assert.Contains("default", result.error, StringComparison.Ordinal);
                Assert.Equal(
                    "stay",
                    JsonNode.Parse(File.ReadAllText(path))!["auths"]!["x"]!["auth"]!
                        .GetValue<string>());
            });
        }

        [Fact]
        public void Export_and_import_round_trip_through_the_command()
        {
            WithConfig(directory =>
            {
                RootCommand root = CreateRoot();
                string ca = Path.Combine(directory, "ca.pem");
                File.WriteAllText(ca, "cli-ca");
                string[] createArgs =
                [
                    "context",
                    "create",
                    "remote",
                    "--docker",
                    "host=tcp://192.0.2.1:2376,ca=" + ca,
                ];
                Assert.Equal(0, Invoke(root, createArgs).code);

                string archive = Path.Combine(directory, "remote.tar");
                string[] exportArgs =
                [
                    "context",
                    "export",
                    "remote",
                    "--output",
                    archive,
                ];
                Assert.Equal(0, Invoke(root, exportArgs).code);
                Assert.Equal(
                    0,
                    Invoke(root, ["context", "rm", "remote"]).code);
                string[] importArgs =
                [
                    "context",
                    "import",
                    "copied",
                    archive,
                ];
                (int code, string output, string error) imported = Invoke(
                    root,
                    importArgs);

                Assert.Equal(0, imported.code);
                Assert.Equal("copied" + Environment.NewLine, imported.output);
                Assert.Equal(string.Empty, imported.error);
                DockerContext context = Assert.Single(DockerContextResolver.List(
                    new DockerContextResolverOptions
                    {
                        ConfigDirectory = directory,
                        UseEnvironment = false,
                    }));
                Assert.Equal("copied", context.Name);
                Assert.Equal(new Uri("tcp://192.0.2.1:2376"), context.Endpoint);
                Assert.Equal(
                    "cli-ca",
                    File.ReadAllText(Path.Combine(context.CertificatePath!, "ca.pem")));
            });
        }

        [Fact]
        public void Export_failure_removes_temporary_output()
        {
            WithConfig(directory =>
            {
                RootCommand root = CreateRoot();
                (int code, _, _) = Invoke(
                    root,
                    [
                        "context",
                        "create",
                        "remote",
                        "--docker",
                        "host=tcp://192.0.2.4:2376",
                    ]);
                Assert.Equal(0, code);
                string tls = Path.Combine(
                    directory,
                    "contexts",
                    "tls",
                    ContextHash("remote"),
                    "docker");
                Directory.CreateDirectory(tls);
                using (FileStream stream = File.Create(Path.Combine(tls, "large.pem")))
                    stream.SetLength((10L * 1024L * 1024L) + 1L);

                string output = Path.Combine(directory, "failed.tar");
                var result = Invoke(
                    root,
                    ["context", "export", "remote", "--output", output]);

                Assert.Equal(1, result.code);
                Assert.Equal(string.Empty, result.output);
                Assert.Contains(
                    "too large",
                    result.error,
                    StringComparison.OrdinalIgnoreCase);
                Assert.False(File.Exists(output));
                Assert.DoesNotContain(
                    Directory.EnumerateFiles(directory),
                    path => Path.GetFileName(path).StartsWith(
                        "failed.tar.tmp-",
                        StringComparison.Ordinal));
            });
        }

        [Fact]
        public void Create_refuses_skip_tls_verify()
        {
            WithConfig(directory =>
            {
                string[] createArgs =
                [
                    "context",
                    "create",
                    "unsafe",
                    "--docker",
                    "host=tcp://192.0.2.2:2376,skip-tls-verify=true",
                ];
                (int code, string output, string error) result = Invoke(
                    CreateRoot(),
                    createArgs);

                Assert.Equal(1, result.code);
                Assert.Equal(string.Empty, result.output);
                Assert.Contains(
                    "SkipTLSVerify",
                    result.error,
                    StringComparison.Ordinal);
                Assert.False(Directory.Exists(Path.Combine(
                    directory,
                    "contexts",
                    "meta")));
            });
        }

        private static RootCommand CreateRoot()
        {
            RootCommand root = new("ndocker context test");
            ResourceCommands.AddTo(root);
            ContextWriteCommands.AddTo(root);
            return root;
        }

        private static (int code, string output, string error) Invoke(
            RootCommand root,
            string[] args)
        {
            ParseResult parsed = root.Parse(args);
            StringWriter output = new();
            StringWriter error = new();
            int code = parsed.Invoke(new InvocationConfiguration
            {
                Output = output,
                Error = error,
            });
            return (code, output.ToString(), error.ToString());
        }

        private static string ContextHash(string name)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static void WithConfig(Action<string> action)
        {
            lock (environmentGate)
            {
                string directory = Path.Combine(
                    Path.GetTempPath(),
                    "ndocker-cli-context-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                string? previous = Environment.GetEnvironmentVariable("DOCKER_CONFIG");
                Environment.SetEnvironmentVariable("DOCKER_CONFIG", directory);
                try
                {
                    action(directory);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("DOCKER_CONFIG", previous);
                    Directory.Delete(directory, recursive: true);
                }
            }
        }
    }
}
