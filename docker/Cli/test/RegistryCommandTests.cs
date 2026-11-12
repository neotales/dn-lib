using System.CommandLine;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class RegistryCommandTests
    {
        [Fact]
        public void Login_and_logout_are_top_level_commands()
        {
            RootCommand root = Root();
            ParseResult login = root.Parse(["login", "--help"]);
            ParseResult logout = root.Parse(["logout", "--help"]);

            Assert.Empty(login.Errors);
            Assert.Empty(logout.Errors);
            Assert.Equal("login", login.CommandResult.Command.Name);
            Assert.Equal("logout", logout.CommandResult.Command.Name);
        }

        [Fact]
        public void Login_accepts_server_user_password_and_host()
        {
            ParseResult parsed = Root().Parse(
            [
                "login",
                "ghcr.io",
                "-u",
                "octo",
                "-p",
                "secret",
                "-H",
                "unix:///tmp/docker.sock",
                "--context",
                "remote",
            ]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("login", parsed.CommandResult.Command.Name);
            Assert.Equal("ghcr.io", parsed.GetValue<string>("server"));
            Assert.Equal("octo", parsed.GetValue<string>("--username"));
            Assert.Equal("secret", parsed.GetValue<string>("--password"));
            Assert.Equal(
                "unix:///tmp/docker.sock",
                parsed.GetValue<string>("--host"));
            Assert.Equal("remote", parsed.GetValue<string>("--context"));
        }

        [Fact]
        public void Login_accepts_password_stdin_without_a_password_flag()
        {
            ParseResult parsed = Root().Parse(
                ["login", "--username", "octo", "--password-stdin"]);

            Assert.Empty(parsed.Errors);
            Assert.True(parsed.GetValue<bool>("--password-stdin"));
            Assert.Null(parsed.GetValue<string?>("server"));
        }

        [Fact]
        public void Login_accepts_password_file_and_password_var()
        {
            ParseResult file = Root().Parse(
                ["login", "-u", "octo", "--password-file", "secret.txt"]);
            ParseResult variable = Root().Parse(
                ["login", "-u", "octo", "--password-var", "REGISTRY_PASSWORD"]);

            Assert.Empty(file.Errors);
            Assert.Empty(variable.Errors);
            Assert.Equal("secret.txt", file.GetValue<string>("--password-file"));
            Assert.Equal("REGISTRY_PASSWORD", variable.GetValue<string>("--password-var"));
        }

        [Fact]
        public void Login_rejects_multiple_password_sources()
        {
            ParseResult parsed = Root().Parse(
            [
                "login",
                "-u",
                "octo",
                "--password-file",
                "secret.txt",
                "--password-var",
                "REGISTRY_PASSWORD",
            ]);

            Assert.Contains(
                parsed.Errors,
                error => error.Message.Contains(
                    "mutually exclusive",
                    StringComparison.Ordinal));
        }

        [Fact]
        public void Login_requires_a_username()
        {
            ParseResult parsed = Root().Parse(["login", "-p", "secret"]);

            Assert.Contains(
                parsed.Errors,
                error => error.Message.Contains(
                    "Username is required",
                    StringComparison.Ordinal));
        }

        [Fact]
        public void Login_rejects_both_password_forms()
        {
            ParseResult parsed = Root().Parse(
                ["login", "-u", "octo", "-p", "secret", "--password-stdin"]);

            Assert.Contains(
                parsed.Errors,
                error => error.Message.Contains(
                    "mutually exclusive",
                    StringComparison.Ordinal));
        }

        [Fact]
        public void Logout_accepts_an_optional_server_and_host()
        {
            ParseResult omitted = Root().Parse(["logout"]);
            ParseResult parsed = Root().Parse(
            [
                "logout",
                "-H",
                "unix:///tmp/docker.sock",
                "--context",
                "remote",
                "ghcr.io",
            ]);

            Assert.Empty(omitted.Errors);
            Assert.Empty(parsed.Errors);
            Assert.Equal("logout", parsed.CommandResult.Command.Name);
            Assert.Equal("ghcr.io", parsed.GetValue<string>("server"));
            Assert.Equal(
                "unix:///tmp/docker.sock",
                parsed.GetValue<string>("--host"));
            Assert.Equal("remote", parsed.GetValue<string>("--context"));
        }

        [Fact]
        public void Login_help_mentions_password_stdin()
        {
            StringWriter output = new();
            int code = Root().Parse(["login", "--help"]).Invoke(
                new InvocationConfiguration
                {
                    Output = output,
                    Error = new StringWriter(),
                });

            Assert.Equal(0, code);
            string text = output.ToString();
            Assert.Contains("--password-stdin", text, StringComparison.Ordinal);
            Assert.Contains("--username", text, StringComparison.Ordinal);
            Assert.Contains("-H", text, StringComparison.Ordinal);
        }

        [Fact]
        public void Logout_text_matches_docker_and_notes_a_missing_login()
        {
            StringWriter output = new();
            StringWriter error = new();
            CliConsole console = new(output, error, interactive: false);
            RegistryCommands.WriteLogout(
                console,
                new DockerConfigLogoutResult(
                    "https://index.docker.io/v1/",
                    hadEntry: false,
                    hadHelper: false,
                    warning: null));

            Assert.Equal(
                "Removing login credentials for https://index.docker.io/v1/"
                    + Environment.NewLine,
                output.ToString());
            Assert.Equal(
                "Not logged in to https://index.docker.io/v1/"
                    + Environment.NewLine,
                error.ToString());
        }

        [Fact]
        public void Logout_text_omits_the_not_logged_in_line_when_a_helper_is_set()
        {
            StringWriter output = new();
            StringWriter error = new();
            CliConsole console = new(output, error, interactive: false);
            RegistryCommands.WriteLogout(
                console,
                new DockerConfigLogoutResult(
                    "ghcr.io",
                    hadEntry: false,
                    hadHelper: true,
                    warning: null));

            Assert.Equal(
                "Removing login credentials for ghcr.io" + Environment.NewLine,
                output.ToString());
            Assert.Equal(string.Empty, error.ToString());
        }

        private static RootCommand Root()
        {
            RootCommand root = new("ndocker");
            RegistryCommands.AddTo(root);
            return root;
        }
    }
}
