using System.Diagnostics;

using Neotales.Oci.Distribution;

namespace Neotales.Docker.Compose
{
    /// <summary>Transport authority and retained cache location for remote include resources.</summary>
    public sealed record ComposeRemoteIncludeOptions
    {
        /// <summary>Gets a factory for a fresh, resolver-owned Distribution client. Null uses anonymous HTTPS with a 16 MiB response limit. Supply a factory for credentials or a local registry.</summary>
        public Func<ComposeOciArtifactReference, OciDistributionClient>? RegistryClientFactory
        {
            get; init;
        }

        /// <summary>Gets registry/repository and digest restrictions. Tags are allowed by default, as in Compose.</summary>
        public ComposeOciArtifactPolicy OciPolicy { get; init; } = new(RequireDigest: false);

        /// <summary>Gets an optional exact allow-list of git repository URLs without fragments. Null permits the supported git transports.</summary>
        public IReadOnlySet<string>? AllowedGitRepositories
        {
            get; init;
        }

        /// <summary>Gets retained cache storage. Null uses the OS user cache under neotales/compose/includes. Keep this storage while containers/builds use its files.</summary>
        public string? CacheDirectory
        {
            get; init;
        }
    }

    /// <summary>Fetches remote sources and retains local files for subsequent build/material operations.</summary>
    internal sealed class ComposeRemoteIncludes
    {
        private static readonly string[] defaultFiles = ["compose.yaml", "compose.yml", "docker-compose.yaml", "docker-compose.yml"];

        private readonly ComposeRemoteIncludeOptions options;

        private readonly Dictionary<string, (IReadOnlyList<string> files, string boundary)> known = new(StringComparer.Ordinal);

        /// <summary>Initializes a new instance of the <see cref="ComposeRemoteIncludes"/> class.</summary>
        /// <param name="options">Remote transport authority.</param>
        internal ComposeRemoteIncludes(ComposeRemoteIncludeOptions options)
            => this.options = options;

        /// <summary>Gets whether a source uses a supported git URL syntax.</summary>
        /// <param name="source">The source text.</param>
        /// <returns>Whether git should load the source.</returns>
        internal static bool IsGit(string source)
            => source.StartsWith("git@", StringComparison.Ordinal)
                || source.StartsWith("git://", StringComparison.Ordinal)
                || source.StartsWith("ssh://", StringComparison.Ordinal)
                || source.StartsWith("git+", StringComparison.Ordinal)
                || source.StartsWith("https://", StringComparison.Ordinal)
                || source.StartsWith("http://", StringComparison.Ordinal)
                || (source.StartsWith("file://", StringComparison.Ordinal) && source.Split('#')[0].TrimEnd('/').EndsWith(".git", StringComparison.Ordinal));

        /// <summary>Gets a platform-appropriate cache root without opening credential/config files.</summary>
        /// <returns>The default cache path.</returns>
        internal static string DefaultCacheDirectory()
        {
            var root = OperatingSystem.IsWindows()
                ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                : Environment.GetEnvironmentVariable("XDG_CACHE_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
            if (string.IsNullOrWhiteSpace(root))
                throw new DockerConfigurationException("A Compose include cache directory must be supplied on this host.");
            return Path.Combine(root, "neotales", "compose", "includes");
        }

        /// <summary>Writes verified raw OCI files into a fresh private cache entry; no archives are extracted.</summary>
        /// <param name="artifact">The verified artifact.</param>
        /// <param name="cache">The retained cache directory.</param>
        /// <returns>Top-level Compose files in descriptor order; auxiliary files remain beside them.</returns>
        internal static IReadOnlyList<string> Materialize(ComposeOciArtifact artifact, string cache)
        {
            ComposeOciArtifactVerifier.Verify(artifact);
            var root = NewDirectory(cache);
            var result = new List<string>();
            try
            {
                var files = new[] { new ComposeOciLayer(artifact.LayerMediaType, artifact.FileName, artifact.Layer, artifact.LayerDigest) }.Concat(artifact.AdditionalLayers);
                foreach (var file in files)
                {
                    var main = file.MediaType == ComposeOciArtifactBuilder.LayerMediaType && !file.IsExtends;
                    if (!main && file.FileName.StartsWith(".compose-source-", StringComparison.Ordinal))
                        throw new DockerConfigurationException("OCI Compose file uses a reserved cache filename.");
                    var name = main ? $".compose-source-{result.Count}.yaml" : file.FileName;
                    var path = Path.Combine(root, name);
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        output.Write(file.Content);
                    if (!OperatingSystem.IsWindows())
                        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    if (main)
                        result.Add(path);
                }

                return result;
            }
            catch
            {
                Directory.Delete(root, recursive: true);
                throw;
            }
        }

        /// <summary>Checks a local reference against the fetched resource root, including symlink parents.</summary>
        /// <param name="path">The absolute local path.</param>
        /// <param name="boundary">The fetched resource directory.</param>
        internal static void RequireContained(string path, string boundary)
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(boundary).TrimEnd(Path.DirectorySeparatorChar);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!full.Equals(root, comparison) && !full.StartsWith(root + Path.DirectorySeparatorChar, comparison))
                throw new DockerConfigurationException("A remote Compose resource cannot read files outside its fetched directory.");
            for (var current = full; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                if (new FileInfo(current).LinkTarget is not null || new DirectoryInfo(current).LinkTarget is not null)
                    throw new DockerConfigurationException("Remote Compose file references cannot traverse symlinks.");
            }
        }

        /// <summary>Loads a source once per resolution, using Distribution or the git binary on PATH.</summary>
        /// <param name="source">The OCI or git reference.</param>
        /// <param name="cancellationToken">Cancels transfer and any git child process.</param>
        /// <returns>The fetched Compose files and their allowed local resource boundary.</returns>
        internal async Task<(IReadOnlyList<string> files, string boundary)> LoadAsync(string source, CancellationToken cancellationToken)
        {
            if (this.known.TryGetValue(source, out var cached))
                return cached;
            var cache = this.options.CacheDirectory ?? DefaultCacheDirectory();
            (IReadOnlyList<string> files, string boundary) result;
            if (source.StartsWith("oci://", StringComparison.Ordinal))
            {
                var reference = ComposeOciArtifactReference.Parse(source);
                this.options.OciPolicy.Validate(reference);
                using var client = this.options.RegistryClientFactory?.Invoke(reference)
                    ?? new OciDistributionClient(new Uri("https://" + reference.Registry)) { MaxResponseBytes = 16 * 1024 * 1024 };
                var artifact = await ComposeOciArtifactRegistry.PullAsync(client, reference, this.options.OciPolicy, cancellationToken).ConfigureAwait(false);
                var files = Materialize(artifact, cache);
                result = (files, Path.GetDirectoryName(files[0])!);
            }
            else
            {
                result = await this.LoadGitAsync(source, cache, cancellationToken).ConfigureAwait(false);
            }

            this.known.Add(source, result);
            return result;
        }

        private static string NewDirectory(string cache)
        {
            var root = Path.Combine(Path.GetFullPath(cache), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            RequireContained(root, root);
            return root;
        }

        private static async Task RunGitAsync(string directory, CancellationToken cancellationToken, params string[] arguments)
        {
            var start = new ProcessStartInfo("git") { WorkingDirectory = directory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add("core.hooksPath=" + Path.Combine(directory, ".git", "compose-no-hooks"));
            foreach (var argument in arguments)
                start.ArgumentList.Add(argument);
            start.Environment["GIT_TERMINAL_PROMPT"] = "0";
            if (!start.Environment.ContainsKey("GIT_SSH_COMMAND"))
                start.Environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes -o ControlMaster=no";
            using var process = Process.Start(start) ?? throw new DockerConfigurationException("The git binary could not be started for a Compose include.");
            var output = DrainAsync(process.StandardOutput);
            var error = DrainAsync(process.StandardError);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }

                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            finally
            {
                await Task.WhenAll(output, error).ConfigureAwait(false);
            }

            if (process.ExitCode != 0)
                throw new DockerConfigurationException("Git could not fetch or check out the Compose include. Git output is withheld because it can contain credentials.");
        }

        private static async Task DrainAsync(StreamReader reader)
        {
            var buffer = new char[4096];
            while (await reader.ReadAsync(buffer).ConfigureAwait(false) != 0)
            {
            }
        }

        private async Task<(IReadOnlyList<string> files, string boundary)> LoadGitAsync(string source, string cache, CancellationToken cancellationToken)
        {
            var parts = source.Split('#', 2);
            var repository = parts[0].StartsWith("git+", StringComparison.Ordinal) ? parts[0][4..] : parts[0];
            if (this.options.AllowedGitRepositories is not null && !this.options.AllowedGitRepositories.Contains(repository))
                throw new DockerConfigurationException("Git repository is not allowed by the Compose include policy.");
            if (!IsGit(source) || repository.StartsWith('-'))
                throw new DockerConfigurationException("Unsupported git include URL.");
            if (!repository.StartsWith("git@", StringComparison.Ordinal) && (!Uri.TryCreate(repository, UriKind.Absolute, out var protocol) || protocol.Scheme is not ("http" or "https" or "ssh" or "git" or "file")))
                throw new DockerConfigurationException("Unsupported git transport for a Compose include.");
            if (Uri.TryCreate(repository, UriKind.Absolute, out var uri) && (uri.UserInfo.Contains(':') || uri.Query.Length > 0))
                throw new DockerConfigurationException("Git include credentials and query parameters must not be embedded in URLs.");
            var fragment = parts.Length == 2 ? parts[1].Split(':', 2) : [];
            var reference = fragment.Length > 0 && fragment[0].Length > 0 ? Uri.UnescapeDataString(fragment[0]) : "HEAD";
            var relative = fragment.Length == 2 ? Uri.UnescapeDataString(fragment[1]) : ".";
            if (reference.StartsWith('-') || Path.IsPathRooted(relative) || relative.Contains('\\'))
                throw new DockerConfigurationException("Git include ref/path is invalid.");
            var root = NewDirectory(cache);
            try
            {
                var selected = Path.GetFullPath(relative, root);
                RequireContained(selected, root);
                await RunGitAsync(root, cancellationToken, "init", "--quiet", ".").ConfigureAwait(false);
                await RunGitAsync(root, cancellationToken, "fetch", "--quiet", "--depth=1", "--no-tags", "--", repository, reference).ConfigureAwait(false);
                await RunGitAsync(root, cancellationToken, "checkout", "--quiet", "--detach", "--force", "FETCH_HEAD").ConfigureAwait(false);
                RequireContained(selected, root);
                if (Directory.Exists(selected))
                {
                    selected = defaultFiles.Select(name => Path.Combine(selected, name)).FirstOrDefault(File.Exists)
                        ?? throw new DockerConfigurationException("The git include does not contain a default Compose file.");
                }

                if (!File.Exists(selected))
                    throw new DockerConfigurationException("The git include Compose file was not found.");
                RequireContained(selected, root);
                return ([selected], root);
            }
            catch
            {
                Directory.Delete(root, recursive: true);
                throw;
            }
        }
    }
}
