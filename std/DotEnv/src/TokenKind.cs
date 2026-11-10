namespace Neotales.DotEnv
{

    /// <summary>
    /// The kinds of unit the lexer produces.
    /// </summary>
    internal enum TokenKind
    {
        /// <summary>
        /// Nothing has been read yet, or the input ended mid unit.
        /// </summary>
        None = 0,

        /// <summary>
        /// A comment, from a <c>#</c> to the end of the line.
        /// </summary>
        Comment = 1,

        /// <summary>
        /// A name: the part before the <c>=</c>.
        /// </summary>
        Name = 2,

        /// <summary>
        /// A value: the part after the <c>=</c>, with quoting removed.
        /// </summary>
        Value = 3,

        /// <summary>
        /// The end of a line, which the document keeps so the original spacing
        /// survives a round trip.
        /// </summary>
        Newline = 4,
    }

    /// <summary>
    /// The quoting a value was written with. The two styles that process escape
    /// sequences are <see cref="Double"/> and <see cref="Backtick"/>; the one
    /// that does not is <see cref="Single"/>.
    /// </summary>
    internal enum QuoteState
    {
        /// <summary>
        /// The value was not quoted.
        /// </summary>
        None = 0,

        /// <summary>
        /// The value was written between single quotes.
        /// </summary>
        Single = 1,

        /// <summary>
        /// The value was written between double quotes.
        /// </summary>
        Double = 2,

        /// <summary>
        /// The value was written between backticks.
        /// </summary>
        Backtick = 3,
    }
}
