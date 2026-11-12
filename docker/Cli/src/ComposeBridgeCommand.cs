using System.CommandLine;

using Neotales.Docker.Cli.Console;
using Neotales.Docker.Compose;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Converts a Compose file into the neotales.compose/v1 ComposeBridge
    /// model. This command is not wired into <c>compose</c>.
    /// </summary>
    public static class ComposeBridgeCommand
    {
        private static readonly string[] defaultFileNames =
        [
            "compose.yaml",
            "compose.yml",
            "docker-compose.yaml",
            "docker-compose.yml",
        ];

        /// <summary>
        /// Creates the <c>bridge</c> command. <c>bridge convert</c> prints
        /// the model. Flags are <c>--file</c>/<c>-f</c>,
        /// <c>--project-name</c>, <c>--project-directory</c>, and
        /// <c>--format</c>.
        /// </summary>
        /// <returns>The bridge command.</returns>
        public static Command Create()
        {
            const string description =
                "Convert a Compose file into the neotales.compose/v1 "
                + "ComposeBridge model.";
            Command command = new("bridge", description);
            command.Subcommands.Add(ConvertCommand());
            return command;
        }

        private static Command ConvertCommand()
        {
            const string description =
                "Print the bridge model as indented JSON or YAML. "
                + "The model is not a Kubernetes manifest.";
            Command command = new("convert", description);
            Option<string[]> files = new("--file", "-f")
            {
                Description =
                    "Compose file. Repeat to merge files. "
                    + "The default is the first existing compose.yaml, "
                    + "compose.yml, docker-compose.yaml, or "
                    + "docker-compose.yml.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            Option<string?> projectName = new(
                "--project-name",
                "-p")
            {
                Description = "Compose project name.",
            };
            Option<string?> projectDirectory = new(
                "--project-directory")
            {
                Description =
                    "Base directory for relative compose files.",
            };
            Option<string> format = new("--format")
            {
                Description = "Output format: json or yaml. The default is json.",
                DefaultValueFactory = _ => "json",
            };
            format.AcceptOnlyFromAmong("json", "yaml");
            command.Options.Add(files);
            command.Options.Add(projectName);
            command.Options.Add(projectDirectory);
            command.Options.Add(format);
            Handle(
                command,
                (parseResult, console) =>
                {
                    ComposeBridgeDocument document = ComposeBridge.Convert(
                        LoadDocuments(
                            parseResult.GetValue(projectDirectory),
                            parseResult.GetValue(files)),
                        new ComposeResolveOptions
                        {
                            ProjectName = parseResult.GetValue(projectName),
                        });
                    WriteText(
                        console,
                        Render(document, parseResult.GetValue(format)));
                    return Task.FromResult(0);
                });
            return command;
        }

        private static void Handle(
            Command command,
            Func<ParseResult, CliConsole, Task<int>> action)
        {
            command.SetAction(
                (ParseResult parseResult, CancellationToken _) =>
                {
                    CliInvocation.Apply(parseResult);
                    CliConsole console = ConsoleFor(parseResult);
                    try
                    {
                        return action(parseResult, console);
                    }
                    catch (Exception exception) when (IsReported(exception))
                    {
                        console.Error(CliFailures.Describe(exception));
                        return Task.FromResult(1);
                    }
                });
        }

        private static IReadOnlyList<ComposeDocument> LoadDocuments(
            string? projectDirectory,
            string[]? files)
        {
            string directory = projectDirectory
                ?? Directory.GetCurrentDirectory();
            if (!Directory.Exists(directory))
            {
                throw new DockerConfigurationException(
                    $"Project directory '{directory}' was not found.");
            }

            List<string> paths = [];
            if (files is { Length: > 0 })
            {
                foreach (string file in files)
                {
                    string path = Path.IsPathRooted(file)
                        ? file
                        : Path.GetFullPath(Path.Combine(directory, file));
                    paths.Add(path);
                }
            }
            else
            {
                string? found = FindDefaultFile(directory);
                if (found is null)
                {
                    throw new DockerConfigurationException(
                        "No Compose file was found. Expected compose.yaml, "
                        + "compose.yml, docker-compose.yaml, or "
                        + "docker-compose.yml.");
                }

                paths.Add(found);
            }

            List<ComposeDocument> documents = [];
            foreach (string path in paths)
            {
                if (!File.Exists(path))
                {
                    throw new DockerConfigurationException(
                        $"Compose file '{path}' was not found.");
                }

                documents.Add(
                    ComposeDocument.Parse(File.ReadAllText(path), path));
            }

            return documents;
        }

        private static string? FindDefaultFile(string directory)
        {
            foreach (string name in defaultFileNames)
            {
                string path = Path.Combine(directory, name);
                if (File.Exists(path))
                    return path;
            }

            return null;
        }

        private static string Render(
            ComposeBridgeDocument document,
            string? format)
        {
            string selected = format ?? "json";
            if (selected == "json")
                return document.ToJson();
            if (selected == "yaml")
                return document.ToYaml();

            throw new DockerConfigurationException(
                $"Unknown format '{selected}'. Use json or yaml.");
        }

        private static void WriteText(CliConsole console, string text)
        {
            console.Out.Write(text);
            if (!text.EndsWith('\n'))
                console.Out.WriteLine();
        }

        private static CliConsole ConsoleFor(ParseResult parseResult)
        {
            InvocationConfiguration configuration =
                parseResult.InvocationConfiguration;
            return CliConsole.Create(
                configuration.Output,
                configuration.Error);
        }

        private static bool IsReported(Exception exception)
            => exception is DockerConfigurationException or IOException;
    }
}
