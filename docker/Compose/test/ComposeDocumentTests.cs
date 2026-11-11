namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeDocumentTests
    {
        [Fact]
        public void Parse_preserves_extensions_anchors_aliases_and_source_spans()
        {
            var document = ComposeDocument.Parse(
                """
                x-common: &common
                  image: alpine:3.22
                services:
                  app: *common
                """,
                "fixtures/compose.yaml");

            var root = Assert.IsType<ComposeMappingNode>(document.Root);
            Assert.Empty(document.Diagnostics);
            Assert.True(document.Extensions.ContainsKey("x-common"));
            Assert.Equal("fixtures/compose.yaml", root.Span.FilePath);
            Assert.IsType<ComposeMappingNode>(root.Entries.Single(entry => entry.Key.Value == "services").Value.AsMapping().Entries.Single().Value);
        }

        [Theory]
        [InlineData("compose.yaml")]
        [InlineData("compose.json")]
        public void Parse_ignore_removes_only_unknown_top_level_keys(string filePath)
        {
            var source = filePath.EndsWith(".json", StringComparison.Ordinal)
                ? """
                  {
                    "x-owner": "platform",
                    "custom": "value",
                    "services": {
                      "app": {
                        "image": "alpine",
                        "custom_nested": "value"
                      }
                    }
                  }
                  """
                : """
                  x-owner: platform
                  custom: value
                  services:
                    app:
                      image: alpine
                      custom_nested: value
                  """;
            var document = ComposeDocument.Parse(
                source,
                filePath,
                new ComposeDocumentParseOptions { ParseMode = ComposeParseMode.Ignore });
            var root = Assert.IsType<ComposeMappingNode>(document.Root);
            var services = root.Entries
                .Single(entry => entry.Key.Value == "services")
                .Value.AsMapping();
            var service = services.Entries.Single().Value.AsMapping();

            Assert.DoesNotContain(root.Entries, entry => entry.Key.Value == "custom");
            Assert.Contains(root.Entries, entry => entry.Key.Value == "x-owner");
            Assert.True(document.Extensions.ContainsKey("x-owner"));
            Assert.Contains(service.Entries, entry => entry.Key.Value == "custom_nested");
        }

        [Fact]
        public void Parse_returns_structured_diagnostics_for_invalid_top_level_and_yaml()
        {
            var sequence = ComposeDocument.Parse("- app\n", "compose.yaml");
            var malformed = ComposeDocument.Parse("services: [\n", "compose.yaml");

            Assert.Equal("CP1002", sequence.Diagnostics.Single().Code);
            Assert.Equal("CP1001", malformed.Diagnostics.Single().Code);
            Assert.All(malformed.Diagnostics, diagnostic => Assert.Equal("compose.yaml", diagnostic.Span.FilePath));
        }

        [Fact]
        public void Parse_runs_the_caller_owned_preprocessor_before_yaml_parsing()
        {
            var calls = 0;
            var document = ComposeDocument.Parse(
                "services:\n  app:\n    image: ${IMAGE}\n",
                "fixtures/compose.yaml",
                new ComposeDocumentParseOptions
                {
                    Preprocessor = (source, path) =>
                    {
                        calls++;
                        Assert.Equal("fixtures/compose.yaml", path);
                        return source.Replace("${IMAGE}", "alpine:3.22", StringComparison.Ordinal);
                    },
                });

            var services = document.Root!.AsMapping().Entries.Single(entry => entry.Key.Value == "services").Value.AsMapping();
            var image = services.Entries.Single().Value.AsMapping().Entries.Single(entry => entry.Key.Value == "image").Value;

            Assert.Equal(1, calls);
            Assert.Equal("alpine:3.22", Assert.IsType<ComposeScalarNode>(image).Value);
        }

        [Fact]
        public void Environment_map_preprocessor_expands_only_the_supplied_values()
        {
            var preprocessor = ComposeDocumentPreprocessors.ExpandEnvironment(new Dictionary<string, string?>
            {
                ["IMAGE"] = "alpine:3.22",
            });
            var document = ComposeDocument.Parse(
                "services:\n  app:\n    image: ${IMAGE}\n",
                "compose.yaml",
                new ComposeDocumentParseOptions { Preprocessor = preprocessor });

            var image = document.Root!.AsMapping().Entries.Single(entry => entry.Key.Value == "services").Value.AsMapping().Entries.Single().Value.AsMapping().Entries.Single(entry => entry.Key.Value == "image").Value;
            Assert.Empty(document.Diagnostics);
            Assert.Equal("alpine:3.22", Assert.IsType<ComposeScalarNode>(image).Value);
        }

        [Fact]
        public void Parse_redacts_preprocessor_errors_into_a_structured_diagnostic()
        {
            var document = ComposeDocument.Parse(
                "services: {}",
                "compose.yaml",
                new ComposeDocumentParseOptions { Preprocessor = (_, _) => throw new InvalidOperationException("secret-value") });

            var diagnostic = Assert.Single(document.Diagnostics);
            Assert.Equal("CP1003", diagnostic.Code);
            Assert.DoesNotContain("secret-value", diagnostic.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Parse_keeps_version_and_include_as_ordinary_keys()
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "spec", "compose.yaml");
            var document = ComposeDocument.Parse(File.ReadAllText(file), file);
            var root = Assert.IsType<ComposeMappingNode>(document.Root);

            Assert.Empty(document.Diagnostics);
            var version = Assert.IsType<ComposeScalarNode>(
                root.Entries.Single(entry => entry.Key.Value == "version").Value);
            Assert.Equal("2.4", version.Value);
            Assert.IsType<ComposeSequenceNode>(
                root.Entries.Single(entry => entry.Key.Value == "include").Value);
            Assert.Contains(
                root.Entries.Single(entry => entry.Key.Value == "services")
                    .Value
                    .AsMapping()
                    .Entries,
                entry => entry.Key.Value == "web");
        }

        [Fact]
        public void Documents_render_to_yaml_json_and_files()
        {
            var directory = Path.Combine(Path.GetTempPath(), "compose-doc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var document = ComposeDocument.Parse(
                    """
                    x-common: &common
                      image: alpine
                    services:
                      app: *common
                    """);
                var yaml = document.ToYaml();
                var json = document.ToJson();
                var yamlPath = Path.Combine(directory, "compose.yaml");
                var jsonPath = Path.Combine(directory, "compose.json");

                document.WriteYaml(yamlPath);
                document.WriteJson(jsonPath);

                Assert.Contains("x-common: &common", yaml, StringComparison.Ordinal);
                Assert.Contains("\"services\"", json, StringComparison.Ordinal);
                Assert.Equal(yaml, File.ReadAllText(yamlPath));
                Assert.Equal(json, File.ReadAllText(jsonPath));
                Assert.Empty(ComposeDocument.Parse(yaml).Diagnostics);
                Assert.Empty(ComposeDocument.Parse(json).Diagnostics);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    internal static class ComposeNodeExtensions
    {
        public static ComposeMappingNode AsMapping(this ComposeNode node)
            => Assert.IsType<ComposeMappingNode>(node);
    }
}
