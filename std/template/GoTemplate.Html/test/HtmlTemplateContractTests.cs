
namespace Neotales.GoTemplate.Html.Tests
{

    public sealed class HtmlTemplateContractTests
    {
        [Theory]
        [InlineData("<p>{{ .value }}</p>", "<img src=x>", "<p>&lt;img src=x&gt;</p>")]
        [InlineData("<a title=\"{{ .value }}\">ok</a>", "\" onmouseover=\"x", "<a title=\"&#34; onmouseover=&#34;x\">ok</a>")]
        [InlineData("<div data-id={{ .value }}>ok</div>", "x onmouseover=1", "<div data-id=x&#32;onmouseover&#61;1>ok</div>")]
        [InlineData("<a href=\"{{ .value }}\">ok</a>", "javascript:alert(1)", "<a href=\"#ZgotmplZ\">ok</a>")]
        public void RendersValuesForTheirInferredContext(string source, string value, string expected)
        {
            HtmlTemplate template = HtmlTemplate.Parse(source);
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String(value))]);

            Assert.Equal(expected, template.Render(root));
        }

        [Theory]
        [InlineData("<a title=\">\" href=\"{{ .value }}\">ok</a>")]
        [InlineData("<a href={{ .value }}>ok</a>")]
        [InlineData("<a href = \"{{ .value }}\">ok</a>")]
        [InlineData("<a href \t=\t{{ .value }}>ok</a>")]
        public void FiltersUrlsDespiteEarlierAttributeDelimitersOrUnquotedValues(string source)
        {
            HtmlTemplate template = HtmlTemplate.Parse(source);
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("javascript:alert(1)"))]);

            string actual = template.Render(root);

            Assert.Contains("#ZgotmplZ", actual);
            Assert.DoesNotContain("javascript:", actual, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("javascript:alert(1)")]
        [InlineData("JaVaScRiPt:alert(1)")]
        [InlineData("data:text/html,<script>alert(1)</script>")]
        [InlineData("vbscript:msgbox(1)")]
        [InlineData("\u0001javascript:alert(1)")]
        public void FiltersAdversarialSchemesWithWhitespaceBeforeEquals(string value)
        {
            HtmlTemplate template = HtmlTemplate.Parse("<a href = \"{{ .value }}\">ok</a>");
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String(value))]);

            string actual = template.Render(root);

            Assert.Contains("#ZgotmplZ", actual);
            Assert.DoesNotContain("javascript:", actual, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("<a onclick=\"{{ .value }}\">ok</a>")]
        [InlineData("<script>let value = '{{ .value }}';</script>")]
        [InlineData("<div style=\"color: {{ .value }}\">ok</div>")]
        [InlineData("<!-- {{ .value }} -->")]
        [InlineData("<iframe srcdoc=\"{{ .value }}\"></iframe>")]
        [InlineData("<img srcset=\"{{ .value }}\">")]
        [InlineData("<object data=\"{{ .value }}\"></object>")]
        [InlineData("<meta http-equiv=\"refresh\" content=\"{{ .value }}\">")]
        [InlineData("<meta http-equiv=\"{{ .value }}\" content=\"0;url=/safe\">")]
        [InlineData("<svg xmlns=\"{{ .value }}\"></svg>")]
        [InlineData("<svg xmlns:xlink=\"{{ .value }}\"></svg>")]
        [InlineData("<div unknown-attribute=\"{{ .value }}\"></div>")]
        public void RejectsUnsupportedDynamicContexts(string source)
        {
            HtmlTemplateException error = Assert.Throws<HtmlTemplateException>(() => HtmlTemplate.Parse(source));

            Assert.Equal(HtmlTemplateDiagnosticCode.UnsupportedContext, error.Code);
        }

        [Theory]
        [InlineData("<img alt=\"{{ .value }}\">")]
        [InlineData("<input placeholder=\"{{ .value }}\">")]
        [InlineData("<div aria-label=\"{{ .value }}\"></div>")]
        [InlineData("<div data-id=\"{{ .value }}\"></div>")]
        public void SupportsApprovedOrdinaryAttributes(string source)
        {
            HtmlTemplate template = HtmlTemplate.Parse(source);
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("\" <bad>"))]);

            string actual = template.Render(root);

            Assert.Contains("&#34; &lt;bad&gt;", actual);
        }

        [Fact]
        public void PreservesTextContextThroughNamedTemplatesAndBranches()
        {
            HtmlTemplate template = HtmlTemplate.Parse("{{ define \"line\" }}{{ . }}{{ end }}<p>{{ if .enabled }}{{ template \"line\" .value }}{{ else }}none{{ end }}</p>");
            TemplateValue root = TemplateValue.Map([
                new("enabled", TemplateValue.Boolean(true)),
                new("value", TemplateValue.String("<b>untrusted</b>")),
            ]);

            Assert.Equal("<p>&lt;b&gt;untrusted&lt;/b&gt;</p>", template.Render(root));
        }

        [Fact]
        public void ComposesRegisteredFunctionsWithoutGivingThemRawOutput()
        {
            HtmlTemplate template = HtmlTemplate.Parse("<p>{{ .value | upper }}</p>");
            TemplateValue root = TemplateValue.Map([new("value", TemplateValue.String("<script>"))]);

            // The function is registered here rather than taken from the Sprig
            // package: what this test is about is that a registered function's
            // result is escaped like any other value, and that is true of any
            // function. Naming the helper here keeps the assertion about the
            // escaping rather than about which package supplied an upper case.
            TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty
                .With("upper", static invocation => TemplateValue.String(
                    invocation.Arguments[0].TryGetString(out string? text) ? text.ToUpperInvariant() : string.Empty));

            Assert.Equal(
                "<p>&lt;SCRIPT&gt;</p>",
                template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        Functions = functions,
                    }));
        }

        [Fact]
        public void PublicApiHasNoTrustedContentBypassTypes()
        {
            string[] typeNames = [.. typeof(HtmlTemplate).Assembly
                .GetExportedTypes()
                .Select(static type => type.Name)];

            Assert.DoesNotContain("HTML", typeNames);
            Assert.DoesNotContain("HTMLAttr", typeNames);
            Assert.DoesNotContain("JS", typeNames);
            Assert.DoesNotContain("JSStr", typeNames);
            Assert.DoesNotContain("URL", typeNames);
            Assert.DoesNotContain("Srcset", typeNames);
        }

        [Fact]
        public void PublicApiDoesNotExposeTheTransformedTextTemplate()
        {
            Assert.Null(typeof(HtmlTemplate).GetProperty("Template"));
        }

        [Fact]
        public void AnalysisFailuresUseSharedSourceAwareDiagnostics()
        {
            const string source = "<script>{{ .value }}</script>";
            HtmlTemplateException error = Assert.Throws<HtmlTemplateException>(
                () => HtmlTemplate.Parse(source, new TemplateParseOptions { Name = "page.html" }));

            Assert.IsAssignableFrom<TemplateException>(error);
            Assert.Equal(TemplateDiagnosticCode.HtmlUnsupportedContext, error.Diagnostic.Code);
            Assert.Equal("page.html", error.Diagnostic.SourceName);
            Assert.Equal(
                new TemplateSourceSpan(source.IndexOf("{{", StringComparison.Ordinal), "{{ .value }}".Length),
                error.Diagnostic.Span);
            Assert.Contains("<script>", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void AnalysisFailuresNameTheElementAndAttribute()
        {
            const string source = "<iframe srcdoc=\"{{ .value }}\"></iframe>";

            HtmlTemplateException error = Assert.Throws<HtmlTemplateException>(() => HtmlTemplate.Parse(source));

            Assert.Contains("'srcdoc'", error.Message, StringComparison.Ordinal);
            Assert.Contains("<iframe>", error.Message, StringComparison.Ordinal);
            Assert.Equal(
                new TemplateSourceSpan(source.IndexOf("{{", StringComparison.Ordinal), "{{ .value }}".Length),
                error.Diagnostic.Span);
        }

        [Theory]
        [InlineData("script", "x")]
        [InlineData("script", "=")]
        [InlineData("script", "\u00a0")]
        [InlineData("script", "\v")]
        [InlineData("script", "\0")]
        [InlineData("style", "x")]
        [InlineData("style", "=")]
        [InlineData("style", "\u00a0")]
        [InlineData("style", "\v")]
        [InlineData("style", "\0")]
        public void RawTextOnlyClosesAtHtmlTokenizationBoundaries(string element, string suffix)
        {
            string source = $"<{element}>// </{element}{suffix}>\n{{{{ .payload }}}}";

            HtmlTemplateException error = Assert.Throws<HtmlTemplateException>(() => HtmlTemplate.Parse(source));

            Assert.Equal(HtmlTemplateDiagnosticCode.UnsupportedContext, error.Code);
            Assert.Equal(new TemplateSourceSpan(source.IndexOf("{{", StringComparison.Ordinal), 14), error.Diagnostic.Span);
        }

        [Theory]
        [InlineData("script", ">")]
        [InlineData("script", " >")]
        [InlineData("script", "/>")]
        [InlineData("style", ">")]
        [InlineData("style", " >")]
        [InlineData("style", "/>")]
        public void RawTextRecognizesOnlyApprovedClosingBoundaries(string element, string suffix)
        {
            string source = $"<{element}>// </{element}{suffix}{{{{ .payload }}}}";
            HtmlTemplate template = HtmlTemplate.Parse(source);

            Assert.Contains(
                "&lt;unsafe&gt;",
                template.Render(TemplateValue.Map([
                new("payload", TemplateValue.String("<unsafe>")),
            ])));
        }

        [Fact]
        public void AppliesTheSourceLimitBeforeInternalHandlerInjection()
        {
            const string source = "<p>{{ .value }}</p>";
            HtmlTemplate template = HtmlTemplate.Parse(
                source,
                new TemplateParseOptions
                {
                    MaximumSourceLength = source.Length,
                });

            Assert.Equal(
                "<p>ok</p>",
                template.Render(TemplateValue.Map([
                new("value", TemplateValue.String("ok")),
            ])));

            TemplateParseException error = Assert.Throws<TemplateParseException>(() => HtmlTemplate.Parse(
                source,
                new TemplateParseOptions { MaximumSourceLength = source.Length - 1, Name = "page.html" }));
            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
            Assert.Equal("page.html", error.Diagnostic.SourceName);
        }

        [Fact]
        public void CoreParseErrorsMapBackToTheOriginalSourceAfterEarlierActions()
        {
            const string source = "<p>{{ .value }}{{ if }}</p>";
            TemplateParseException error = Assert.Throws<TemplateParseException>(() => HtmlTemplate.Parse(source, new TemplateParseOptions { Name = "page.html" }));

            Assert.Equal("page.html", error.Diagnostic.SourceName);
            Assert.Equal(source.IndexOf("{{ if }}", StringComparison.Ordinal), error.Diagnostic.Span?.Start);
            Assert.Equal("{{ if }}".Length, error.Diagnostic.Span?.Length);
        }

        [Fact]
        public void RenderErrorsMapBackToTheOriginalSourceAfterEarlierActions()
        {
            const string source = "<p>{{ .first }}{{ .missing }}</p>";
            HtmlTemplate template = HtmlTemplate.Parse(source, new TemplateParseOptions { Name = "page.html" });

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(() => template.Render(
                TemplateValue.Map([new("first", TemplateValue.String("present"))])));

            Assert.Equal("page.html", error.Diagnostic.SourceName);
            Assert.Equal(source.IndexOf("{{ .missing }}", StringComparison.Ordinal), error.Diagnostic.Span?.Start);
            Assert.Equal("{{ .missing }}".Length, error.Diagnostic.Span?.Length);
        }

        [Fact]
        public void PreservesRenderLimitsWhenComposingHtmlFunctions()
        {
            HtmlTemplate template = HtmlTemplate.Parse("<p>{{ .value }}</p>");
            TemplateValue root = TemplateValue.Map([
                new("value", TemplateValue.String("long value")),
            ]);

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(root, new TemplateRenderOptions { MaximumOutputLength = 8 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void PreservesTheTotalWorkLimitWhenComposingHtmlFunctions()
        {
            HtmlTemplate template = HtmlTemplate.Parse("<p>{{ .value }}</p>");

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(() => template.Render(
                TemplateValue.Map([new("value", TemplateValue.String("ok"))]),
                new TemplateRenderOptions { MaximumNodeEvaluations = 1 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void RejectsEscapedExpansionThatExceedsOutputLimit()
        {
            HtmlTemplate template = HtmlTemplate.Parse("<p>{{ .value }}</p>");
            TemplateValue root = TemplateValue.Map([
                new("value", TemplateValue.String("&&&")),
            ]);

            TemplateRenderException error = Assert.Throws<TemplateRenderException>(
                () => template.Render(root, new TemplateRenderOptions { MaximumOutputLength = 10 }));

            Assert.Equal(TemplateDiagnosticCode.ResourceLimitExceeded, error.Diagnostic.Code);
        }

        [Fact]
        public void ObservesCancellationWhileRenderingHtmlEscapeArguments()
        {
            using var cancellation = new CancellationTokenSource();
            HtmlTemplate template = HtmlTemplate.Parse("<p>{{ .value | cancel }}</p>");
            TemplateValue root = TemplateValue.Map([
                new("value", TemplateValue.String(new string('&', 4_096))),
            ]);
            TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty.With(
                "cancel",
                invocation =>
                {
                    cancellation.Cancel();
                    return invocation.Arguments[0];
                });

            Assert.Throws<OperationCanceledException>(
                () => template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        CancellationToken = cancellation.Token,
                        Functions = functions,
                    }));
        }
    }
}
