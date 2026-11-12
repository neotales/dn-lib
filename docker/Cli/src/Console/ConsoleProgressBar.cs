namespace Neotales.Docker.Cli.Console
{
    /// <summary>
    /// A caller-driven progress bar. Interactive mode rewrites one line.
    /// Non-interactive mode prints a line when the 10% bucket or label changes.
    /// </summary>
    public sealed class ConsoleProgressBar
    {
        private readonly CliConsole console;
        private readonly int width;
        private int lastLength;
        private int? lastBucket;
        private string? lastLabel;
        private int mark;
        private bool completed;

        private static int Percent(double fraction)
        {
            if (!double.IsFinite(fraction))
                return 0;

            double clamped = Math.Clamp(fraction, 0d, 1d);
            return (int)Math.Round(clamped * 100d, MidpointRounding.AwayFromZero);
        }

        private static int PercentBucket(double? fraction)
        {
            if (fraction is null)
                return -1;

            return Percent(fraction.Value) / 10;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ConsoleProgressBar"/> class.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="width">The number of characters inside the bar.</param>
        public ConsoleProgressBar(CliConsole console, int width = 24)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);

            this.console = console;
            this.width = width;
        }

        /// <summary>
        /// Renders the current progress. <paramref name="fraction"/> is from 0 to
        /// 1, or <see langword="null"/> for an indeterminate mark.
        /// </summary>
        /// <param name="label">The task name.</param>
        /// <param name="fraction">Completed fraction, or <see langword="null"/>.</param>
        /// <param name="detail">Optional trailing detail. Omitted when empty.</param>
        public void Report(string label, double? fraction, string? detail)
        {
            ArgumentNullException.ThrowIfNull(label);
            if (this.completed)
                return;

            int bucket = PercentBucket(fraction);
            if (!this.console.Interactive
                && this.lastBucket == bucket
                && this.lastLabel == label)
                return;

            string line = this.Format(label, fraction, detail, complete: false);
            this.lastBucket = bucket;
            this.lastLabel = label;
            if (this.console.Interactive)
                this.WriteInPlace(line, newline: false);
            else
                this.console.Out.WriteLine(line);
        }

        /// <summary>
        /// Ends an in-place progress line without marking the task complete.
        /// </summary>
        public void Stop()
        {
            if (this.completed)
                return;

            this.completed = true;
            if (!this.console.Interactive || this.lastLength == 0)
                return;

            this.console.Out.WriteLine();
            this.lastLength = 0;
            this.console.Out.Flush();
        }

        /// <summary>
        /// Prints a full bar and finishes the line. A second call does nothing.
        /// </summary>
        /// <param name="label">The task name shown on the final line.</param>
        public void Complete(string label)
        {
            ArgumentNullException.ThrowIfNull(label);
            if (this.completed)
                return;

            this.completed = true;
            string line = this.Format(label, 1d, null, complete: true);
            if (this.console.Interactive)
                this.WriteInPlace(line, newline: true);
            else
                this.console.Out.WriteLine(line);
        }

        private string Format(
            string label,
            double? fraction,
            string? detail,
            bool complete)
        {
            string bar;
            string percent;
            if (complete)
            {
                bar = this.FilledBar(1d);
                percent = "100%";
            }
            else if (fraction is null)
            {
                bar = this.IndeterminateBar();
                percent = "?";
            }
            else
            {
                bar = this.FilledBar(fraction.Value);
                percent = $"{Percent(fraction.Value)}%";
            }

            if (string.IsNullOrEmpty(detail))
                return $"{bar} {percent} {label}";

            return $"{bar} {percent} {label} {detail}";
        }

        private string FilledBar(double fraction)
        {
            int filled = 0;
            if (double.IsFinite(fraction))
            {
                double clamped = Math.Clamp(fraction, 0d, 1d);
                filled = (int)Math.Round(
                    clamped * this.width,
                    MidpointRounding.AwayFromZero);
            }

            if (filled < 0)
                filled = 0;
            if (filled > this.width)
                filled = this.width;

            string gaps = new('-', this.width - filled);
            if (filled == 0)
                return $"[{gaps}]";

            string marks = Ansi.Green(new string('#', filled));
            return $"[{marks}{gaps}]";
        }

        private string IndeterminateBar()
        {
            int index = this.mark % this.width;
            this.mark++;
            string gaps = new('-', this.width);
            string body = gaps.Remove(index, 1).Insert(index, "#");
            return $"[{body}]";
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
