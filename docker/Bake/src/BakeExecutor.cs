using System.Formats.Tar;
using System.Text;

using Neotales.Docker.BuildKit;

namespace Neotales.Docker.Bake
{
    /// <summary>Executes Bake JSON on the Engine's default docker driver without a CLI or daemon startup.</summary>
    public sealed class BakeExecutor
    {
        private readonly DockerClient engine;

        /// <summary>Initializes a new instance of the <see cref="BakeExecutor"/> class.</summary>
        /// <param name="engine">The caller-owned Engine client. It is not disposed by the executor.</param>
        public BakeExecutor(DockerClient engine)
        {
            ArgumentNullException.ThrowIfNull(engine);
            this.engine = engine;
        }

        /// <summary>Compiles a resolved target without reading host inputs or contacting Docker.</summary>
        /// <param name="target">The target from BakePlanParser.</param>
        /// <param name="workingDirectory">Base for relative paths, normally the Bake file's directory.</param>
        /// <returns>The request, including deferred secret sources and all supported build settings.</returns>
        public static BakeBuildRequest CreateRequest(BakeTarget target, string workingDirectory)
        {
            ArgumentNullException.ThrowIfNull(target);
            ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
            try
            {
                return BakeRequestCompiler.Compile(target, workingDirectory);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or BuildKitConfigurationException)
            {
                throw new BakeException("Bake target contains invalid build settings.", exception);
            }
        }

        /// <summary>Reads a Bake JSON file, compiles selected targets, then builds them in selection order. HCL is refused.</summary>
        /// <param name="path">The local Bake file. Relative input/output paths are based on its directory.</param>
        /// <param name="options">Selection and permissions. Null uses the default group/target and confines inputs/outputs to the file's directory.</param>
        /// <param name="cancellationToken">Cancels reading and builds. Images and outputs from completed targets remain after a later failure.</param>
        /// <returns>Completed solves keyed by target name. A failure throws rather than returning a partial success map.</returns>
        public async Task<IReadOnlyDictionary<string, BuildKitSolveResult>> ExecuteFileAsync(string path, BakeExecutionOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (Path.GetExtension(path).Equals(".hcl", StringComparison.OrdinalIgnoreCase))
                throw new BakeException("HCL bake waits on the HCL evaluator.");
            var fullPath = Path.GetFullPath(path);
            var root = Path.GetDirectoryName(fullPath)!;
            var plan = BakePlanParser.Parse(await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(false));
            options ??= new BakeExecutionOptions();
            var selected = options.Targets.Count == 0 ? ["default"] : options.Targets;
            var targets = plan.Targets.ToDictionary(target => target.Name, StringComparer.Ordinal);
            var groups = plan.Groups.ToDictionary(group => group.Name, StringComparer.Ordinal);
            var names = new List<string>();
            foreach (var name in selected)
            {
                if (groups.TryGetValue(name, out var group))
                    names.AddRange(group.Targets);
                else if (targets.ContainsKey(name))
                    names.Add(name);
                else
                    throw new BakeException("The selected Bake target or group is not defined.");
            }

            // Compile every selected target before building any: unsupported flags must not
            // silently produce partial builds while the rest of the document is still unchecked.
            var requests = names.Distinct(StringComparer.Ordinal).Select(name => CreateRequest(targets[name], root)).ToArray();
            var results = new Dictionary<string, BuildKitSolveResult>(StringComparer.Ordinal);
            foreach (var request in requests)
                results.Add(request.Name, await this.BuildAsync(request, options, cancellationToken).ConfigureAwait(false));
            return results;
        }

        /// <summary>Builds a compiled target. Captures archive outputs, materializes local outputs, and loads default/docker outputs into this Engine.</summary>
        /// <param name="request">A request from CreateRequest.</param>
        /// <param name="options">Host read/write permissions and explicit secret environment. Null confines file access to the request directory.</param>
        /// <param name="cancellationToken">Cancels work without rolling back already written outputs or images. Host outputs may be partial on failure.</param>
        /// <returns>The BuildKit exporter response, including containerimage.digest for image outputs.</returns>
        public async Task<BuildKitSolveResult> BuildAsync(BakeBuildRequest request, BakeExecutionOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            options ??= new BakeExecutionOptions();
            var reads = options.ReadRoots.Count == 0 ? [request.WorkingDirectory] : options.ReadRoots;
            var writes = options.WriteRoots.Count == 0 ? [request.WorkingDirectory] : options.WriteRoots;
            CheckPath(request.ContextPath, reads);
            CheckPath(request.Dockerfile, reads);
            foreach (var output in request.Outputs)
            {
                if (output.Destination is not null)
                    CheckPath(output.Destination, writes);
            }

            var files = new BuildKitLocalFiles();
            await CaptureAsync(files, "context", request.ContextPath, cancellationToken).ConfigureAwait(false);
            files.Add("dockerfile", "Dockerfile", await File.ReadAllBytesAsync(request.Dockerfile, cancellationToken).ConfigureAwait(false));
            var contexts = new Dictionary<string, string>(request.SolveOptions.AdditionalContexts, StringComparer.Ordinal);
            foreach (var context in contexts.ToArray())
            {
                if (!context.Value.StartsWith("local:", StringComparison.Ordinal))
                    continue;
                var path = context.Value[6..];
                CheckPath(path, reads);
                var directory = "bake-" + context.Key;
                await CaptureAsync(files, directory, path, cancellationToken).ConfigureAwait(false);
                contexts[context.Key] = "local:" + directory;
            }

            var secrets = options.Secrets.ToDictionary(secret => secret.Id, StringComparer.Ordinal);
            foreach (var source in request.Secrets)
            {
                if (secrets.ContainsKey(source.Id))
                    continue;
                byte[] bytes;
                var file = source.File;
                var variable = source.Environment;
                if (file is null && variable is null)
                {
                    if (options.Environment.ContainsKey(source.Id))
                        variable = source.Id;
                    else
                        file = BakeRequestCompiler.LocalPath(source.Id, request.WorkingDirectory);
                }

                if (file is not null)
                {
                    CheckPath(file, reads);
                    if (new FileInfo(file).Length > 500 * 1024)
                        throw new BakeException("A Bake secret cannot exceed 500 KiB.");
                    bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
                }
                else if (variable is not null && options.Environment.TryGetValue(variable, out var value))
                {
                    bytes = Encoding.UTF8.GetBytes(value);
                }
                else
                {
                    throw new BakeException("A required Bake secret environment value was not supplied.");
                }

                try
                {
                    secrets[source.Id] = new BuildKitSecret(source.Id, bytes);
                }
                finally
                {
                    System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                }
            }

            foreach (var mount in request.SshMounts)
            {
                foreach (var path in mount.Paths)
                    CheckPath(path, reads);
            }

            var capture = request.Outputs.Any(output => output.Destination is not null) ? new BuildKitExportCapture() : null;
            await using var client = BuildKitClient.ConnectDocker(this.engine);
            await using var session = await client.OpenSessionAsync(
                new BuildKitSessionOptions
                {
                    Files = files,
                    Secrets = secrets.Values.ToArray(),
                    SshMounts = request.SshMounts,
                    ExportCapture = capture,
                },
                cancellationToken).ConfigureAwait(false);
            var solve = request.SolveOptions with
            {
                AdditionalContexts = contexts,
            };
            var result = await client.SolveDockerfileAsync(session, solve, cancellationToken).ConfigureAwait(false);
            for (var index = 0; index < request.Outputs.Count; index++)
            {
                var output = request.Outputs[index];
                if (output.Destination is null)
                    continue;
                var archive = await capture!.WaitForArchiveAsync(index, cancellationToken).ConfigureAwait(false);
                if (output.Type == "local")
                {
                    await ExtractAsync(archive, output.Destination, writes, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    CheckPath(output.Destination, writes);
                    Directory.CreateDirectory(Path.GetDirectoryName(output.Destination)!);
                    await File.WriteAllBytesAsync(output.Destination, archive, cancellationToken).ConfigureAwait(false);
                }
            }

            return result;
        }

        private static async Task CaptureAsync(BuildKitLocalFiles files, string name, string root, CancellationToken cancellationToken)
        {
            foreach (var path in BuildContextArchive.EnumerateContextFiles(root))
                files.Add(name, Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'), await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));
        }

        private static void CheckPath(string path, IReadOnlyList<string> roots)
        {
            var fullPath = Path.GetFullPath(path);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!roots.Select(Path.GetFullPath).Any(root => fullPath.Equals(root, comparison) || fullPath.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, comparison)))
                throw new BakeException("Bake file access is outside the approved roots.");
            for (var current = fullPath; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                if (new FileInfo(current).LinkTarget is not null || new DirectoryInfo(current).LinkTarget is not null)
                    throw new BakeException("Bake file access through symlinks is not permitted.");
            }
        }

        private static async Task ExtractAsync(byte[] archive, string destination, IReadOnlyList<string> roots, CancellationToken cancellationToken)
        {
            CheckPath(destination, roots);
            Directory.CreateDirectory(destination);
            await using var stream = new MemoryStream(archive, writable: false);
            await using var reader = new TarReader(stream);
            while (await reader.GetNextEntryAsync(cancellationToken: cancellationToken).ConfigureAwait(false) is { } entry)
            {
                if (Path.IsPathRooted(entry.Name) || entry.Name.Contains('\\'))
                    throw new BakeException("Bake local output contains an unsafe archive path.");
                var path = Path.GetFullPath(entry.Name, destination);
                CheckPath(path, [destination]);
                CheckPath(path, roots);
                if (entry.EntryType == TarEntryType.Directory)
                {
                    Directory.CreateDirectory(path);
                }
                else if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await using var output = File.Create(path);
                    if (entry.DataStream is not null)
                        await entry.DataStream.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    if (!OperatingSystem.IsWindows())
                        File.SetUnixFileMode(path, entry.Mode);
                }
                else
                {
                    throw new BakeException("Bake local outputs refuse links and special files.");
                }
            }
        }
    }
}
