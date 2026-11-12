namespace Neotales.Docker.Cli.Console
{
    /// <summary>
    /// Red error helper for <see cref="CliConsole"/>.
    /// </summary>
    /// <remarks>
    /// This is an extension so <c>Error(string)</c> can share its name with the
    /// <see cref="CliConsole.Error"/> writer.
    /// </remarks>
    public static class CliConsoleExtensions
    {
        /// <summary>
        /// Writes an error line in red to <see cref="CliConsole.Error"/>.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="message">The line text.</param>
        public static void Error(this CliConsole console, string message)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(message);
            console.WriteError(Ansi.Red(message));
        }
    }

    /// <summary>
    /// Writes CLI text to output and error streams.
    /// </summary>
    public sealed class CliConsole
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CliConsole"/> class.
        /// </summary>
        /// <param name="output">The standard output writer.</param>
        /// <param name="error">The standard error writer.</param>
        /// <param name="interactive">
        /// <see langword="true"/> when widgets may redraw a line in place.
        /// </param>
        public CliConsole(TextWriter output, TextWriter error, bool interactive)
        {
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(error);
            this.Out = output;
            this.Error = error;
            this.Interactive = interactive;
        }

        /// <summary>
        /// Gets the standard output writer.
        /// </summary>
        public TextWriter Out
        {
            get;
        }

        /// <summary>
        /// Gets the standard error writer.
        /// </summary>
        public TextWriter Error
        {
            get;
        }

        /// <summary>
        /// Gets or sets a value indicating whether widgets redraw the current line.
        /// </summary>
        public bool Interactive
        {
            get; set;
        }

        /// <summary>
        /// Creates a console bound to the given writers, or the process console
        /// when a writer is omitted.
        /// </summary>
        /// <param name="output">
        /// Standard output. Defaults to <see cref="System.Console.Out"/>.
        /// </param>
        /// <param name="error">
        /// Standard error. Defaults to <see cref="System.Console.Error"/>.
        /// </param>
        /// <param name="interactive">
        /// When omitted, interactive mode is enabled only when
        /// <paramref name="output"/> is omitted and standard output is not
        /// redirected. A supplied writer defaults to non-interactive.
        /// </param>
        /// <returns>A console that writes to the resolved streams.</returns>
        public static CliConsole Create(
            TextWriter? output = null,
            TextWriter? error = null,
            bool? interactive = null)
        {
            bool isInteractive = interactive
                ?? (output is null && !System.Console.IsOutputRedirected);
            return new CliConsole(
                output ?? System.Console.Out,
                error ?? System.Console.Error,
                isInteractive);
        }

        /// <summary>
        /// Writes a line to <see cref="Out"/>.
        /// </summary>
        /// <param name="message">The line text.</param>
        public void WriteLine(string message)
        {
            ArgumentNullException.ThrowIfNull(message);
            this.Out.WriteLine(message);
        }

        /// <summary>
        /// Writes a line to <see cref="Error"/>.
        /// </summary>
        /// <param name="message">The line text.</param>
        public void WriteError(string message)
        {
            ArgumentNullException.ThrowIfNull(message);
            this.Error.WriteLine(message);
        }

        /// <summary>
        /// Writes an informational line in cyan.
        /// </summary>
        /// <param name="message">The line text.</param>
        public void Info(string message)
        {
            ArgumentNullException.ThrowIfNull(message);
            this.WriteLine(Ansi.Cyan(message));
        }

        /// <summary>
        /// Writes a success line in green.
        /// </summary>
        /// <param name="message">The line text.</param>
        public void Success(string message)
        {
            ArgumentNullException.ThrowIfNull(message);
            this.WriteLine(Ansi.Green(message));
        }

        /// <summary>
        /// Writes a warning line in yellow.
        /// </summary>
        /// <param name="message">The line text.</param>
        public void Warning(string message)
        {
            ArgumentNullException.ThrowIfNull(message);
            this.WriteLine(Ansi.Yellow(message));
        }
    }
}
