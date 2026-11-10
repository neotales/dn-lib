namespace Neotales.GoTemplate.Tests
{

    public sealed class TemplateParserRendererRegressionTests
    {
        [Theory]
        [InlineData("true", "true")]
        [InlineData("false", "false")]
        public void BooleanLiteralsArePassedToFunctionsAsBooleanValues(string literal, string expected)
        {
            TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty.With("kind", invocation => TemplateValue.String(invocation.Arguments[0].Kind.ToString()));

            string result = Template.Parse($"{{{{ kind {literal} }}}}").Render(TemplateValue.Map([]), new TemplateRenderOptions { Functions = functions });

            Assert.Equal("Boolean", result);
            Assert.Equal(expected, Template.Parse($"{{{{ {literal} }}}}").Render(TemplateValue.Map([])));
        }

        [Fact]
        public void ResolvesDefinitionsDeclaredAfterTheirCalls()
        {
            Template template = Template.Parse("{{ template \"line\" .value }}{{ define \"line\" }}<{{ . }}>{{ end }}");
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("ready"))]);

            Assert.Equal("<ready>", template.Render(root));
        }

        [Fact]
        public void RejectsDuplicateDefinitionsAtParseTime()
        {
            TemplateParseException error = Assert.Throws<TemplateParseException>(
                () => Template.Parse("{{ define \"line\" }}a{{ end }}{{ define \"line\" }}b{{ end }}"));

            Assert.Equal("duplicate template definition: line", error.Message);
        }

        [Fact]
        public void RejectsRecursiveDefinitionsAtParseTime()
        {
            TemplateParseException error = Assert.Throws<TemplateParseException>(
                () => Template.Parse("{{ define \"line\" }}{{ template \"line\" . }}{{ end }}"));

            Assert.Equal("recursive template definition: line", error.Message);
        }

        [Theory]
        [InlineData("{{ else }}")]
        [InlineData("{{ end }}")]
        [InlineData("{{ if .value }}")]
        public void RejectsStructuralErrorsAtParseTime(string source)
        {
            Assert.Throws<TemplateParseException>(() => Template.Parse(source));
        }

        [Fact]
        public void AllowsEqualsInsideQuotedLiterals()
        {
            Template template = Template.Parse("{{ contains .value \"=\" }}");
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("a=b"))]);
            TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty.With(
                "contains",
                invocation => TemplateValue.Boolean(
                    invocation.Arguments[0].Render().Contains(invocation.Arguments[1].Render(), StringComparison.Ordinal)));

            Assert.Equal("true", template.Render(root, new TemplateRenderOptions { Functions = functions }));
        }

        [Fact]
        public void AllowsRootValueRanges()
        {
            Template template = Template.Parse("{{ range $.items }}{{ . }}{{ end }}");
            TemplateValue root = TemplateValue.Map([
                new("items", TemplateValue.List([TemplateValue.String("a"), TemplateValue.String("b")])),
            ]);

            Assert.Equal("ab", template.Render(root));
        }

        [Fact]
        public void ReusesParsedPlansAcrossRepeatedRenders()
        {
            Template template = Template.Parse(
                "{{ $label := .name | upper }}{{ if $label }}{{ template \"line\" $label }}{{ end }}" +
                "{{ define \"line\" }}[{{ . }}]{{ end }}");
            TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty.With(
                "upper",
                invocation => TemplateValue.String(invocation.RenderArgument(0).ToUpperInvariant()));
            TemplateValue root = TemplateValue.Map([new("name", TemplateValue.String("neo"))]);
            var options = new TemplateRenderOptions { Functions = functions };

            for (int index = 0; index < 100; index++)
            {
                Assert.Equal("[NEO]", template.Render(root, options));
            }
        }
    }
}
