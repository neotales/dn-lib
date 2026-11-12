using System.Globalization;
using System.Text;

namespace Neotales.Hcl;

/// <summary>Evaluates literal variable defaults, interpolation, scalar equality, lazy conditionals, and scoped for expressions in Bake-sized HCL documents.</summary>
public static class HclEvaluator
{
    /// <summary>Returns a new document with variable blocks removed and expressions evaluated. Numeric interpolation and equality preserve exact source tokens. Only selected conditional branches and included for results resolve references, but all expressions reject unsupported syntax. For bindings are local to each iteration; map results reject duplicate keys. Does not read the environment or mutate the input.</summary>
    /// <param name="document">A complete document from <see cref="HclParser.Parse"/>. Only variable, target, and group blocks are accepted.</param>
    /// <returns>Target and group blocks in source order, with evaluated attributes. Inheritance is left to the consumer.</returns>
    /// <exception cref="InvalidOperationException">A variable has no literal default, an evaluated reference is unbound, or an unsupported construct occurs, even in an unselected branch or unused block.</exception>
    public static HclDocument Evaluate(HclDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Attributes.Count != 0)
            throw Unsupported($"top-level attribute '{document.Attributes[0].Name}' (external variable overrides are not supported)");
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
            if (block.Attributes.Count != 1)
                throw Unsupported("variable default: exactly one literal default is required");
            var value = block.Attributes[0].Value;
            CheckLiteral(value);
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
                return new HclAttribute(attribute.Name, EvaluateValue(attribute.Value, variables));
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
        if (value.Kind is "reference" or "conditional" or "equal" or "not-equal" or "list-for" or "map-for")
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

    private static HclValue EvaluateValue(HclValue value, Dictionary<string, HclValue> variables)
    {
        if (value.Kind is "list-for" or "map-for")
            return EvaluateFor(value, variables);
        if (value.Kind == "reference")
        {
            if (!variables.TryGetValue(value.Text!, out var bound))
                throw new InvalidOperationException($"HCL unbound variable '{value.Text}'.");
            return bound;
        }

        if (value.Kind == "conditional")
        {
            var condition = EvaluateValue(value.Items[0], variables);
            if (condition.Kind != "bool")
                throw Unsupported("conditional condition (a boolean is required)");
            return EvaluateValue(value.Items[condition.Boolean ? 1 : 2], variables);
        }

        if (value.Kind is "equal" or "not-equal")
        {
            var left = EvaluateValue(value.Items[0], variables);
            var right = EvaluateValue(value.Items[1], variables);
            if (left.Kind is not ("string" or "number" or "bool") || right.Kind is not ("string" or "number" or "bool"))
                throw Unsupported("equality operands (strings, numbers, or booleans are required)");
            bool equal = left.Kind == right.Kind && ScalarText(left) == ScalarText(right);
            return HclValue.FromBoolean(value.Kind == "equal" ? equal : !equal);
        }

        if (value.Kind == "string")
            return HclValue.FromString(Interpolate(value.Text!, variables));
        if (value.Kind == "list")
            return HclValue.FromList(value.Items.Select(item => EvaluateValue(item, variables)).ToArray());
        if (value.Kind == "map")
        {
            return HclValue.FromMap(value.Entries.Select(entry =>
            {
                CheckName(entry.Name);
                return new HclAttribute(entry.Name, EvaluateValue(entry.Value, variables));
            }).ToArray());
        }

        return value;
    }

    private static HclValue EvaluateFor(HclValue expression, Dictionary<string, HclValue> variables)
    {
        // Resolve the collection before introducing the binding; a shadowed outer
        // name can still supply the collection. Each nested loop owns its scope.
        var collection = EvaluateValue(expression.Items[0], variables);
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
            var filter = EvaluateValue(expression.Items[3], scope);
            if (filter.Kind != "bool")
                throw Unsupported("for condition (a boolean is required)");
            if (!filter.Boolean)
                continue;
            if (expression.Kind == "list-for")
            {
                items.Add(EvaluateValue(expression.Items[2], scope));
                continue;
            }

            var key = EvaluateValue(expression.Items[1], scope);
            if (key.Kind != "string")
                throw Unsupported("for map key (a string is required)");
            if (!keys.Add(key.Text!))
                throw Unsupported($"duplicate map key '{key.Text}' in for expression");
            entries.Add(new HclAttribute(key.Text!, EvaluateValue(expression.Items[2], scope)));
        }

        return expression.Kind == "list-for" ? HclValue.FromList(items) : HclValue.FromMap(entries);
    }

    private static void ValidateValue(HclValue value)
    {
        // Syntax validation visits both branches without resolving references. Value
        // evaluation is separate so unused references cannot defeat lazy selection.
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

    private static string Interpolate(string text, Dictionary<string, HclValue>? variables)
    {
        if (text.Contains("%{", StringComparison.Ordinal))
            throw Unsupported("template directive");
        if (text.Contains("$${", StringComparison.Ordinal))
            throw Unsupported("escaped interpolation");
        var result = new StringBuilder();
        int offset = 0;
        while (text.IndexOf("${", offset, StringComparison.Ordinal) is var start && start >= 0)
        {
            result.Append(text.AsSpan(offset, start - offset));
            int end = HclTemplate.FindEnd(text, start + 2);
            if (end < 0)
                throw Unsupported("unterminated interpolation");
            HclValue expression;
            try
            {
                expression = HclParser.ParseExpression(text[(start + 2)..end]);
            }
            catch (HclParseException error)
            {
                throw new InvalidOperationException(error.Message, error);
            }

            ValidateValue(expression);
            if (variables is not null)
                result.Append(ScalarText(EvaluateValue(expression, variables)));
            offset = end + 1;
        }

        result.Append(text.AsSpan(offset));
        return result.ToString();
    }

    private static string FormatNumber(double number)
    {
        if (!double.IsFinite(number))
            throw Unsupported("non-finite number interpolation");
        return number.ToString("R", CultureInfo.InvariantCulture);
    }
}
