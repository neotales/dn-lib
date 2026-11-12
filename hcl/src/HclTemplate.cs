namespace Neotales.Hcl;

/// <summary>Locates template boundaries without confusing nested strings with expression syntax.</summary>
internal static class HclTemplate
{
    /// <summary>Names an unterminated directive from its opening keyword.</summary>
    /// <param name="text">Source containing the directive.</param>
    /// <param name="start">Offset immediately after the opening brace.</param>
    /// <returns>A diagnostic construct name including the directive keyword.</returns>
    internal static string UnclosedConstruct(string text, int start)
    {
        while (start < text.Length && (char.IsWhiteSpace(text[start]) || text[start] == '~'))
            start++;
        int end = start;
        while (end < text.Length && char.IsLetter(text[end]))
            end++;
        return $"unclosed {text[start..end]} template directive";
    }

    /// <summary>Finds the closing brace of an interpolation or directive, tracking nested templates, strings, and map braces.</summary>
    /// <param name="text">Source containing the template.</param>
    /// <param name="start">Offset immediately after the opening brace.</param>
    /// <returns>The closing brace offset, or -1 if any context is unterminated.</returns>
    internal static int FindEnd(string text, int start)
    {
        var contexts = new Stack<char>();
        contexts.Push('}');
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                i++;
                continue;
            }

            if (contexts.Peek() == '"')
            {
                if (c == '"')
                {
                    contexts.Pop();
                }
                else if (c is '$' or '%' && i + 1 < text.Length && text[i + 1] == '{')
                {
                    contexts.Push('}');
                    i++;
                }
            }
            else if (c == '"')
            {
                contexts.Push('"');
            }
            else if (c == '{')
            {
                contexts.Push('}');
            }
            else if (c == '}')
            {
                contexts.Pop();
                if (contexts.Count == 0)
                    return i;
            }
        }

        return -1;
    }
}
