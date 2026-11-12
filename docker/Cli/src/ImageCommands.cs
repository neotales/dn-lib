using System.CommandLine;
using System.Globalization;
using System.Text;

using Neotales.Docker.BuildKit;
using Neotales.Docker.Cli.Console;
using Neotales.Docker.Compose;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Image commands for the ndocker Engine API client.
    /// </summary>
    public static class ImageCommands
    {
        /// <summary>
        /// Adds image commands to <paramref name="root"/>.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            root.Subcommands.Add(BuildCommand());
            root.Subcommands.Add(HistoryCommand());
            root.Subcommands.Add(ImportCommand());
            root.Subcommands.Add(LoadCommand());
            root.Subcommands.Add(PushCommand());
            root.Subcommands.Add(RemoveCommand());
            root.Subcommands.Add(SaveCommand());
            root.Subcommands.Add(TagCommand());
            root.Subcommands.Add(SearchCommand());
        }

        private static Command BuildCommand()
        {
            Command command = new(
                "build",
                "Build an image from a local directory context.");
            Option<string?> file = new("--file", "-f")
            {
                Description = "Dockerfile path relative to the build context.",
            };
            Option<string?> tag = new("--tag", "-t")
            {
                Description = "Name and optional tag for the built image.",
            };
            Option<string?> target = new("--target")
            {
                Description = "Target build stage.",
            };
            Option<string?> platform = new("--platform")
            {
                Description = "Target platform.",
            };
            Option<bool> noCache = new("--no-cache")
            {
                Description = "Do not use the build cache.",
            };
            Option<bool> pull = new("--pull")
            {
                Description = "Always attempt to pull newer base images.",
            };
            Option<bool> remove = new("--rm")
            {
                DefaultValueFactory = _ => true,
                Description = "Compatibility flag; BuildKit does not create intermediate containers.",
            };
            Option<bool> forceRemove = new("--force-rm")
            {
                Description = "Compatibility flag; BuildKit does not create intermediate containers.",
            };
            Option<bool> quiet = new("--quiet", "-q")
            {
                Description = "Suppress build output.",
            };
            Option<string[]> buildArguments = new("--build-arg")
            {
                Arity = ArgumentArity.OneOrMore,
                Description = "Build argument in KEY=VALUE form; may be repeated.",
            };
            Option<string[]> labels = new("--label")
            {
                Arity = ArgumentArity.OneOrMore,
                Description = "Image label in KEY=VALUE form; may be repeated.",
            };
            Option<string[]> cacheFrom = new("--cache-from")
            {
                Arity = ArgumentArity.OneOrMore,
                Description = "External cache source; may be repeated.",
            };
            Argument<string> context = new("context")
            {
                Description = "Local build context directory.",
            };
            command.Options.Add(file);
            command.Options.Add(tag);
            command.Options.Add(target);
            command.Options.Add(platform);
            command.Options.Add(noCache);
            command.Options.Add(pull);
            command.Options.Add(remove);
            command.Options.Add(forceRemove);
            command.Options.Add(quiet);
            command.Options.Add(buildArguments);
            command.Options.Add(labels);
            command.Options.Add(cacheFrom);
            command.Arguments.Add(context);
            Handle(
                command,
                (parseResult, host, dockerContext, cancellationToken) =>
                    BuildAsync(
                        host,
                        dockerContext,
                        parseResult.GetRequiredValue(context),
                        parseResult.GetValue(file),
                        parseResult.GetValue(tag),
                        parseResult.GetValue(target),
                        parseResult.GetValue(platform),
                        parseResult.GetValue(noCache),
                        parseResult.GetValue(pull),
                        parseResult.GetValue(remove),
                        parseResult.GetValue(forceRemove),
                        parseResult.GetValue(quiet),
                        parseResult.GetValue(buildArguments),
                        parseResult.GetValue(labels),
                        parseResult.GetValue(cacheFrom),
                        cancellationToken));
            return command;
        }

        private static Command HistoryCommand()
        {
            Command command = new("history", "Show image layer history.");
            Argument<string> image = new("image")
            {
                Description = "Image name or ID.",
            };
            command.Arguments.Add(image);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    HistoryAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(image),
                        cancellationToken));
            return command;
        }

        private static Command ImportCommand()
        {
            Command command = new(
                "import",
                "Import an image from a remote tar archive URL.");
            Argument<string> source = new("source")
            {
                Description = "Remote tar archive URL.",
            };
            Argument<string?> target = new("target")
            {
                Arity = ArgumentArity.ZeroOrOne,
                Description = "Target repository with an optional tag.",
            };
            command.Arguments.Add(source);
            command.Arguments.Add(target);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ImportAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(source),
                        parseResult.GetValue(target),
                        cancellationToken));
            return command;
        }

        private static Command LoadCommand()
        {
            Command command = new("load", "Load an image archive.");
            Option<bool> quiet = new("--quiet", "-q")
            {
                Description = "Suppress load output.",
            };
            Argument<string> archive = new("archive")
            {
                Description = "Tar archive path, or - for standard input.",
            };
            command.Options.Add(quiet);
            command.Arguments.Add(archive);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    LoadAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(archive),
                        parseResult.GetValue(quiet),
                        cancellationToken));
            return command;
        }

        private static Command PushCommand()
        {
            Command command = new("push", "Push an image to a registry.");
            Argument<string> image = new("image")
            {
                Description = "Image name with an optional tag.",
            };
            command.Arguments.Add(image);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    PushAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(image),
                        cancellationToken));
            return command;
        }

        private static Command RemoveCommand()
        {
            Command command = new("rmi", "Remove one or more images.");
            Option<bool> force = new("--force", "-f")
            {
                Description = "Force removal of images used by containers.",
            };
            Option<bool> noPrune = new("--no-prune")
            {
                Description = "Do not delete untagged parent images.",
            };
            Argument<string[]> images = new("images")
            {
                Arity = ArgumentArity.OneOrMore,
                Description = "Image names or IDs.",
            };
            command.Options.Add(force);
            command.Options.Add(noPrune);
            command.Arguments.Add(images);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    RemoveAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(images),
                        parseResult.GetValue(force),
                        parseResult.GetValue(noPrune),
                        cancellationToken));
            return command;
        }

        private static Command SaveCommand()
        {
            Command command = new(
                "save",
                "Write one or more images to standard output as a tar archive.");
            Option<string?> platform = new("--platform")
            {
                Description = "Target platform for the saved image.",
            };
            Argument<string[]> images = new("images")
            {
                Arity = ArgumentArity.OneOrMore,
                Description = "Image names or IDs.",
            };
            command.Options.Add(platform);
            command.Arguments.Add(images);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    SaveAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(images),
                        parseResult.GetValue(platform),
                        cancellationToken));
            return command;
        }

        private static Command TagCommand()
        {
            Command command = new("tag", "Create a tag for an image.");
            Option<bool> force = new("--force")
            {
                Description = "Replace an existing target tag.",
            };
            Argument<string> source = new("source")
            {
                Description = "Source image with an optional tag.",
            };
            Argument<string> target = new("target")
            {
                Description = "Target repository with an optional tag.",
            };
            command.Options.Add(force);
            command.Arguments.Add(source);
            command.Arguments.Add(target);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    TagAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(source),
                        parseResult.GetRequiredValue(target),
                        parseResult.GetValue(force),
                        cancellationToken));
            return command;
        }

        private static Command SearchCommand()
        {
            Command command = new("search", "Search a registry for images.");
            Option<long?> limit = new("--limit")
            {
                Description = "Maximum number of results.",
            };
            Argument<string> term = new("term")
            {
                Description = "Search term.",
            };
            command.Options.Add(limit);
            command.Arguments.Add(term);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    SearchAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(term),
                        parseResult.GetValue(limit),
                        cancellationToken));
            return command;
        }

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

        private static Task<int> BuildAsync(
            string? host,
            string? context,
            string buildContext,
            string? dockerfile,
            string? tag,
            string? target,
            string? platform,
            bool noCache,
            bool pull,
            bool remove,
            bool forceRemove,
            bool quiet,
            string[]? buildArguments,
            string[]? labels,
            string[]? cacheFrom,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            ConsoleProgressBar bar = new(console);
            return RunAsync(
                console,
                host,
                context,
                (client, token) =>
                    BuildCoreAsync(
                        console,
                        bar,
                        client,
                        buildContext,
                        dockerfile,
                        tag,
                        target,
                        platform,
                        noCache,
                        pull,
                        remove,
                        forceRemove,
                        quiet,
                        buildArguments,
                        labels,
                        cacheFrom,
                        token),
                cancellationToken);
        }

        private static async Task<int> BuildCoreAsync(
            CliConsole console,
            ConsoleProgressBar bar,
            DockerClient client,
            string buildContext,
            string? dockerfile,
            string? tag,
            string? target,
            string? platform,
            bool noCache,
            bool pull,
            bool remove,
            bool forceRemove,
            bool quiet,
            string[]? buildArguments,
            string[]? labels,
            string[]? cacheFrom,
            CancellationToken cancellationToken)
        {
            // Legacy intermediate-container flags have no BuildKit equivalent.
            _ = remove;
            _ = forceRemove;
            cancellationToken.ThrowIfCancellationRequested();
            var files = ComposeBuildKitContext.Capture(Path.GetFullPath(buildContext), dockerfile);
            var options = CliBuildOptions.Create(
                tag,
                target,
                platform,
                noCache,
                pull,
                ParseAssignments(buildArguments, "--build-arg"),
                ParseAssignments(labels, "--label"),
                EmptyIfMissing(cacheFrom));
            await using var buildKit = BuildKitClient.ConnectDocker(client);
            await using var session = await buildKit.OpenSessionAsync(new BuildKitSessionOptions { Files = files }, cancellationToken).ConfigureAwait(false);
            var solved = await buildKit.SolveDockerfileAsync(session, options, cancellationToken).ConfigureAwait(false);
            if (quiet && solved.ExporterResponse.TryGetValue("containerimage.digest", out var digest))
                console.WriteLine(digest);
            else if (!quiet)
                bar.Complete(buildContext);
            return 0;
        }

        private static Task<int> HistoryAsync(
            string? host,
            string? context,
            string image,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<ImageHistoryResponse> history = await client.Images
                        .GetImageHistoryAsync(image, token)
                        .ConfigureAwait(false);
                    WriteHistory(console, history);
                    return 0;
                },
                cancellationToken);
        }

        private static Task<int> ImportAsync(
            string? host,
            string? context,
            string source,
            string? target,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            ConsoleProgressBar bar = new(console);
            return RunAsync(
                console,
                host,
                context,
                (client, token) =>
                {
                    (string repository, string? tag) = SplitImageReference(target);
                    ImageImportParameters parameters = new()
                    {
                        Source = source,
                        Repository = string.IsNullOrEmpty(repository) ? null : repository,
                        Tag = tag,
                    };
                    return ReportImageProgressAsync(
                        console,
                        bar,
                        client.Images.ImportImageAsync(parameters, token),
                        "import",
                        source);
                },
                cancellationToken);
        }

        private static Task<int> LoadAsync(
            string? host,
            string? context,
            string archivePath,
            bool quiet,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            ConsoleProgressBar bar = new(console);
            return RunAsync(
                console,
                host,
                context,
                (client, token) => LoadCoreAsync(
                    console,
                    bar,
                    client,
                    archivePath,
                    quiet,
                    token),
                cancellationToken);
        }

        private static async Task<int> LoadCoreAsync(
            CliConsole console,
            ConsoleProgressBar bar,
            DockerClient client,
            string archivePath,
            bool quiet,
            CancellationToken cancellationToken)
        {
            bool ownsArchive = !string.Equals(archivePath, "-", StringComparison.Ordinal);
            Stream archive = ownsArchive
                ? new FileStream(
                    archivePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 64 * 1024,
                    FileOptions.Asynchronous | FileOptions.SequentialScan)
                : System.Console.OpenStandardInput();
            try
            {
                ImageLoadParameters parameters = new()
                {
                    Quiet = quiet,
                };
                await foreach (ImageLoadResponse response in client.Images
                    .LoadImageAsync(archive, parameters, cancellationToken)
                    .ConfigureAwait(false))
                {
                    if (!string.IsNullOrWhiteSpace(response.Error))
                    {
                        console.Error(response.Error);
                        return 1;
                    }

                    if (!quiet && !string.IsNullOrWhiteSpace(response.Stream))
                        bar.Report(archivePath, null, response.Stream.TrimEnd());
                }

                if (!quiet)
                    bar.Complete(archivePath);

                return 0;
            }
            finally
            {
                if (ownsArchive)
                    await archive.DisposeAsync().ConfigureAwait(false);
            }
        }

        private static Task<int> PushAsync(
            string? host,
            string? context,
            string image,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            ConsoleProgressBar bar = new(console);
            return RunAsync(
                console,
                host,
                context,
                (client, token) =>
                {
                    (string repository, string? tag) = SplitImageReference(image);
                    ImagePushParameters parameters = new()
                    {
                        Tag = tag,
                    };
                    return ReportImageProgressAsync(
                        console,
                        bar,
                        client.Images.PushImageAsync(repository, parameters, token),
                        "push",
                        image);
                },
                cancellationToken);
        }

        private static Task<int> RemoveAsync(
            string? host,
            string? context,
            string[] images,
            bool force,
            bool noPrune,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ImageDeleteParameters parameters = new()
                    {
                        Force = force,
                        NoPrune = noPrune,
                    };
                    bool failed = false;
                    foreach (string image in images)
                    {
                        try
                        {
                            IList<ImageDeleteResponse> deleted = await client.Images
                                .DeleteImageAsync(image, parameters, token)
                                .ConfigureAwait(false);
                            WriteDeleteResults(console, deleted);
                        }
                        catch (DockerApiException exception)
                        {
                            console.Error(CliFailures.Describe(exception));
                            failed = true;
                        }
                    }

                    return failed ? 1 : 0;
                },
                cancellationToken);
        }

        private static Task<int> SaveAsync(
            string? host,
            string? context,
            string[] images,
            string? platform,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ImageSaveParameters parameters = new()
                    {
                        Names = images,
                        Platform = platform,
                    };
                    await SaveImagesAsync(console, client, parameters, token)
                        .ConfigureAwait(false);
                    return 0;
                },
                cancellationToken);
        }

        private static Task<int> TagAsync(
            string? host,
            string? context,
            string source,
            string target,
            bool force,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    (string repository, string? tag) = SplitImageReference(target);
                    ImageTagParameters parameters = new()
                    {
                        Repository = repository,
                        Tag = tag,
                        Force = force,
                    };
                    await client.Images
                        .TagImageAsync(source, parameters, token)
                        .ConfigureAwait(false);
                    return 0;
                },
                cancellationToken);
        }

        private static Task<int> SearchAsync(
            string? host,
            string? context,
            string term,
            long? limit,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    if (limit <= 0)
                        ThrowInvalidSearchLimit();

                    ImagesSearchParameters parameters = new()
                    {
                        Term = term,
                        Limit = limit,
                    };
                    IList<ImageSearchResponse> images = await client.Images
                        .SearchImagesAsync(parameters, token)
                        .ConfigureAwait(false);
                    WriteSearchResults(console, images);
                    return 0;
                },
                cancellationToken);
        }

        private static void ReportBuildProgress(
            ConsoleProgressBar bar,
            DockerProgressUpdate update,
            string buildContext)
        {
            if (string.IsNullOrWhiteSpace(update.Message)
                && string.IsNullOrWhiteSpace(update.Detail))
            {
                return;
            }

            bar.Report(
                buildContext,
                ProgressText.Fraction(update.Detail, update.Message),
                ProgressDetail(update));
        }

        private static async Task<int> ReportImageProgressAsync(
            CliConsole console,
            ConsoleProgressBar bar,
            IAsyncEnumerable<ImagePullResponse> responses,
            string operation,
            string resource)
        {
            string operationId = Guid.NewGuid().ToString("N");
            await foreach (ImagePullResponse response in responses
                .ConfigureAwait(false))
            {
                DockerProgressUpdate update = DockerProgressUpdate.FromImage(
                    operationId,
                    operation,
                    resource,
                    response);
                if (update.State == DockerProgressState.Failed)
                {
                    bar.Stop();
                    console.Error(FailureText(update, $"Image {operation} failed."));
                    return 1;
                }

                bar.Report(
                    resource,
                    ProgressText.Fraction(update.Detail, update.Message),
                    ProgressDetail(update));
            }

            bar.Complete(resource);
            return 0;
        }

        private static Task SaveImagesAsync(
            CliConsole console,
            DockerClient client,
            ImageSaveParameters parameters,
            CancellationToken cancellationToken)
        {
            if (console.Out is not StreamWriter writer)
            {
                throw new IOException(
                    "The image archive must be written to a stream-backed console.");
            }

            return client.Images.SaveImagesAsync(
                parameters,
                writer.BaseStream,
                cancellationToken);
        }

#pragma warning disable SA1202 // Internal archive helper is colocated with the build path.
        /// <summary>
        /// Builds the tar archive the Engine <c>POST /build</c> path uploads.
        /// </summary>
        /// <param name="buildContext">The directory to archive.</param>
        /// <param name="dockerfile">
        /// The Dockerfile to place at the archive root, or null to keep whatever
        /// name the context already has.
        /// </param>
        /// <param name="cancellationToken">A token that cancels the archive.</param>
        /// <returns>The archive path, which the caller deletes once the build ends.</returns>
        /// <remarks>
        /// The archive is written to a temporary file rather than streamed, because
        /// the Engine build endpoint takes a multipart body whose length has to be
        /// known before the request starts. <c>.dockerignore</c> is applied, so a
        /// secret in the build context does not reach the daemon.
        /// </remarks>
        internal static async Task<string> CreateBuildArchiveAsync(
            string buildContext,
            string? dockerfile,
            CancellationToken cancellationToken)
        {
            return await BuildContextArchive.CreateArchiveFileAsync(
                buildContext,
                dockerfile is null ? null : [dockerfile],
                cancellationToken).ConfigureAwait(false);
        }
#pragma warning restore SA1202

        private static void ThrowInvalidSearchLimit()
        {
            throw new ArgumentOutOfRangeException(
                "limit",
                "Search limit must be greater than zero.");
        }

        private static IReadOnlyDictionary<string, string>? ParseAssignments(
            string[]? values,
            string optionName)
        {
            if (values is null || values.Length == 0)
                return null;

            Dictionary<string, string> parsed = new(StringComparer.Ordinal);
            foreach (string value in values)
            {
                int separator = value.IndexOf('=', StringComparison.Ordinal);
                if (separator <= 0)
                {
                    throw new ArgumentException(
                        $"{optionName} values must use KEY=VALUE form.",
                        optionName);
                }

                parsed[value[..separator]] = value[(separator + 1)..];
            }

            return parsed;
        }

        private static IReadOnlyList<string>? EmptyIfMissing(string[]? values)
        {
            if (values is null || values.Length == 0)
                return null;

            return values;
        }

        private static (string repository, string? tag) SplitImageReference(
            string? image)
        {
            if (string.IsNullOrWhiteSpace(image))
                return (string.Empty, null);

            int digest = image.IndexOf('@', StringComparison.Ordinal);
            if (digest >= 0)
                return (image[..digest], null);

            if (image.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                return (image, null);

            int slash = image.LastIndexOf('/');
            int colon = image.LastIndexOf(':');
            if (colon <= slash)
                return (image, null);

            return (image[..colon], image[(colon + 1)..]);
        }

        private static void WriteDeleteResults(
            CliConsole console,
            IEnumerable<ImageDeleteResponse> results)
        {
            foreach (ImageDeleteResponse result in results)
            {
                if (!string.IsNullOrWhiteSpace(result.Untagged))
                    console.WriteLine($"Untagged: {result.Untagged}");
                if (!string.IsNullOrWhiteSpace(result.Deleted))
                    console.WriteLine($"Deleted: {result.Deleted}");
            }
        }

        private static void WriteHistory(
            CliConsole console,
            IEnumerable<ImageHistoryResponse> history)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            List<string[]> rows = [];
            foreach (ImageHistoryResponse entry in history)
                rows.Add(DockerCliText.HistoryCells(entry, now));

            DockerCliText.WriteTable(
                console,
                ["IMAGE", "CREATED", "CREATED BY", "SIZE", "COMMENT"],
                rows);
        }

#pragma warning disable SA1202 // The search table stays with the other image writers.
        /// <summary>
        /// Writes the <c>docker search</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="images">The registry's answers.</param>
        /// <remarks>
        /// The star and official columns come from the registry response rather
        /// than from the name, so a repository is marked official only when the
        /// registry said so.
        /// </remarks>
        internal static void WriteSearchResults(
            CliConsole console,
            IEnumerable<ImageSearchResponse> images)
        {
            List<string[]> rows = [];
            foreach (ImageSearchResponse image in images)
            {
                rows.Add(
                [
                    image.Name,
                    Truncate(image.Description, 45),
                    Text(image.StarCount),
                    Mark(image.IsOfficial),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["NAME", "DESCRIPTION", "STARS", "OFFICIAL"],
                rows);
        }
#pragma warning restore SA1202

        private static string ProgressDetail(DockerProgressUpdate update)
        {
            StringBuilder detail = new();
            AppendDetail(detail, update.ItemId);
            AppendDetail(detail, update.Message);
            AppendDetail(detail, update.Detail);
            return detail.ToString();
        }

        private static void AppendDetail(StringBuilder detail, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            if (detail.Length > 0)
                detail.Append(' ');

            detail.Append(value.Trim());
        }

        private static string FailureText(
            DockerProgressUpdate update,
            string fallback)
        {
            if (string.IsNullOrWhiteSpace(update.Error))
                return fallback;

            return update.Error;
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

        private static string Text(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string Mark(bool value)
        {
            return value ? "[OK]" : string.Empty;
        }

        private static string Truncate(string value, int width)
        {
            if (string.IsNullOrEmpty(value) || width <= 0)
                return string.Empty;

            StringInfo info = new(value);
            if (info.LengthInTextElements <= width)
                return value;

            if (width <= 3)
                return info.SubstringByTextElements(0, width);

            return info.SubstringByTextElements(0, width - 3) + "...";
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
