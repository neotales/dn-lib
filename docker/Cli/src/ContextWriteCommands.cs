using System.CommandLine;

using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Context create, update, remove, use, export, and import commands.
    /// </summary>
    public static class ContextWriteCommands
    {
        /// <summary>
        /// Adds context write commands to the existing <c>context</c> command.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            Command context = FindContextCommand(root);
            context.Subcommands.Add(CreateCommand());
            context.Subcommands.Add(UpdateCommand());
            context.Subcommands.Add(RemoveCommand());
            context.Subcommands.Add(UseCommand());
            context.Subcommands.Add(ExportCommand());
            context.Subcommands.Add(ImportCommand());
        }

        private static Command CreateCommand()
        {
            Command command = new(
                "create",
                "Create a Docker context.");
            Argument<string> name = NameArgument();
            Option<string?> description = DescriptionOption();
            Option<string?> from = new("--from")
            {
                Description = "Create the context from a named context.",
            };
            Option<List<string>> docker = DockerOption();
            command.Arguments.Add(name);
            command.Options.Add(description);
            command.Options.Add(from);
            command.Options.Add(docker);
            Handle(
                command,
                (parseResult, console) =>
                {
                    DockerEndpointFields endpoint = ReadDocker(parseResult, docker);
                    string contextName = parseResult.GetRequiredValue(name);
                    DockerContextStore.Create(
                        contextName,
                        endpoint.Host,
                        OptionalText(parseResult, description),
                        endpoint.SkipTlsVerify ?? false,
                        parseResult.GetValue(from),
                        endpoint.ToTlsFiles());
                    console.WriteLine(contextName);
                    return 0;
                });
            return command;
        }

        private static Command UpdateCommand()
        {
            Command command = new(
                "update",
                "Update a Docker context.");
            Argument<string> name = NameArgument();
            Option<string?> description = DescriptionOption();
            Option<List<string>> docker = DockerOption();
            command.Arguments.Add(name);
            command.Options.Add(description);
            command.Options.Add(docker);
            Handle(
                command,
                (parseResult, console) =>
                {
                    DockerEndpointFields endpoint = ReadDocker(parseResult, docker);
                    string contextName = parseResult.GetRequiredValue(name);
                    DockerContextStore.Update(
                        name: contextName,
                        endpoint: endpoint.Host,
                        description: OptionalText(parseResult, description),
                        tls: endpoint.ToTlsFiles(),
                        skipTlsVerify: endpoint.SkipTlsVerify);
                    console.WriteLine(contextName);
                    return 0;
                });
            return command;
        }

        private static Command RemoveCommand()
        {
            Command command = new(
                "rm",
                "Remove one or more Docker contexts.");
            command.Aliases.Add("remove");
            Argument<string[]> names = new("context")
            {
                Description = "Context names to remove.",
                Arity = ArgumentArity.OneOrMore,
            };
            command.Arguments.Add(names);
            Handle(
                command,
                (parseResult, console) =>
                {
                    int failures = 0;
                    foreach (string contextName in parseResult.GetRequiredValue(names))
                    {
                        try
                        {
                            DockerContextStore.Remove(contextName);
                            console.WriteLine(contextName);
                        }
                        catch (Exception exception)
                        {
                            console.Error(CliFailures.Describe(exception));
                            failures++;
                        }
                    }

                    return failures == 0 ? 0 : 1;
                });
            return command;
        }

        private static Command UseCommand()
        {
            Command command = new(
                "use",
                "Set the current Docker context.");
            Argument<string> name = NameArgument();
            command.Arguments.Add(name);
            Handle(
                command,
                (parseResult, console) =>
                {
                    string contextName = parseResult.GetRequiredValue(name);
                    DockerContextStore.Use(contextName);
                    console.WriteLine(
                        "Current context is now \"" + contextName + "\"");
                    return 0;
                });
            return command;
        }

        private static Command ExportCommand()
        {
            Command command = new(
                "export",
                "Export a Docker context as a tar archive.");
            Argument<string> name = NameArgument();
            Option<string?> output = new("--output", "-o")
            {
                Description = "Write the archive to a file instead of stdout.",
            };
            command.Arguments.Add(name);
            command.Options.Add(output);
            Handle(
                command,
                (parseResult, _) =>
                {
                    WriteArchive(
                        parseResult.GetRequiredValue(name),
                        parseResult.GetValue(output));
                    return 0;
                });
            return command;
        }

        private static Command ImportCommand()
        {
            Command command = new(
                "import",
                "Import a Docker context from a tar or zip archive.");
            Argument<string> name = NameArgument();
            Argument<string> file = new("file")
            {
                Description = "Context archive to import.",
            };
            command.Arguments.Add(name);
            command.Arguments.Add(file);
            Handle(
                command,
                (parseResult, console) =>
                {
                    string contextName = parseResult.GetRequiredValue(name);
                    string path = parseResult.GetRequiredValue(file);
                    if (!File.Exists(path))
                    {
                        throw new DockerConfigurationException(
                            $"Docker context archive '{path}' was not found.");
                    }

                    using FileStream archive = new(
                        path,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read);
                    DockerContextStore.Import(contextName, archive);
                    console.WriteLine(contextName);
                    return 0;
                });
            return command;
        }

        private static void Handle(
            Command command,
            Func<ParseResult, CliConsole, int> action)
        {
            command.SetAction((ParseResult parseResult) =>
            {
                CliInvocation.Apply(parseResult);
                InvocationConfiguration configuration =
                    parseResult.InvocationConfiguration;
                CliConsole console = CliConsole.Create(
                    configuration.Output,
                    configuration.Error);
                try
                {
                    return action(parseResult, console);
                }
                catch (Exception exception)
                {
                    console.Error(CliFailures.Describe(exception));
                    return 1;
                }
            });
        }

        private static Command FindContextCommand(RootCommand root)
        {
            foreach (Command command in root.Subcommands)
            {
                if (string.Equals(
                    command.Name,
                    "context",
                    StringComparison.Ordinal))
                {
                    return command;
                }
            }

            Command created = new("context", "Manage Docker contexts.");
            root.Subcommands.Add(created);
            return created;
        }

        private static Argument<string> NameArgument()
        {
            return new Argument<string>("context")
            {
                Description = "Context name.",
            };
        }

        private static Option<string?> DescriptionOption()
        {
            return new Option<string?>("--description")
            {
                Description = "Description of the context.",
            };
        }

        private static Option<List<string>> DockerOption()
        {
            return new Option<List<string>>("--docker")
            {
                Description =
                    "Docker endpoint as KEY=VALUE. "
                    + "Keys: host or endpoint, ca, cert, key, skip-tls-verify.",
                Arity = ArgumentArity.OneOrMore,
            };
        }

        private static string? OptionalText(
            ParseResult parseResult,
            Option<string?> option)
        {
            if (parseResult.GetResult(option) is null)
                return null;

            return parseResult.GetValue(option);
        }

        private static DockerEndpointFields ReadDocker(
            ParseResult parseResult,
            Option<List<string>> option)
        {
            List<string>? values = parseResult.GetValue(option);
            string? host = null;
            string? ca = null;
            string? cert = null;
            string? key = null;
            bool? skip = null;
            if (values is null)
                return new DockerEndpointFields(host, ca, cert, key, skip);

            foreach (string value in values)
            {
                foreach (string pair in value.Split(','))
                    ApplyDockerPair(pair, ref host, ref ca, ref cert, ref key, ref skip);
            }

            return new DockerEndpointFields(host, ca, cert, key, skip);
        }

        private static void ApplyDockerPair(
            string pair,
            ref string? host,
            ref string? ca,
            ref string? cert,
            ref string? key,
            ref bool? skip)
        {
            if (pair.Length == 0)
            {
                throw new DockerConfigurationException(
                    "Docker endpoint value is missing a KEY=VALUE pair.");
            }

            int split = pair.IndexOf('=', StringComparison.Ordinal);
            if (split <= 0)
            {
                throw new DockerConfigurationException(
                    $"Docker endpoint '{pair}' must use KEY=VALUE.");
            }

            string itemKey = pair[..split];
            string itemValue = pair[(split + 1)..];
            if (itemKey is "host" or "endpoint")
            {
                host = itemValue;
                return;
            }

            if (itemKey == "ca")
            {
                ca = itemValue;
                return;
            }

            if (itemKey == "cert")
            {
                cert = itemValue;
                return;
            }

            if (itemKey == "key")
            {
                key = itemValue;
                return;
            }

            if (itemKey == "skip-tls-verify")
            {
                skip = ParseBool(itemValue);
                return;
            }

            throw new DockerConfigurationException(
                $"unrecognized config key: {itemKey}");
        }

        private static bool ParseBool(string text)
        {
            if (text is "1" or "t" or "T" or "true" or "TRUE" or "True")
                return true;

            if (text is "0" or "f" or "F" or "false" or "FALSE" or "False")
                return false;

            throw new DockerConfigurationException(
                $"skip-tls-verify: parsing \"{text}\": invalid syntax");
        }

        private static void WriteArchive(string name, string? output)
        {
            if (string.IsNullOrWhiteSpace(output) || output == "-")
            {
                using Stream stdout = System.Console.OpenStandardOutput();
                DockerContextStore.Export(name, stdout);
                return;
            }

            string destination = Path.GetFullPath(output);
            string temporary = destination + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream archive = new(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    DockerContextStore.Export(name, archive);
                    archive.Flush();
                }

                File.Move(temporary, destination, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        private readonly record struct DockerEndpointFields(
            string? Host,
            string? CaFile,
            string? CertificateFile,
            string? KeyFile,
            bool? SkipTlsVerify)
        {
            public DockerContextTlsFiles? ToTlsFiles()
            {
                if (this.CaFile is null
                    && this.CertificateFile is null
                    && this.KeyFile is null)
                {
                    return null;
                }

                return new DockerContextTlsFiles(
                    this.CaFile,
                    this.CertificateFile,
                    this.KeyFile);
            }
        }
    }
}
