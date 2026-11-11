namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeResolverTests
    {
        [Fact]
        public void Resolve_interpolates_only_supplied_environment_and_merges_maps_and_lists()
        {
            var baseDocument = ComposeDocument.Parse(
                """
                services:
                  app:
                    image: ${IMAGE:-alpine}
                    command: [base]
                    environment:
                      A: ${SET?required}
                """,
                "base.yaml");
            var overrideDocument = ComposeDocument.Parse(
                """
                services:
                  app:
                    command: [override]
                    environment:
                      B: $$${UNSET-default}
                """,
                "override.yaml");

            var resolved = ComposeResolver.Resolve([baseDocument, overrideDocument], new ComposeResolveOptions { Environment = new Dictionary<string, string?> { ["SET"] = "yes" } });
            var app = Root(resolved).Entries.Single(entry => entry.Key.Value == "services").Value.AsMapping().Entries.Single().Value.AsMapping();

            Assert.Empty(resolved.Diagnostics);
            Assert.Equal(["base", "override"], app.Entries.Single(entry => entry.Key.Value == "command").Value.AsSequence().Items.Cast<ComposeScalarNode>().Select(node => node.Value));
            Assert.Equal("alpine", app.Entries.Single(entry => entry.Key.Value == "image").Value.AsScalar().Value);
            Assert.Equal("$default", app.Entries.Single(entry => entry.Key.Value == "environment").Value.AsMapping().Entries.Single(entry => entry.Key.Value == "B").Value.AsScalar().Value);
        }

        [Fact]
        public void Resolve_merges_maps_without_changing_order_duplicates_or_anchors()
        {
            ComposeSourceSpan span = new("test.yaml", 1, 1, 1, 1);
            ComposeMappingNode leftNested = new(
                [Entry("value", new ComposeScalarNode("left", null, span), span)],
                "left-nested",
                span);
            ComposeMappingNode rightNested = new(
                [Entry("value", new ComposeScalarNode("right", null, span), span)],
                "right-nested",
                span);
            var left = new ComposeDocument(
                new ComposeMappingNode(
                    [
                        Entry("left", new ComposeScalarNode("value", null, span), span),
                        Entry("duplicate", new ComposeScalarNode("left-first", null, span), span),
                        Entry("duplicate", new ComposeScalarNode("left-second", null, span), span),
                        Entry("nested", leftNested, span),
                        Entry("nested", leftNested with { Anchor = "left-nested-two" }, span),
                    ],
                    "left-root",
                    span),
                [],
                new Dictionary<string, ComposeNode>());
            var right = new ComposeDocument(
                new ComposeMappingNode(
                    [
                        Entry("nested", rightNested, span),
                        Entry("duplicate", new ComposeScalarNode("right-first", null, span), span),
                        Entry("duplicate", new ComposeScalarNode("right-last", null, span), span),
                        Entry(
                            "right-only",
                            new ComposeScalarNode(
                                "${MISSING?required diagnostic}",
                                null,
                                span),
                            span),
                        Entry("right-only", new ComposeScalarNode("second", null, span), span),
                    ],
                    "right-root",
                    span),
                [],
                new Dictionary<string, ComposeNode>());

            var resolved = ComposeResolver.Resolve([left, right]);
            var root = Root(resolved);

            Assert.Equal(
                ["left", "duplicate", "duplicate", "nested", "nested", "right-only", "right-only"],
                root.Entries.Select(entry => entry.Key.Value));
            Assert.Equal("right-root", root.Anchor);
            Assert.Equal("right-nested", root.Entries[3].Value.AsMapping().Anchor);
            Assert.Equal("right", root.Entries[3].Value.AsMapping().Entries.Single().Value.AsScalar().Value);
            Assert.Equal("right", root.Entries[4].Value.AsMapping().Entries.Single().Value.AsScalar().Value);
            Assert.Equal(
                ["right-last", "right-last"],
                root.Entries
                    .Where(entry => entry.Key.Value == "duplicate")
                    .Select(entry => entry.Value.AsScalar().Value));
            Assert.Equal(
                [string.Empty, "second"],
                root.Entries
                    .Where(entry => entry.Key.Value == "right-only")
                    .Select(entry => entry.Value.AsScalar().Value));
            Assert.Equal(
                "required diagnostic",
                resolved.Diagnostics.Single().Message);
        }

        [Fact]
        public void Resolve_treats_escaped_dollars_and_empty_versus_unset()
        {
            var document = ComposeDocument.Parse(
                """
                services:
                  app:
                    image: $$notvar
                    environment:
                      PRICE: $$5
                      EMPTY_COLON: ${EMPTY:-from-empty}
                      UNSET_COLON: ${UNSET:-from-unset}
                      EMPTY_DASH: ${EMPTY-keep-empty}
                      UNSET_DASH: ${UNSET-from-unset}
                      EMPTY_PLUS: ${EMPTY+set}
                      UNSET_PLUS: ${UNSET+set}
                      EMPTY_COLON_PLUS: ${EMPTY:+nonempty}
                      SET_COLON_PLUS: ${SET:+nonempty}
                """,
                "compose.yaml");

            var resolved = ComposeResolver.Resolve(
                [document],
                new ComposeResolveOptions
                {
                    Environment = new Dictionary<string, string?>
                    {
                        ["EMPTY"] = string.Empty,
                        ["SET"] = "yes",
                    },
                });
            var app = Service(resolved, "app");
            var environment = app.Entries
                .Single(entry => entry.Key.Value == "environment")
                .Value
                .AsMapping();

            Assert.Empty(resolved.Diagnostics);
            Assert.Equal("$notvar", app.Entries.Single(entry => entry.Key.Value == "image").Value.AsScalar().Value);
            Assert.Equal("$5", Scalar(environment, "PRICE"));
            Assert.Equal("from-empty", Scalar(environment, "EMPTY_COLON"));
            Assert.Equal("from-unset", Scalar(environment, "UNSET_COLON"));
            Assert.Equal(string.Empty, Scalar(environment, "EMPTY_DASH"));
            Assert.Equal("from-unset", Scalar(environment, "UNSET_DASH"));
            Assert.Equal("set", Scalar(environment, "EMPTY_PLUS"));
            Assert.Equal(string.Empty, Scalar(environment, "UNSET_PLUS"));
            Assert.Equal(string.Empty, Scalar(environment, "EMPTY_COLON_PLUS"));
            Assert.Equal("nonempty", Scalar(environment, "SET_COLON_PLUS"));
        }

        [Fact]
        public void Resolve_reports_required_interpolation_failures()
        {
            var document = ComposeDocument.Parse(
                """
                services:
                  app:
                    environment:
                      UNSET_REQUIRED: ${MISSING?missing required}
                      EMPTY_REQUIRED: ${EMPTY:?empty required}
                      SET_REQUIRED: ${SET?present}
                      EMPTY_OPTIONAL: ${EMPTY?empty is set}
                """,
                "compose.yaml");

            var resolved = ComposeResolver.Resolve(
                [document],
                new ComposeResolveOptions
                {
                    Environment = new Dictionary<string, string?>
                    {
                        ["EMPTY"] = string.Empty,
                        ["SET"] = "yes",
                    },
                });
            var environment = Service(resolved, "app").Entries
                .Single(entry => entry.Key.Value == "environment")
                .Value
                .AsMapping();

            Assert.Equal(["CP2001", "CP2001"], resolved.Diagnostics.Select(diagnostic => diagnostic.Code));
            Assert.Equal("missing required", resolved.Diagnostics[0].Message);
            Assert.Equal("empty required", resolved.Diagnostics[1].Message);
            Assert.Equal("yes", Scalar(environment, "SET_REQUIRED"));
            Assert.Equal(string.Empty, Scalar(environment, "EMPTY_OPTIONAL"));
        }

        [Fact]
        public void Resolve_merges_override_documents_and_loads_include()
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "spec", "compose.yaml");
            var document = ComposeDocument.Parse(File.ReadAllText(file), file);
            var overrideDocument = ComposeDocument.Parse(
                """
                services:
                  web:
                    command: [override]
                """,
                "override.yaml");

            var resolved = ComposeResolver.Resolve(
                [document, overrideDocument],
                new ComposeResolveOptions
                {
                    Environment = new Dictionary<string, string?>
                    {
                        ["EMPTY"] = string.Empty,
                    },
                });
            var web = Service(resolved, "web");
            Assert.DoesNotContain(Root(resolved).Entries, entry => entry.Key.Value == "include");
            Assert.Empty(resolved.Diagnostics);
            var version = Root(resolved).Entries
                .Single(entry => entry.Key.Value == "version")
                .Value
                .AsScalar()
                .Value;
            Assert.Equal("2.4", version);
            var included = Service(resolved, "web").Entries
                .Single(entry => entry.Key.Value == "labels")
                .Value
                .AsMapping()
                .Entries
                .Single(entry => entry.Key.Value == "included")
                .Value
                .AsScalar()
                .Value;
            Assert.Equal("true", included);
            Assert.Equal(
                ["echo", "$notvar", "override"],
                web.Entries
                    .Single(entry => entry.Key.Value == "command")
                    .Value
                    .AsSequence()
                    .Items
                    .Cast<ComposeScalarNode>()
                    .Select(node => node.Value));
        }

        [Fact]
        public void Resolve_diagnoses_a_missing_include()
        {
            var resolved = ComposeResolver.Resolve(
                [ComposeDocument.Parse(
                    """
                    include:
                      - missing.yaml
                    services:
                      app:
                        image: alpine
                    """,
                    "compose.yaml")]);

            Assert.Contains(resolved.Diagnostics, diagnostic => diagnostic.Code == "CP3068");
        }

        private static ComposeMappingEntry Entry(
            string key,
            ComposeNode value,
            ComposeSourceSpan span)
            => new(new ComposeScalarNode(key, null, span), value);

        private static ComposeMappingNode Root(ComposeResolvedDocument document)
        {
            return document.Root;
        }

        private static ComposeMappingNode Service(ComposeResolvedDocument document, string name)
        {
            return Root(document).Entries
                .Single(entry => entry.Key.Value == "services")
                .Value
                .AsMapping()
                .Entries
                .Single(entry => entry.Key.Value == name)
                .Value
                .AsMapping();
        }

        private static string Scalar(ComposeMappingNode map, string key)
        {
            return map.Entries
                .Single(entry => entry.Key.Value == key)
                .Value
                .AsScalar()
                .Value;
        }
    }

    internal static class ComposeResolverNodeExtensions
    {
        public static ComposeSequenceNode AsSequence(this ComposeNode node)
            => Assert.IsType<ComposeSequenceNode>(node);

        public static ComposeScalarNode AsScalar(this ComposeNode node)
            => Assert.IsType<ComposeScalarNode>(node);
    }
}
