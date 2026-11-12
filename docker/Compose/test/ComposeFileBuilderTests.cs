namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeFileBuilderTests
    {
        [Fact]
        public void Local_builder_emits_yaml_json_and_document()
        {
            var builder = ComposeFileBuilder.Local()
                .WithName("demo")
                .WithService(
                    "web",
                    service => service
                        .WithImage("nginx:alpine")
                        .WithPullPolicy("never")
                        .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
                        .WithPort("8080:80")
                        .WithVolume("cache:/cache"))
                .WithVolume("cache");

            var yaml = builder.ToYaml();
            var json = builder.ToJson();
            var document = builder.BuildDocument();
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([document]));

            Assert.Contains("services:", yaml, StringComparison.Ordinal);
            Assert.Contains("\"services\"", json, StringComparison.Ordinal);
            Assert.Empty(document.Diagnostics);
            Assert.Equal("demo", project.Name);
            Assert.Equal("nginx:alpine", project.Services["web"].Image);
            Assert.True(project.Volumes.ContainsKey("cache"));
        }

        [Fact]
        public void Typed_resources_render_equivalent_yaml_and_json_and_preserve_services()
        {
            var builder = ComposeFileBuilder.Local()
                .WithName("typed")
                .WithExtension("x-enabled", true)
                .WithExtension("x-retries", 3L)
                .WithExtension("x-tags", ["api", "internal"])
                .WithExtension(
                    "x-owner",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["team"] = "platform",
                    })
                .WithConfig(
                    "settings",
                    new(ComposeFileResourceSource.Environment, "SETTINGS_VALUE"))
                .WithConfig(
                    "inline",
                    new(ComposeFileResourceSource.Content, "debug=true"))
                .WithSecret(
                    "password",
                    new(ComposeFileResourceSource.File, "./password.txt"))
                .WithNetwork("backend")
                .WithNetwork("frontend")
                .WithVolume("data")
                .WithService(
                    "api",
                    service => service
                        .WithImage("example/api")
                        .WithEnvironment("FIRST", "kept")
                        .WithNetwork("backend", "api.internal")
                        .WithPort(new ComposePortMapping(80, 8080, "tcp", "127.0.0.1"))
                        .WithConfig("settings", "/etc/settings.json", false))
                .WithService(
                    "api",
                    service => service
                        .WithEnvironment("SECOND", "added")
                        .WithNetwork("frontend", "api.public")
                        .WithPort(new ComposePortMapping(443, 8443, "udp"))
                        .WithVolume(new ComposeVolumeMapping(
                            ComposeMountType.Volume,
                            "data",
                            "/var/lib/api",
                            true))
                        .WithSecret("password", "/run/secrets/password")
                        .WithHealthcheck(new(
                            ["CMD", "curl", "-f", "http://localhost/health"],
                            TimeSpan.FromSeconds(5),
                            TimeSpan.FromSeconds(2),
                            TimeSpan.FromSeconds(10),
                            TimeSpan.FromSeconds(3),
                            4))
                        .WithResources(new(
                            Cpus: 0.5m,
                            MemoryLimit: 67_108_864,
                            PidsLimit: 100)));

            var yaml = builder.ToYaml();
            var json = builder.ToJson();
            var yamlProject = Resolve(builder.ToYaml());
            var jsonProject = Resolve(json);

            Assert.Empty(yamlProject.Diagnostics);
            Assert.Empty(jsonProject.Diagnostics);
            Assert.Equal(
                "true",
                Assert.IsType<ComposeScalarNode>(yamlProject.Extensions["x-enabled"]).Value);
            Assert.True(yamlProject.Extensions.ContainsKey("x-retries"));
            var owner = Assert.IsType<ComposeMappingNode>(yamlProject.Extensions["x-owner"]);
            var team = owner.Entries.Single(entry => entry.Key.Value == "team");
            Assert.Equal("platform", Assert.IsType<ComposeScalarNode>(team.Value).Value);
            Assert.Equal("kept", yamlProject.Services["api"].Environment["FIRST"]);
            Assert.Equal("added", yamlProject.Services["api"].Environment["SECOND"]);
            Assert.Equal(2, yamlProject.Services["api"].Ports.Count);
            Assert.Single(yamlProject.Services["api"].Mounts);
            Assert.Equal(
                ["api.internal", "api.public"],
                yamlProject.Services["api"].Networks.SelectMany(network => network.Aliases));
            Assert.Equal("/etc/settings.json", yamlProject.Services["api"].Configs.Single().Target);
            Assert.False(yamlProject.Services["api"].Configs.Single().ReadOnly);
            Assert.Equal(
                "/run/secrets/password",
                yamlProject.Services["api"].Secrets.Single().Target);
            Assert.Equal(
                4,
                yamlProject.Services["api"].Healthcheck!.Retries);
            Assert.Equal(67_108_864, yamlProject.Services["api"].MemoryLimit);
            Assert.Equal("SETTINGS_VALUE", yamlProject.Configs["settings"].Environment);
            Assert.Equal("debug=true", yamlProject.Configs["inline"].Content);
            Assert.Equal("./password.txt", yamlProject.Secrets["password"].File);
            Assert.Equal(0.5m, yamlProject.Services["api"].Cpus);
            Assert.Equal(0.5m, jsonProject.Services["api"].Cpus);
            Assert.Equal(67_108_864, jsonProject.Services["api"].MemoryLimit);
            Assert.Equal(2, jsonProject.Services["api"].Ports.Count);
            Assert.Equal(
                ["api.internal", "api.public"],
                jsonProject.Services["api"].Networks.SelectMany(network => network.Aliases));
            Assert.Equal("debug=true", jsonProject.Configs["inline"].Content);
            Assert.Contains("\"x-enabled\": true", json, StringComparison.Ordinal);
            Assert.Contains("\"x-retries\": 3", json, StringComparison.Ordinal);
            Assert.Contains("target: \"80\"", yaml, StringComparison.Ordinal);
        }

        [Fact]
        public void Stack_builder_accepts_swarm_resources_and_preserves_target_rules()
        {
            var stack = ComposeFileBuilder.Stack()
                .WithConfig("settings", new(ComposeFileResourceSource.External))
                .WithSecret("token", new(ComposeFileResourceSource.File, "./token.txt"))
                .WithService(
                    "api",
                    service => service
                        .WithImage("example/api")
                        .WithConfig("settings")
                        .WithSecret("token", "/run/secrets/token")
                        .WithHealthcheck(new(["CMD", "true"]))
                        .WithResources(new(Cpus: 1.0m))
                        .WithDeployReplicas(2));

            var document = stack.BuildDocument();
            var project = ComposeProject.Resolve(
                ComposeResolver.Resolve([document]),
                new ComposeResolveOptions { EnableSwarmDeploy = true });

            Assert.Equal(ComposeDocumentKind.SwarmStack, ComposeStackDocument.Classify(document));
            Assert.Empty(project.Diagnostics);
            Assert.Equal(2, project.Services["api"].Deploy!.Replicas);
            Assert.Contains("version: \"3.8\"", stack.ToYaml(), StringComparison.Ordinal);

            var local = ComposeFileBuilder.Local()
                .WithService("api", service => service.WithDeployReplicas(3))
                .BuildDocument();
            var localProject = ComposeProject.Resolve(ComposeResolver.Resolve([local]));
            Assert.Equal(3, localProject.Services["api"].Deploy!.Replicas);
            Assert.DoesNotContain(localProject.Diagnostics, diagnostic => diagnostic.Code == "CP3024");
            Assert.Throws<DockerConfigurationException>(
                () => ComposeFileBuilder.Stack().WithConfig(
                    "settings",
                    new(ComposeFileResourceSource.Environment, "SETTINGS_VALUE")));
        }

        [Fact]
        public void Typed_builders_reject_invalid_values()
        {
            Assert.Throws<ArgumentException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithNetwork("backend", " ")));
            Assert.Throws<ArgumentException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithEnvironment(" ", "value")));
            Assert.Throws<ArgumentException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithConfig(" ")));
            Assert.Throws<ArgumentException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithSecret(" ")));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithPort(new ComposePortMapping(0))));
            Assert.Throws<ArgumentException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithPort(
                        new ComposePortMapping(80, Protocol: "sctp"))));
            Assert.Throws<ArgumentException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithVolume(new ComposeVolumeMapping(
                        ComposeMountType.Bind,
                        null,
                        "/config"))));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithHealthcheck(new(["CMD", "true"], TimeSpan.FromSeconds(-1)))));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ComposeFileBuilder.Local().WithService(
                    "api",
                    service => service.WithResources(new(Cpus: 0))));
            Assert.Throws<DockerConfigurationException>(
                () => ComposeFileBuilder.Local().WithSecret(
                    "token",
                    new(ComposeFileResourceSource.Content, "debug=true")));
            Assert.Throws<DockerConfigurationException>(
                () => ComposeFileBuilder.Local().WithSecret(
                    "token",
                    new(ComposeFileResourceSource.External, "ignored")));
            Assert.Throws<DockerConfigurationException>(
                () => ComposeFileBuilder.Local().WithExtension("owner", "platform"));
        }

        [Fact]
        public void Stack_builder_emits_version_and_rejects_build_contexts()
        {
            var stack = ComposeFileBuilder.Stack()
                .WithService(
                    "web",
                    service => service
                        .WithImage("nginx:alpine")
                        .WithDeployReplicas(2))
                .BuildDocument();

            Assert.Equal(ComposeDocumentKind.SwarmStack, ComposeStackDocument.Classify(stack));

            var error = Assert.Throws<DockerConfigurationException>(
                () => ComposeFileBuilder.Stack()
                    .WithService("web", service => service.WithBuild(".")));
            Assert.Contains("stack", error.Message, StringComparison.OrdinalIgnoreCase);
        }

        private static ComposeProject Resolve(string source)
        {
            var document = ComposeDocument.Parse(source, "compose.yaml");
            return ComposeProject.Resolve(ComposeResolver.Resolve([document]));
        }
    }
}
