using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class EngineCommandTests
    {
        [Fact]
        public void Root_help_parses_without_throwing()
        {
            ParseResult parsed = Program.CreateRoot().Parse(["--help"]);
            int code = InvokeQuiet(parsed);
            Assert.Equal(0, code);
        }

        [Fact]
        public void Version_help_exits_zero()
        {
            ParseResult parsed = Program.CreateRoot().Parse(["version", "--help"]);
            int code = InvokeQuiet(parsed);
            Assert.Equal(0, code);
        }

        [Fact]
        public void Pull_without_an_image_fails()
        {
            StringWriter output = new();
            StringWriter error = new();
            ParseResult parsed = Program.CreateRoot().Parse(["pull"]);
            int code = parsed.Invoke(new InvocationConfiguration
            {
                Output = output,
                Error = error,
            });

            string visible = Shown(parsed, output.ToString(), error.ToString());
            Assert.True(code != 0 || parsed.Errors.Count > 0);
            Assert.False(string.IsNullOrWhiteSpace(visible));
        }

        [Fact]
        public void Exec_bundles_interactive_tty_flags()
        {
            ParseResult parsed = Program.CreateRoot().Parse(
                ["exec", "-it", "web", "sh"]);
            string tokens = string.Join(
                ",",
                parsed.Tokens.Select(token => $"{token.Type}:{token.Value}"));

            Assert.Empty(parsed.Errors);
            Assert.Equal("exec", parsed.CommandResult.Command.Name);
            Assert.Contains("Option:-i", tokens, StringComparison.Ordinal);
            Assert.Contains("Option:-t", tokens, StringComparison.Ordinal);
            Assert.Contains("Argument:web", tokens, StringComparison.Ordinal);
            Assert.Contains("Argument:sh", tokens, StringComparison.Ordinal);
        }

        [Fact]
        public void Inspect_help_exits_zero()
        {
            ParseResult parsed = Program.CreateRoot().Parse(["inspect", "--help"]);
            int code = InvokeQuiet(parsed);
            Assert.Equal(0, code);
        }

        [Fact]
        public void Inspect_task_help_exits_zero()
        {
            ParseResult parsed = Program.CreateRoot().Parse(
                ["inspect", "task", "--help"]);
            int code = InvokeQuiet(parsed);
            Assert.Equal(0, code);
        }

        [Fact]
        public void Inspect_task_accepts_host_context_and_id()
        {
            ParseResult parsed = Program.CreateRoot().Parse(
            [
                "inspect",
                "task",
                "-H",
                "unix:///tmp/docker.sock",
                "--context",
                "remote",
                "task-1",
            ]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("task", parsed.CommandResult.Command.Name);
            Assert.Equal("task-1", parsed.GetValue<string>("task"));
        }

        [Fact]
        public void Create_rejects_a_relative_host()
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(
                () => DockerClients.Create("relative-host", "unused-context"));

            Assert.Equal("host", exception.ParamName);
            Assert.Contains("absolute", exception.Message);
        }

        private static int InvokeQuiet(ParseResult parsed)
        {
            return parsed.Invoke(new InvocationConfiguration
            {
                Output = new StringWriter(),
                Error = new StringWriter(),
            });
        }

        private static string Shown(
            ParseResult parsed,
            string output,
            string error)
        {
            StringBuilder builder = new();
            builder.Append(output);
            builder.Append(error);
            foreach (ParseError item in parsed.Errors)
                builder.AppendLine(item.Message);

            return builder.ToString();
        }
    }
}
