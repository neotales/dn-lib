namespace Neotales.DotEnv
{

    /// <summary>
    /// A position in the input, so a parse failure can name the line and the
    /// column rather than an offset the reader has to convert.
    /// </summary>
    internal readonly struct Mark
    {
        /// <summary>
        /// Gets the one based line the position is on.
        /// </summary>
        public int Line
        {
            get; init;
        }

        /// <summary>
        /// Gets the one based column the position is on.
        /// </summary>
        public int Column
        {
            get; init;
        }
    }

    /// <summary>
    /// One lexical unit of dotenv content: a name, a value, a comment, a
    /// newline, or the absence of one. The lexer produces these and
    /// <see cref="DotEnvFile"/> turns them into a document.
    /// </summary>
    internal sealed class Token
    {
        /// <summary>
        /// Gets which kind of unit this is.
        /// </summary>
        public TokenKind Kind
        {
            get; init;
        }

        /// <summary>
        /// Gets the text of the unit with the quotes removed and the escape
        /// sequences already processed, which is the value the document stores.
        /// </summary>
        public string RawValue { get; init; } = string.Empty;

        /// <summary>
        /// Gets the quoting the unit was written with, so a round trip can write
        /// it back the way it was.
        /// </summary>
        public QuoteState Quote
        {
            get; init;
        }

        /// <summary>
        /// Gets the position the unit starts at.
        /// </summary>
        public Mark Start
        {
            get; init;
        }

        /// <summary>
        /// Gets the position the unit ends at.
        /// </summary>
        public Mark End
        {
            get; init;
        }
    }
}
