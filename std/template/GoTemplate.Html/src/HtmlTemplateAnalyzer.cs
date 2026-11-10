using System.Text;

namespace Neotales.GoTemplate.Html
{

    /// <summary>
    /// Where in an HTML document an action's value lands, which decides how it has to be escaped. The five cases are the five the V1 context model accepts; anything else is refused rather than guessed at.
    /// </summary>
    internal enum HtmlOutputContext
    {
        /// <summary>
        /// The action is in HTML text, between tags.
        /// </summary>
        HtmlText,

        /// <summary>
        /// The action is inside a quoted attribute value.
        /// </summary>
        QuotedAttribute,

        /// <summary>
        /// The action is inside an unquoted attribute value.
        /// </summary>
        UnquotedAttribute,

        /// <summary>
        /// The action is inside a quoted attribute that the analyzer has decided is a URL.
        /// </summary>
        QuotedUrl,

        /// <summary>
        /// The action is inside an unquoted attribute that the analyzer has decided is a URL.
        /// </summary>
        UnquotedUrl,
    }

    /// <summary>
    /// The analyzer. It reads the template's markup once, decides the context of every action, refuses the contexts the V1 model does not accept, and rewrites the accepted actions to call an escaping handler instead of rendering themselves. The rewrite is what makes the escaping impossible to forget: there is no action left in the transformed source that renders unescaped.
    /// </summary>
    internal static class HtmlTemplateAnalyzer
    {
        private const string TextHandler = "__neotales_html_text";
        private const string AttributeHandler = "__neotales_html_attribute";
        private const string UnquotedAttributeHandler = "__neotales_html_unquoted_attribute";
        private const string QuotedUrlHandler = "__neotales_html_quoted_url";
        private const string UnquotedUrlHandler = "__neotales_html_unquoted_url";

        /// <summary>
        /// Analyses template source and rewrites it so that every action renders through an escaping handler.
        /// </summary>
        /// <param name="source">The template source, as the caller wrote it.</param>
        /// <returns>The transformed source and the map that takes a span in it back to the source the caller wrote.</returns>
        /// <exception cref="HtmlTemplateException">Thrown when an action lands in a context this package refuses.</exception>
        internal static HtmlTemplateTransform Transform(string source)
        {
            var output = new StringBuilder(source.Length);
            var map = new HtmlTemplateSourceMap();
            var context = new HtmlLexicalContext();
            var position = 0;

            while (position < source.Length)
            {
                var start = source.IndexOf("{{", position, StringComparison.Ordinal);
                if (start < 0)
                {
                    context.Consume(source.AsSpan(position));
                    output.Append(source[position..]);
                    map.AppendIdentity(output.Length - (source.Length - position), source.Length - position, position);
                    break;
                }

                context.Consume(source.AsSpan(position, start - position));
                var actionStart = start + (source.AsSpan(start).StartsWith("{{-") ? 3 : 2);
                var end = FindActionEnd(source, actionStart);
                if (end < 0)
                {
                    output.Append(source[position..]);
                    map.AppendIdentity(output.Length - (source.Length - position), source.Length - position, position);
                    break;
                }

                output.Append(source[position..actionStart]);
                map.AppendIdentity(output.Length - (actionStart - position), actionStart - position, position);
                string replacement = TransformAction(context, source[actionStart..end], start, end + 2 - start);
                int replacementStart = output.Length;
                output.Append(replacement);
                map.AppendReplacement(replacementStart, replacement.Length, actionStart, end - actionStart);
                output.Append("}}");
                map.AppendIdentity(output.Length - 2, 2, end);
                position = end + 2;
            }

            return new HtmlTemplateTransform(output.ToString(), map);
        }

        private static string TransformAction(HtmlLexicalContext context, string rawAction, int actionStart, int actionLength)
        {
            string action = GetAction(rawAction, out bool trimRight);
            if (IsNonOutputAction(action))
            {
                EnsureControlActionIsSafe(context, action, actionStart, actionLength);
                return rawAction;
            }

            return trimRight
                ? $" {action} | {HandlerFor(context.GetOutputContext(actionStart, actionLength))} -"
                : $" {action} | {HandlerFor(context.GetOutputContext(actionStart, actionLength))} ";
        }

        private static string GetAction(string rawAction, out bool trimRight)
        {
            string trimmed = rawAction.TrimEnd();
            trimRight = trimmed.EndsWith('-', StringComparison.Ordinal);
            if (trimRight)
            {
                trimmed = trimmed[..^1];
            }

            return trimmed.Trim();
        }

        private static void EnsureControlActionIsSafe(HtmlLexicalContext context, string action, int actionStart, int actionLength)
        {
            if (action.StartsWith("if ", StringComparison.Ordinal) ||
                action.StartsWith("with ", StringComparison.Ordinal) ||
                action.StartsWith("range ", StringComparison.Ordinal) ||
                action.StartsWith("define ", StringComparison.Ordinal) ||
                action.StartsWith("template ", StringComparison.Ordinal) ||
                action is "else" or "end")
            {
                if (context.GetOutputContext(actionStart, actionLength) != HtmlOutputContext.HtmlText)
                {
                    throw Unsupported(
                        "template control actions outside HTML text are not supported in V1",
                        actionStart,
                        actionLength);
                }
            }
        }

        private static bool IsNonOutputAction(string action)
        {
            return action.Length == 0 ||
                action.StartsWith("/*", StringComparison.Ordinal) ||
                action.StartsWith("if ", StringComparison.Ordinal) ||
                action.StartsWith("with ", StringComparison.Ordinal) ||
                action.StartsWith("range ", StringComparison.Ordinal) ||
                action.StartsWith("define ", StringComparison.Ordinal) ||
                action.StartsWith("template ", StringComparison.Ordinal) ||
                (action.StartsWith('$') && action.Contains(":=", StringComparison.Ordinal)) ||
                action is "else" or "end";
        }

        private static string HandlerFor(HtmlOutputContext context)
        {
            return context switch
            {
                HtmlOutputContext.HtmlText => TextHandler,
                HtmlOutputContext.QuotedAttribute => AttributeHandler,
                HtmlOutputContext.UnquotedAttribute => UnquotedAttributeHandler,
                HtmlOutputContext.QuotedUrl => QuotedUrlHandler,
                HtmlOutputContext.UnquotedUrl => UnquotedUrlHandler,
                _ => throw new InvalidOperationException($"unsupported context: {context}"),
            };
        }

        private static int FindActionEnd(string source, int position)
        {
            char quote = '\0';
            var escaped = false;
            for (var index = position; index < source.Length - 1; index++)
            {
                char character = source[index];
                if (quote == '\0' && character == '}' && source[index + 1] == '}')
                {
                    return index;
                }

                if (character is '"' or '`' && !escaped)
                {
                    quote = quote == character ? '\0' : quote == '\0' ? character : quote;
                }

                escaped = character == '\\' && quote == '"' && !escaped;
                if (character != '\\')
                {
                    escaped = false;
                }
            }

            return -1;
        }

        private static HtmlTemplateException Unsupported(string message, int start, int length)
        {
            return new HtmlTemplateException(
                HtmlTemplateDiagnosticCode.UnsupportedContext,
                message,
                new TemplateSourceSpan(start, length));
        }

        private static bool IsUrlAttribute(string name)
        {
            return name.Equals("href", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("src", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("action", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("formaction", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("poster", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("cite", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("xlink:href", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSupportedOrdinaryAttribute(string name)
        {
            return name.StartsWith("aria-", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("data-", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("accesskey", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("alt", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("autocomplete", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("autocapitalize", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("autofocus", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("checked", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("class", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("cols", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("colspan", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("contenteditable", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("controls", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("crossorigin", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("charset", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("disabled", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("download", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("draggable", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("dir", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("enctype", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("enterkeyhint", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("for", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("form", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("formenctype", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("formmethod", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("formnovalidate", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("formtarget", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("headers", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("height", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("hidden", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("high", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("id", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("inert", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("inputmode", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("integrity", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("ismap", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("kind", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("label", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("lang", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("list", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("loading", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("loop", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("low", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("max", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("maxlength", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("media", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("method", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("min", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("minlength", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("multiple", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("muted", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("name", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("novalidate", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("open", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("optimum", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("pattern", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("placeholder", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("playsinline", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("popover", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("popovertarget", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("popovertargetaction", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("preload", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("readonly", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("referrerpolicy", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("rel", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("required", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("reversed", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("role", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("rows", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("rowspan", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("sandbox", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("scope", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("selected", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("shape", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("size", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("sizes", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("slot", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("span", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("spellcheck", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("start", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("step", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("tabindex", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("target", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("title", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("translate", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("type", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("usemap", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("value", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("width", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("wrap", StringComparison.OrdinalIgnoreCase);
        }

        private sealed class HtmlLexicalContext
        {
            private readonly StringBuilder attributeName = new();
            private readonly StringBuilder tagName = new();
            private HtmlLexerState state = HtmlLexerState.HtmlText;
            private bool isClosingTag;
            private char quote;

            internal void Consume(ReadOnlySpan<char> source)
            {
                for (var index = 0; index < source.Length; index++)
                {
                    char character = source[index];
                    switch (this.state)
                    {
                        case HtmlLexerState.HtmlText:
                            if (StartsWith(source, index, "<!--"))
                            {
                                this.state = HtmlLexerState.Comment;
                                index += 3;
                            }
                            else if (character == '<')
                            {
                                this.BeginTag(source, ref index);
                            }

                            break;
                        case HtmlLexerState.Comment:
                            if (StartsWith(source, index, "-->"))
                            {
                                this.state = HtmlLexerState.HtmlText;
                                index += 2;
                            }

                            break;
                        case HtmlLexerState.Script:
                            if (StartsWithTagClose(source, index, "script"))
                            {
                                this.BeginClosingTag("script");
                                index += "</script".Length - 1;
                            }

                            break;
                        case HtmlLexerState.Style:
                            if (StartsWithTagClose(source, index, "style"))
                            {
                                this.BeginClosingTag("style");
                                index += "</style".Length - 1;
                            }

                            break;
                        case HtmlLexerState.TagName:
                            this.ConsumeTagName(character);
                            break;
                        case HtmlLexerState.Tag:
                            this.ConsumeTag(source, ref index);
                            break;
                        case HtmlLexerState.AttributeName:
                            this.ConsumeAttributeName(character);
                            break;
                        case HtmlLexerState.AfterAttributeName:
                            this.ConsumeAfterAttributeName(source, ref index);
                            break;
                        case HtmlLexerState.BeforeAttributeValue:
                            this.ConsumeBeforeAttributeValue(source, ref index);
                            break;
                        case HtmlLexerState.QuotedAttribute:
                            if (character == this.quote)
                            {
                                this.state = HtmlLexerState.Tag;
                            }

                            break;
                        case HtmlLexerState.UnquotedAttribute:
                            if (character == '>')
                            {
                                this.EndTag();
                            }
                            else if (IsHtmlWhitespace(character))
                            {
                                this.state = HtmlLexerState.Tag;
                            }

                            break;
                    }
                }
            }

            internal HtmlOutputContext GetOutputContext(int actionStart, int actionLength)
            {
                return this.state switch
                {
                    HtmlLexerState.HtmlText => HtmlOutputContext.HtmlText,
                    HtmlLexerState.QuotedAttribute => this.ContextForAttribute(false, actionStart, actionLength),
                    HtmlLexerState.UnquotedAttribute or HtmlLexerState.BeforeAttributeValue =>
                        this.ContextForAttribute(true, actionStart, actionLength),
                    HtmlLexerState.Comment => throw Unsupported(
                        "dynamic HTML comments are not supported in V1",
                        actionStart,
                        actionLength),
                    HtmlLexerState.Script => throw Unsupported(
                        "dynamic JavaScript in <script> is not supported in V1",
                        actionStart,
                        actionLength),
                    HtmlLexerState.Style => throw Unsupported(
                        "dynamic CSS in <style> is not supported in V1",
                        actionStart,
                        actionLength),
                    _ => throw new HtmlTemplateException(
                        HtmlTemplateDiagnosticCode.AmbiguousContext,
                        $"dynamic action has an ambiguous HTML context in <{this.tagName}>",
                        new TemplateSourceSpan(actionStart, actionLength)),
                };
            }

            private static bool IsUnsupportedDynamicAttribute(string tag, string name)
            {
                return name.Equals("style", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("srcdoc", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("srcset", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("data", StringComparison.OrdinalIgnoreCase) ||
                    (tag.Equals("meta", StringComparison.Ordinal) &&
                        (name.Equals("content", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("http-equiv", StringComparison.OrdinalIgnoreCase))) ||
                    name.Equals("xmlns", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("xmlns:", StringComparison.OrdinalIgnoreCase);
            }

            private static bool IsNameCharacter(char character)
            {
                return char.IsLetterOrDigit(character) || character is ':' or '_' or '-' or '.';
            }

            private static bool StartsWith(ReadOnlySpan<char> value, int position, string expected)
            {
                return position + expected.Length <= value.Length &&
                    value[position..(position + expected.Length)].SequenceEqual(expected);
            }

            private static bool StartsWithTagClose(ReadOnlySpan<char> value, int position, string name)
            {
                string opening = $"</{name}";
                int end = position + opening.Length;
                return end < value.Length &&
                    value[position..end].Equals(opening, StringComparison.OrdinalIgnoreCase) &&
                    (IsHtmlWhitespace(value[end]) || value[end] is '/' or '>');
            }

            private static bool IsHtmlWhitespace(char character)
            {
                return character is '\t' or '\n' or '\f' or '\r' or ' ';
            }

            private void BeginTag(ReadOnlySpan<char> source, ref int index)
            {
                this.tagName.Clear();
                this.attributeName.Clear();
                this.isClosingTag = index + 1 < source.Length && source[index + 1] == '/';
                if (this.isClosingTag)
                {
                    index++;
                }

                this.state = HtmlLexerState.TagName;
            }

            private void BeginClosingTag(string name)
            {
                this.tagName.Clear();
                this.tagName.Append(name);
                this.isClosingTag = true;
                this.state = HtmlLexerState.TagName;
            }

            private void ConsumeTagName(char character)
            {
                if (IsNameCharacter(character))
                {
                    this.tagName.Append(char.ToLowerInvariant(character));
                    return;
                }

                if (character == '>')
                {
                    this.EndTag();
                    return;
                }

                if (IsHtmlWhitespace(character) || character == '/')
                {
                    this.state = HtmlLexerState.Tag;
                    return;
                }

                this.state = HtmlLexerState.Tag;
            }

            private void ConsumeTag(ReadOnlySpan<char> source, ref int index)
            {
                char character = source[index];
                if (character == '>')
                {
                    this.EndTag();
                    return;
                }

                if (character == '/' && index + 1 < source.Length && source[index + 1] == '>')
                {
                    this.EndTag();
                    index++;
                    return;
                }

                if (!IsHtmlWhitespace(character))
                {
                    this.attributeName.Clear();
                    this.state = HtmlLexerState.AttributeName;
                    index--;
                }
            }

            private void ConsumeAttributeName(char character)
            {
                if (IsNameCharacter(character))
                {
                    this.attributeName.Append(char.ToLowerInvariant(character));
                    return;
                }

                if (character == '=')
                {
                    this.state = HtmlLexerState.BeforeAttributeValue;
                    return;
                }

                if (character == '>')
                {
                    this.EndTag();
                    return;
                }

                if (IsHtmlWhitespace(character))
                {
                    this.state = HtmlLexerState.AfterAttributeName;
                }
            }

            private void ConsumeAfterAttributeName(ReadOnlySpan<char> source, ref int index)
            {
                char character = source[index];
                if (IsHtmlWhitespace(character))
                {
                    return;
                }

                if (character == '=')
                {
                    this.state = HtmlLexerState.BeforeAttributeValue;
                    return;
                }

                if (character == '>')
                {
                    this.EndTag();
                    return;
                }

                if (character == '/' && index + 1 < source.Length && source[index + 1] == '>')
                {
                    this.EndTag();
                    index++;
                    return;
                }

                this.attributeName.Clear();
                this.state = HtmlLexerState.AttributeName;
                index--;
            }

            private void ConsumeBeforeAttributeValue(ReadOnlySpan<char> source, ref int index)
            {
                char character = source[index];
                if (IsHtmlWhitespace(character))
                {
                    return;
                }

                if (character is '"' or '\'')
                {
                    this.quote = character;
                    this.state = HtmlLexerState.QuotedAttribute;
                    return;
                }

                if (character == '>')
                {
                    this.EndTag();
                    return;
                }

                this.state = HtmlLexerState.UnquotedAttribute;
            }

            private HtmlOutputContext ContextForAttribute(bool unquoted, int actionStart, int actionLength)
            {
                string name = this.attributeName.ToString();
                if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                {
                    throw Unsupported(
                        $"dynamic event-handler attribute '{name}' on <{this.tagName}> is not supported in V1",
                        actionStart,
                        actionLength);
                }

                if (IsUnsupportedDynamicAttribute(this.tagName.ToString(), name))
                {
                    throw Unsupported(
                        $"dynamic values for attribute '{name}' on <{this.tagName}> are not supported in V1",
                        actionStart,
                        actionLength);
                }

                if (IsUrlAttribute(name))
                {
                    return unquoted ? HtmlOutputContext.UnquotedUrl : HtmlOutputContext.QuotedUrl;
                }

                if (!IsSupportedOrdinaryAttribute(name))
                {
                    throw Unsupported(
                        $"dynamic values for attribute '{name}' on <{this.tagName}> are not supported in V1",
                        actionStart,
                        actionLength);
                }

                return unquoted ? HtmlOutputContext.UnquotedAttribute : HtmlOutputContext.QuotedAttribute;
            }

            private void EndTag()
            {
                this.state = this.tagName.ToString() switch
                {
                    "script" when !this.isClosingTag => HtmlLexerState.Script,
                    "style" when !this.isClosingTag => HtmlLexerState.Style,
                    _ => HtmlLexerState.HtmlText,
                };
                this.attributeName.Clear();
                this.tagName.Clear();
            }
        }

        private enum HtmlLexerState
        {
            HtmlText,
            Comment,
            Script,
            Style,
            TagName,
            Tag,
            AttributeName,
            AfterAttributeName,
            BeforeAttributeValue,
            QuotedAttribute,
            UnquotedAttribute,
        }
    }

    /// <summary>
    /// The rewritten template source together with the map back to what the caller wrote.
    /// </summary>
    internal sealed class HtmlTemplateTransform
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HtmlTemplateTransform"/> class.
        /// </summary>
        /// <param name="source">The rewritten source the engine parses.</param>
        /// <param name="sourceMap">The map from a span in the rewritten source back to the source the caller wrote.</param>
        internal HtmlTemplateTransform(string source, HtmlTemplateSourceMap sourceMap)
        {
            this.Source = source;
            this.sourceMap = sourceMap;
        }

        /// <summary>
        /// Gets the rewritten source. It is not what the caller wrote: every accepted action now calls an escaping handler, which is the whole point of the transform.
        /// </summary>
        internal string Source
        {
            get;
        }

        /// <summary>
        /// Gets the map from a span in the rewritten source to a span in the source the caller wrote, so a diagnostic names a line the caller recognises.
        /// </summary>
        internal HtmlTemplateSourceMap SourceMap => this.sourceMap;

        private readonly HtmlTemplateSourceMap sourceMap;

        /// <summary>
        /// Maps a span in the rewritten source back to the source the caller wrote.
        /// </summary>
        /// <param name="span">The span in the rewritten source, or null when the diagnostic has no position.</param>
        /// <returns>The span in the caller's source, or null when there was no span to map.</returns>
        internal TemplateSourceSpan? Map(TemplateSourceSpan? span)
        {
            return span is null ? null : this.sourceMap.Map(span.Value);
        }
    }

    /// <summary>
    /// The map from the rewritten source back to the source the caller wrote. It is a list of segments rather than an offset table because a rewrite replaces a run of characters with a longer one, so a single offset would be wrong and a single ratio would be wronger.
    /// </summary>
    internal sealed class HtmlTemplateSourceMap
    {
        private readonly List<HtmlTemplateSourceSegment> segments = [];

        /// <summary>
        /// Records a run of the rewritten source that was copied through unchanged.
        /// </summary>
        /// <param name="transformedStart">Where the run starts in the rewritten source.</param>
        /// <param name="length">How long the run is in both sources.</param>
        /// <param name="originalStart">Where the run starts in the caller's source.</param>
        internal void AppendIdentity(int transformedStart, int length, int originalStart)
        {
            this.Append(transformedStart, length, originalStart, length, false);
        }

        /// <summary>
        /// Records a run of the rewritten source that replaced a run of the caller's source.
        /// </summary>
        /// <param name="transformedStart">Where the replacement starts in the rewritten source.</param>
        /// <param name="transformedLength">How long the replacement is.</param>
        /// <param name="originalStart">Where the replaced run starts in the caller's source.</param>
        /// <param name="originalLength">How long the replaced run is.</param>
        internal void AppendReplacement(int transformedStart, int transformedLength, int originalStart, int originalLength)
        {
            this.Append(transformedStart, transformedLength, originalStart, originalLength, true);
        }

        /// <summary>
        /// Maps a span in the rewritten source to the span of the caller's source it came from.
        /// </summary>
        /// <param name="transformedSpan">The span in the rewritten source.</param>
        /// <returns>The span in the caller's source, or the span unchanged when no segment covers it.</returns>
        internal TemplateSourceSpan Map(TemplateSourceSpan transformedSpan)
        {
            int transformedEnd = transformedSpan.End;
            HtmlTemplateSourceSegment? first = this.Find(transformedSpan.Start);
            HtmlTemplateSourceSegment? last = this.FindEnd(transformedEnd);
            if (first is null || last is null)
            {
                return transformedSpan;
            }

            int start = first.Value.OriginalStartFor(transformedSpan.Start);
            int end = last.Value.OriginalEndFor(transformedEnd);
            return new TemplateSourceSpan(start, Math.Max(0, end - start));
        }

        /// <summary>
        /// Maps a span in the rewritten source, or passes null through.
        /// </summary>
        /// <param name="transformedSpan">The span in the rewritten source, or null.</param>
        /// <returns>The span in the caller's source, or null.</returns>
        internal TemplateSourceSpan? Map(TemplateSourceSpan? transformedSpan)
        {
            return transformedSpan is null ? null : this.Map(transformedSpan.Value);
        }

        private void Append(
            int transformedStart,
            int transformedLength,
            int originalStart,
            int originalLength,
            bool isReplacement)
        {
            if (transformedLength > 0)
            {
                this.segments.Add(new HtmlTemplateSourceSegment(transformedStart, transformedLength, originalStart, originalLength, isReplacement));
            }
        }

        private HtmlTemplateSourceSegment? Find(int position)
        {
            int low = 0;
            int high = this.segments.Count - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) / 2);
                HtmlTemplateSourceSegment segment = this.segments[middle];
                if (position >= segment.TransformedStart && position < segment.TransformedEnd)
                {
                    return segment;
                }

                if (position < segment.TransformedStart)
                {
                    high = middle - 1;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return null;
        }

        private HtmlTemplateSourceSegment? FindEnd(int position)
        {
            if (position == 0)
            {
                return this.segments.Count > 0 ? this.segments[0] : null;
            }

            return this.Find(position - 1);
        }

        private readonly record struct HtmlTemplateSourceSegment(
            int TransformedStart,
            int TransformedLength,
            int OriginalStart,
            int OriginalLength,
            bool IsReplacement)
        {
            internal int TransformedEnd => this.TransformedStart + this.TransformedLength;

            internal int OriginalStartFor(int transformedPosition)
            {
                return this.IsReplacement ? this.OriginalStart : this.OriginalStart + transformedPosition - this.TransformedStart;
            }

            internal int OriginalEndFor(int transformedEnd)
            {
                return this.IsReplacement
                    ? this.OriginalStart + this.OriginalLength
                    : this.OriginalStart + transformedEnd - this.TransformedStart;
            }
        }
    }
}
