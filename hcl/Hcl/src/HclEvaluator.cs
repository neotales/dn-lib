using System.Globalization;

namespace Neotales.Hcl;

/// <summary>Evaluates literal variable defaults, string interpolation and directives, scalar equality, exact numeric comparisons, boolean negation, short-circuit boolean operators, lazy conditionals, scoped for expressions, splat projections, and a bounded pure function set in Bake-sized HCL documents.</summary>
public static partial class HclEvaluator
{
    /// <summary>Returns a new document with variable blocks removed and expressions evaluated. Numeric interpolation and equality preserve exact source tokens. Operators &lt;, &gt;, &lt;=, and &gt;= compare exact decimal token values without rounding, rejecting non-numbers and numbers without tokens by operator name. Unary ! requires a boolean. Negation binds tighter than numeric comparisons, which bind tighter than equality and &amp;&amp;. Only selected conditional branches and included for results resolve references, but all expressions reject unsupported syntax. For bindings are local to each iteration; map results reject duplicate keys. Does not read the environment or mutate the input.</summary>
    /// <remarks>Operators &amp;&amp; and || require boolean operands and skip the right operand when the left determines the result; unsupported syntax is still rejected on both sides. Equality binds tighter than &amp;&amp;, then ||, then conditionals; parentheses can group expressions. Quoted templates and heredocs support interpolation and if/else/endif and for/endfor directives with local bindings; tilde markers trim adjacent literal whitespace. Only selected template branches resolve references, but all bodies validate syntax. Both &lt;&lt;MARKER and &lt;&lt;-MARKER heredocs are accepted in attributes, lists, and maps. MARKER is an identifier; its closing line contains only that identifier, optionally preceded by indentation for &lt;&lt;-. The &lt;&lt;- form strips up to the closing marker's number of leading spaces or tabs from each body line. The closing marker and the newline immediately before it are not part of the value. Full <c>subject[*]</c> splats require a list or null and return the list itself or an empty list. Attribute <c>subject.*.name</c> splats wrap a non-list subject in a one-element list and project an identifier attribute from each map element; a null subject yields an empty list. Projected values must be strings, numbers, booleans, or null; missing keys, non-map elements, and collection-valued attributes fail closed. A bare <c>.*</c> is refused while parsing. Only lower, upper, trimspace, replace, join, split, length, and, or, and not calls are accepted. Call arguments evaluate left to right, without boolean short-circuiting. Case conversion is invariant; string length counts UTF-16 code units. Calls perform no I/O and read no clock. Variable defaults must remain literals.</remarks>
    /// <param name="document">A complete document from <see cref="HclParser.Parse"/>. Only variable, target, and group blocks are accepted.</param>
    /// <returns>Target and group blocks in source order, with evaluated attributes. Inheritance is left to the consumer.</returns>
    /// <exception cref="InvalidOperationException">A variable has no literal default, an evaluated reference is unbound, or an unsupported construct occurs, even in an unselected branch or unused block.</exception>
    public static HclDocument Evaluate(HclDocument document) => Evaluate(document, new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>Evaluates a document with caller-supplied string variable overrides, without reading the environment, files, or clock or mutating either input.</summary>
    /// <remarks>Overrides replace literal defaults and remain strings without numeric coercion or template expansion. Omitted overrides use declared defaults. Names are case-sensitive. When overrides are nonempty, equality rejects mismatched scalar types; empty overrides preserve default-only behavior. Unsupported syntax is rejected even in replaced defaults and unselected branches.</remarks>
    /// <param name="document">The complete parsed document containing variable, target, and group blocks.</param>
    /// <param name="variableOverrides">String values for declared variables only. An empty string is a value, not an omitted override.</param>
    /// <returns>A new document with variable blocks removed and target and group expressions evaluated.</returns>
    /// <exception cref="ArgumentNullException">Either input or an override value is null.</exception>
    /// <exception cref="InvalidOperationException">An override names an undeclared variable, a variable has neither override nor default, a comparison has mismatched types, or the document contains an unsupported construct or evaluated unbound reference.</exception>
    public static HclDocument Evaluate(HclDocument document, IReadOnlyDictionary<string, string> variableOverrides)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(variableOverrides);
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in variableOverrides)
        {
            ArgumentNullException.ThrowIfNull(pair.Value);
            overrides.Add(pair.Key, pair.Value);
        }

        if (document.Attributes.Count != 0)
            throw Unsupported($"top-level attribute '{document.Attributes[0].Name}' (external variable overrides are not supported)");
        var declaredNames = document.Blocks.Where(block => block.Type == "variable" && block.Labels.Count == 1)
            .Select(block => block.Labels[0]).ToHashSet(StringComparer.Ordinal);
        foreach (var name in overrides.Keys)
        {
            if (!declaredNames.Contains(name))
                throw Unsupported($"override for undeclared variable '{name}'");
        }

        var variables = new Dictionary<string, HclValue>(StringComparer.Ordinal);
        foreach (var block in document.Blocks)
        {
            if (block.Type is not ("variable" or "target" or "group"))
                throw Unsupported($"block '{block.Type}'");
            if (block.Labels.Count != 1 || block.Labels[0].Length == 0)
                throw Unsupported($"{block.Type} block labels");
            CheckName(block.Labels[0]);
            if (block.Blocks.Count != 0)
                throw Unsupported($"nested block '{block.Blocks[0].Type}'");
            if (block.Type != "variable")
                continue;
            if (block.Attributes.Any(attribute => attribute.Name != "default"))
                throw Unsupported($"variable attribute '{block.Attributes.First(attribute => attribute.Name != "default").Name}' (external variable overrides are not supported)");
            if (block.Attributes.Count > 1)
                throw Unsupported("variable default: at most one literal default is allowed");
            var value = block.Attributes.Count == 1 ? block.Attributes[0].Value : null;
            if (value is not null)
                CheckLiteral(value);
            if (overrides.TryGetValue(block.Labels[0], out var replacement))
                value = HclValue.FromString(replacement);
            if (value is null)
                throw Unsupported($"variable '{block.Labels[0]}' without an override or literal default");
            if (!variables.TryAdd(block.Labels[0], value))
                throw Unsupported("duplicate variable");
        }

        var blocks = document.Blocks.Where(block => block.Type != "variable").Select(block => new HclBlock(
            block.Type,
            block.Labels.ToArray(),
            block.Attributes.Select(attribute =>
            {
                CheckName(attribute.Name);
                ValidateValue(attribute.Value);
                return new HclAttribute(attribute.Name, EvaluateValue(attribute.Value, variables, overrides.Count != 0));
            }).ToArray(),
            [])).ToArray();
        return new HclDocument([], blocks);
    }

    private static InvalidOperationException Unsupported(string construct) => new($"Unsupported HCL {construct}.");

    private static void CheckName(string name)
    {
        if (name.Contains("%{", StringComparison.Ordinal))
            throw Unsupported("template directive in a label or map key");
        if (name.Contains("${", StringComparison.Ordinal))
            throw Unsupported("template in a label or map key");
    }

    private static void CheckLiteral(HclValue value)
    {
        ValidateValue(value);
        if (value.Kind is "reference" or "conditional" or "equal" or "not-equal" or "and" or "or" or "list-for" or "map-for" or "call" or "splat" or "attribute-splat" or "<" or ">" or "<=" or ">=" or "!")
            throw Unsupported("variable default expression (a literal is required)");
        if (value.Kind == "string" && value.Text!.Contains("%{", StringComparison.Ordinal))
            throw Unsupported("template directive in variable default");
        if (value.Kind == "string" && value.Text!.Contains("${", StringComparison.Ordinal))
        {
            throw Unsupported("variable default template (a literal is required)");
        }

        foreach (var item in value.Items)
            CheckLiteral(item);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in value.Entries)
        {
            if (!keys.Add(entry.Name))
                throw Unsupported("duplicate map key in variable default");
            CheckName(entry.Name);
            CheckLiteral(entry.Value);
        }
    }

    private static HclValue EvaluateValue(HclValue value, Dictionary<string, HclValue> variables, bool strictEquality)
    {
        if (value.Kind == "call")
            return EvaluateCall(value, variables, strictEquality);
        if (value.Kind is "list-for" or "map-for")
            return EvaluateFor(value, variables, strictEquality);
        if (value.Kind == "reference")
        {
            if (!variables.TryGetValue(value.Text!, out var bound))
                throw new InvalidOperationException($"HCL unbound variable '{value.Text}'.");
            return bound;
        }

        if (value.Kind == "!")
        {
            var operand = EvaluateValue(value.Items[0], variables, strictEquality);
            if (operand.Kind != "bool")
                throw Unsupported("operator '!' operand (a boolean is required)");
            return HclValue.FromBoolean(!operand.Boolean);
        }

        if (value.Kind is "<" or ">" or "<=" or ">=")
        {
            var left = EvaluateValue(value.Items[0], variables, strictEquality);
            var right = EvaluateValue(value.Items[1], variables, strictEquality);
            if (left.Kind != "number" || right.Kind != "number")
                throw Unsupported($"operator '{value.Kind}' operands (numeric tokens are required)");
            if (left.NumberToken is null || right.NumberToken is null)
                throw Unsupported($"operator '{value.Kind}' operands (exact numeric tokens are required; rounding is refused)");
            int order = CompareNumericTokens(left.NumberToken, right.NumberToken);
            return HclValue.FromBoolean(value.Kind switch
            {
                "<" => order < 0,
                ">" => order > 0,
                "<=" => order <= 0,
                _ => order >= 0,
            });
        }

        if (value.Kind is "and" or "or")
        {
            string operation = value.Kind == "and" ? "&&" : "||";
            var left = EvaluateValue(value.Items[0], variables, strictEquality);
            if (left.Kind != "bool")
                throw Unsupported($"operator '{operation}' operand (a boolean is required)");
            if (left.Boolean == (value.Kind == "or"))
                return left;
            var right = EvaluateValue(value.Items[1], variables, strictEquality);
            if (right.Kind != "bool")
                throw Unsupported($"operator '{operation}' operand (a boolean is required)");
            return right;
        }

        if (value.Kind == "conditional")
        {
            var condition = EvaluateValue(value.Items[0], variables, strictEquality);
            if (condition.Kind != "bool")
                throw Unsupported("conditional condition (a boolean is required)");
            return EvaluateValue(value.Items[condition.Boolean ? 1 : 2], variables, strictEquality);
        }

        if (value.Kind is "splat" or "attribute-splat")
            return EvaluateSplat(value, variables, strictEquality);

        if (value.Kind is "equal" or "not-equal")
        {
            var left = EvaluateValue(value.Items[0], variables, strictEquality);
            var right = EvaluateValue(value.Items[1], variables, strictEquality);
            if (left.Kind is not ("string" or "number" or "bool") || right.Kind is not ("string" or "number" or "bool"))
                throw Unsupported("equality operands (strings, numbers, or booleans are required)");

            // Preserve the original default-only comparison contract. Once caller
            // strings enter evaluation, mismatched types must never hide coercion.
            if (strictEquality && left.Kind != right.Kind)
                throw Unsupported($"equality type mismatch ({left.Kind} and {right.Kind})");
            bool equal = left.Kind == right.Kind && ScalarText(left) == ScalarText(right);
            return HclValue.FromBoolean(value.Kind == "equal" ? equal : !equal);
        }

        if (value.Kind == "string")
            return HclValue.FromString(Interpolate(value.Text!, variables, strictEquality));
        if (value.Kind == "list")
            return HclValue.FromList(value.Items.Select(item => EvaluateValue(item, variables, strictEquality)).ToArray());
        if (value.Kind == "map")
        {
            return HclValue.FromMap(value.Entries.Select(entry =>
            {
                CheckName(entry.Name);
                return new HclAttribute(entry.Name, EvaluateValue(entry.Value, variables, strictEquality));
            }).ToArray());
        }

        return value;
    }

    private static HclValue EvaluateSplat(HclValue expression, Dictionary<string, HclValue> variables, bool strictEquality)
    {
        // The subject is always evaluated: projection is not lazy, and a refused
        // construct inside it must still name that construct.
        var subject = EvaluateValue(expression.Items[0], variables, strictEquality);
        if (subject.Kind == "null")
            return HclValue.FromList([]);
        if (expression.Kind == "splat")
        {
            if (subject.Kind != "list")
                throw Unsupported("splat expression operand (a list or null is required)");
            if (expression.Text is null)
                return subject;
        }
        else if (subject.Kind != "list")
        {
            // Attribute splats wrap a single non-list value so one projection rule
            // serves both forms.
            subject = HclValue.FromList([subject]);
        }

        string attribute = expression.Text!;
        var projected = new List<HclValue>();
        foreach (var element in subject.Items)
        {
            if (element.Kind != "map")
                throw Unsupported($"splat expression element (a map is required to project '{attribute}')");
            var entry = element.Entries.FirstOrDefault(candidate => string.Equals(candidate.Name, attribute, StringComparison.Ordinal));
            if (entry is null)
                throw Unsupported($"splat expression attribute '{attribute}' (no such key in an element)");
            if (entry.Value.Kind is not ("string" or "number" or "bool" or "null"))
                throw Unsupported($"splat expression attribute '{attribute}' (a string, number, boolean, or null is required)");
            projected.Add(entry.Value);
        }

        return HclValue.FromList(projected);
    }

    private static int CompareNumericTokens(string left, string right)
    {
        // The lexer admits signed decimal tokens only (no exponents). Normalize
        // zero and insignificant digits, then compare magnitudes without rounding
        // or allocating a power of ten, even for tokens beyond double's range.
        static (bool negative, string integer, string fraction) Parts(string token)
        {
            bool negative = token.StartsWith('-');
            string magnitude = negative ? token[1..] : token;
            int dot = magnitude.IndexOf('.', StringComparison.Ordinal);
            string integer = (dot < 0 ? magnitude : magnitude[..dot]).TrimStart('0');
            string fraction = dot < 0 ? string.Empty : magnitude[(dot + 1)..].TrimEnd('0');
            return (negative && (integer.Length != 0 || fraction.Length != 0), integer, fraction);
        }

        var a = Parts(left);
        var b = Parts(right);
        if (a.negative != b.negative)
            return a.negative ? -1 : 1;
        int order = a.integer.Length.CompareTo(b.integer.Length);
        if (order == 0)
            order = string.CompareOrdinal(a.integer, b.integer);
        if (order == 0)
            order = string.CompareOrdinal(a.fraction, b.fraction);
        return a.negative ? -order : order;
    }

    private static int FunctionArity(string name) => name switch
    {
        "lower" or "upper" or "trimspace" or "length" or "not" => 1,
        "join" or "split" or "and" or "or" => 2,
        "replace" => 3,
        _ => throw Unsupported($"function '{name}'"),
    };

    private static HclValue EvaluateCall(HclValue call, Dictionary<string, HclValue> variables, bool strictEquality)
    {
        // Evaluate every argument in source order, including both boolean operands.
        // Operators and branch/for selection are lazy; function calls never short-circuit.
        var arguments = new HclValue[call.Items.Count];
        for (int i = 0; i < arguments.Length; i++)
            arguments[i] = EvaluateValue(call.Items[i], variables, strictEquality);
        string name = call.Text!;
        int arity = FunctionArity(name);
        if (arguments.Length != arity)
            throw Unsupported($"function '{name}' arity (expected {arity} arguments)");

        string StringArgument(int index)
        {
            if (arguments[index].Kind != "string")
                throw Unsupported($"function '{name}' argument {index + 1} (a string is required)");
            return arguments[index].Text!;
        }

        bool BooleanArgument(int index)
        {
            if (arguments[index].Kind != "bool")
                throw Unsupported($"function '{name}' argument {index + 1} (a boolean is required)");
            return arguments[index].Boolean;
        }

        switch (name)
        {
            case "lower":
                return HclValue.FromString(StringArgument(0).ToLowerInvariant());
            case "upper":
                return HclValue.FromString(StringArgument(0).ToUpperInvariant());
            case "trimspace":
                return HclValue.FromString(StringArgument(0).Trim());
            case "replace":
                var text = StringArgument(0);
                var old = StringArgument(1);
                var replacement = StringArgument(2);
                if (old.Length == 0)
                    throw Unsupported("function 'replace' empty old string");
                return HclValue.FromString(text.Replace(old, replacement, StringComparison.Ordinal));
            case "join":
                var separator = StringArgument(0);
                var list = arguments[1];
                if (list.Kind != "list" || list.Items.Any(item => item.Kind != "string"))
                    throw Unsupported("function 'join' argument 2 (a list of strings is required)");
                return HclValue.FromString(string.Join(separator, list.Items.Select(item => item.Text!)));
            case "split":
                var delimiter = StringArgument(0);
                var source = StringArgument(1);
                if (delimiter.Length == 0)
                    throw Unsupported("function 'split' empty separator");
                return HclValue.FromList(source.Split(delimiter, StringSplitOptions.None).Select(HclValue.FromString).ToArray());
            case "length":
                int count = arguments[0].Kind switch
                {
                    "string" => arguments[0].Text!.Length,
                    "list" => arguments[0].Items.Count,
                    _ => throw Unsupported("function 'length' argument 1 (a string or list is required)"),
                };
                return HclValue.FromNumberToken(count.ToString(CultureInfo.InvariantCulture), count);
            case "and":
                return HclValue.FromBoolean(BooleanArgument(0) & BooleanArgument(1));
            case "or":
                return HclValue.FromBoolean(BooleanArgument(0) | BooleanArgument(1));
            case "not":
                return HclValue.FromBoolean(!BooleanArgument(0));
            default:
                throw Unsupported($"function '{name}'");
        }
    }

    private static HclValue EvaluateFor(HclValue expression, Dictionary<string, HclValue> variables, bool strictEquality)
    {
        // Resolve the collection before introducing the binding; a shadowed outer
        // name can still supply the collection. Each nested loop owns its scope.
        var collection = EvaluateValue(expression.Items[0], variables, strictEquality);
        if (collection.Kind is not ("list" or "map"))
            throw Unsupported("for collection (a list or map is required)");
        var scope = new Dictionary<string, HclValue>(variables, StringComparer.Ordinal);
        var items = new List<HclValue>();
        var entries = new List<HclAttribute>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var elements = collection.Kind == "list" ? collection.Items : collection.Entries.Select(entry => entry.Value);
        foreach (var element in elements)
        {
            scope[expression.Text!] = element;
            var filter = EvaluateValue(expression.Items[3], scope, strictEquality);
            if (filter.Kind != "bool")
                throw Unsupported("for condition (a boolean is required)");
            if (!filter.Boolean)
                continue;
            if (expression.Kind == "list-for")
            {
                items.Add(EvaluateValue(expression.Items[2], scope, strictEquality));
                continue;
            }

            var key = EvaluateValue(expression.Items[1], scope, strictEquality);
            if (key.Kind != "string")
                throw Unsupported("for map key (a string is required)");
            if (!keys.Add(key.Text!))
                throw Unsupported($"duplicate map key '{key.Text}' in for expression");
            entries.Add(new HclAttribute(key.Text!, EvaluateValue(expression.Items[2], scope, strictEquality)));
        }

        return expression.Kind == "list-for" ? HclValue.FromList(items) : HclValue.FromMap(entries);
    }

    private static void ValidateValue(HclValue value)
    {
        // Syntax validation visits both branches without resolving references. Value
        // evaluation is separate so unused references cannot defeat lazy selection.
        if (value.Kind == "call")
            FunctionArity(value.Text!);
        if (value.Kind == "string")
            Interpolate(value.Text!, null);
        foreach (var item in value.Items)
            ValidateValue(item);
        foreach (var entry in value.Entries)
        {
            CheckName(entry.Name);
            ValidateValue(entry.Value);
        }
    }

    private static string ScalarText(HclValue value) => value.Kind switch
    {
        "string" => value.Text!,
        "number" => value.NumberToken ?? FormatNumber(value.Number),
        "bool" => value.Boolean ? "true" : "false",
        _ => throw Unsupported("non-scalar variable interpolation"),
    };

    private static string Interpolate(string text, Dictionary<string, HclValue>? variables, bool strictEquality = false)
    {
        if (text.Contains("$${", StringComparison.Ordinal))
            throw Unsupported("escaped interpolation");
        if (text.Contains("%%{", StringComparison.Ordinal))
            throw Unsupported("escaped template directive");
        var nodes = new TemplateReader(text).Read();
        return variables is null ? string.Empty : RenderTemplate(nodes, variables, strictEquality);
    }

    private static string FormatNumber(double number)
    {
        if (!double.IsFinite(number))
            throw Unsupported("non-finite number interpolation");
        return number.ToString("R", CultureInfo.InvariantCulture);
    }
}
