namespace Neotales.GoTemplate.Html
{

    /// <summary>
    /// Represents an immutable template that will be rendered with HTML context analysis.
    /// </summary>
    public sealed class HtmlTemplate
    {
        private readonly Template template;
        private readonly HtmlTemplateSourceMap sourceMap;

        private HtmlTemplate(string source, Template template, HtmlTemplateSourceMap sourceMap)
        {
            this.Source = source;
            this.template = template;
            this.sourceMap = sourceMap;
        }

        /// <summary>
        /// Gets the original HTML template source.
        /// </summary>
        public string Source
        {
            get;
        }

        /// <summary>
        /// Parses HTML source and binds each dynamic action to its inferred context.
        /// </summary>
        /// <param name="source">The application-controlled HTML template source.</param>
        /// <param name="options">The shared text-template parse options.</param>
        /// <returns>An immutable HTML template with context analysis bound to it.</returns>
        /// <exception cref="HtmlTemplateException">
        /// Thrown when a dynamic action occurs in an unsupported V1 context.
        /// </exception>
        public static HtmlTemplate Parse(string source, TemplateParseOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(source);
            TemplateParseOptions effectiveOptions = options ?? new TemplateParseOptions();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(effectiveOptions.MaximumSourceLength);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(effectiveOptions.MaximumNestingDepth);
            if (source.Length > effectiveOptions.MaximumSourceLength)
            {
                throw new TemplateParseException(new TemplateDiagnostic(
                    TemplateDiagnosticCode.ResourceLimitExceeded,
                    $"template source exceeds the {effectiveOptions.MaximumSourceLength} character limit",
                    null)
                {
                    SourceName = effectiveOptions.Name,
                });
            }

            HtmlTemplateTransform transformed;
            try
            {
                transformed = HtmlTemplateAnalyzer.Transform(source);
            }
            catch (HtmlTemplateException error)
            {
                throw new HtmlTemplateException(error.Code, error.Message, error.Diagnostic.Span, effectiveOptions.Name);
            }

            try
            {
                return new HtmlTemplate(
                    source,
                    Template.Parse(
                        transformed.Source,
                        new TemplateParseOptions
                        {
                            Name = effectiveOptions.Name,
                            MaximumNestingDepth = effectiveOptions.MaximumNestingDepth,

                            // The public source was checked above. Handler injection is internal.
                            MaximumSourceLength = int.MaxValue,
                        }),
                    transformed.SourceMap);
            }
            catch (TemplateParseException error)
            {
                throw new TemplateParseException(new TemplateDiagnostic(
                    error.Diagnostic.Code,
                    error.Diagnostic.Message,
                    transformed.Map(error.Diagnostic.Span))
                {
                    SourceName = error.Diagnostic.SourceName,
                });
            }
        }

        /// <summary>
        /// Renders the template with context-specific escaping for untrusted values.
        /// </summary>
        /// <param name="root">The typed root value.</param>
        /// <param name="options">The shared rendering options.</param>
        /// <returns>Contextually escaped HTML output.</returns>
        public string Render(TemplateValue root, TemplateRenderOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(root);
            TemplateRenderOptions effectiveOptions = options ?? new TemplateRenderOptions();
            try
            {
                return this.template.Render(
                    root,
                    new TemplateRenderOptions
                    {
                        Functions = HtmlTemplateFunctions.Compose(effectiveOptions.Functions),
                        CancellationToken = effectiveOptions.CancellationToken,
                        MaximumFunctionCalls = effectiveOptions.MaximumFunctionCalls,
                        MaximumIterations = effectiveOptions.MaximumIterations,
                        MaximumNestingDepth = effectiveOptions.MaximumNestingDepth,
                        MaximumNodeEvaluations = effectiveOptions.MaximumNodeEvaluations,
                        MaximumOutputLength = effectiveOptions.MaximumOutputLength,
                    });
            }
            catch (TemplateRenderException error)
            {
                throw new TemplateRenderException(new TemplateDiagnostic(
                    error.Diagnostic.Code,
                    error.Diagnostic.Message,
                    this.sourceMap.Map(error.Diagnostic.Span))
                {
                    SourceName = error.Diagnostic.SourceName,
                });
            }
        }
    }

    /// <summary>
    /// Identifies an HTML-template analysis failure.
    /// </summary>
    public enum HtmlTemplateDiagnosticCode
    {
        /// <summary>
        /// A dynamic action occurs in a context outside the V1 matrix.
        /// </summary>
        UnsupportedContext,

        /// <summary>
        /// Source does not provide one unambiguous V1 context for a dynamic action.
        /// </summary>
        AmbiguousContext,
    }

    /// <summary>
    /// Represents a stable HTML template analysis failure.
    /// </summary>
    public sealed class HtmlTemplateException : TemplateException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HtmlTemplateException"/> class.
        /// </summary>
        /// <param name="code">The analysis failure, which is the part of the exception a caller can branch on.</param>
        /// <param name="message">What was rejected and where.</param>
        /// <param name="span">The source range the rejection is about, when the analysis knows one.</param>
        /// <param name="sourceName">The name the caller gave the template, when they gave one.</param>
        internal HtmlTemplateException(
            HtmlTemplateDiagnosticCode code,
            string message,
            TemplateSourceSpan? span = null,
            string? sourceName = null)
            : base(new TemplateDiagnostic(ToTemplateCode(code), message, span)
            {
                SourceName = sourceName,
            })
        {
            this.Code = code;
        }

        /// <summary>
        /// Gets the stable category of this analysis failure.
        /// </summary>
        public HtmlTemplateDiagnosticCode Code
        {
            get;
        }

        private static TemplateDiagnosticCode ToTemplateCode(HtmlTemplateDiagnosticCode code)
        {
            return code switch
            {
                HtmlTemplateDiagnosticCode.UnsupportedContext =>
                    TemplateDiagnosticCode.HtmlUnsupportedContext,
                HtmlTemplateDiagnosticCode.AmbiguousContext =>
                    TemplateDiagnosticCode.HtmlAmbiguousContext,
                _ => TemplateDiagnosticCode.Unknown,
            };
        }
    }
}
