namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeMaterializerTests
    {
        [Fact]
        public async Task Materialize_uses_only_explicit_environment_and_never_exposes_value()
        {
            var resource = new ComposeResource("password", "password", false, null, "PASSWORD", null, new Dictionary<string, string>(), new("compose.yaml", 1, 1, 1, 1));
            var material = await ComposeMaterializer.MaterializeAsync(
                resource,
                ComposeMaterialKind.Secret,
                new ComposeMaterializationPolicy
                {
                    Environment = new Dictionary<string, string?>
                    {
                        ["PASSWORD"] = "do-not-display",
                    },
                },
                TestContext.Current.CancellationToken);

            Assert.Equal(ComposeMaterialSource.Environment, material.Source);
            Assert.DoesNotContain("do-not-display", material.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public async Task Materialize_rejects_unapproved_files_and_local_secrets_without_leaking_path()
        {
            var resource = new ComposeResource("password", "password", false, "/private/secret", null, null, new Dictionary<string, string>(), new("compose.yaml", 1, 1, 1, 1));
            var denied = await Assert.ThrowsAsync<DockerConfigurationException>(
                () => ComposeMaterializer.MaterializeAsync(
                    resource,
                    ComposeMaterialKind.Secret,
                    new ComposeMaterializationPolicy(),
                    TestContext.Current.CancellationToken));

            Assert.DoesNotContain("/private/secret", denied.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Materialize_checks_external_resources_without_creating_them()
        {
            var resource = new ComposeResource("shared", "shared", true, null, null, null, new Dictionary<string, string>(), new("compose.yaml", 1, 1, 1, 1));
            var error = await Assert.ThrowsAsync<DockerConfigurationException>(
                () => ComposeMaterializer.MaterializeAsync(
                    resource,
                    ComposeMaterialKind.Config,
                    new ComposeMaterializationPolicy
                    {
                        ExternalResourceExists = (_, _, _) => Task.FromResult(false),
                    },
                    TestContext.Current.CancellationToken));

            Assert.Contains("External config 'shared' was not found.", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Materialize_uses_inline_content()
        {
            var resource = new ComposeResource(
                "app",
                "app",
                false,
                null,
                null,
                "debug=true",
                new Dictionary<string, string>(),
                new("compose.yaml", 1, 1, 1, 1));
            var material = await ComposeMaterializer.MaterializeAsync(
                resource,
                ComposeMaterialKind.Config,
                new ComposeMaterializationPolicy(),
                TestContext.Current.CancellationToken);

            Assert.Equal(ComposeMaterialSource.Content, material.Source);
        }
    }
}
