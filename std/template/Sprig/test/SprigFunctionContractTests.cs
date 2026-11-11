using Neotales.GoTemplate;

namespace Neotales.Sprig.Tests
{

    public sealed class SprigFunctionContractTests
    {
        [Theory]
        [InlineData("{{ default \"fallback\" .value }}", "", "fallback")]
        [InlineData("{{ default \"fallback\" .value }}", "neo", "neo")]
        [InlineData("{{ .value | trim }}", "  neo  ", "neo")]
        [InlineData("{{ .value | lower }}", "NÉO", "néo")]
        [InlineData("{{ .value | upper }}", "néo", "NÉO")]
        [InlineData("{{ contains \"neo\" .value }}", "neoenv", "true")]
        public void RegisteredHelpersRenderDeterministically(string source, string value, string expected)
        {
            Assert.Equal(expected, Render(source, value));
        }

        [Fact]
        public void QuoteUsesGoCompatibleEscapes()
        {
            Assert.Equal("\"néo\\n\\x01\"", Render("{{ .value | quote }}", "néo\n\u0001"));
        }

        [Theory]
        [InlineData("{{ trim .value \"extra\" }}", "safe Sprig helper trim expects 1 arguments, received 2")]
        [InlineData("{{ contains .value }}", "safe Sprig helper contains expects 2 arguments, received 1")]
        public void HelpersRejectWrongArityWithStableErrors(string source, string expected)
        {
            TemplateRenderException error = Assert.Throws<TemplateRenderException>(() => Render(source, "neo"));

            Assert.Equal(TemplateDiagnosticCode.UnsupportedFunction, error.Diagnostic.Code);
            Assert.Equal(expected, error.Message);
        }

        [Theory]
        [InlineData("{{ add 2 3 }}", "5")]
        [InlineData("{{ .items | reverse }}", "[gamma beta alpha]")]
        [InlineData("{{ splitList \"-\" .value }}", "[neo env]")]
        [InlineData("{{ sha256sum .value }}", "7bc84fb1cd2f2f9fc37003fa204e906ad0b23130e2b56914073dc13e4e1ab540")]
        [InlineData("{{ regexReplaceAll \"-\" \"#\" .value }}", "neo#env")]
        public void ExpandedHelpersRender(string source, string expected)
        {
            Template template = Template.Parse(source);
            TemplateValue root = TemplateValue.Map([
                new("value", TemplateValue.String("neo-env")),
                new("items", TemplateValue.ListStrings(["alpha", "beta", "gamma"])),
            ]);

            Assert.Equal(expected, template.Render(root, new TemplateRenderOptions { Functions = SprigFunctions.CreateRegistry() }));
        }

        [Fact]
        public void RegistryComposesWithoutReplacingSafeFunctions()
        {
            TemplateFunctionRegistry registry = SprigFunctions.CreateSafeRegistry().With("identity", Identity);

            Assert.Contains("identity", registry.Names);
            Assert.Throws<ArgumentException>(() => registry.With("upper", Identity));
        }

        [Fact]
        public void FullRegistryContainsSystemAndCryptoHelpers()
        {
            TemplateFunctionRegistry registry = SprigFunctions.CreateRegistry();

            Assert.Equal(211, registry.Names.Count);
            Assert.Contains("env", registry.Names);
            Assert.Contains("now", registry.Names);
            Assert.Contains("uuidv4", registry.Names);
            Assert.Contains("genCA", registry.Names);
            Assert.Contains("mustRegexReplaceAllLiteral", registry.Names);
            Assert.Contains("mustMergeOverwrite", registry.Names);
            Assert.Contains("urlJoin", registry.Names);
            Assert.Contains("semverCompare", registry.Names);
        }

        private static string Render(string source, string value)
        {
            Template template = Template.Parse(source);
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String(value))]);
            return template.Render(
                root,
                new TemplateRenderOptions
                {
                    Functions = SprigFunctions.CreateSafeRegistry(),
                });
        }

        private static TemplateValue Identity(TemplateFunctionInvocation invocation)
        {
            return invocation.Arguments[0];
        }
    }
}
