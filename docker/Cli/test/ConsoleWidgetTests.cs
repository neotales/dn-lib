using System.Text;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;
using Neotales.Docker.Cli.Exec;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ConsoleWidgetTests
    {
        [Fact]
        public void Tick_and_stop_include_carriage_return_and_final_message()
        {
            StringWriter output = new();
            CliConsole console = CliConsole.Create(output, interactive: true);
            ConsoleSpinner spinner = new(console, "working");

            spinner.Tick();
            spinner.Tick();
            spinner.Stop("finished");
            spinner.Stop("finished");

            string text = output.ToString();
            Assert.Contains("\r", text);
            Assert.Contains("finished", text);
            Assert.Equal(1, text.Split("finished").Length - 1);
        }

        [Fact]
        public void Noninteractive_spinner_writes_the_label_once()
        {
            StringWriter output = new();
            CliConsole console = CliConsole.Create(output, interactive: false);
            ConsoleSpinner spinner = new(console, "working");

            spinner.Tick();
            spinner.Tick();
            spinner.Tick();
            spinner.Stop();

            Assert.Equal($"working{Environment.NewLine}", output.ToString());
        }

        [Fact]
        public void Report_renders_percent_and_bar()
        {
            StringWriter output = new();
            CliConsole console = CliConsole.Create(output, interactive: true);
            ConsoleProgressBar bar = new(console);

            bar.Report("pull", 0.4, "layer");

            string text = output.ToString();
            Assert.Contains("40", text);
            Assert.Contains("[", text);
            Assert.Contains("#", text);
            Assert.Contains("]", text);
        }

        [Fact]
        public void Complete_prints_one_full_line()
        {
            StringWriter output = new();
            CliConsole console = CliConsole.Create(output, interactive: true);
            ConsoleProgressBar bar = new(console, 8);

            bar.Complete("done");
            bar.Complete("done");

            string text = output.ToString();
            Assert.Equal(1, text.Count(character => character == '\n'));
            Assert.Contains(new string('#', 8), text);
            Assert.Contains("done", text);
        }

        [Fact]
        public async Task RunAsync_writes_the_label_and_the_final_line()
        {
            StringWriter output = new();
            CliConsole console = CliConsole.Create(output, interactive: false);
            using ConsoleSpinner spinner = new(console, "working");

            await spinner.RunAsync(
                _ => Task.CompletedTask,
                "done",
                CancellationToken.None);

            Assert.Equal(
                $"working{Environment.NewLine}done{Environment.NewLine}",
                output.ToString());
        }

        [Fact]
        public void Fraction_reads_a_byte_pair()
        {
            double? fraction = ProgressText.Fraction(
                "[==> ]  1.5kB/3kB",
                "Downloading");

            Assert.Equal(0.5, fraction);
        }

        [Fact]
        public void Fraction_is_null_without_a_pair()
        {
            Assert.Null(ProgressText.Fraction("Pulling fs layer", null));
        }

        [Fact]
        public void Raw_mode_rejects_a_bad_descriptor()
        {
            Assert.Null(TerminalRawMode.TryEnable(-1));
            if (OperatingSystem.IsLinux())
                Assert.Equal(60, TerminalRawMode.NativeSize);
        }

        [Fact]
        public async Task Copy_splits_multiplexed_output_and_forwards_input()
        {
            TaskCompletionSource wrote = new(
                TaskCreationOptions.RunContinuationsAsynchronously);
            ScriptedPipe pipe = new(wrote);
            await using DockerAttachment session = new(
                pipe,
                multiplexed: true);
            MemoryStream output = new();
            MemoryStream error = new();
            MemoryStream input = new(Encoding.UTF8.GetBytes("hi"));

            await AttachedCopy.CopyAsync(
                session,
                input,
                output,
                error,
                CancellationToken.None);

            Assert.Equal("out", Encoding.UTF8.GetString(output.ToArray()));
            Assert.Equal("err", Encoding.UTF8.GetString(error.ToArray()));
            Assert.Equal("hi", Encoding.UTF8.GetString(pipe.Written.ToArray()));
        }

        private sealed class ScriptedPipe : Stream
        {
            private readonly TaskCompletionSource wrote;
            private readonly byte[] inbound;
            private int offset;
            private bool released;

            public ScriptedPipe(TaskCompletionSource wrote)
            {
                this.wrote = wrote;
                byte[] stdout = Frame(1, "out");
                byte[] stderr = Frame(2, "err");
                this.inbound = new byte[stdout.Length + stderr.Length];
                stdout.CopyTo(this.inbound, 0);
                stderr.CopyTo(this.inbound, stdout.Length);
            }

            public MemoryStream Written { get; } = new MemoryStream();

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => true;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
            }

            public override int Read(byte[] buffer, int offset, int count)
                => throw new NotSupportedException();

            public override long Seek(long offset, SeekOrigin origin)
                => throw new NotSupportedException();

            public override void SetLength(long value)
                => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count)
                => this.Written.Write(buffer, offset, count);

            public override async ValueTask<int> ReadAsync(
                Memory<byte> buffer,
                CancellationToken cancellationToken = default)
            {
                if (!this.released)
                {
                    await this.wrote.Task.WaitAsync(cancellationToken);
                    this.released = true;
                }

                int count = Math.Min(buffer.Length, this.inbound.Length - this.offset);
                if (count <= 0)
                    return 0;

                this.inbound.AsSpan(this.offset, count).CopyTo(buffer.Span);
                this.offset += count;
                return count;
            }

            public override ValueTask WriteAsync(
                ReadOnlyMemory<byte> buffer,
                CancellationToken cancellationToken = default)
            {
                this.Written.Write(buffer.Span);
                this.wrote.TrySetResult();
                return ValueTask.CompletedTask;
            }

            private static byte[] Frame(byte stream, string text)
            {
                byte[] payload = Encoding.UTF8.GetBytes(text);
                byte[] frame = new byte[8 + payload.Length];
                frame[0] = stream;
                frame[7] = (byte)payload.Length;
                payload.CopyTo(frame.AsSpan(8));
                return frame;
            }
        }
    }
}
