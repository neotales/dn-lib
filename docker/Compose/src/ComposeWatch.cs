using System.Formats.Tar;
using System.Threading.Channels;

namespace Neotales.Docker.Compose
{

    /// <summary>Restricts host paths that may be observed by a future Compose watch session.</summary>
    public sealed record ComposeWatchPolicy
    {
        /// <summary>Gets directories from which watch sources may be selected. An empty list denies all sources.</summary>
        public IReadOnlyList<string> ApprovedRoots { get; init; } = [];

        /// <summary>
        /// Gets a value indicating whether when false (the default), secret-bearing file and directory names are
        /// rejected by the planner and sync archive. Callers must opt in to watch
        /// or sync those paths.
        /// </summary>
        public bool AllowSecretBearingFiles
        {
            get; init;
        }
    }

    /// <summary>A validated, absolute watch action. Creating a plan never starts a watcher.</summary>
    public sealed record ComposeWatchPlanItem(
        string Service,
        string SourcePath,
        string? TargetPath,
        ComposeWatchAction Action,
        IReadOnlyList<string> Ignore,
        bool InitialSync,
        ComposeSourceSpan Span,
        bool AllowSecretBearingFiles = false);

    /// <summary>A file change observed for a validated Compose watch plan item.</summary>
    public sealed record ComposeWatchChange(ComposeWatchPlanItem Item, string FullPath, WatcherChangeTypes ChangeType);

    /// <summary>Coalesces watcher bursts without imposing a console or task scheduler policy.</summary>
    public static class ComposeWatchDebouncer
    {
        /// <summary>
        /// Groups changes separated by less than <paramref name="quietPeriod"/> and retains the most
        /// recent event for each service/path pair.
        /// </summary>
        /// <param name="source">
        /// The document, node or file the operation reads.
        /// </param>
        /// <param name="quietPeriod">
        /// How long a burst of changes is collected before the batch is released.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public static IAsyncEnumerable<IReadOnlyList<ComposeWatchChange>> CoalesceAsync(
            IAsyncEnumerable<ComposeWatchChange> source,
            TimeSpan quietPeriod,
            CancellationToken cancellationToken)
        {
            return CoalesceAsync(source, quietPeriod, Task.Delay, cancellationToken);
        }

        /// <summary>
        /// Same as <see cref="CoalesceAsync(IAsyncEnumerable{ComposeWatchChange}, TimeSpan,
        /// CancellationToken)"/> with an injectable delay used by unit tests as a fake clock.
        /// </summary>
        /// <param name="source">
        /// The document, node or file the operation reads.
        /// </param>
        /// <param name="quietPeriod">
        /// How long a burst of changes is collected before the batch is released.
        /// </param>
        /// <param name="delay">
        /// Waits for the given interval. Tests replace it with a fake clock so a quiet period does not
        /// become a real wait.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public static async IAsyncEnumerable<IReadOnlyList<ComposeWatchChange>> CoalesceAsync(
            IAsyncEnumerable<ComposeWatchChange> source,
            TimeSpan quietPeriod,
            Func<TimeSpan, CancellationToken, Task> delay,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(delay);
            ArgumentOutOfRangeException.ThrowIfLessThan(quietPeriod, TimeSpan.Zero);

            var enumerator = source.GetAsyncEnumerator(cancellationToken);
            try
            {
                Task<bool>? pending = null;
                while (true)
                {
                    pending ??= enumerator.MoveNextAsync().AsTask();
                    if (!await pending.ConfigureAwait(false))
                        yield break;

                    var batch = new Dictionary<string, ComposeWatchChange>(StringComparer.Ordinal)
                    {
                        [Key(enumerator.Current)] = enumerator.Current,
                    };
                    pending = null;
                    while (true)
                    {
                        pending = enumerator.MoveNextAsync().AsTask();
                        var wait = delay(quietPeriod, cancellationToken);
                        if (await Task.WhenAny(pending, wait).ConfigureAwait(false) != pending)
                        {
                            await wait.ConfigureAwait(false);
                            yield return SortBatch(batch);
                            break;
                        }

                        if (!await pending.ConfigureAwait(false))
                        {
                            yield return SortBatch(batch);
                            yield break;
                        }

                        batch[Key(enumerator.Current)] = enumerator.Current;
                        pending = null;
                    }
                }
            }
            finally
            {
                try
                {
                    await enumerator.DisposeAsync().ConfigureAwait(false);
                }
                catch (NotSupportedException)
                {
                    // ChannelReader.ReadAllAsync cannot dispose after cancel.
                }
            }
        }

        private static IReadOnlyList<ComposeWatchChange> SortBatch(
            Dictionary<string, ComposeWatchChange> batch)
        {
            return [.. batch.Values
                .OrderBy(change => change.Item.Service, StringComparer.Ordinal)
                .ThenBy(change => change.FullPath, StringComparer.Ordinal)];
        }

        private static string Key(ComposeWatchChange change)
            => $"{change.Item.Service}\0{change.FullPath}";
    }

    /// <summary>Builds narrowly scoped tar payloads for a single safe sync change.</summary>
    public static class ComposeWatchArchive
    {

        /// <summary>
        /// Creates a tar containing only the changed regular file, preserving its path relative to the
        /// declared watch source. Deleted files are rejected: Docker's archive endpoint has no delete
        /// operation.
        /// </summary>
        /// <param name="change">
        /// The file change the action is being taken for.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static MemoryStream CreateSyncArchive(ComposeWatchChange change)
        {
            ArgumentNullException.ThrowIfNull(change);
            if (change.Item.Action is not (ComposeWatchAction.Sync or ComposeWatchAction.SyncAndRestart))
                throw new DockerConfigurationException("Only sync watch actions can create an archive payload.");
            if (change.ChangeType.HasFlag(WatcherChangeTypes.Deleted) || !File.Exists(change.FullPath))
                throw new DockerConfigurationException("Deleted develop.watch files require an explicit deletion handler.");
            var file = new FileInfo(change.FullPath);
            if (!change.Item.AllowSecretBearingFiles &&
                ComposeWatchSecretPaths.IsSecretBearing(change.FullPath))
            {
                throw new DockerConfigurationException(
                    "Secret-bearing develop.watch files require explicit policy opt-in.");
            }

            if (file.LinkTarget is not null)
            {
                throw new DockerConfigurationException(
                    "Symbolic links are not permitted in develop.watch sync payloads.");
            }

            var source = change.Item.SourcePath;
            if (Directory.Exists(source) && HasLinkedParent(source, change.FullPath))
                throw new DockerConfigurationException("Symbolic links are not permitted in develop.watch sync payloads.");
            var relative = Directory.Exists(source) ? Path.GetRelativePath(source, change.FullPath) : Path.GetFileName(change.FullPath);
            if (relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                throw new DockerConfigurationException("A develop.watch change is outside its declared source.");
            var archive = new MemoryStream();
            using (var writer = new TarWriter(archive, TarEntryFormat.Pax, leaveOpen: true))
            using (var input = File.OpenRead(change.FullPath))
            {
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, relative.Replace(Path.DirectorySeparatorChar, '/'))
                {
                    DataStream = input,
                    ModificationTime = DateTimeOffset.UnixEpoch,
                    Mode = (UnixFileMode)Convert.ToInt32("644", 8),
                });
            }

            archive.Position = 0;
            return archive;
        }

        private static bool HasLinkedParent(string source, string path)
        {
            for (var current = Path.GetDirectoryName(path); current is not null && current.StartsWith(source, StringComparison.Ordinal); current = Path.GetDirectoryName(current))
            {
                if (new DirectoryInfo(current).LinkTarget is not null)
                    return true;
            }

            return false;
        }
    }

    /// <summary>Applies safe watch actions through the local Compose executor.</summary>
    public static class ComposeWatchDispatcher
    {
        /// <summary>
        /// Creates a rebuild callback backed by the local Compose build subset. The callback builds
        /// only the changed service and reports sanitized build frames; callers still decide whether
        /// and how to recreate containers.
        /// </summary>
        /// <param name="builder">
        /// The builder the options are applied to.
        /// </param>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <param name="progress">
        /// Receives transfer progress. Null discards it.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeWatchRebuildHandler CreateBuildHandler(
            DockerComposeBuilder builder,
            ComposeProject project,
            ComposeBuildPolicy policy,
            IProgress<ComposeBuildProgress>? progress = null)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(policy);
            return async (change, cancellationToken) =>
            {
                var request = DockerComposeBuilder.CreateRequest(project, change.Item.Service);
                await foreach (var update in builder.BuildAsync(request, policy, cancellationToken).ConfigureAwait(false))
                    progress?.Report(update);
            };
        }

        /// <summary>
        /// Creates an explicit rebuild callback that replaces only the changed service's existing owned
        /// containers after a successful build. The callback is opt-in: callers choose to pass it to
        /// <see cref="DispatchAsync"/> and retain control of the builder policy and progress sinks.
        /// </summary>
        /// <param name="builder">
        /// The builder the options are applied to.
        /// </param>
        /// <param name="executor">
        /// The executor the facade forwards to.
        /// </param>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <param name="buildProgress">
        /// Receives one update per BuildKit solve step, so a caller can show progress without polling.
        /// </param>
        /// <param name="watchProgress">
        /// Receives one entry per watch transition so a caller can render what the watcher did.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeWatchRebuildHandler CreateBuildAndRecreateHandler(
            DockerComposeBuilder builder,
            DockerComposeExecutor executor,
            ComposeProject project,
            ComposeBuildPolicy policy,
            IProgress<ComposeBuildProgress>? buildProgress = null,
            IProgress<ComposeWatchEvent>? watchProgress = null)
        {
            ArgumentNullException.ThrowIfNull(executor);
            var rebuild = CreateBuildHandler(builder, project, policy, buildProgress);
            return async (change, cancellationToken) =>
            {
                await rebuild(change, cancellationToken).ConfigureAwait(false);
                watchProgress?.Report(new(change, ComposeWatchEventKind.RecreateStarted));
                await executor.RecreateAsync(project, new ComposeServiceSelection([change.Item.Service]), cancellationToken: cancellationToken).ConfigureAwait(false);
                watchProgress?.Report(new(change, ComposeWatchEventKind.RecreateCompleted));
            };
        }

        /// <summary>
        /// Sync uploads a one-file tar, restart targets only the changed service, and rebuild invokes
        /// the explicit caller-supplied build hook. A rebuild hook owns image creation and any recreate
        /// policy.
        /// </summary>
        /// <param name="executor">
        /// The executor the facade forwards to.
        /// </param>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="change">
        /// The file change the action is being taken for.
        /// </param>
        /// <param name="rebuild">
        /// Runs when a watched file changes and the service's image has to be rebuilt.
        /// </param>
        /// <param name="delete">
        /// Runs when a synced host file is removed and the removal has to reach the container.
        /// </param>
        /// <param name="progress">
        /// Receives transfer progress. Null discards it.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A <see cref="Task"/> that completes when the operation has finished.
        /// </returns>
        public static async Task DispatchAsync(
            DockerComposeExecutor executor,
            ComposeProject project,
            ComposeWatchChange change,
            ComposeWatchRebuildHandler? rebuild = null,
            ComposeWatchDeleteHandler? delete = null,
            IProgress<ComposeWatchEvent>? progress = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(executor);
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(change);
            if (!project.Services.ContainsKey(change.Item.Service))
                throw new DockerConfigurationException("The develop.watch service is not in the Compose project.");
            try
            {
                if (change.Item.Action is ComposeWatchAction.Sync or ComposeWatchAction.SyncAndRestart)
                {
                    if (change.ChangeType.HasFlag(WatcherChangeTypes.Deleted))
                    {
                        if (delete is null)
                            throw new DockerConfigurationException("A deleted develop.watch file requires an explicit deletion handler.");
                        progress?.Report(new(change, ComposeWatchEventKind.DeleteStarted));
                        await delete(change, cancellationToken).ConfigureAwait(false);
                        progress?.Report(new(change, ComposeWatchEventKind.DeleteCompleted));
                    }
                    else
                    {
                        progress?.Report(new(change, ComposeWatchEventKind.SyncStarted));
                        await using var archive = ComposeWatchArchive.CreateSyncArchive(change);
                        await executor.CopyToAsync(project, change.Item.Service, change.Item.TargetPath!, archive, cancellationToken: cancellationToken).ConfigureAwait(false);
                        progress?.Report(new(change, ComposeWatchEventKind.SyncCompleted));
                    }
                }

                if (change.Item.Action == ComposeWatchAction.Rebuild)
                {
                    if (rebuild is null)
                        throw new DockerConfigurationException("A develop.watch rebuild action requires an explicit rebuild handler.");
                    progress?.Report(new(change, ComposeWatchEventKind.RebuildStarted));
                    await rebuild(change, cancellationToken).ConfigureAwait(false);
                    progress?.Report(new(change, ComposeWatchEventKind.RebuildCompleted));
                }

                if (change.Item.Action is ComposeWatchAction.Restart or ComposeWatchAction.SyncAndRestart)
                {
                    progress?.Report(new(change, ComposeWatchEventKind.RestartStarted));
                    await executor.RestartAsync(project, new ComposeServiceSelection([change.Item.Service]), cancellationToken).ConfigureAwait(false);
                    progress?.Report(new(change, ComposeWatchEventKind.RestartCompleted));
                }
            }
            catch
            {
                progress?.Report(new(change, ComposeWatchEventKind.Failed));
                throw;
            }
        }
    }

    /// <summary>
    /// Optional application-owned hook used for a `rebuild` watch action.
    /// </summary>
    /// <param name="change">
    /// The file change the action is being taken for.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the operation. A cancelled operation stops before the next Engine request rather
    /// than leaving a container half created.
    /// </param>
    /// <returns>
    /// A task that completes when the operation has finished.
    /// </returns>
    public delegate Task ComposeWatchRebuildHandler(ComposeWatchChange change, CancellationToken cancellationToken);

    /// <summary>
    /// Optional application-owned hook used when a synced host file is deleted.
    /// </summary>
    /// <param name="change">
    /// The file change the action is being taken for.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the operation. A cancelled operation stops before the next Engine request rather
    /// than leaving a container half created.
    /// </param>
    /// <returns>
    /// A task that completes when the operation has finished.
    /// </returns>
    public delegate Task ComposeWatchDeleteHandler(ComposeWatchChange change, CancellationToken cancellationToken);

    /// <summary>Describes a library-native watch action transition for UI or telemetry consumers.</summary>
    public enum ComposeWatchEventKind
    {

        /// <summary>
        /// A sync of a host path into the container has begun.
        /// </summary>
        SyncStarted,

        /// <summary>
        /// A sync of a host path into the container has finished.
        /// </summary>
        SyncCompleted,

        /// <summary>
        /// The removal of a synced host file is being pushed into the container.
        /// </summary>
        DeleteStarted,

        /// <summary>
        /// The removal of a synced host file has reached the container.
        /// </summary>
        DeleteCompleted,

        /// <summary>
        /// A rebuild of the service image has begun.
        /// </summary>
        RebuildStarted,

        /// <summary>
        /// A rebuild of the service image has finished.
        /// </summary>
        RebuildCompleted,

        /// <summary>
        /// The container is being recreated from the rebuilt image.
        /// </summary>
        RecreateStarted,

        /// <summary>
        /// The container has been recreated from the rebuilt image.
        /// </summary>
        RecreateCompleted,

        /// <summary>
        /// The container is being restarted.
        /// </summary>
        RestartStarted,

        /// <summary>
        /// The container has restarted.
        /// </summary>
        RestartCompleted,

        /// <summary>
        /// The transition failed, and the failure is in the event rather than swallowed.
        /// </summary>
        Failed,
    }

    /// <summary>A structured watch action event. Error details are intentionally not included.</summary>
    public sealed record ComposeWatchEvent(ComposeWatchChange Change, ComposeWatchEventKind Kind);

    /// <summary>Creates safe, daemon-free plans from parsed <c>develop.watch</c> declarations.</summary>
    public static class ComposeWatchPlanner
    {

        /// <summary>
        /// Turns a service's `develop.watch` rules into validated absolute actions, or throws naming
        /// the rule that could not be validated.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static IReadOnlyList<ComposeWatchPlanItem> CreatePlan(ComposeProject project, string service, ComposeWatchPolicy policy)
        {
            ArgumentNullException.ThrowIfNull(project);
            ArgumentException.ThrowIfNullOrWhiteSpace(service);
            ArgumentNullException.ThrowIfNull(policy);
            if (!project.Services.TryGetValue(service, out var definition))
                throw new DockerConfigurationException($"Service '{service}' does not exist in the Compose project.");

            var roots = policy.ApprovedRoots.Select(Path.GetFullPath).Select(TrimDirectorySeparator).Distinct(StringComparer.Ordinal).ToArray();
            var result = new List<ComposeWatchPlanItem>();
            foreach (var rule in definition.DevelopWatch)
            {
                var baseDirectory = Path.GetDirectoryName(rule.Span.FilePath);
                var source = Path.GetFullPath(Path.IsPathRooted(rule.Path) ? rule.Path : Path.Combine(string.IsNullOrWhiteSpace(baseDirectory) ? Directory.GetCurrentDirectory() : baseDirectory, rule.Path));
                if (!File.Exists(source) && !Directory.Exists(source))
                    throw new DockerConfigurationException("A develop.watch source path does not exist.");
                if (new FileInfo(source).LinkTarget is not null || new DirectoryInfo(source).LinkTarget is not null)
                    throw new DockerConfigurationException("Symbolic links are not permitted as develop.watch sources.");
                if (!policy.AllowSecretBearingFiles &&
                    ComposeWatchSecretPaths.IsSecretBearing(source))
                {
                    throw new DockerConfigurationException(
                        "A develop.watch source path looks secret-bearing and is denied by default.");
                }

                if (!roots.Any(root => IsWithin(root, source)))
                    throw new DockerConfigurationException("A develop.watch source path is not permitted by policy.");
                if (rule.Target is { } target && (!Path.IsPathRooted(target) || target.Split('/', StringSplitOptions.RemoveEmptyEntries).Contains("..", StringComparer.Ordinal)))
                    throw new DockerConfigurationException("A develop.watch sync target must be an absolute container path without parent traversal.");
                if (rule.Ignore.Any(value => Path.IsPathRooted(value) || value.Split('/', StringSplitOptions.RemoveEmptyEntries).Contains("..", StringComparer.Ordinal)))
                    throw new DockerConfigurationException("develop.watch ignore entries must be relative and cannot contain parent traversal.");
                result.Add(new(
                    service,
                    source,
                    rule.Target,
                    rule.Action,
                    rule.Ignore,
                    rule.InitialSync,
                    rule.Span,
                    policy.AllowSecretBearingFiles));
            }

            return result;
        }

        private static string TrimDirectorySeparator(string path)
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool IsWithin(string root, string candidate)
        {
            return candidate.Equals(root, StringComparison.Ordinal) ||
                candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Owns opt-in file-system watchers for a validated plan. It observes changes
    /// only; callers choose how a sync, rebuild, or restart action is executed.
    /// </summary>
    public sealed class ComposeWatchSession : IAsyncDisposable
    {
        private readonly CancellationTokenSource shutdown = new();

        private readonly Channel<ComposeWatchChange> changes = Channel.CreateUnbounded<ComposeWatchChange>(new() { SingleReader = false, SingleWriter = false });

        private readonly List<FileSystemWatcher> watchers = [];

        private bool disposed;

        private ComposeWatchSession(IReadOnlyList<ComposeWatchPlanItem> plan)
        {
            foreach (var item in plan)
            {
                var isFile = File.Exists(item.SourcePath);
                var directory = isFile ? Path.GetDirectoryName(item.SourcePath)! : item.SourcePath;
                var watcher = new FileSystemWatcher(directory)
                {
                    IncludeSubdirectories = !isFile,
                    Filter = isFile ? Path.GetFileName(item.SourcePath) : "*",
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    EnableRaisingEvents = true,
                };

                // A local function rather than two lambdas, so the two handlers
                // are the same code and a reader can see what they publish.
                void Changed(object? sender, FileSystemEventArgs value)
                    => this.Publish(item, value.FullPath, value.ChangeType);

                void Renamed(object? sender, RenamedEventArgs value)
                    => this.Publish(item, value.FullPath, value.ChangeType);

                watcher.Changed += Changed;
                watcher.Created += Changed;
                watcher.Deleted += Changed;
                watcher.Renamed += Renamed;
                watcher.Error += (_, _) => this.changes.Writer.TryComplete(new DockerConfigurationException("A Compose watch source became unavailable."));
                this.watchers.Add(watcher);
            }
        }

        /// <summary>
        /// Starts file system watchers for a validated plan. Nothing is synced until a change arrives.
        /// </summary>
        /// <param name="plan">
        /// The plan the operation belongs to.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeWatchSession Start(IReadOnlyList<ComposeWatchPlanItem> plan)
        {
            ArgumentNullException.ThrowIfNull(plan);
            return new ComposeWatchSession(plan);
        }

        /// <summary>
        /// The observed changes, in the order the watchers reported them.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeWatchChange> GetChangesAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(this.shutdown.Token, cancellationToken);
            await foreach (var change in this.changes.Reader.ReadAllAsync(linked.Token).ConfigureAwait(false))
                yield return change;
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            if (this.disposed)
                return ValueTask.CompletedTask;
            this.disposed = true;
            this.shutdown.Cancel();
            foreach (var watcher in this.watchers)
                watcher.Dispose();
            this.changes.Writer.TryComplete();
            this.shutdown.Dispose();
            return ValueTask.CompletedTask;
        }

        private static bool IsIgnored(ComposeWatchPlanItem item, string path)
        {
            var relative = Path.GetRelativePath(item.SourcePath, path).Replace(Path.DirectorySeparatorChar, '/');
            return item.Ignore.Any(ignore => relative.Equals(ignore, StringComparison.Ordinal) || relative.StartsWith(ignore.TrimEnd('/') + "/", StringComparison.Ordinal));
        }

        private static bool IsWithin(string root, string candidate)
            => candidate.Equals(root, StringComparison.Ordinal) || candidate.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

        private void Publish(ComposeWatchPlanItem item, string path, WatcherChangeTypes changeType)
        {
            if (this.disposed)
                return;

            var fullPath = Path.GetFullPath(path);
            if (!IsWithin(item.SourcePath, fullPath) || IsIgnored(item, fullPath))
                return;

            if (!item.AllowSecretBearingFiles &&
                ComposeWatchSecretPaths.IsSecretBearing(fullPath))
            {
                return;
            }

            this.changes.Writer.TryWrite(new(item, fullPath, changeType));
        }
    }

    /// <summary>Name-based secret-path defaults for develop.watch.</summary>
    internal static class ComposeWatchSecretPaths
    {
        private static readonly string[] exactNames =
        [
            ".env",
            ".env.local",
            ".netrc",
            ".npmrc",
            ".pypirc",
            "id_rsa",
            "id_ed25519",
            "id_ecdsa",
            "id_dsa",
            "credentials",
            "secrets",
            "secret",
        ];

        private static readonly string[] extensions =
        [
            ".pem",
            ".key",
            ".p12",
            ".pfx",
            ".asc",
        ];

        /// <summary>
        /// Whether a path names something secret enough that watching or syncing it has to be opted
        /// into.
        /// </summary>
        /// <param name="path">
        /// The JSON path of the attribute inside the document, as a dotted path such as
        /// `$.services.web.ports`.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static bool IsSecretBearing(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            foreach (var part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (exactNames.Contains(part, StringComparer.OrdinalIgnoreCase))
                    return true;

                if (part.StartsWith(".env.", StringComparison.OrdinalIgnoreCase))
                    return true;

                var extension = Path.GetExtension(part);
                if (extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
