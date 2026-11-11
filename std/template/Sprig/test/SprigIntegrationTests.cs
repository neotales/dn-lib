using Neotales.GoTemplate;

namespace Neotales.Sprig.Tests
{

    public sealed class SprigIntegrationTests
    {
        [Fact]
        public void RendersAReportWithVariablesPipelinesListsAndDictionaries()
        {
            Template template = Template.Parse(
                "{{ $title := .title | trim | title }}" +
                "{{ $tags := .tags | compact | uniq | sortAlpha }}" +
                "{{ $metadata := dict \"name\" $title \"tags\" $tags }}" +
                "{{ get $metadata \"name\" }}|{{ get $metadata \"tags\" | join \",\" }}");

            TemplateValue root = TemplateValue.Map([
                new("title", TemplateValue.String("  neo tales  ")),
                new("tags", TemplateValue.ListStrings(["dotnet", string.Empty, "go", "dotnet"])),
            ]);

            Assert.Equal(
                "Neo Tales|dotnet,go",
                template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        Functions = SprigFunctions.CreateRegistry(),
                    }));
        }

        [Fact]
        public void RendersACollectionWorkflowInsideARange()
        {
            Template template = Template.Parse(
                "{{ range .items }}{{ . | trim | upper | quote }};{{ end }}" +
                "{{ .items | reverse | first | trim }}");

            TemplateValue root = TemplateValue.Map([
                new("items", TemplateValue.ListStrings([" neo ", " sprig "])),
            ]);

            Assert.Equal(
                "\"NEO\";\"SPRIG\";sprig",
                template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        Functions = SprigFunctions.CreateRegistry(),
                    }));
        }

        [Fact]
        public void RendersJsonAndRegexTransformationsThroughPipelines()
        {
            Template template = Template.Parse(
                "{{ .identifier | regexReplaceAll \"[^A-Za-z0-9]+\" \"-\" | trimSuffix \"-\" }}" +
                "|{{ .values | toJson }}");

            TemplateValue root = TemplateValue.Map([
                new("identifier", TemplateValue.String("Neo Tales!!!")),
                new("values", TemplateValue.ListStrings(["go", "dotnet"])),
            ]);

            Assert.Equal(
                "Neo-Tales|[\"go\",\"dotnet\"]",
                template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        Functions = SprigFunctions.CreateRegistry(),
                    }));
        }

        [Fact]
        public void PreservesCoreRenderLimitsWhenSprigRendersCompoundValues()
        {
            Template template = Template.Parse("{{ .items | join \",\" }}");
            TemplateValue root = TemplateValue.Map([
                new("items", TemplateValue.ListStrings(["alpha", "beta", "gamma"])),
            ]);

            Assert.Throws<TemplateRenderException>(() => template.Render(
                root,
                new TemplateRenderOptions
                {
                    Functions = SprigFunctions.CreateRegistry(),
                    MaximumOutputLength = 5,
                }));
        }
    }
}
