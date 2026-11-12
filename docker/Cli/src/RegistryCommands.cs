using System.CommandLine;

using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Registry login and logout commands for ndocker.
    /// </summary>
    public static class RegistryCommands
    {
        /// <summary>
        /// Adds <c>login</c> and <c>logout</c> to <paramref name="root"/>.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            root.Subcommands.Add(LoginCommand());
            root.Subcommands.Add(LogoutCommand());
        }

        /// <summary>
        /// Writes the docker logout lines for <paramref name="result"/>.
        /// </summary>
        /// <param name="console">The console that receives the lines.</param>
        /// <param name="result">The config logout result.</param>
        internal static void WriteLogout(
            CliConsole console,
            DockerConfigLogoutResult result)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(result);
            console.WriteLine(
                "Removing login credentials for " + result.Server);
            if (!string.IsNullOrWhiteSpace(result.Warning))
            {
                console.WriteError(
                    "WARNING: could not erase credentials: " + result.Warning);
            }

            if (!result.HadEntry && !result.HadHelper)
                console.WriteError("Not logged in to " + result.Server);
        }

        private static Command LoginCommand()
        {
            Command command = new("login", "Log in to a registry.");
            Argument<string?> server = ServerArgument();
            Option<string?> username = new("--username", "-u")
            {
                Description = "Username.",
            };
            Option<string?> password = new("--password", "-p")
            {
                Description = "Password.",
            };
            Option<bool> passwordStdin = new("--password-stdin")
            {
                Description = "Read the password from stdin.",
            };
            Option<string?> passwordFile = new("--password-file")
            {
                Description = "Read the password from a file.",
            };
            Option<string?> passwordVar = new("--password-var")
            {
                Description = "Read the password from an environment variable.",
            };
            command.Arguments.Add(server);
            command.Options.Add(username);
            command.Options.Add(password);
            command.Options.Add(passwordStdin);
            command.Options.Add(passwordFile);
            command.Options.Add(passwordVar);
            command.Validators.Add(result =>
            {
                string? error = LoginError(
                    result.GetValue(username),
                    result.GetValue(password),
                    result.GetValue(passwordStdin),
                    result.GetValue(passwordFile),
                    result.GetValue(passwordVar));
                if (error is not null)
                    result.AddError(error);
            });
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    LoginAsync(
                        parseResult,
                        host,
                        context,
                        server,
                        username,
                        password,
                        passwordStdin,
                        passwordFile,
                        passwordVar,
                        cancellationToken));
            return command;
        }

        private static Command LogoutCommand()
        {
            Command command = new("logout", "Log out from a registry.");
            Argument<string?> server = ServerArgument();
            command.Arguments.Add(server);
            Handle(
                command,
                (parseResult, _, _, _) =>
                    Task.FromResult(Logout(parseResult, server)));
            return command;
        }

        private static async Task<int> LoginAsync(
            ParseResult parseResult,
            string? host,
            string? context,
            Argument<string?> server,
            Option<string?> username,
            Option<string?> password,
            Option<bool> passwordStdin,
            Option<string?> passwordFile,
            Option<string?> passwordVar,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            string? user = parseResult.GetValue(username);
            string? secret = parseResult.GetValue(password);
            bool fromStdin = parseResult.GetValue(passwordStdin);
            string? file = parseResult.GetValue(passwordFile);
            string? variable = parseResult.GetValue(passwordVar);
            string? error = LoginError(user, secret, fromStdin, file, variable);
            if (error is not null)
            {
                console.Error(error);
                return 1;
            }

            if (fromStdin)
            {
                string? line = System.Console.In.ReadLine();
                if (line is null)
                {
                    console.Error("Password is required on stdin.");
                    return 1;
                }

                secret = line;
            }
            else if (file is not null)
            {
                try
                {
                    secret = File.ReadAllText(file).TrimEnd('\r', '\n');
                }
                catch (Exception exception) when (
                    exception is IOException
                    or UnauthorizedAccessException
                    or ArgumentException)
                {
                    console.Error($"Could not read password file '{file}': {exception.Message}");
                    return 1;
                }
            }
            else if (variable is not null)
            {
                secret = Environment.GetEnvironmentVariable(variable);
                if (secret is null)
                {
                    console.Error($"Environment variable '{variable}' is not set.");
                    return 1;
                }
            }

            string? registry = parseResult.GetValue(server);
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    RegistryAuthenticationResponse response = await client.System
                        .AuthenticateRegistryAsync(
                            new RegistryAuthentication
                            {
                                Username = user,
                                Password = secret,
                                ServerAddress = DockerConfigCredentials.RegistryKey(
                                    registry),
                            },
                            token)
                        .ConfigureAwait(false);
                    if (!response.Status.Contains(
                        "Login Succeeded",
                        StringComparison.Ordinal))
                    {
                        console.Error(CliFailures.DescribeMessage(response.Status));
                        return 1;
                    }

                    string stored = secret!;
                    if (!string.IsNullOrEmpty(response.IdentityToken))
                        stored = response.IdentityToken;

                    DockerConfigCredentials credentials = new();
                    credentials.Store(registry, user!, stored);
                    console.WriteLine("Login Succeeded");
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static int Logout(
            ParseResult parseResult,
            Argument<string?> server)
        {
            CliConsole console = CliConsole.Create();
            try
            {
                DockerConfigCredentials credentials = new();
                DockerConfigLogoutResult result = credentials.Logout(
                    parseResult.GetValue(server));
                WriteLogout(console, result);
                return 0;
            }
            catch (Exception exception)
            {
                console.Error(FailureText(exception));
                return 1;
            }
        }

        private static string? LoginError(
            string? username,
            string? password,
            bool passwordStdin,
            string? passwordFile,
            string? passwordVar)
        {
            if (string.IsNullOrWhiteSpace(username))
                return "Username is required. Pass --username or -u.";

            int sources = 0;
            if (password is not null)
                sources++;
            if (passwordStdin)
                sources++;
            if (passwordFile is not null)
                sources++;
            if (passwordVar is not null)
                sources++;
            if (sources > 1)
            {
                return "Password options are mutually exclusive: use one of "
                    + "--password, --password-stdin, --password-file, or "
                    + "--password-var.";
            }

            if (sources == 0)
            {
                return "Password is required. Pass --password, -p, "
                    + "--password-stdin, --password-file, or --password-var.";
            }

            return null;
        }

        private static async Task<int> RunAsync(
            CliConsole console,
            string? host,
            string? context,
            Func<DockerClient, CancellationToken, Task<int>> action,
            CancellationToken cancellationToken)
        {
            try
            {
                using DockerClient client = DockerClients.Create(host, context);
                return await action(client, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                console.Error(FailureText(exception));
                return 1;
            }
        }

        private static string FailureText(Exception exception)
            => CliFailures.Describe(exception);

        private static void Handle(
            Command command,
            Func<ParseResult, string?, string?, CancellationToken, Task<int>> action)
        {
            Option<string?> host = CreateHostOption();
            Option<string?> context = CreateContextOption();
            command.Options.Add(host);
            command.Options.Add(context);
            command.SetAction(
                async (ParseResult parseResult, CancellationToken cancellationToken) =>
                {
                    CliInvocation.Apply(parseResult);
                    return await action(
                        parseResult,
                        parseResult.GetValue(host),
                        parseResult.GetValue(context),
                        cancellationToken).ConfigureAwait(false);
                });
        }

        private static Argument<string?> ServerArgument()
        {
            return new Argument<string?>("server")
            {
                Description = "Registry server. Defaults to Docker Hub.",
                Arity = ArgumentArity.ZeroOrOne,
            };
        }

        private static Option<string?> CreateHostOption()
        {
            return new Option<string?>("--host", "-H")
            {
                Description = "Daemon socket to connect to.",
            };
        }

        private static Option<string?> CreateContextOption()
        {
            return new Option<string?>("--context")
            {
                Description = "Docker context name.",
            };
        }
    }
}
