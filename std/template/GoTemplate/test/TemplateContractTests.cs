using System.Globalization;
using System.Reflection;

namespace Neotales.GoTemplate.Tests
{

    public sealed class TemplateContractTests
    {
        [Fact]
        public void GoLenAndIndexBuiltInsSupportStringsListsAndMaps()
        {
            TemplateValue root = TemplateValue.Map([
                new("items", TemplateValue.ListStrings(["one", "two"])),
                new("map", TemplateValue.MapStrings([new("name", "neo")])),
            ]);

            Assert.Equal(
                "2|two|neo|97",
                Template.Parse("{{ len .items }}|{{ index .items 1 }}|{{ index .map \"name\" }}|{{ index \"abc\" 0 }}")
                    .Render(root));
        }

        [Fact]
        public void RangeVariableDeclarationsExposeListIndexesAndValues()
        {
            Assert.Equal(
                "0one1two",
                Template.Parse("{{ range $index, $value := .items }}{{ $index }}{{ $value }}{{ end }}")
                    .Render(TemplateValue.Map([
                        new("items", TemplateValue.ListStrings(["one", "two"])),
                    ])));
        }

        [Fact]
        public void NullValuesMatchGoTemplateRenderingAndTruthiness()
        {
            Assert.Equal(
                "<no value>|false",
                Template.Parse("{{ nil }}|{{ if nil }}true{{ else }}false{{ end }}")
                    .Render(TemplateValue.Map([])));
        }

        [Fact]
        public void RendersPathsAndRegisteredFunctionPipelines()
        {
            Template template = Template.Parse("hello {{ .name | upper }}");
            TemplateValue root = TemplateValue.Map([new("name", TemplateValue.String("neo"))]);

            Assert.Equal(
                "hello NEO",
                template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        Functions = TemplateFunctionRegistry.Empty.With("upper", ToUpper),
                    }));
        }

        [Fact]
        public void RendersIfRangeVariablesAndNamedTemplates()
        {
            Template template = Template.Parse("{{ $p := .prefix }}{{ define \"line\" }}{{ $p }}{{ . }};{{ end }}{{ if .enabled }}{{ range .items }}{{ template \"line\" . }}{{ end }}{{ end }}");
            TemplateValue root = TemplateValue.Map([
                new("prefix", TemplateValue.String("item-")), new("enabled", TemplateValue.Boolean(true)),
                new("items", TemplateValue.List([TemplateValue.String("a"), TemplateValue.String("b")])),
            ]);

            Assert.Equal("item-a;item-b;", template.Render(root));
        }

        [Fact]
        public void ParserRetainsActionsAndAppliesTrimMarkers()
        {
            Template template = Template.Parse("before {{- .name -}} after {{/* note */}}");

            Assert.Equal("before {{- .name -}} after {{/* note */}}", template.Source);
            Assert.Collection(
                template.Nodes,
                node => Assert.Equal("before", Assert.IsType<TextNode>(node).Value),
                node => Assert.Equal(".name", Assert.IsType<ActionNode>(node).Value),
                node => Assert.Equal("after ", Assert.IsType<TextNode>(node).Value));
        }

        [Fact]
        public void ParserReportsUnterminatedActionsWithASpan()
        {
            TemplateParseException error = Assert.Throws<TemplateParseException>(
                () => Template.Parse("{{ .name"));

            Assert.Equal("unterminated template action", error.Message);
            Assert.Equal(new TemplateSourceSpan(0, 8), error.Diagnostic.Span);
        }

        [Fact]
        public void CoreAssemblyDoesNotReferenceExtensionAssemblies()
        {
            var references = typeof(Template).Assembly
                .GetReferencedAssemblies()
                .Select(static assembly => assembly.Name)
                .ToArray();

            Assert.DoesNotContain("Neotales.Sprig", references);
            Assert.DoesNotContain("Neotales.GoTemplate.Html", references);
        }

        [Fact]
        public void RegistryDoesNotReplaceExistingFunctionRegistrations()
        {
            var registry = TemplateFunctionRegistry.Empty.With("constant", ReturnFirstArgument);

            Assert.Throws<ArgumentException>(() => registry.With("constant", ReturnFirstArgument));
        }

        [Fact]
        public void PublicFunctionContractDoesNotExposeAmbientServiceTypes()
        {
            var publicParameterTypes = typeof(TemplateFunction)
                .GetMethod("Invoke", BindingFlags.Instance | BindingFlags.Public)!
                .GetParameters()
                .Select(static parameter => parameter.ParameterType)
                .ToArray();

            Assert.DoesNotContain(typeof(IServiceProvider), publicParameterTypes);
        }

        [Fact]
        public void ValuesRenderInOrdinalMapOrderRegardlessOfCurrentCulture()
        {
            CultureInfo originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                TemplateValue value = TemplateValue.Map(
                [
                    new KeyValuePair<string, TemplateValue>("I", TemplateValue.String("first")),
                    new KeyValuePair<string, TemplateValue>("a", TemplateValue.String("second")),
                ]);

                Assert.Equal("map[I:first a:second]", value.Render());
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Fact]
        public void ValueFactoriesCopyInputCollections()
        {
            TemplateValue[] values = [TemplateValue.String("first")];
            TemplateValue list = TemplateValue.List(values);
            values[0] = TemplateValue.String("second");

            Assert.Equal("[first]", list.Render());
        }

        [Theory]
        [InlineData("", false)]
        [InlineData("value", true)]
        public void StringsExposeTheirDefinedValueKind(string value, bool expectedTruthiness)
        {
            TemplateValue templateValue = TemplateValue.String(value);

            Assert.Equal(TemplateValueKind.String, templateValue.Kind);
            Assert.Equal(expectedTruthiness, TemplateValueOperations.IsTruthy(templateValue));
        }

        [Fact]
        public void LookupReportsMissingPathsByDefault()
        {
            TemplateValue root = TemplateValue.Map(
            [
                new KeyValuePair<string, TemplateValue>("env", TemplateValue.Map([])),
            ]);

            Assert.Throws<TemplateRenderException>(
                () => TemplateValueOperations.Lookup(root, "env.MISSING"));
        }

        private static TemplateValue ReturnFirstArgument(TemplateFunctionInvocation invocation)
        {
            return invocation.Arguments[0];
        }

        private static TemplateValue ToUpper(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(invocation.Arguments[0].Render().ToUpperInvariant());
        }
    }
}
