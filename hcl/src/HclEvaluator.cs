using System.Globalization;
using System.Text;

namespace Neotales.Hcl;

/// <summary>Evaluates literal variable defaults and simple variable interpolation in Bake-sized HCL documents.</summary>
public static class HclEvaluator
{
    /// <summary>Returns a new document with variable blocks removed and string templates evaluated. Parsed numeric interpolation preserves the exact source token. Does not read the environment or mutate the input.</summary>
    /// <param name="document">A complete document from <see cref="HclParser.Parse"/>. Only variable, target, and group blocks are accepted.</param>
    /// <returns>Target and group blocks in source order, with evaluated attributes. Inheritance is left to the consumer.</returns>
    /// <exception cref="InvalidOperationException">A variable has no literal default, a reference is unbound, or an unsupported construct occurs, even in an unused block.</exception>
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
        if (value.Kind == "string" && value.Text!.Contains("%{", StringComparison.Ordinal))
            throw Unsupported("template directive in variable default");
        if (value.Kind == "string" && value.Text!.Contains("${", StringComparison.Ordinal))
        {
            // Diagnose unsupported expressions even in defaults that are never used.
            int start = value.Text.IndexOf("${", StringComparison.Ordinal) + 2;
            int end = value.Text.IndexOf('}', start);
            if (end >= start)
                RejectExpression(value.Text[start..end]);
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

    private static string Interpolate(string text, Dictionary<string, HclValue> variables)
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
            int end = text.IndexOf('}', start + 2);
            if (end < 0)
                throw Unsupported("unterminated interpolation");
            string name = text[(start + 2)..end];
            RejectExpression(name);
            if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_') || name.Any(c => !(char.IsLetterOrDigit(c) || c is '_' or '-')))
                throw Unsupported("interpolation expression (only variable names are supported)");
            if (!variables.TryGetValue(name, out var value))
                throw new InvalidOperationException($"HCL unbound variable '{name}'.");
            result.Append(value.Kind switch
            {
                "string" => value.Text,
                "number" => value.NumberToken ?? FormatNumber(value.Number),
                "bool" => value.Boolean ? "true" : "false",
                _ => throw Unsupported("non-scalar variable interpolation"),
            });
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

    private static void RejectExpression(string expression)
    {
        if (expression.Contains('('))
            throw Unsupported("function call");
        if (expression.Contains('?'))
            throw Unsupported("conditional expression");
        if (expression.Contains('*'))
            throw Unsupported("splat expression");
        if (expression.StartsWith("for ", StringComparison.Ordinal) || expression.Contains("[for ", StringComparison.Ordinal) || expression.Contains("{for ", StringComparison.Ordinal))
            throw Unsupported("for expression");
    }
}
