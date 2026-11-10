using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Neotales.GoTemplate.Html
{

    /// <summary>
    /// The escaping handlers. Each one takes a value and produces the text for one output context, and the analyzer rewrites an action into a call to the handler for the context that action landed in.
    /// </summary>
    internal static partial class HtmlTemplateFunctions
    {
        private const string TextHandler = "__neotales_html_text";
        private const string AttributeHandler = "__neotales_html_attribute";
        private const string UnquotedAttributeHandler = "__neotales_html_unquoted_attribute";
        private const string QuotedUrlHandler = "__neotales_html_quoted_url";
        private const string UnquotedUrlHandler = "__neotales_html_unquoted_url";

        /// <summary>
        /// The composed registry per caller's registry, so the handlers are added once per registry rather than once per render.
        /// </summary>
        private static readonly ConditionalWeakTable<TemplateFunctionRegistry, TemplateFunctionRegistry>
            composedRegistries = [];

        /// <summary>
        /// Returns a registry that is the caller's functions plus the escaping handlers.
        /// </summary>
        /// <param name="functions">The registry the caller supplied.</param>
        /// <returns>A registry holding the caller's functions and the five internal handlers. It is cached per input registry, because a render composes it every time and building it is not free.</returns>
        internal static TemplateFunctionRegistry Compose(TemplateFunctionRegistry functions)
        {
            return composedRegistries.GetValue(functions, static registry => ComposeRegistry(registry));
        }

        private static TemplateFunctionRegistry ComposeRegistry(TemplateFunctionRegistry functions)
        {
            return TemplateFunctionRegistry.Empty.WithInternalRange(functions.Entries.Concat([
                new KeyValuePair<string, TemplateFunction>(TextHandler, EncodeText),
                new KeyValuePair<string, TemplateFunction>(AttributeHandler, EncodeAttribute),
                new KeyValuePair<string, TemplateFunction>(UnquotedAttributeHandler, EncodeUnquotedAttribute),
                new KeyValuePair<string, TemplateFunction>(QuotedUrlHandler, EncodeQuotedUrl),
                new KeyValuePair<string, TemplateFunction>(UnquotedUrlHandler, EncodeUnquotedUrl),
            ]));
        }

        private static TemplateValue EncodeText(TemplateFunctionInvocation invocation)
        {
            return Escape(invocation, invocation.RenderArgument(0), false);
        }

        private static TemplateValue EncodeAttribute(TemplateFunctionInvocation invocation)
        {
            return Escape(invocation, invocation.RenderArgument(0), false);
        }

        private static TemplateValue EncodeUnquotedAttribute(TemplateFunctionInvocation invocation)
        {
            return Escape(invocation, invocation.RenderArgument(0), true);
        }

        private static TemplateValue EncodeQuotedUrl(TemplateFunctionInvocation invocation)
        {
            return Escape(invocation, FilterUrl(invocation.RenderArgument(0)), false);
        }

        private static TemplateValue EncodeUnquotedUrl(TemplateFunctionInvocation invocation)
        {
            return Escape(invocation, FilterUrl(invocation.RenderArgument(0)), true);
        }

        private static string FilterUrl(string value)
        {
            return IsSafeUrl(value) ? value : "#ZgotmplZ";
        }

        private static TemplateValue Escape(TemplateFunctionInvocation invocation, string value, bool unquoted)
        {
            var output = new StringBuilder(Math.Min(value.Length, 4_096));
            foreach (char character in value)
            {
                switch (character)
                {
                    case '&':
                        invocation.RenderContext.Append(output, "&amp;");
                        break;
                    case '<':
                        invocation.RenderContext.Append(output, "&lt;");
                        break;
                    case '>':
                        invocation.RenderContext.Append(output, "&gt;");
                        break;
                    case '"':
                        invocation.RenderContext.Append(output, "&#34;");
                        break;
                    case '\'':
                        invocation.RenderContext.Append(output, "&#39;");
                        break;
                    case '\0':
                        invocation.RenderContext.Append(output, '�');
                        break;
                    case ' ' when unquoted:
                        invocation.RenderContext.Append(output, "&#32;");
                        break;
                    case '=' when unquoted:
                        invocation.RenderContext.Append(output, "&#61;");
                        break;
                    case '`' when unquoted:
                        invocation.RenderContext.Append(output, "&#96;");
                        break;
                    default:
                        if (unquoted && char.IsWhiteSpace(character))
                        {
                            AppendCharacterReference(invocation, output, character);
                        }
                        else
                        {
                            invocation.RenderContext.Append(output, character);
                        }

                        break;
                }
            }

            return TemplateValue.String(output.ToString());
        }

        private static void AppendCharacterReference(TemplateFunctionInvocation invocation, StringBuilder output, char character)
        {
            invocation.RenderContext.Append(output, "&#");

            Span<char> digits = stackalloc char[5];
            var value = (int)character;
            var index = digits.Length;
            do
            {
                digits[--index] = (char)('0' + (value % 10));
                value /= 10;
            }
            while (value > 0);

            foreach (char digit in digits[index..])
            {
                invocation.RenderContext.Append(output, digit);
            }

            invocation.RenderContext.Append(output, ';');
        }

        private static bool IsSafeUrl(string value)
        {
            if (value.Any(char.IsControl))
            {
                return false;
            }

            Match scheme = UrlSchemePattern().Match(value.TrimStart());
            return !scheme.Success || scheme.Groups["scheme"].Value.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                scheme.Groups["scheme"].Value.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                scheme.Groups["scheme"].Value.Equals("mailto", StringComparison.OrdinalIgnoreCase);
        }

        [GeneratedRegex("^(?<scheme>[A-Za-z][A-Za-z0-9+.-]*):")]
        private static partial Regex UrlSchemePattern();
    }
}
