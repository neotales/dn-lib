using System.Globalization;
using System.Numerics;
using System.Text;

namespace Neotales.GoTemplate
{

    /// <summary>
    /// The renderer. It walks a template's node tree against a data value and writes text, and it is where every render time limit is counted.
    /// </summary>
    internal static class TemplateRenderer
    {
        /// <summary>
        /// Renders a template against a data value.
        /// </summary>
        /// <param name="template">The parsed template.</param>
        /// <param name="root">The value the template starts with, which is what the dot refers to outside a block.</param>
        /// <param name="options">The functions the template may call and the limits the render is held to.</param>
        /// <returns>The rendered text.</returns>
        /// <exception cref="TemplateRenderException">Thrown when a value is missing, a function fails, or a limit is reached.</exception>
        internal static string Render(Template template, TemplateValue root, TemplateRenderOptions options)
        {
            TemplateDocument document = TemplateStructureStore.Get(template);
            var output = new StringBuilder();
            var budget = new RenderBudget(options);
            try
            {
                RenderNodes(
                    document.Root,
                    new RenderContext(root, root, options.MissingValueBehavior == TemplateMissingValueBehavior.Null),
                    options.Functions,
                    document.Definitions,
                    output,
                    budget);
                return output.ToString();
            }
            catch (TemplateRenderException error)
                when (error.Diagnostic.SourceName is null || error.Diagnostic.Span is null)
            {
                throw new TemplateRenderException(error.Diagnostic with
                {
                    SourceName = error.Diagnostic.SourceName ?? template.SourceName,
                    Span = error.Diagnostic.Span ?? budget.CurrentSpan,
                });
            }
        }

        private static void RenderNodes(
            IReadOnlyList<TemplateAstNode> nodes,
            RenderContext context,
            TemplateFunctionRegistry functions,
            IReadOnlyDictionary<string, TemplateDefinitionNode> definitions,
            StringBuilder output,
            RenderBudget budget)
        {
            budget.EnterDepth();
            try
            {
                foreach (TemplateAstNode node in nodes)
                {
                    budget.ObserveNode(node.Span);
                    switch (node)
                    {
                        case TemplateTextNode text:
                            budget.Append(output, text.Value);
                            break;
                        case TemplateActionNode action:
                            RenderAction(action.Plan, context, functions, definitions, output, budget);
                            break;
                        case TemplateBlockNode block:
                            RenderBlock(block, context, functions, definitions, output, budget);
                            break;
                        case TemplateDefinitionNode:
                            break;
                    }
                }
            }
            finally
            {
                budget.ExitDepth();
            }
        }

        private static void RenderAction(
            TemplateActionPlan action,
            RenderContext context,
            TemplateFunctionRegistry functions,
            IReadOnlyDictionary<string, TemplateDefinitionNode> definitions,
            StringBuilder output,
            RenderBudget budget)
        {
            if (action.Kind == TemplateActionKind.NamedTemplate)
            {
                RenderNamedTemplate(action, context, functions, definitions, output, budget);
                return;
            }

            if (action.Kind == TemplateActionKind.VariableAssignment)
            {
                AssignVariable(action, context, functions, budget);
                return;
            }

            TemplateValueRenderer.RenderTo(Evaluate(action.Evaluation, context, functions, budget), output, budget);
        }

        private static void RenderBlock(
            TemplateBlockNode block,
            RenderContext context,
            TemplateFunctionRegistry functions,
            IReadOnlyDictionary<string, TemplateDefinitionNode> definitions,
            StringBuilder output,
            RenderBudget budget)
        {
            TemplateValue value = Evaluate(block.ExpressionPlan, context, functions, budget);
            if (block.Action.StartsWith("if ", StringComparison.Ordinal))
            {
                RenderNodes(
                    TemplateValueOperations.IsTruthy(value) ? block.Body : block.Else,
                    context,
                    functions,
                    definitions,
                    output,
                    budget);
                return;
            }

            if (block.Action.StartsWith("with ", StringComparison.Ordinal))
            {
                var truthy = TemplateValueOperations.IsTruthy(value);
                RenderNodes(
                    truthy ? block.Body : block.Else,
                    truthy ? context.WithDot(value) : context,
                    functions,
                    definitions,
                    output,
                    budget);
                return;
            }

            RenderRange(value, block, context, functions, definitions, output, budget);
        }

        private static void RenderRange(
            TemplateValue value,
            TemplateBlockNode block,
            RenderContext context,
            TemplateFunctionRegistry functions,
            IReadOnlyDictionary<string, TemplateDefinitionNode> definitions,
            StringBuilder output,
            RenderBudget budget)
        {
            if (value is TemplateListValue list && list.Values.Count > 0)
            {
                for (int index = 0; index < list.Values.Count; index++)
                {
                    budget.CountIteration();
                    RenderNodes(
                        block.Body,
                        WithRangeVariables(context, block.RangeBinding, TemplateValue.Number(index), list.Values[index]),
                        functions,
                        definitions,
                        output,
                        budget);
                }

                return;
            }

            if (value is TemplateMapValue map && map.Values.Count > 0)
            {
                foreach (KeyValuePair<string, TemplateValue> entry in map.Values)
                {
                    budget.CountIteration();
                    RenderNodes(
                        block.Body,
                        WithRangeVariables(context, block.RangeBinding, TemplateValue.String(entry.Key), entry.Value),
                        functions,
                        definitions,
                        output,
                        budget);
                }

                return;
            }

            RenderNodes(block.Else, context, functions, definitions, output, budget);
        }

        private static RenderContext WithRangeVariables(RenderContext context, TemplateRangeBinding? binding, TemplateValue index, TemplateValue value)
        {
            RenderContext child = context.WithDot(value);
            if (binding is null)
                return child;

            if (binding.IndexName is not null)
                child.SetVariable(binding.IndexName, index);
            child.SetVariable(binding.ValueName, value);
            return child;
        }

        private static void RenderNamedTemplate(
            TemplateActionPlan action,
            RenderContext context,
            TemplateFunctionRegistry functions,
            IReadOnlyDictionary<string, TemplateDefinitionNode> definitions,
            StringBuilder output,
            RenderBudget budget)
        {
            IReadOnlyList<string> tokens = action.NamedTemplateTokens!;
            if (tokens.Count < 2)
            {
                throw RenderError(TemplateDiagnosticCode.MissingTemplate, "missing template definition");
            }

            string name = ParseLiteral(tokens[0], budget);
            if (!definitions.TryGetValue(name, out TemplateDefinitionNode? definition))
            {
                throw RenderError(TemplateDiagnosticCode.MissingTemplate, $"missing template definition: {name}");
            }

            budget.ObserveTemplateExpansion(definition.Span);

            TemplateValue dot = Evaluate(action.Evaluation, context, functions, budget);
            RenderNodes(definition.Body, context.WithDot(dot), functions, definitions, output, budget);
        }

        private static void AssignVariable(
            TemplateActionPlan action,
            RenderContext context,
            TemplateFunctionRegistry functions,
            RenderBudget budget)
        {
            context.SetVariable(action.VariableName!, Evaluate(action.Evaluation, context, functions, budget));
        }

        private static TemplateValue Evaluate(
            TemplatePipelinePlan expression,
            RenderContext context,
            TemplateFunctionRegistry functions,
            RenderBudget budget)
        {
            TemplateValue? value = null;
            foreach (IReadOnlyList<string> tokens in expression.Stages)
            {
                if (tokens.Count == 0)
                {
                    throw RenderError(TemplateDiagnosticCode.ParseError, "unsupported template action");
                }

                if (value is not null && TryResolveObjectMethod(tokens, context, functions, budget, out TemplateObjectMethod? method))
                {
                    var methodArguments = new List<TemplateValue>(tokens.Count) { value };
                    for (var index = 1; index < tokens.Count; index++)
                        methodArguments.Add(Resolve(tokens[index], context, functions, budget));
                    budget.CountFunctionCall();
                    value = method!(methodArguments.AsReadOnly());
                    continue;
                }

                if (IsValue(tokens[0]))
                {
                    if (tokens.Count != 1)
                    {
                        throw RenderError(TemplateDiagnosticCode.ParseError, "unsupported template action");
                    }

                    value = Resolve(tokens[0], context, functions, budget);
                    continue;
                }

                if (
                    (!functions.TryGet(tokens[0], out TemplateFunction? function) || function is null) &&
                    !TryGetBuiltIn(tokens[0], out function))
                {
                    throw RenderError(
                        TemplateDiagnosticCode.UnsupportedFunction,
                        $"unsupported safe Sprig helper: {tokens[0]}");
                }

                var arguments = new List<TemplateValue>(tokens.Count);
                for (var index = 1; index < tokens.Count; index++)
                {
                    arguments.Add(Resolve(tokens[index], context, functions, budget));
                }

                if (value is not null)
                {
                    arguments.Add(value);
                }

                budget.CountFunctionCall();
                value = function!(new TemplateFunctionInvocation(arguments.AsReadOnly(), new TemplateRenderContext(budget)));
                if (value is null)
                {
                    throw RenderError(TemplateDiagnosticCode.ParseError, $"template function returned null: {tokens[0]}");
                }
            }

            return value ?? throw RenderError(TemplateDiagnosticCode.ParseError, "unsupported template action");
        }

        private static bool TryGetBuiltIn(string name, out TemplateFunction? function)
        {
            function = name switch
            {
                "len" => Length,
                "index" => Index,
                _ => null,
            };
            return function is not null;
        }

        private static TemplateValue Length(TemplateFunctionInvocation invocation)
        {
            if (invocation.Arguments.Count != 1)
                throw RenderError(TemplateDiagnosticCode.ParseError, "len expects one argument");

            TemplateValue value = invocation.Arguments[0];
            if (value.TryGetString(out string? text))
                return TemplateValue.Number(Encoding.UTF8.GetByteCount(text));
            if (value.TryGetList(out IReadOnlyList<TemplateValue>? list))
                return TemplateValue.Number(list.Count);
            if (value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map))
                return TemplateValue.Number(map.Count);
            throw RenderError(TemplateDiagnosticCode.ParseError, "len expects a string, list, or map");
        }

        private static TemplateValue Index(TemplateFunctionInvocation invocation)
        {
            if (invocation.Arguments.Count < 2)
                throw RenderError(TemplateDiagnosticCode.ParseError, "index expects a value and index");

            TemplateValue value = invocation.Arguments[0];
            foreach (TemplateValue index in invocation.Arguments.Skip(1))
            {
                if (value.TryGetList(out IReadOnlyList<TemplateValue>? list))
                {
                    value = list[IntegerIndex(index, list.Count)];
                    continue;
                }

                if (value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map))
                {
                    if (!map.TryGetValue(index.Render(), out TemplateValue? mappedValue))
                        throw RenderError(TemplateDiagnosticCode.ParseError, "map key was not found");
                    value = mappedValue;
                    continue;
                }

                if (value.TryGetString(out string? text))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    value = TemplateValue.Number(bytes[IntegerIndex(index, bytes.Length)]);
                    continue;
                }

                throw RenderError(TemplateDiagnosticCode.ParseError, "index expects a string, list, or map");
            }

            return value;
        }

        private static int IntegerIndex(TemplateValue value, int length)
        {
            if (!value.TryGetNumber(out decimal number) ||
                decimal.Truncate(number) != number ||
                number is < 0 or >= int.MaxValue)
                throw RenderError(TemplateDiagnosticCode.ParseError, "index must be a valid integer");

            int index = decimal.ToInt32(number);
            return index < length
                ? index
                : throw RenderError(TemplateDiagnosticCode.ParseError, "index is out of range");
        }

        private static TemplateValue Resolve(string token, RenderContext context, TemplateFunctionRegistry functions, RenderBudget budget)
        {
            if (token.StartsWith('('))
            {
                return ResolveParenthesized(token, context, functions, budget);
            }

            if (token.StartsWith('.', StringComparison.Ordinal))
            {
                return TemplateValueOperations.Lookup(context.Dot, token[1..], context.MissingValueIsNull);
            }

            if (token.StartsWith('$'))
            {
                return ResolveVariable(token, context);
            }

            if (token == "true")
            {
                return TemplateValue.Boolean(true);
            }

            if (token == "false")
            {
                return TemplateValue.Boolean(false);
            }

            if (token == "nil")
            {
                return TemplateValue.Null;
            }

            if (TryParseNumericLiteral(token, out string numericValue))
            {
                return TemplateValue.NumberRaw(numericValue);
            }

            return TemplateValue.String(ParseLiteral(token, budget));
        }

        private static TemplateValue ResolveVariable(string token, RenderContext context)
        {
            if (token == "$")
            {
                return context.Root;
            }

            if (token.StartsWith("$.", StringComparison.Ordinal))
            {
                return TemplateValueOperations.Lookup(context.Root, token[2..], context.MissingValueIsNull);
            }

            var pathStart = token.IndexOf('.');
            var name = pathStart < 0 ? token[1..] : token[1..pathStart];
            if (!context.TryGetVariable(name, out TemplateValue? value) || value is null)
            {
                throw RenderError(TemplateDiagnosticCode.MissingVariable, $"missing template variable: {token}");
            }

            return pathStart < 0
                ? value
                : TemplateValueOperations.Lookup(value, token[(pathStart + 1)..], context.MissingValueIsNull);
        }

        private static bool IsValue(string token)
        {
            return token.StartsWith('(') ||
                token.StartsWith('.', StringComparison.Ordinal) ||
                token.StartsWith('$') ||
                token.StartsWith('"') ||
                token.StartsWith('`') ||
                TryParseNumericLiteral(token, out _) ||
                token is "true" or "false" or "nil";
        }

        private static TemplateValue ResolveParenthesized(string token, RenderContext context, TemplateFunctionRegistry functions, RenderBudget budget)
        {
            int close = FindClosingParenthesis(token);
            if (close < 0)
            {
                throw RenderError(TemplateDiagnosticCode.ParseError, "unterminated parenthesized expression");
            }

            TemplateValue value = Evaluate(TemplatePipelinePlan.Create(token[1..close]), context, functions, budget);

            if (close == token.Length - 1)
            {
                return value;
            }

            if (token[close + 1] != '.')
            {
                throw RenderError(TemplateDiagnosticCode.ParseError, "invalid parenthesized expression");
            }

            return TemplateValueOperations.Lookup(value, token[(close + 2)..], context.MissingValueIsNull);
        }

        private static bool TryResolveObjectMethod(
            IReadOnlyList<string> tokens,
            RenderContext context,
            TemplateFunctionRegistry functions,
            RenderBudget budget,
            out TemplateObjectMethod? method)
        {
            method = null;
            string token = tokens[0];
            if (!token.StartsWith('('))
                return false;

            int close = FindClosingParenthesis(token);
            if (close < 0 || close == token.Length - 1 || token[close + 1] != '.')
                return false;

            TemplateValue target = Evaluate(TemplatePipelinePlan.Create(token[1..close]), context, functions, budget);
            return target is TemplateObjectValue objectValue &&
                objectValue.Methods.TryGetValue(token[(close + 2)..], out method);
        }

        private static int FindClosingParenthesis(string token)
        {
            var depth = 0;
            char quote = '\0';
            var escaped = false;
            for (var index = 0; index < token.Length; index++)
            {
                char character = token[index];
                if (character is '"' or '`' && !escaped)
                {
                    quote = quote == character ? '\0' : quote == '\0' ? character : quote;
                }
                else if (quote == '\0' && character == '(')
                {
                    depth++;
                }
                else if (quote == '\0' && character == ')' && --depth == 0)
                {
                    return index;
                }

                escaped = character == '\\' && quote == '"' && !escaped;
                if (character != '\\')
                {
                    escaped = false;
                }
            }

            return -1;
        }

        private static bool TryParseNumericLiteral(string token, out string value)
        {
            value = string.Empty;
            if (token.Length == 0)
                return false;

            string normalized = token.Replace("_", string.Empty, StringComparison.Ordinal);
            if (TryParseIntegerLiteral(normalized, out BigInteger integer))
            {
                value = integer.ToString(CultureInfo.InvariantCulture);
                return true;
            }

            if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                return false;

            if (double.IsNaN(number) || double.IsInfinity(number))
                return false;

            value = normalized;
            return true;
        }

        private static bool TryParseIntegerLiteral(string value, out BigInteger integer)
        {
            integer = default;
            int sign = 1;
            if (value[0] is '+' or '-')
            {
                sign = value[0] == '-' ? -1 : 1;
                value = value[1..];
            }

            if (value.Length == 0)
                return false;

            int radix = 10;
            if (value.Length > 2 && value[0] == '0')
            {
                char prefix = char.ToLowerInvariant(value[1]);
                radix = prefix switch
                {
                    'b' => 2,
                    'o' => 8,
                    'x' => 16,
                    _ => value[1] is >= '0' and <= '7' ? 8 : 10,
                };
                if (prefix is 'b' or 'o' or 'x')
                    value = value[2..];
            }

            if (value.Length == 0)
                return false;

            foreach (char character in value)
            {
                int digit = character is >= '0' and <= '9' ? character - '0'
                    : character is >= 'a' and <= 'f' ? character - 'a' + 10
                    : character is >= 'A' and <= 'F' ? character - 'A' + 10
                    : -1;
                if (digit < 0 || digit >= radix)
                    return false;

                integer = (integer * radix) + digit;
            }

            integer *= sign;
            return true;
        }

        private static string ParseLiteral(string token, RenderBudget budget)
        {
            if (token.Length < 2 ||
                ((token[0] != '"' || token[^1] != '"') &&
                (token[0] != '`' || token[^1] != '`')))
            {
                return token;
            }

            return token[0] == '`' ? token[1..^1] : DecodeQuoted(token[1..^1], budget);
        }

        private static string DecodeQuoted(string value, RenderBudget budget)
        {
            var output = new StringBuilder();
            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] != '\\')
                {
                    output.Append(value[index]);
                    continue;
                }

                if (index == value.Length - 1)
                {
                    throw InvalidQuotedLiteral(budget);
                }

                index++;
                switch (value[index])
                {
                    case 'n':
                        output.Append('\n');
                        break;
                    case 'r':
                        output.Append('\r');
                        break;
                    case 't':
                        output.Append('\t');
                        break;
                    case 'u':
                        AppendUnicodeEscape(output, value, ref index, budget);
                        break;
                    default:
                        output.Append(value[index]);
                        break;
                }
            }

            return output.ToString();
        }

        private static void AppendUnicodeEscape(StringBuilder output, string value, ref int index, RenderBudget budget)
        {
            if (index + 4 >= value.Length ||
                !ushort.TryParse(
                    value.AsSpan(index + 1, 4),
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out ushort codePoint) ||
                char.IsSurrogate((char)codePoint))
            {
                throw InvalidQuotedLiteral(budget);
            }

            output.Append((char)codePoint);
            index += 4;
        }

        private static TemplateRenderException InvalidQuotedLiteral(RenderBudget budget)
        {
            return new TemplateRenderException(new TemplateDiagnostic(TemplateDiagnosticCode.ParseError, "invalid quoted template literal", budget.CurrentSpan));
        }

        private static TemplateRenderException RenderError(TemplateDiagnosticCode code, string message)
        {
            return new TemplateRenderException(new TemplateDiagnostic(code, message, null));
        }
    }

    /// <summary>
    /// One render in progress: the data at the root, the dot at the current position, the variables, and the budget every limit is counted against.
    /// </summary>
    internal sealed class RenderContext
    {
        private Dictionary<string, TemplateValue>? variables;

        /// <summary>
        /// Initializes a new instance of the <see cref="RenderContext"/> class.
        /// </summary>
        /// <param name="root">The value at the root of the render.</param>
        /// <param name="dot">The value the dot refers to at the current position.</param>
        /// <param name="missingValueIsNull">Whether a reference to a value that is not there renders as empty rather than failing.</param>
        /// <param name="parent">The enclosing context, or null at the root. A lookup that misses here is retried there, which is how a variable resolves outwards.</param>
        internal RenderContext(
            TemplateValue root,
            TemplateValue dot,
            bool missingValueIsNull = false,
            RenderContext? parent = null)
        {
            this.Root = root;
            this.Dot = dot;
            this.MissingValueIsNull = missingValueIsNull;
            this.Parent = parent;
        }

        /// <summary>
        /// Gets the value at the root of the render, which is what a template starts with.
        /// </summary>
        internal TemplateValue Root
        {
            get;
        }

        /// <summary>
        /// Gets the value the dot refers to at the current position, which is the last element of a range, a with body, or the root outside either.
        /// </summary>
        internal TemplateValue Dot
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether a reference to a value that is not there renders as the empty string. This is the Go and Sprig behaviour; the default is to fail with a diagnostic naming the path.
        /// </summary>
        internal bool MissingValueIsNull
        {
            get;
        }

        private RenderContext? Parent
        {
            get;
        }

        /// <summary>
        /// Returns a copy of this context with a different dot, for the body of a range or a with.
        /// </summary>
        /// <param name="dot">The value the dot refers to inside the body.</param>
        /// <returns>A context that shares this one's variables and budget and has the new dot.</returns>
        internal RenderContext WithDot(TemplateValue dot)
        {
            return new RenderContext(this.Root, dot, this.MissingValueIsNull, this);
        }

        /// <summary>
        /// Defines or replaces a template variable.
        /// </summary>
        /// <param name="name">The variable name, without the dollar sign.</param>
        /// <param name="value">The value to bind.</param>
        internal void SetVariable(string name, TemplateValue value)
        {
            this.variables ??= new Dictionary<string, TemplateValue>(StringComparer.Ordinal);
            this.variables[name] = value;
        }

        /// <summary>
        /// Reads a template variable, looking outwards from the innermost scope.
        /// </summary>
        /// <param name="name">The variable name, without the dollar sign.</param>
        /// <param name="value">The value, or the null value when no enclosing scope defines it.</param>
        /// <returns><see langword="true"/> when an enclosing scope defines the variable.</returns>
        internal bool TryGetVariable(string name, out TemplateValue? value)
        {
            for (RenderContext? context = this; context is not null; context = context.Parent)
            {
                if (context.variables is not null && context.variables.TryGetValue(name, out value))
                {
                    return true;
                }
            }

            value = null;
            return false;
        }
    }

    /// <summary>
    /// The budget a render spends: how much output it has written and how much work it has done, against the limits the caller set.
    /// </summary>
    internal sealed class RenderBudget
    {
        private readonly TemplateRenderOptions options;
        private int depth = -1;
        private int functionCalls;
        private int iterations;
        private int nodeEvaluations;
        private int outputLength;

        /// <summary>
        /// Initializes a new instance of the <see cref="RenderBudget"/> class.
        /// </summary>
        /// <param name="options">The limits to hold the render to. Every limit must be positive: a limit of zero or less is refused rather than read as unlimited, so a caller cannot widen a limit by clearing it.</param>
        internal RenderBudget(TemplateRenderOptions options)
        {
            ArgumentNullException.ThrowIfNull(options.Functions);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumOutputLength);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumIterations);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumFunctionCalls);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumNodeEvaluations);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumNestingDepth);
            this.options = options;
        }

        /// <summary>
        /// Gets the source range the renderer is inside, so a diagnostic names the line and column rather than only the action.
        /// </summary>
        internal TemplateSourceSpan? CurrentSpan
        {
            get; private set;
        }

        /// <summary>
        /// Gets the number of characters written to the output so far, which is the output length limit counted against.
        /// </summary>
        internal int OutputLength => this.outputLength;

        /// <summary>
        /// Records that the renderer entered a node.
        /// </summary>
        /// <param name="span">The source range of the node, remembered so the next diagnostic names a line and a column.</param>
        /// <exception cref="TemplateRenderException">Thrown when the total work limit is reached.</exception>
        internal void ObserveNode(TemplateSourceSpan span)
        {
            this.CurrentSpan = span;
            this.options.CancellationToken.ThrowIfCancellationRequested();
            this.CountNodeEvaluation();
        }

        /// <summary>
        /// Records that a value was evaluated, counting it against the total work limit. A value in a pipeline is one evaluation however it was written.
        /// </summary>
        internal void ObserveValue()
        {
            this.options.CancellationToken.ThrowIfCancellationRequested();
            this.CountNodeEvaluation();
        }

        /// <summary>
        /// Records that a named template was expanded.
        /// </summary>
        /// <param name="span">The source range of the expansion.</param>
        /// <exception cref="TemplateRenderException">Thrown when the total work limit is reached, even when the expansion produced no output.</exception>
        internal void ObserveTemplateExpansion(TemplateSourceSpan span)
        {
            this.ObserveNode(span);
        }

        /// <summary>
        /// Enters a nested render, such as the body of a range or a named template, and fails if the nesting is deeper than the depth limit.
        /// </summary>
        internal void EnterDepth()
        {
            this.options.CancellationToken.ThrowIfCancellationRequested();
            this.depth++;
            if (this.depth > this.options.MaximumNestingDepth)
            {
                this.depth--;
                throw this.LimitError(
                    $"rendering exceeds the {this.options.MaximumNestingDepth} level nesting limit");
            }
        }

        /// <summary>
        /// Leaves a nested render, undoing one EnterDepth.
        /// </summary>
        internal void ExitDepth()
        {
            this.depth--;
        }

        /// <summary>
        /// Records one iteration of a range, and fails if the template has iterated more times than the iteration limit.
        /// </summary>
        internal void CountIteration()
        {
            this.options.CancellationToken.ThrowIfCancellationRequested();
            this.iterations++;
            if (this.iterations > this.options.MaximumIterations)
            {
                throw this.LimitError(
                    $"rendering exceeds the {this.options.MaximumIterations} iteration limit");
            }
        }

        /// <summary>
        /// Records one function call, and fails if the template has called more functions than the call limit.
        /// </summary>
        internal void CountFunctionCall()
        {
            this.options.CancellationToken.ThrowIfCancellationRequested();
            this.functionCalls++;
            if (this.functionCalls > this.options.MaximumFunctionCalls)
            {
                throw this.LimitError(
                    $"rendering exceeds the {this.options.MaximumFunctionCalls} function-call limit");
            }
        }

        /// <summary>
        /// Appends rendered text to the output.
        /// </summary>
        /// <param name="output">The buffer the render writes into.</param>
        /// <param name="value">The text to append.</param>
        /// <exception cref="TemplateRenderException">Thrown when the output length limit is reached.</exception>
        internal void Append(StringBuilder output, string value)
        {
            this.options.CancellationToken.ThrowIfCancellationRequested();
            if ((long)output.Length + value.Length > this.options.MaximumOutputLength)
            {
                throw this.LimitError(
                    $"rendered output exceeds the {this.options.MaximumOutputLength} character limit");
            }

            output.Append(value);
            this.outputLength = checked(this.outputLength + value.Length);
        }

        /// <summary>
        /// Appends text that may still be discarded, and charges it as work rather than as output.
        /// </summary>
        /// <param name="output">The buffer the render writes into.</param>
        /// <param name="value">The text to append.</param>
        /// <exception cref="TemplateRenderException">Thrown when the work limit is reached. The output length is not charged, because a branch that is not taken is not output.</exception>
        internal void AppendTemporary(StringBuilder output, string value)
        {
            this.options.CancellationToken.ThrowIfCancellationRequested();
            if ((long)this.outputLength + output.Length + value.Length > this.options.MaximumOutputLength)
            {
                throw this.LimitError(
                    $"rendered output exceeds the {this.options.MaximumOutputLength} character limit");
            }

            output.Append(value);
        }

        /// <summary>
        /// Appends one character of text that may still be discarded.
        /// </summary>
        /// <param name="output">The buffer the render writes into.</param>
        /// <param name="value">The character to append.</param>
        /// <exception cref="TemplateRenderException">Thrown when the work limit is reached.</exception>
        internal void AppendTemporary(StringBuilder output, char value)
        {
            this.options.CancellationToken.ThrowIfCancellationRequested();
            if ((long)this.outputLength + output.Length + 1 > this.options.MaximumOutputLength)
            {
                throw this.LimitError(
                    $"rendered output exceeds the {this.options.MaximumOutputLength} character limit");
            }

            output.Append(value);
        }

        private void CountNodeEvaluation()
        {
            this.nodeEvaluations++;
            if (this.nodeEvaluations > this.options.MaximumNodeEvaluations)
            {
                throw this.LimitError(
                    $"rendering exceeds the {this.options.MaximumNodeEvaluations} node-evaluation limit");
            }
        }

        private TemplateRenderException LimitError(string message)
        {
            return new TemplateRenderException(new TemplateDiagnostic(TemplateDiagnosticCode.ResourceLimitExceeded, message, this.CurrentSpan));
        }
    }

    /// <summary>
    /// Provides friend assemblies with a bounded writer for a template function's
    /// arguments and result. Content appended through this context is limited to
    /// the remaining rendered-output capacity and observes the active cancellation
    /// token.
    /// </summary>
    internal sealed class TemplateRenderContext
    {
        private readonly RenderBudget budget;

        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateRenderContext"/> class.
        /// </summary>
        /// <param name="budget">The budget the rendering is counted against.</param>
        internal TemplateRenderContext(RenderBudget budget)
        {
            this.budget = budget;
        }

        /// <summary>
        /// Creates the buffer a render writes into.
        /// </summary>
        /// <returns>A buffer with no capacity reserved, so a render that produces a megabyte and one that produces nothing start the same way.</returns>
        internal static StringBuilder CreateBuilder()
        {
            return new StringBuilder();
        }

        /// <summary>
        /// Appends rendered text to the output and charges it to the budget.
        /// </summary>
        /// <param name="output">The buffer to append to.</param>
        /// <param name="value">The text to append.</param>
        /// <exception cref="TemplateRenderException">Thrown when a limit is reached.</exception>
        internal void Append(StringBuilder output, string value)
        {
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(value);
            this.budget.AppendTemporary(output, value);
        }

        /// <summary>
        /// Appends one character to the output and charges it to the budget.
        /// </summary>
        /// <param name="output">The buffer to append to.</param>
        /// <param name="value">The character to append.</param>
        /// <exception cref="TemplateRenderException">Thrown when a limit is reached.</exception>
        internal void Append(StringBuilder output, char value)
        {
            ArgumentNullException.ThrowIfNull(output);
            this.budget.AppendTemporary(output, value);
        }

        /// <summary>
        /// Renders a value to text under the budget's limits.
        /// </summary>
        /// <param name="value">The value to render.</param>
        /// <param name="output">The buffer to append to.</param>
        /// <exception cref="TemplateRenderException">Thrown when the depth, work or output limit is reached.</exception>
        internal void RenderValue(TemplateValue value, StringBuilder output)
        {
            TemplateValueRenderer.RenderTo(value, output, this.budget, this.budget.OutputLength);
        }
    }
}
