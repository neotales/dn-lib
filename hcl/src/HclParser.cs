using System.Globalization;
using System.Text;

namespace Neotales.Hcl;

/// <summary>Parses the supported value, conditional, boolean-operator, numeric-comparison, negation, equality, function-call, for-expression, splat-projection, and block subset of HCL without evaluating it.</summary>
public static class HclParser
{
    /// <summary>Parses all input or throws; unsupported expressions and malformed syntax never return partial documents.</summary>
    /// <param name="text">Complete HCL input.</param>
    /// <returns>The parsed document.</returns>
    public static HclDocument Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new Reader(text).Document();
    }

    /// <summary>Parses one complete interpolation expression without evaluating references.</summary>
    /// <param name="text">Expression source without interpolation delimiters.</param>
    /// <returns>The unevaluated expression.</returns>
    internal static HclValue ParseExpression(string text) => new Reader(text).Expression();

    private sealed class Reader(string text)
    {
        public HclDocument Document()
        {
            var (attributes, blocks) = this.Members(false);
            this.Expect(TokenKind.End, "end of file");
            return new HclDocument(attributes, blocks);
        }

        public HclValue Expression()
        {
            var value = this.Value();
            this.Expect(TokenKind.End, "end of expression");
            return value;
        }

        private static void Fail(Token token, string construct) => throw new HclParseException($"Unsupported or invalid {(token.Kind == TokenKind.Unsupported ? token.Text : construct)}", token.Line, token.Column);

        private readonly List<Token> tokens = Lex(text);
        private int index;

        private (IReadOnlyList<HclAttribute>, IReadOnlyList<HclBlock>) Members(bool nested)
        {
            var attributes = new List<HclAttribute>();
            var blocks = new List<HclBlock>();
            while (this.Current.Kind != (nested ? TokenKind.RightBrace : TokenKind.End))
            {
                if (this.Current.Kind == TokenKind.Identifier && this.Peek(1).Kind == TokenKind.Equals)
                {
                    var name = this.Take().Text;
                    this.Take();
                    attributes.Add(new HclAttribute(name, this.Value()));
                    if (this.Current.Kind == TokenKind.Semicolon)
                        this.Take();
                }
                else if (this.Current.Kind == TokenKind.Identifier)
                {
                    var type = this.Take().Text;
                    var labels = new List<string>();
                    while (this.Current.Kind == TokenKind.String)
                        labels.Add(this.Take().Text);
                    this.Expect(TokenKind.LeftBrace, "block body");
                    var children = this.Members(true);
                    this.Expect(TokenKind.RightBrace, "closing brace");
                    blocks.Add(new HclBlock(type, labels, children.Item1, children.Item2));
                }
                else if (this.Current.Kind is TokenKind.LeftBracket or TokenKind.LeftParen)
                {
                    var construct = this.Current.Kind == TokenKind.LeftBracket ? (this.Peek(1).Text == "for" ? "for expression" : "list expression") : "function call";
                    Fail(this.Current, construct);
                }
                else
                {
                    Fail(this.Current, this.Current.Kind == TokenKind.Dot ? "splat expression" : $"HCL construct '{this.Current.Text}'");
                }
            }

            if (nested && this.Current.Kind != TokenKind.RightBrace)
                Fail(this.Current, "closing brace");
            return (attributes, blocks);
        }

        private HclValue Value()
        {
            var value = this.BooleanOr();
            if (this.Current.Kind == TokenKind.Question)
            {
                this.Take();
                var whenTrue = this.Value();
                this.Expect(TokenKind.Colon, "conditional colon");
                value = HclValue.FromExpression("conditional", value, whenTrue, this.Value());
            }

            return value;
        }

        private HclValue BooleanOr()
        {
            var value = this.BooleanAnd();
            while (this.Current.Kind == TokenKind.Or)
            {
                this.Take();
                value = HclValue.FromExpression("or", value, this.BooleanAnd());
            }

            return value;
        }

        private HclValue BooleanAnd()
        {
            var value = this.Equality();
            while (this.Current.Kind == TokenKind.And)
            {
                this.Take();
                value = HclValue.FromExpression("and", value, this.Equality());
            }

            return value;
        }

        private HclValue Equality()
        {
            var value = this.Comparison();
            if (this.Current.Kind is TokenKind.Equal or TokenKind.NotEqual)
            {
                var operation = this.Take().Kind == TokenKind.Equal ? "equal" : "not-equal";
                value = HclValue.FromExpression(operation, value, this.Comparison());
            }

            return value;
        }

        private HclValue Comparison()
        {
            var value = this.Unary();
            if (this.Current.Kind is TokenKind.Less or TokenKind.Greater or TokenKind.LessEqual or TokenKind.GreaterEqual)
            {
                string operation = this.Take().Text;
                value = HclValue.FromExpression(operation, value, this.Unary());
            }

            return value;
        }

        private HclValue Unary()
        {
            if (this.Current.Kind != TokenKind.Not)
                return this.Primary();
            this.Take();
            return HclValue.FromExpression("!", this.Unary());
        }

        private HclValue Primary()
        {
            var value = this.PrimaryValue();
            if (this.Current.Kind == TokenKind.Dot && this.Peek(1).Kind == TokenKind.Star)
            {
                this.Take();
                this.Take();
                value = this.Splat("attribute-splat", value, true);
            }
            else if (this.Current.Kind == TokenKind.LeftBracket && this.Peek(1).Kind == TokenKind.Star)
            {
                this.Take();
                this.Take();
                this.Expect(TokenKind.RightBracket, "splat closing bracket");
                value = this.Splat("splat", value, false);
            }

            if (this.Current.Kind is TokenKind.Dot or TokenKind.Star ||
                (this.Current.Kind == TokenKind.LeftBracket && this.Peek(1).Kind == TokenKind.Star))
                Fail(this.Current, "splat expression");
            return value;
        }

        private HclValue Splat(string kind, HclValue subject, bool projectionRequired)
        {
            string? attribute = null;
            if (this.Current.Kind == TokenKind.Dot)
            {
                this.Take();
                if (this.Current.Kind != TokenKind.Identifier)
                    Fail(this.Current, "splat expression");
                attribute = this.Take().Text;
            }
            else if (projectionRequired)
            {
                Fail(this.Current, "splat expression");
            }

            return HclValue.FromSplat(kind, subject, attribute);
        }

        private HclValue PrimaryValue()
        {
            if (this.Current.Kind == TokenKind.LeftParen)
            {
                this.Take();
                var grouped = this.Value();
                this.Expect(TokenKind.RightParen, "grouped expression closing parenthesis");
                return grouped;
            }

            if (this.Current.Kind is TokenKind.LeftBracket or TokenKind.LeftBrace &&
                this.Peek(1).Kind == TokenKind.Identifier && this.Peek(1).Text == "for")
                return this.ForExpression();
            if (this.Current.Kind == TokenKind.Identifier && this.Peek(1).Kind == TokenKind.LeftParen)
            {
                var name = this.Take().Text;
                this.Take();
                var arguments = new List<HclValue>();
                while (this.Current.Kind != TokenKind.RightParen)
                {
                    arguments.Add(this.Value());
                    if (this.Current.Kind != TokenKind.Comma)
                        break;
                    this.Take();
                }

                this.Expect(TokenKind.RightParen, $"function '{name}' closing parenthesis");
                return HclValue.FromCall(name, arguments);
            }

            if (this.Current.Kind == TokenKind.LeftBracket)
            {
                this.Take();
                var items = new List<HclValue>();
                while (this.Current.Kind != TokenKind.RightBracket)
                {
                    items.Add(this.Value());
                    if (this.Current.Kind != TokenKind.Comma)
                        break;
                    this.Take();
                }

                this.Expect(TokenKind.RightBracket, "list closing bracket");
                return HclValue.FromList(items);
            }

            if (this.Current.Kind == TokenKind.LeftBrace)
            {
                this.Take();
                var entries = new List<HclAttribute>();
                while (this.Current.Kind != TokenKind.RightBrace)
                {
                    var key = this.Take();
                    if (key.Kind is not (TokenKind.String or TokenKind.Identifier))
                        Fail(key, "map key");
                    if (this.Current.Kind == TokenKind.Colon)
                        this.Take();
                    else
                        this.Expect(TokenKind.Equals, "map entry assignment");
                    entries.Add(new HclAttribute(key.Text, this.Value()));
                    if (this.Current.Kind == TokenKind.Comma)
                        this.Take();
                }

                this.Take();
                return HclValue.FromMap(entries);
            }

            var value = this.Take();
            if (value.Kind == TokenKind.String)
                return HclValue.FromString(value.Text);
            if (value.Kind == TokenKind.Number && double.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                return HclValue.FromNumberToken(value.Text, number);
            if (value.Kind == TokenKind.Identifier && value.Text == "true")
                return HclValue.FromBoolean(true);
            if (value.Kind == TokenKind.Identifier && value.Text == "false")
                return HclValue.FromBoolean(false);
            if (value.Kind == TokenKind.Identifier && value.Text == "null")
                return HclValue.Null;
            if (value.Kind == TokenKind.Identifier)
                return HclValue.FromReference(value.Text);
            Fail(value, value.Kind == TokenKind.Identifier ? $"expression '{value.Text}'" : "literal value");
            throw new InvalidOperationException();
        }

        private HclValue ForExpression()
        {
            bool map = this.Take().Kind == TokenKind.LeftBrace;
            this.Take(); // for
            var name = this.Current;
            this.Expect(TokenKind.Identifier, "for binding name");
            if (name.Text is "true" or "false" or "null")
                Fail(name, "for binding name");
            if (this.Current.Kind != TokenKind.Identifier || this.Current.Text != "in")
                Fail(this.Current, "for in keyword");
            this.Take();
            var collection = this.Value();
            this.Expect(TokenKind.Colon, "for colon");
            var result = this.Value();
            var key = HclValue.Null;
            if (map)
            {
                key = result;
                this.Expect(TokenKind.Arrow, "for key => value");
                result = this.Value();
            }

            var filter = HclValue.FromBoolean(true);
            if (this.Current.Kind == TokenKind.Identifier && this.Current.Text == "if")
            {
                this.Take();
                filter = this.Value();
            }

            this.Expect(map ? TokenKind.RightBrace : TokenKind.RightBracket, "for closing delimiter");
            return HclValue.FromFor(map ? "map-for" : "list-for", name.Text, collection, key, result, filter);
        }

        private Token Current => this.tokens[Math.Min(this.index, this.tokens.Count - 1)];

        private Token Peek(int offset) => this.tokens[Math.Min(this.index + offset, this.tokens.Count - 1)];

        private Token Take() => this.tokens[this.index++];

        private void Expect(TokenKind kind, string expected)
        {
            if (this.Current.Kind != kind)
                Fail(this.Current, expected);
            this.Take();
        }

        private enum TokenKind
        {
            Identifier,
            String,
            Number,
            Equals,
            Equal,
            NotEqual,
            Less,
            Greater,
            LessEqual,
            GreaterEqual,
            Not,
            And,
            Or,
            Arrow,
            Question,
            LeftBrace,
            RightBrace,
            LeftBracket,
            RightBracket,
            Colon,
            Star,
            LeftParen,
            RightParen,
            Dot,
            Semicolon,
            Comma,
            Unsupported,
            End,
        }

        private sealed record Token(TokenKind Kind, string Text, int Line, int Column);

        private static List<Token> Lex(string input)
        {
            var result = new List<Token>();
            int i = 0, ln = 1, col = 1;
            void Advance()
            {
                if (input[i++] == '\n')
                {
                    ln++;
                    col = 1;
                }
                else
                {
                    col++;
                }
            }

            void Error(string what, int l, int c) => throw new HclParseException($"Malformed {what}", l, c);
            while (i < input.Length)
            {
                char c = input[i];
                if (c == '<' && i + 1 < input.Length && input[i + 1] == '<')
                {
                    var (body, end) = ReadHeredoc(input, i, ln, col);
                    result.Add(new(TokenKind.String, body, ln, col));
                    while (i < end)
                        Advance();
                    continue;
                }

                if (char.IsWhiteSpace(c))
                {
                    Advance();
                    continue;
                }

                if (c == '#' || (c == '/' && i + 1 < input.Length && input[i + 1] == '/'))
                {
                    while (i < input.Length && input[i] != '\n')
                        Advance();
                    continue;
                }

                if (c == '/' && i + 1 < input.Length && input[i + 1] == '*')
                {
                    var l = ln;
                    var cc = col;
                    Advance();
                    Advance();
                    while (i + 1 < input.Length && !(input[i] == '*' && input[i + 1] == '/'))
                        Advance();
                    if (i + 1 >= input.Length)
                        Error("block comment", l, cc);
                    Advance();
                    Advance();
                    continue;
                }

                int start = i, sl = ln, sc = col;
                if (c == '"')
                {
                    Advance();
                    var b = new StringBuilder();
                    bool closed = false;
                    while (i < input.Length)
                    {
                        c = input[i];
                        if (c is '\n' or '\r')
                            Error("newline in quoted string", ln, col);

                        // Preserve the entire interpolation, including quoted expression
                        // arguments, so the evaluator can parse the complete expression.
                        if (c is '$' or '%' && i + 1 < input.Length && input[i + 1] == '{')
                        {
                            int end = HclTemplate.FindEnd(input, i + 2);
                            if (end < 0)
                                Error(c == '%' ? HclTemplate.UnclosedConstruct(input, i + 2) : "interpolation", sl, sc);
                            while (i <= end)
                            {
                                b.Append(input[i]);
                                Advance();
                            }

                            continue;
                        }

                        if (c == '"')
                        {
                            Advance();
                            closed = true;
                            break;
                        }

                        if (c == '\\')
                        {
                            Advance();
                            if (i == input.Length)
                                break;
                            char e = input[i];
                            Advance();
                            if (e is not ('n' or 'r' or 't' or '"' or '\\'))
                                Error("unsupported string escape", ln, col);
                            b.Append(e switch
                            {
                                'n' => '\n',
                                'r' => '\r',
                                't' => '\t',
                                '"' => '"',
                                '\\' => '\\',
                                _ => e,
                            });
                        }
                        else
                        {
                            b.Append(c);
                            Advance();
                        }
                    }

                    if (!closed)
                        Error("string literal", sl, sc);
                    result.Add(new(TokenKind.String, b.ToString(), sl, sc));
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    Advance();
                    while (i < input.Length && (char.IsLetterOrDigit(input[i]) || input[i] == '_' || input[i] == '-'))
                        Advance();
                    result.Add(new(TokenKind.Identifier, input[start..i], sl, sc));
                    continue;
                }

                if (char.IsDigit(c) || (c == '-' && i + 1 < input.Length && char.IsDigit(input[i + 1])))
                {
                    Advance();
                    while (i < input.Length && (char.IsDigit(input[i]) || input[i] == '.'))
                        Advance();
                    result.Add(new(TokenKind.Number, input[start..i], sl, sc));
                    continue;
                }

                if (c is '&' or '|' && i + 1 < input.Length && input[i + 1] == c)
                {
                    Advance();
                    Advance();
                    result.Add(new(c == '&' ? TokenKind.And : TokenKind.Or, input[start..i], sl, sc));
                    continue;
                }

                if (c == '=' && i + 1 < input.Length && input[i + 1] == '>')
                {
                    Advance();
                    Advance();
                    result.Add(new(TokenKind.Arrow, "=>", sl, sc));
                    continue;
                }

                if (c is '=' or '!' && i + 1 < input.Length && input[i + 1] == '=')
                {
                    Advance();
                    Advance();
                    result.Add(new(c == '=' ? TokenKind.Equal : TokenKind.NotEqual, input[start..i], sl, sc));
                    continue;
                }

                if (c is '<' or '>' && i + 1 < input.Length && input[i + 1] == '=')
                {
                    Advance();
                    Advance();
                    result.Add(new(c == '<' ? TokenKind.LessEqual : TokenKind.GreaterEqual, input[start..i], sl, sc));
                    continue;
                }

                Advance();
                var kind = c switch
                {
                    '<' => TokenKind.Less,
                    '>' => TokenKind.Greater,
                    '!' => TokenKind.Not,
                    '?' => TokenKind.Question,
                    '=' => TokenKind.Equals,
                    '{' => TokenKind.LeftBrace,
                    '}' => TokenKind.RightBrace,
                    '[' => TokenKind.LeftBracket,
                    ']' => TokenKind.RightBracket,
                    ':' => TokenKind.Colon,
                    '*' => TokenKind.Star,
                    '(' => TokenKind.LeftParen,
                    ')' => TokenKind.RightParen,
                    '.' => TokenKind.Dot,
                    ';' => TokenKind.Semicolon,
                    ',' => TokenKind.Comma,
                    _ => TokenKind.Unsupported,
                };
                var tokenText = c switch
                {
                    '&' => "&& operator",
                    '|' => "|| operator",
                    _ => c.ToString(),
                };
                result.Add(new(kind, tokenText, sl, sc));
            }

            result.Add(new(TokenKind.End, string.Empty, ln, col));
            return result;
        }

        private static (string body, int end) ReadHeredoc(string input, int start, int line, int column)
        {
            HclParseException Malformed() => new("Malformed or unclosed heredoc", line, column);
            int i = start + 2;
            bool indented = i < input.Length && input[i] == '-';
            if (indented)
                i++;
            int markerStart = i;
            if (i == input.Length || !(char.IsLetter(input[i]) || input[i] == '_'))
                throw Malformed();
            i++;
            while (i < input.Length && (char.IsLetterOrDigit(input[i]) || input[i] is '_' or '-'))
                i++;
            string marker = input[markerStart..i];
            if (i < input.Length && input[i] == '\r')
                i++;
            if (i == input.Length || input[i] != '\n')
                throw Malformed();
            int bodyStart = ++i;
            while (i < input.Length)
            {
                int lineStart = i;
                int end = input.IndexOf('\n', i);
                if (end < 0)
                    end = input.Length;
                int contentEnd = end;
                if (contentEnd > lineStart && input[contentEnd - 1] == '\r')
                    contentEnd--;
                if (indented)
                {
                    while (i < contentEnd && input[i] is ' ' or '\t')
                        i++;
                }

                if (input.AsSpan(i, contentEnd - i).SequenceEqual(marker.AsSpan()))
                {
                    int bodyEnd = lineStart;

                    // The separator immediately before the closing marker is not body text.
                    if (bodyEnd > bodyStart && input[bodyEnd - 1] == '\n')
                    {
                        bodyEnd--;
                        if (bodyEnd > bodyStart && input[bodyEnd - 1] == '\r')
                            bodyEnd--;
                    }

                    string body = input[bodyStart..bodyEnd];
                    return (indented ? StripHeredocIndent(body, i - lineStart) : body, end);
                }

                i = end + 1;
            }

            throw Malformed();
        }

        private static string StripHeredocIndent(string body, int indent)
        {
            var result = new StringBuilder(body.Length);
            int removed = 0;
            bool atStart = true;
            foreach (char c in body)
            {
                if (atStart && removed < indent && c is ' ' or '\t')
                {
                    removed++;
                    continue;
                }

                result.Append(c);
                atStart = c == '\n';
                if (atStart)
                    removed = 0;
            }

            return result.ToString();
        }
    }
}
