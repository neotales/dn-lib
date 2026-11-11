using System.Security.Cryptography;
using System.Text;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeAppBuilderFacadeTests
    {
        [Fact]
        public void Inputs_merge_in_order_and_dotenv_precedence_is_explicit()
        {
            var builder = new ComposeAppBuilder()
                .AddYaml(
                    """
                    services:
                      app:
                        image: alpine
                        environment:
                          FIRST: yaml
                          DOTENV_VALUE: ${DOTENV}
                          EXPLICIT: ${OVERRIDE}
                          SHARED_VALUE: ${SHARED}
                    """,
                    "first.yaml")
                .AddJson(
                    """
                    {
                      "services": {
                        "app": {
                          "environment": {
                            "SECOND": "json"
                          }
                        }
                      }
                    }
                    """)
                .AddDotEnvContent(
                    "DOTENV=first\nOVERRIDE=dotenv-one\nSHARED=dotenv-one\n")
                .AddDotEnvContent(
                    "DOTENV=second\nOVERRIDE=dotenv-two\nSHARED=dotenv-two\n")
                .AddEnv("OVERRIDE", "explicit");
            var project = builder.BuildDocument().ToComposeProjectForTest();

            Assert.Equal("yaml", project.Services["app"].Environment["FIRST"]);
            Assert.Equal("json", project.Services["app"].Environment["SECOND"]);
            Assert.Equal("second", project.Services["app"].Environment["DOTENV_VALUE"]);
            Assert.Equal("explicit", project.Services["app"].Environment["EXPLICIT"]);
            Assert.Equal("dotenv-two", project.Services["app"].Environment["SHARED_VALUE"]);
        }

        [Fact]
        public void Project_options_select_profiles_and_services()
        {
            var builder = new ComposeAppBuilder()
                .AddYaml(
                    """
                    services:
                      app:
                        image: alpine
                        profiles: [debug]
                      worker:
                        image: alpine
                      sidecar:
                        image: alpine
                    """)
                .WithProfiles(["debug"])
                .WithServices(["app", "worker"]);
            using var client = new DockerClient(new DockerClientOptions
            {
                Endpoint = new Uri("unix:///tmp/compose-project-options.sock"),
            });
            var project = builder.BuildLocal(client).Project;

            Assert.Equal(
                ["app", "worker"],
                project.Services.Keys.Order(StringComparer.Ordinal));
        }

        [Fact]
        public void In_memory_document_uses_the_supplied_file_path()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "compose-document-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllText(Path.Combine(directory, "service.env"), "FROM=file\n");
                var document = ComposeDocument.Parse(
                    """
                    services:
                      app:
                        image: alpine
                        env_file: service.env
                    """,
                    "wrong.yaml");
                var project = new ComposeAppBuilder()
                    .AddDocument(document, Path.Combine(directory, "compose.yaml"))
                    .BuildDocument()
                    .ToComposeProjectForTest();

                Assert.Equal("file", project.Services["app"].Environment["FROM"]);
                Assert.Equal(
                    Path.Combine(directory, "compose.yaml"),
                    project.Services["app"].Span.FilePath);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Command_substitution_requires_explicit_enablement()
        {
            bool invoked = false;
            var builder = new ComposeAppBuilder()
                .AddYaml(
                    """
                    services:
                      app:
                        image: $(resolve-image)
                    """)
                .WithEnvExpansion(new ComposeEnvExpansionOptions
                {
                    ResolveCommand = _ =>
                    {
                        invoked = true;
                        return "alpine:latest";
                    },
                });

            var error = Assert.Throws<DockerConfigurationException>(
                builder.BuildDocument);

            Assert.False(invoked);
            Assert.Contains(
                "Command substitution is not supported",
                error.Message,
                StringComparison.Ordinal);
        }

        [Fact]
        public void Client_context_creates_bound_facades_without_daemon_contact()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "compose-context-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                const string context = "compose-test";
                string hash = Convert.ToHexString(
                    SHA256.HashData(Encoding.UTF8.GetBytes(context))).ToLowerInvariant();
                string metadata = Path.Combine(
                    directory,
                    "contexts",
                    "meta",
                    hash,
                    "meta.json");
                Directory.CreateDirectory(Path.GetDirectoryName(metadata)!);
                const string metadataJson =
                    """
                    {
                      "Name": "compose-test",
                      "Endpoints": {
                        "docker": {
                          "Host": "unix:///tmp/compose-test.sock"
                        }
                      }
                    }
                    """;
                File.WriteAllText(metadata, metadataJson);

                var builder = new ComposeAppBuilder()
                    .AddYaml(
                        """
                        version: "3.8"
                        services:
                          app:
                            image: alpine
                        """)
                    .WithContext(context, directory);
                var capabilities = new ComposeDockerCapabilities(
                    new Version(1, 44),
                    new Version(1, 24),
                    "test",
                    true,
                    "swarm",
                    SwarmManager: true);
                var options = new ComposeSwarmExecutionOptions { Enabled = true };

                using var client = builder.CreateClient();
                using var local = builder.BuildLocal();
                using var swarm = builder.BuildSwarm(capabilities, options);
                using var stack = builder.BuildStack(capabilities, options);

                Assert.Equal("app", Assert.Single(swarm.Plan.Services).Service);
                Assert.Equal("app", Assert.Single(stack.Project.Services).Value.Name);
                Assert.Contains("\"app\"", builder.BuildJson(), StringComparison.Ordinal);
                Assert.Contains("\"version\"", builder.BuildStackJson(), StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Exact_client_options_avoid_default_context_resolution()
        {
            using var client = new ComposeAppBuilder()
                .WithContextResolution(new DockerContextResolverOptions
                {
                    UseEnvironment = false,
                })
                .WithClientOptions(new DockerClientOptions
                {
                    Endpoint = new Uri("unix:///tmp/compose-options.sock"),
                    Timeout = TimeSpan.FromSeconds(1),
                })
                .CreateClient();

            Assert.NotNull(client);
        }
    }

    internal static class ComposeAppBuilderTestExtensions
    {
        internal static ComposeProject ToComposeProjectForTest(this ComposeDocument document)
        {
            var options = new ComposeResolveOptions();
            return ComposeProject.Resolve(ComposeResolver.Resolve([document], options), options);
        }
    }
}
