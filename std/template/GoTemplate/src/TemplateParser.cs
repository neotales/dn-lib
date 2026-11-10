namespace Neotales.GoTemplate
{

    /// <summary>
    /// A node in the parse tree. The span is the source range the node came from, and every diagnostic about the template names one.
    /// </summary>
    internal abstract record TemplateNode(TemplateSourceSpan Span);

    /// <summary>
    /// A run of literal text between two actions. The value is the text as written, with no escape processing: an action decides what a delimiter means, and text does not.
    /// </summary>
    internal sealed record TextNode(string Value, TemplateSourceSpan Span) : TemplateNode(Span);

    /// <summary>
    /// An action, held as its source text. The action becomes a plan the first time it is needed rather than at parse time, so a template that is never rendered does not pay to plan it.
    /// </summary>
    internal sealed record ActionNode(string Value, TemplateSourceSpan Span) : TemplateNode(Span);

    /// <summary>
    /// The parser. It turns template source into the node tree, and it is the only place that knows the delimiters and the quoting rules.
    /// </summary>
    internal static class TemplateParser
    {
        /// <summary>
        /// Parses template source into a template.
        /// </summary>
        /// <param name="source">The template source.</param>
        /// <param name="options">The source length and nesting limits the parse is held to.</param>
        /// <returns>The parsed template.</returns>
        /// <exception cref="TemplateParseException">Thrown when the source cannot be parsed or a limit is reached.</exception>
        internal static Template Parse(string source, TemplateParseOptions options)
        {
            ValidateOptions(options);
            if (source.Length > options.MaximumSourceLength)
            {
                throw ParseError(
                    TemplateDiagnosticCode.ResourceLimitExceeded,
                    $"template source exceeds the {options.MaximumSourceLength} character limit",
                    null,
                    options.Name);
            }

            List<TemplateNode> nodes = Lex(source, options.Name);
            TemplateDocument document = BuildDocument(nodes, options);
            var template = new Template(source, nodes.AsReadOnly(), options.Name);
            TemplateStructureStore.Add(template, document);
            return template;
        }

        private static List<TemplateNode> Lex(string source, string? sourceName)
        {
            var nodes = new List<TemplateNode>();
            var position = 0;
            while (position < source.Length)
            {
                var start = source.IndexOf("{{", position, StringComparison.Ordinal);
                if (start < 0)
                {
                    AddText(nodes, source[position..], position);
                    break;
                }

                AddText(nodes, source[position..start], position);
                var actionStart = start + (source.AsSpan(start).StartsWith("{{-") ? 3 : 2);
                var end = FindActionEnd(source, actionStart);
                if (end < 0)
                {
                    throw ParseError("unterminated template action", start, source.Length - start, sourceName);
                }

                if (actionStart == start + 3 && nodes.LastOrDefault() is TextNode text)
                {
                    nodes[^1] = text with
                    {
                        Value = text.Value.TrimEnd(),
                    };
                }

                var raw = source[actionStart..end];
                var trimRight = raw.EndsWith('-', StringComparison.Ordinal);
                var action = raw.Trim().TrimEnd('-').Trim();
                if (!action.StartsWith("/*", StringComparison.Ordinal))
                {
                    ValidateAction(action, start, end + 2 - start, sourceName);
                    nodes.Add(new ActionNode(action, new TemplateSourceSpan(start, end + 2 - start)));
                }

                position = end + 2;
                if (trimRight)
                {
                    while (position < source.Length && char.IsWhiteSpace(source[position]))
                    {
                        position++;
                    }
                }
            }

            return nodes;
        }

        private static TemplateDocument BuildDocument(IReadOnlyList<TemplateNode> nodes, TemplateParseOptions options)
        {
            var root = new List<TemplateAstNode>();
            var definitions = new Dictionary<string, PendingDefinition>(StringComparer.Ordinal);
            var frames = new Stack<ParseFrame>();
            List<TemplateAstNode> current = root;

            foreach (TemplateNode node in nodes)
            {
                if (node is TextNode text)
                {
                    current.Add(new TemplateTextNode(text.Value, text.Span));
                    continue;
                }

                var action = (ActionNode)node;
                if (IsBlockAction(action.Value))
                {
                    EnsureNestingDepth(frames.Count + 1, action.Span, options);
                    var block = new PendingBlock(action.Value, [], action.Span);
                    current.Add(block);
                    frames.Push(new ParseFrame(block, current));
                    current = block.Body;
                    continue;
                }

                if (action.Value.StartsWith("define ", StringComparison.Ordinal))
                {
                    EnsureNestingDepth(frames.Count + 1, action.Span, options);
                    string name = ParseDefinitionName(action, options.Name);
                    var definition = new PendingDefinition(name, [], action.Span);
                    if (!definitions.TryAdd(name, definition))
                    {
                        throw ParseError(
                            $"duplicate template definition: {name}",
                            action.Span.Start,
                            action.Span.Length,
                            options.Name);
                    }

                    current.Add(definition);
                    frames.Push(new ParseFrame(definition, current));
                    current = definition.Body;
                    continue;
                }

                if (action.Value == "else")
                {
                    if (frames.Count == 0 || frames.Peek().Node is not PendingBlock block || block.Else is not null)
                    {
                        throw ParseError(
                            "unexpected template control action: else",
                            action.Span.Start,
                            action.Span.Length,
                            options.Name);
                    }

                    block.Else = [];
                    current = block.Else;
                    continue;
                }

                if (action.Value == "end")
                {
                    if (frames.Count == 0)
                    {
                        throw ParseError(
                            "unexpected template control action: end",
                            action.Span.Start,
                            action.Span.Length,
                            options.Name);
                    }

                    ParseFrame frame = frames.Pop();
                    current = frame.Parent;
                    continue;
                }

                current.Add(new TemplateActionNode(action.Value, action.Span));
            }

            if (frames.Count > 0)
            {
                PendingNode opening = frames.Peek().Node;
                throw ParseError(
                    "unexpected template control action: missing end",
                    opening.Span.Start,
                    opening.Span.Length,
                    options.Name);
            }

            var immutableDefinitions = definitions.ToDictionary(
                static entry => entry.Key,
                static entry => (TemplateDefinitionNode)entry.Value.ToImmutable(),
                StringComparer.Ordinal);
            ValidateNamedTemplateGraph(immutableDefinitions, options.Name);
            return new TemplateDocument([.. root.Select(Freeze)], immutableDefinitions);
        }

        private static string ParseDefinitionName(ActionNode action, string? sourceName)
        {
            List<string> tokens = TemplateSyntax.Tokenize(action.Value[7..]);
            if (tokens.Count != 1 || tokens[0].Length < 2 || tokens[0][0] is not '"' and not '`')
            {
                throw ParseError("invalid template definition", action.Span.Start, action.Span.Length, sourceName);
            }

            return TemplateSyntax.ParseLiteral(tokens[0]);
        }

        private static void ValidateNamedTemplateGraph(IReadOnlyDictionary<string, TemplateDefinitionNode> definitions, string? sourceName)
        {
            var graph = definitions.ToDictionary(
                static entry => entry.Key,
                entry => FindNamedTemplateCalls(entry.Value.Body)
                    .Where(definitions.ContainsKey)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);
            var states = new Dictionary<string, byte>(StringComparer.Ordinal);
            foreach (string start in definitions.Keys)
            {
                if (states.ContainsKey(start))
                {
                    continue;
                }

                var pending = new Stack<(string name, int nextTarget)>();
                states[start] = 1;
                pending.Push((start, 0));
                while (pending.Count > 0)
                {
                    (string name, int nextTarget) = pending.Pop();
                    string[] targets = graph[name];
                    if (nextTarget >= targets.Length)
                    {
                        states[name] = 2;
                        continue;
                    }

                    pending.Push((name, nextTarget + 1));
                    string target = targets[nextTarget];
                    if (states.TryGetValue(target, out byte state))
                    {
                        if (state == 1)
                        {
                            TemplateDefinitionNode definition = definitions[target];
                            throw ParseError(
                                $"recursive template definition: {target}",
                                definition.Span.Start,
                                definition.Span.Length,
                                sourceName);
                        }

                        continue;
                    }

                    states[target] = 1;
                    pending.Push((target, 0));
                }
            }
        }

        private static IEnumerable<string> FindNamedTemplateCalls(IReadOnlyList<TemplateAstNode> nodes)
        {
            foreach (TemplateAstNode node in nodes)
            {
                switch (node)
                {
                    case TemplateActionNode { Value: var value } when value.StartsWith("template ", StringComparison.Ordinal):
                        List<string> tokens = TemplateSyntax.Tokenize(value[9..]);
                        if (tokens.Count > 0)
                        {
                            yield return TemplateSyntax.ParseLiteral(tokens[0]);
                        }

                        break;
                    case TemplateBlockNode block:
                        foreach (string call in FindNamedTemplateCalls(block.Body))
                        {
                            yield return call;
                        }

                        foreach (string call in FindNamedTemplateCalls(block.Else))
                        {
                            yield return call;
                        }

                        break;
                }
            }
        }

        private static TemplateAstNode Freeze(TemplateAstNode node)
        {
            return node is PendingNode pending ? pending.ToImmutable() : node;
        }

        private static void AddText(List<TemplateNode> nodes, string value, int start)
        {
            if (value.Length > 0)
            {
                nodes.Add(new TextNode(value, new TemplateSourceSpan(start, value.Length)));
            }
        }

        private static int FindActionEnd(string source, int position)
        {
            char quote = '\0';
            var escaped = false;
            for (var index = position; index < source.Length - 1; index++)
            {
                var character = source[index];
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

        private static void ValidateAction(string action, int start, int length, string? sourceName)
        {
            if (action.Length == 0 || action.StartsWith("/*", StringComparison.Ordinal))
            {
                return;
            }

            if (TemplateSyntax.ContainsVariableReassignment(action))
            {
                throw ParseError("unsupported template action: variable reassignment", start, length, sourceName);
            }
        }

        private static bool IsBlockAction(string action)
        {
            return action.StartsWith("if ", StringComparison.Ordinal) ||
                action.StartsWith("with ", StringComparison.Ordinal) ||
                action.StartsWith("range ", StringComparison.Ordinal);
        }

        private static void ValidateOptions(TemplateParseOptions options)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumSourceLength);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumNestingDepth);
        }

        private static void EnsureNestingDepth(int depth, TemplateSourceSpan span, TemplateParseOptions options)
        {
            if (depth > options.MaximumNestingDepth)
            {
                throw ParseError(
                    TemplateDiagnosticCode.ResourceLimitExceeded,
                    $"template nesting exceeds the {options.MaximumNestingDepth} level limit",
                    span,
                    options.Name);
            }
        }

        private static TemplateParseException ParseError(string message, int start, int length, string? sourceName)
        {
            return ParseError(
                TemplateDiagnosticCode.ParseError,
                message,
                new TemplateSourceSpan(start, length),
                sourceName);
        }

        private static TemplateParseException ParseError(TemplateDiagnosticCode code, string message, TemplateSourceSpan? span, string? sourceName)
        {
            return new TemplateParseException(new TemplateDiagnostic(code, message, span)
            {
                SourceName = sourceName,
            });
        }

        private sealed class ParseFrame
        {
            internal ParseFrame(PendingNode node, List<TemplateAstNode> parent)
            {
                this.Node = node;
                this.Parent = parent;
            }

            internal PendingNode Node
            {
                get;
            }

            internal List<TemplateAstNode> Parent
            {
                get;
            }
        }

        private abstract record PendingNode(TemplateSourceSpan Span) : TemplateAstNode(Span)
        {
            internal abstract TemplateAstNode ToImmutable();
        }

        private sealed record PendingBlock(string Action, List<TemplateAstNode> Body, TemplateSourceSpan Span) : PendingNode(Span)
        {
            internal List<TemplateAstNode> Body { get; } = Body;

            internal List<TemplateAstNode>? Else
            {
                get; set;
            }

            internal override TemplateAstNode ToImmutable()
            {
                return new TemplateBlockNode(
                    this.Action,
                    [.. this.Body.Select(Freeze)],
                    this.Else?.Select(Freeze).ToArray() ?? [],
                    this.Span);
            }
        }

        private sealed record PendingDefinition(string Name, List<TemplateAstNode> Body, TemplateSourceSpan Span) : PendingNode(Span)
        {
            internal string Name { get; } = Name;

            internal List<TemplateAstNode> Body { get; } = Body;

            internal override TemplateAstNode ToImmutable()
            {
                return new TemplateDefinitionNode(this.Name, [.. this.Body.Select(Freeze)], this.Span);
            }
        }
    }
}
