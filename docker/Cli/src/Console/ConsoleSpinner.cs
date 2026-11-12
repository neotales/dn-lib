namespace Neotales.Docker.Cli.Console
{
    /// <summary>
    /// A caller-ticked spinner. Interactive mode rewrites one line; otherwise the
    /// label is printed once.
    /// </summary>
    public sealed class ConsoleSpinner : IDisposable
    {
        private static readonly char[] frames = ['|', '/', '-', '\\'];

        private readonly CliConsole console;
        private string label;
        private int frame;
        private int lastLength;
        private bool stopped;
        private string? printed;

        /// <summary>
        /// Initializes a new instance of the <see cref="ConsoleSpinner"/> class.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="label">The status text shown beside the spinner.</param>
        public ConsoleSpinner(CliConsole console, string label)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(label);
            this.console = console;
            this.label = label;
        }

        /// <summary>
        /// Advances one frame. When the console is not interactive, writes the
        /// label once until <see cref="SetLabel"/> changes it.
        /// </summary>
        public void Tick()
        {
            if (this.stopped)
                return;

            if (!this.console.Interactive)
            {
                if (this.printed == this.label)
                    return;

                this.console.Out.WriteLine(this.label);
                this.printed = this.label;
                return;
            }

            char current = frames[this.frame];
            this.frame = (this.frame + 1) % frames.Length;
            string line = $"{Ansi.Bold(current.ToString())} {this.label}";
            this.WriteInPlace(line, newline: false);
        }

        /// <summary>
        /// Replaces the status text used by the next <see cref="Tick"/>.
        /// </summary>
        /// <param name="label">The new status text.</param>
        public void SetLabel(string label)
        {
            ArgumentNullException.ThrowIfNull(label);
            this.label = label;
        }

        /// <summary>
        /// Finishes the current line. A second call does nothing.
        /// </summary>
        /// <param name="finalMessage">
        /// Text to print instead of the label. When omitted, the label is used.
        /// </param>
        public void Stop(string? finalMessage = null)
        {
            if (this.stopped)
                return;

            this.stopped = true;
            if (!this.console.Interactive)
            {
                if (finalMessage is not null)
                {
                    this.console.Out.WriteLine(finalMessage);
                    return;
                }

                if (this.printed != this.label)
                    this.console.Out.WriteLine(this.label);

                return;
            }

            string text = finalMessage ?? this.label;
            this.WriteInPlace(text, newline: true);
        }

        /// <summary>
        /// Ticks until <paramref name="action"/> finishes, then stops with
        /// <paramref name="done"/>.
        /// </summary>
        /// <param name="action">The work to wait for.</param>
        /// <param name="done">The final status line.</param>
        /// <param name="cancellationToken">A token that cancels the wait.</param>
        /// <returns>A task that completes when the work and the final line are done.</returns>
        public async Task RunAsync(
            Func<CancellationToken, Task> action,
            string done,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(action);
            ArgumentNullException.ThrowIfNull(done);
            this.Tick();
            using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(100));
            Task work = action(cancellationToken);
            try
            {
                while (true)
                {
                    Task<bool> tick = timer.WaitForNextTickAsync(cancellationToken).AsTask();
                    if (await Task.WhenAny(work, tick).ConfigureAwait(false) == work)
                        break;

                    if (!await tick.ConfigureAwait(false))
                        break;

                    this.Tick();
                }

                await work.ConfigureAwait(false);
                this.Stop(done);
            }
            catch
            {
                this.Stop();
                throw;
            }
        }

        /// <summary>
        /// Stops the spinner.
        /// </summary>
        public void Dispose()
        {
            this.Stop();
        }

        private void WriteInPlace(string text, bool newline)
        {
            TextWriter writer = this.console.Out;
            writer.Write('\r');
            writer.Write(text);
            if (text.Length < this.lastLength)
                writer.Write(new string(' ', this.lastLength - text.Length));

            this.lastLength = text.Length;
            if (newline)
            {
                writer.WriteLine();
                this.lastLength = 0;
            }

            writer.Flush();
        }
    }
}
