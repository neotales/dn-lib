namespace Neotales.ClearScript
{

    /// <summary>
    /// A Node-compatible standard stream backed by the .NET console.
    /// </summary>
    /// <remarks>
    /// The name ends in <c>Stream</c> on purpose and does not derive from
    /// <see cref="System.IO.Stream"/>: this models <c>process.stdout</c> and
    /// <c>process.stderr</c>, which are writable character streams over a
    /// <see cref="TextWriter"/>, and naming it after the Node surface is worth more than
    /// matching the .NET base type convention. CA1711 is suppressed for that reason.
    /// </remarks>
#pragma warning disable CA1711 // The Node surface calls this a stream; it is a TextWriter, and renaming it would not match process.stdout.
    public sealed class NeotalesStandardStream(TextWriter writer, string name, bool isTerm)
    {
        private long writeCount;

        /// <summary>Gets the stream name, for example <c>stdout</c> or <c>stderr</c>.</summary>
        public string Name { get; } = name;

        /// <summary>Gets the number of writes performed through this stream.</summary>
        public long WriteCount => this.writeCount;

        /// <summary>Gets a value indicating whether the stream is attached to a terminal.</summary>
        public bool IsTerm { get; } = isTerm;

        /// <summary>Gets the number of columns reported to JavaScript.</summary>
        public int Columns => this.IsTerm ? ReadColumns() : 0;

        /// <summary>Gets the number of rows reported to JavaScript.</summary>
        public int Rows => this.IsTerm ? ReadRows() : 0;

        /// <summary>Writes text followed by a newline.</summary>
        /// <param name="text">The text to write.</param>
        public void WriteLine(string text)
        {
            this.writeCount++;
            writer.WriteLine(text);
        }

        /// <summary>Writes text without a trailing newline.</summary>
        /// <param name="text">The text to write.</param>
        public void Write(string text)
        {
            this.writeCount++;
            writer.Write(text);
        }

        /// <summary>Flushes buffered output.</summary>
        public void Flush() => writer.Flush();

        /// <summary>Reads the console width, falling back to the 80 columns Node reports when it cannot tell.</summary>
        /// <returns>The column count, or <c>80</c> when the console does not report one.</returns>
        private static int ReadColumns()
        {
            try
            {
                return Console.WindowWidth > 0 ? Console.WindowWidth : 80;
            }
            catch (IOException)
            {
                return 80;
            }
        }

        /// <summary>Reads the console height, falling back to the 24 rows Node reports when it cannot tell.</summary>
        /// <returns>The row count, or <c>24</c> when the console does not report one.</returns>
        private static int ReadRows()
        {
            try
            {
                return Console.WindowHeight > 0 ? Console.WindowHeight : 24;
            }
            catch (IOException)
            {
                return 24;
            }
        }
    }
#pragma warning restore CA1711
}
