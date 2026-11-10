namespace Neotales.GoTemplate.Tests
{

    public sealed class TemplateResourceLimitTests
    {
        [Fact]
        public void LimitsRenderedOutputAndReportsItsSource()
        {
            Template template = Template.Parse(
                "hello {{ . }}",
                new TemplateParseOptions
                {
                    Name = "message.tmpl",
                });

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(TemplateValue.String("world"), new TemplateRenderOptions { MaximumOutputLength = 8 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
            Assert.Equal("message.tmpl", error.Diagnostic.SourceName);
            Assert.Equal(new TemplateSourceSpan(6, 7), error.Diagnostic.Span);
        }

        [Fact]
        public void LimitsRangeIterations()
        {
            Template template = Template.Parse("{{ range . }}{{ . }}{{ end }}");
            TemplateValue root = TemplateValue.ListStrings(["a", "b"]);

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(root, new TemplateRenderOptions { MaximumIterations = 1 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void LimitsFunctionCalls()
        {
            Template template = Template.Parse("{{ same . }}{{ same . }}");
            TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty.With("same", static invocation => invocation.Arguments[0]);

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(
                    TemplateValue.String("a"),
                    new TemplateRenderOptions
                    {
                        Functions = functions,
                        MaximumFunctionCalls = 1,
                    }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void LimitsAcyclicNamedTemplateFanOutByNodeEvaluations()
        {
            Template template = Template.Parse(
                "{{ template \"root\" . }}" +
                "{{ define \"root\" }}{{ template \"branch\" . }}{{ template \"branch\" . }}{{ end }}" +
                "{{ define \"branch\" }}{{ template \"leaf\" . }}{{ template \"leaf\" . }}{{ end }}" +
                "{{ define \"leaf\" }}{{ end }}");

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(
                    TemplateValue.String(string.Empty),
                    new TemplateRenderOptions { MaximumNodeEvaluations = 10 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void LimitsRenderingDepth()
        {
            Template template = Template.Parse(
                "{{ if . }}{{ if . }}{{ . }}{{ end }}{{ end }}");

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(TemplateValue.Boolean(true), new TemplateRenderOptions { MaximumNestingDepth = 1 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void ObservesCancellation()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Template template = Template.Parse("hello");

            Assert.Throws<OperationCanceledException>(() => template.Render(
                TemplateValue.String(string.Empty),
                new TemplateRenderOptions { CancellationToken = cancellation.Token }));
        }

        [Fact]
        public void BoundsValueRenderingBeforeCompoundValueMaterialization()
        {
            TemplateValue root = TemplateValue.ListStrings(Enumerable.Repeat("value", 100));
            Template template = Template.Parse("{{ . }}");

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(root, new TemplateRenderOptions { MaximumOutputLength = 16 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void CountsEveryRenderedValueAgainstTheTotalWorkLimit()
        {
            TemplateValue root = TemplateValue.ListStrings(Enumerable.Repeat(string.Empty, 100));

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => Template.Parse("{{ . }}").Render(
                    root,
                    new TemplateRenderOptions
                    {
                        MaximumNodeEvaluations = 20,
                        MaximumOutputLength = 1_000,
                    }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void AppliesRenderingDepthLimitToDeepTemplateValuesWithoutRecursion()
        {
            TemplateValue root = TemplateValue.String("leaf");
            for (int index = 0; index < 128; index++)
            {
                root = TemplateValue.List([root]);
            }

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => Template.Parse("{{ . }}").Render(root, new TemplateRenderOptions { MaximumNestingDepth = 32 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void LimitsSourceLengthAndParseNesting()
        {
            TemplateParseException lengthError = Assert.Throws<TemplateParseException>(
                () => Template.Parse(
                    "hello",
                    new TemplateParseOptions
                    {
                        MaximumSourceLength = 4,
                        Name = "large.tmpl",
                    }));
            TemplateParseException depthError = Assert.Throws<TemplateParseException>(
                () => Template.Parse(
                    "{{ if . }}{{ if . }}x{{ end }}{{ end }}",
                    new TemplateParseOptions { MaximumNestingDepth = 1 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, lengthError.Diagnostic.Code);
            Assert.Equal("large.tmpl", lengthError.Diagnostic.SourceName);
            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, depthError.Diagnostic.Code);
        }

        [Fact]
        public void NormalizesInvalidUnicodeEscapeDiagnostics()
        {
            Template template = Template.Parse("""{{ "\uD800" }}""");

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(TemplateValue.String(string.Empty)));

            Assert.Equal(TemplateDiagnosticCode.ParseError, error.Diagnostic.Code);
            Assert.NotNull(error.Diagnostic.Span);
        }

        [Fact]
        public void ReportsSourceNameForParseErrors()
        {
            TemplateParseException error = Assert.Throws<TemplateParseException>(
                () => Template.Parse(
                    "{{ if . }}",
                    new TemplateParseOptions
                    {
                        Name = "broken.tmpl",
                    }));

            Assert.Equal("broken.tmpl", error.Diagnostic.SourceName);
        }
    }
}
