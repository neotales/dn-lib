using System.Runtime.CompilerServices;

namespace Neotales.GoTemplate
{

    /// <summary>
    /// A template's parsed document: the node tree and the named templates defined in it.
    /// </summary>
    internal sealed record TemplateDocument(
        IReadOnlyList<TemplateAstNode> Root,
        IReadOnlyDictionary<string, TemplateDefinitionNode> Definitions);

    /// <summary>
    /// A node in the document tree. The document is the analysed form: a text node, an action node with a plan, a block, or a named template definition.
    /// </summary>
    internal abstract record TemplateAstNode(TemplateSourceSpan Span);

    /// <summary>
    /// A run of literal text, in the analysed form.
    /// </summary>
    internal sealed record TemplateTextNode(string Value, TemplateSourceSpan Span) : TemplateAstNode(Span);

    /// <summary>
    /// An action, in the analysed form. The plan is derived from the source text once, when the node is built, so a rendered template does not re-analyse every action it walks.
    /// </summary>
    internal sealed record TemplateActionNode(string Value, TemplateSourceSpan Span) : TemplateAstNode(Span)
    {
        /// <summary>
        /// Gets the analysed form of the action: which kind of action it is, its evaluation pipeline, its named template tokens, and the variable it assigns to.
        /// </summary>
        internal TemplateActionPlan Plan { get; } = TemplateActionPlan.Create(Value);
    }

    /// <summary>
    /// A block action: an if, a with, a range, or a define, with the body it guards and the else branch it falls back to.
    /// </summary>
    internal sealed record TemplateBlockNode(
        string Action,
        IReadOnlyList<TemplateAstNode> Body,
        IReadOnlyList<TemplateAstNode> Else,
        TemplateSourceSpan Span) : TemplateAstNode(Span)
    {
        /// <summary>
        /// Gets the names a range action binds: the index name, which may be absent, and the value name. Parsed from the action once, so the renderer does not re-read the action for every iteration.
        /// </summary>
        internal TemplateRangeBinding? RangeBinding
        {
            get;
        }

        =
            TemplateSyntax.ParseRangeBinding(Action);

        /// <summary>
        /// Gets the analysed expression a block guards on, which for a range is the collection rather than the assignment.
        /// </summary>
        internal TemplatePipelinePlan ExpressionPlan
        {
            get;
        }

        =
            TemplatePipelinePlan.Create(TemplateSyntax.GetBlockExpression(Action));
    }

    /// <summary>
    /// The names a range action binds. A range over a list may bind only the value, and a range over a map may bind both, so the index name is optional.
    /// </summary>
    internal sealed record TemplateRangeBinding(string? IndexName, string ValueName);

    /// <summary>
    /// A named template definition: the name, the body, and the span the definition was written at. A definition is a template body, and the order of the definitions does not matter because they are looked up by name.
    /// </summary>
    internal sealed record TemplateDefinitionNode(string Name, IReadOnlyList<TemplateAstNode> Body, TemplateSourceSpan Span) : TemplateAstNode(Span);

    /// <summary>
    /// Attaches a parsed document to a template. The document is derived from the source, so it is cached on the template rather than stored in it, and a template that is never rendered never builds one.
    /// </summary>
    internal static class TemplateStructureStore
    {
        private static readonly ConditionalWeakTable<Template, TemplateDocument> documents = [];

        /// <summary>
        /// Records the document parsed from a template.
        /// </summary>
        /// <param name="template">The template the document belongs to.</param>
        /// <param name="document">The document, which is a function of the source and so is the same for every parse of it.</param>
        internal static void Add(Template template, TemplateDocument document)
        {
            documents.Add(template, document);
        }

        /// <summary>
        /// Returns the document parsed from a template, building it on first use.
        /// </summary>
        /// <param name="template">The template to get the document for.</param>
        /// <returns>The document, which is cached on the template rather than stored in it.</returns>
        internal static TemplateDocument Get(Template template)
        {
            return documents.TryGetValue(template, out TemplateDocument? document)
                ? document
                : throw new InvalidOperationException("missing parsed template structure");
        }
    }

    /// <summary>
    /// The syntax helpers: tokenizing an action's text, splitting a pipeline, reading a literal, and recognising the two actions the Go grammar spells with punctuation.
    /// </summary>
    internal static class TemplateSyntax
    {
        /// <summary>
        /// Splits an action into whitespace separated tokens.
        /// </summary>
        /// <param name="value">The action's source text.</param>
        /// <returns>The tokens, with the empty ones dropped. Quoted text stays one token.</returns>
        internal static List<string> Tokenize(string value)
        {
            return [.. Split(value, ' ').Where(static token => token.Length > 0)];
        }

        /// <summary>
        /// Splits an expression on the pipeline character.
        /// </summary>
        /// <param name="value">The expression's source text.</param>
        /// <returns>The stages, left to right.</returns>
        internal static IEnumerable<string> SplitPipeline(string value)
        {
            return Split(value, '|');
        }

        /// <summary>
        /// Removes the quotes from a literal token.
        /// </summary>
        /// <param name="token">The token as written.</param>
        /// <returns>The contents when the token is quoted, and the token unchanged when it is not.</returns>
        internal static string ParseLiteral(string token)
        {
            if (token.Length < 2 ||
                ((token[0] != '"' || token[^1] != '"') && (token[0] != '`' || token[^1] != '`')))
            {
                return token;
            }

            return token[1..^1];
        }

        /// <summary>
        /// Reports whether an action reassigns a template variable.
        /// </summary>
        /// <param name="action">The action's source text.</param>
        /// <returns><see langword="true"/> for the reassignment form, which this package refuses.</returns>
        internal static bool ContainsVariableReassignment(string action)
        {
            var quote = '\0';
            var escaped = false;
            for (var index = 0; index < action.Length; index++)
            {
                var character = action[index];
                if (character is '"' or '`' && !escaped)
                {
                    quote = quote == character ? '\0' : quote == '\0' ? character : quote;
                    continue;
                }

                if (character == '=' && quote == '\0' && (index == 0 || action[index - 1] != ':'))
                {
                    var start = index - 1;
                    while (start >= 0 && !char.IsWhiteSpace(action[start]))
                    {
                        start--;
                    }

                    return start + 1 < index && action[start + 1] == '$';
                }

                escaped = character == '\\' && quote == '"' && !escaped;
                if (character != '\\')
                {
                    escaped = false;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns the expression a block action guards on.
        /// </summary>
        /// <param name="action">The block action's source text.</param>
        /// <returns>Everything after the keyword, with a range's assignment target removed.</returns>
        internal static string GetBlockExpression(string action)
        {
            string expression = action[(action.IndexOf(' ') + 1)..].TrimStart();
            if (!action.StartsWith("range ", StringComparison.Ordinal))
                return expression;

            int assignment = expression.IndexOf(":=", StringComparison.Ordinal);
            return assignment < 0 ? expression : expression[(assignment + 2)..].TrimStart();
        }

        /// <summary>
        /// Reads the names a range action binds.
        /// </summary>
        /// <param name="action">The action's source text.</param>
        /// <returns>The bound names, or null when the action is not a range.</returns>
        internal static TemplateRangeBinding? ParseRangeBinding(string action)
        {
            if (!action.StartsWith("range ", StringComparison.Ordinal))
                return null;

            string expression = action[5..].TrimStart();
            var assignment = expression.IndexOf(":=", StringComparison.Ordinal);
            if (assignment < 0)
                return null;

            string[] names = expression[..assignment].Split(',', StringSplitOptions.TrimEntries);
            if (names.Length is < 1 or > 2 || names.Any(static name =>
                !name.StartsWith('$', StringComparison.Ordinal) || name.Length == 1))
                throw new FormatException("A range declaration needs one or two variable names.");

            return names.Length == 1
                ? new TemplateRangeBinding(null, names[0][1..])
                : new TemplateRangeBinding(names[0][1..], names[1][1..]);
        }

        private static IEnumerable<string> Split(string value, char separator)
        {
            var token = new System.Text.StringBuilder();
            char quote = '\0';
            var escaped = false;
            var parenthesisDepth = 0;

            foreach (char character in value)
            {
                if (character is '"' or '`' && !escaped)
                {
                    quote = quote == character ? '\0' : quote == '\0' ? character : quote;
                }

                if (quote == '\0' && character == '(')
                {
                    parenthesisDepth++;
                }
                else if (quote == '\0' && character == ')' && parenthesisDepth > 0)
                {
                    parenthesisDepth--;
                }

                if (character == separator && quote == '\0' && parenthesisDepth == 0)
                {
                    yield return token.ToString().Trim();
                    token.Clear();
                }
                else
                {
                    token.Append(character);
                }

                escaped = character == '\\' && quote == '"' && !escaped;
                if (character != '\\')
                {
                    escaped = false;
                }
            }

            yield return token.ToString().Trim();
        }
    }

    /// <summary>
    /// What an action does, which decides which of the other fields on the plan is meaningful.
    /// </summary>
    internal enum TemplateActionKind
    {
        /// <summary>
        /// The action evaluates a pipeline and writes the result.
        /// </summary>
        Evaluate,

        /// <summary>
        /// The action expands a named template.
        /// </summary>
        NamedTemplate,

        /// <summary>
        /// The action assigns a template variable.
        /// </summary>
        VariableAssignment,
    }

    /// <summary>
    /// The analysed form of one action. It is built once per action node and is then immutable, so a render that walks the same action a hundred times analyses it once.
    /// </summary>
    internal sealed class TemplateActionPlan
    {
        private TemplateActionPlan(
            TemplateActionKind kind,
            TemplatePipelinePlan evaluation,
            IReadOnlyList<string>? namedTemplateTokens,
            string? variableName)
        {
            this.Kind = kind;
            this.Evaluation = evaluation;
            this.NamedTemplateTokens = namedTemplateTokens;
            this.VariableName = variableName;
        }

        /// <summary>
        /// Gets what the action does.
        /// </summary>
        internal TemplateActionKind Kind
        {
            get;
        }

        /// <summary>
        /// Gets the pipeline to evaluate, for an action that evaluates one.
        /// </summary>
        internal TemplatePipelinePlan Evaluation
        {
            get;
        }

        /// <summary>
        /// Gets the tokens of the named template to expand, for an action that expands one. Null for every other kind.
        /// </summary>
        internal IReadOnlyList<string>? NamedTemplateTokens
        {
            get;
        }

        /// <summary>
        /// Gets the name of the variable the action assigns to, for an action that assigns one. Null for every other kind.
        /// </summary>
        internal string? VariableName
        {
            get;
        }

        /// <summary>
        /// Analyses an action's source text into a plan.
        /// </summary>
        /// <param name="action">The action's source text.</param>
        /// <returns>The plan.</returns>
        /// <exception cref="TemplateParseException">Thrown when the action is one this package does not implement.</exception>
        internal static TemplateActionPlan Create(string action)
        {
            if (action.StartsWith("template ", StringComparison.Ordinal))
            {
                string[] tokens = [.. TemplateSyntax.Tokenize(action[9..])];
                return new TemplateActionPlan(
                    TemplateActionKind.NamedTemplate,
                    TemplatePipelinePlan.Create(string.Join(' ', tokens.Skip(1))),
                    tokens,
                    variableName: null);
            }

            if (action.StartsWith('$') && action.Contains(":=", StringComparison.Ordinal))
            {
                string[] assignment = action.Split(":=", 2, StringSplitOptions.None);
                return new TemplateActionPlan(
                    TemplateActionKind.VariableAssignment,
                    TemplatePipelinePlan.Create(assignment[1].Trim()),
                    namedTemplateTokens: null,
                    assignment[0].Trim()[1..]);
            }

            return new TemplateActionPlan(
                TemplateActionKind.Evaluate,
                TemplatePipelinePlan.Create(action),
                namedTemplateTokens: null,
                variableName: null);
        }
    }

    /// <summary>
    /// A pipeline: the stages to run, left to right, each stage receiving the previous stage's result as its final argument.
    /// </summary>
    internal sealed class TemplatePipelinePlan
    {
        private TemplatePipelinePlan(IReadOnlyList<IReadOnlyList<string>> stages)
        {
            this.Stages = stages;
        }

        /// <summary>
        /// Gets the stages. Each stage is its own token list, because a stage's last token is an argument rather than a command when the stage has more than one token.
        /// </summary>
        internal IReadOnlyList<IReadOnlyList<string>> Stages
        {
            get;
        }

        /// <summary>
        /// Analyses an expression into its pipeline stages.
        /// </summary>
        /// <param name="expression">The expression's source text.</param>
        /// <returns>The stages, left to right.</returns>
        internal static TemplatePipelinePlan Create(string expression)
        {
            IReadOnlyList<string>[] stages =
                [.. TemplateSyntax.SplitPipeline(expression)
                    .Select(static stage => (IReadOnlyList<string>)[.. TemplateSyntax.Tokenize(stage)])];
            return new TemplatePipelinePlan(stages);
        }
    }
}
