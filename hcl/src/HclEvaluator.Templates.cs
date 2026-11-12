using System.Text;

namespace Neotales.Hcl;

/// <summary>Validates nested string template directives before lazily rendering selected text.</summary>
public static partial class HclEvaluator
{
    private sealed record TemplateNode(string Kind, string Text, HclValue? Expression = null,
        IReadOnlyList<TemplateNode>? Body = null, IReadOnlyList<TemplateNode>? Otherwise = null);

    private static string RenderTemplate(IReadOnlyList<TemplateNode> nodes, Dictionary<string, HclValue> variables, bool strictEquality)
    {
        var result = new StringBuilder();
        foreach (var node in nodes)
        {
            if (node.Kind == "text")
            {
                result.Append(node.Text);
                continue;
            }

            var value = EvaluateValue(node.Expression!, variables, strictEquality);
            if (node.Kind == "interpolation")
            {
                result.Append(ScalarText(value));
            }
            else if (node.Kind == "if")
            {
                if (value.Kind != "bool")
                    throw Unsupported("if directive condition (a boolean is required)");
                result.Append(RenderTemplate(value.Boolean ? node.Body! : node.Otherwise!, variables, strictEquality));
            }
            else
            {
                if (value.Kind is not ("list" or "map"))
                    throw Unsupported("for directive collection (a list or map is required)");
                var scope = new Dictionary<string, HclValue>(variables, StringComparer.Ordinal);
                var elements = value.Kind == "list" ? value.Items : value.Entries.Select(entry => entry.Value);
                foreach (var element in elements)
                {
                    scope[node.Text] = element;
                    result.Append(RenderTemplate(node.Body!, scope, strictEquality));
                }
            }
        }

        return result.ToString();
    }

    // Parse every body before rendering any value. This keeps unsupported syntax
    // fatal even in unselected branches and empty loops, without binding names.
    private sealed class TemplateReader
    {
        private readonly List<TemplateNode> tokens = [];
        private int index;

        public TemplateReader(string text)
        {
            int offset = 0;
            bool trimNext = false;
            while (offset < text.Length)
            {
                int start = offset;
                while (start < text.Length && !(text[start] is '$' or '%' && start + 1 < text.Length && text[start + 1] == '{'))
                    start++;
                string literal = text[offset..start];
                if (trimNext)
                    literal = literal.TrimStart();
                if (start == text.Length)
                {
                    this.tokens.Add(new TemplateNode("text", literal));
                    break;
                }

                bool directive = text[start] == '%';
                int end = HclTemplate.FindEnd(text, start + 2);
                if (end < 0)
                    throw Unsupported(directive ? HclTemplate.UnclosedConstruct(text, start + 2) : "unterminated interpolation");
                int contentStart = start + 2;
                if (directive && text[contentStart] == '~')
                {
                    literal = literal.TrimEnd();
                    contentStart++;
                }

                this.tokens.Add(new TemplateNode("text", literal));
                trimNext = directive && text[end - 1] == '~';
                int contentEnd = Math.Max(contentStart, trimNext ? end - 1 : end);
                this.tokens.Add(new TemplateNode(directive ? "directive" : "interpolation", text[contentStart..contentEnd].Trim()));
                offset = end + 1;
            }
        }

        public List<TemplateNode> Read()
        {
            var nodes = this.ReadBody(out string closing);
            if (closing.Length != 0)
                throw Unsupported($"unexpected template directive '{closing}'");
            return nodes;
        }

        private List<TemplateNode> ReadBody(out string closing)
        {
            var nodes = new List<TemplateNode>();
            while (this.index < this.tokens.Count)
            {
                var token = this.tokens[this.index++];
                if (token.Kind == "text")
                {
                    nodes.Add(token);
                }
                else if (token.Kind == "interpolation")
                {
                    nodes.Add(token with
                    {
                        Expression = ParseTemplateExpression(token.Text),
                    });
                }
                else
                {
                    int separator = 0;
                    while (separator < token.Text.Length && !char.IsWhiteSpace(token.Text[separator]))
                        separator++;
                    string keyword = token.Text[..separator];
                    string argument = token.Text[separator..].Trim();
                    if (keyword is "else" or "endif" or "endfor")
                    {
                        if (argument.Length != 0)
                            throw Unsupported($"template directive '{keyword}' arguments");
                        closing = keyword;
                        return nodes;
                    }

                    if (keyword == "if")
                    {
                        var condition = ParseTemplateExpression(argument);
                        var body = this.ReadBody(out string end);
                        IReadOnlyList<TemplateNode> otherwise = [];
                        if (end == "else")
                            otherwise = this.ReadBody(out end);
                        if (end != "endif")
                            throw Unsupported("unclosed if directive (expected endif)");
                        nodes.Add(new TemplateNode("if", string.Empty, condition, body, otherwise));
                    }
                    else if (keyword == "for")
                    {
                        // Reuse the expression grammar for the binding and collection.
                        var loop = ParseTemplateExpression($"[for {argument} : true]");
                        var body = this.ReadBody(out string end);
                        if (end != "endfor")
                            throw Unsupported("unclosed for directive (expected endfor)");
                        nodes.Add(new TemplateNode("for", loop.Text!, loop.Items[0], body));
                    }
                    else
                    {
                        throw Unsupported($"template directive '{keyword}'");
                    }
                }
            }

            closing = string.Empty;
            return nodes;
        }
    }

    private static HclValue ParseTemplateExpression(string text)
    {
        HclValue expression;
        try
        {
            expression = HclParser.ParseExpression(text);
        }
        catch (HclParseException error)
        {
            throw new InvalidOperationException(error.Message, error);
        }

        ValidateValue(expression);
        return expression;
    }
}
