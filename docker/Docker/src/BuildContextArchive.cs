using System.Formats.Tar;
using System.Text;
using System.Text.RegularExpressions;

namespace Neotales.Docker
{

    /// <summary>Creates filtered, safe tar archives for Docker build contexts.</summary>
    public static class BuildContextArchive
    {
        /// <summary>Creates a deterministic build context archive in memory.</summary>
        /// <param name="root">The build context directory.</param>
        /// <param name="explicitIncludes">Files that must remain in the archive.</param>
        /// <returns>A positioned tar archive stream.</returns>
        public static MemoryStream CreateArchive(
            string root,
            IReadOnlyCollection<string>? explicitIncludes = null)
        {
            string context = ValidateRoot(root);
            HashSet<string> includes = NormalizeIncludes(context, explicitIncludes);
            var stream = new MemoryStream();
            try
            {
                using (var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true))
                {
                    WriteArchive(
                        writer,
                        context,
                        DockerIgnoreMatcher.Load(context),
                        includes);
                }

                stream.Position = 0;
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        /// <summary>Creates a filtered build context archive in a temporary file.</summary>
        /// <param name="root">The build context directory.</param>
        /// <param name="explicitIncludes">Files that must remain in the archive.</param>
        /// <param name="cancellationToken">A cancellation token.</param>
        /// <returns>The path of the temporary archive.</returns>
        public static async Task<string> CreateArchiveFileAsync(
            string root,
            IReadOnlyCollection<string>? explicitIncludes,
            CancellationToken cancellationToken)
        {
            string context = ValidateRoot(root);
            cancellationToken.ThrowIfCancellationRequested();
            HashSet<string> includes = NormalizeIncludes(context, explicitIncludes);
            string archivePath = Path.Combine(
                Path.GetTempPath(),
                $"ndocker-build-context-{Guid.NewGuid():N}.tar");
            try
            {
                await using var stream = new FileStream(
                    archivePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 64 * 1024,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                await using var writer = new TarWriter(
                    stream,
                    TarEntryFormat.Pax,
                    leaveOpen: true);
                await WriteArchiveAsync(
                    writer,
                    context,
                    DockerIgnoreMatcher.Load(context),
                    includes,
                    cancellationToken).ConfigureAwait(false);
                return archivePath;
            }
            catch
            {
                DeleteArchive(archivePath);
                throw;
            }
        }

        /// <summary>
        /// Lists context files after <c>.dockerignore</c> filtering. Symlinks are rejected.
        /// </summary>
        /// <param name="root">The build context directory.</param>
        /// <param name="explicitIncludes">Files that must remain even when ignored.</param>
        /// <returns>Absolute paths in archive order.</returns>
        public static IReadOnlyList<string> EnumerateContextFiles(
            string root,
            IReadOnlyCollection<string>? explicitIncludes = null)
        {
            string context = ValidateRoot(root);
            HashSet<string> includes = NormalizeIncludes(context, explicitIncludes);
            return [.. EnumerateFiles(
                context,
                DockerIgnoreMatcher.Load(context),
                includes,
                CancellationToken.None)];
        }

        /// <summary>Deletes a temporary build archive.</summary>
        /// <param name="archivePath">The archive to delete.</param>
        public static void DeleteArchive(string archivePath)
        {
            try
            {
                File.Delete(archivePath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static string ValidateRoot(string root)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(root);
            string context = Path.GetFullPath(root);
            if (!Directory.Exists(context))
                throw new DirectoryNotFoundException($"Build context directory '{context}' does not exist.");
            if (new DirectoryInfo(context).LinkTarget is not null)
                throw new DockerConfigurationException("Build context symlinks are not supported.");
            return context;
        }

        private static HashSet<string> NormalizeIncludes(
            string root,
            IReadOnlyCollection<string>? explicitIncludes)
        {
            HashSet<string> includes = new(StringComparer.Ordinal);
            if (File.Exists(Path.Combine(root, ".dockerignore")))
                includes.Add(".dockerignore");
            includes.Add("Dockerfile");
            if (explicitIncludes is null)
                return includes;

            foreach (string include in explicitIncludes)
            {
                if (string.IsNullOrWhiteSpace(include))
                    continue;
                string? relative = SafeRelativePath(root, include);
                if (relative is not null)
                    includes.Add(relative);
            }

            return includes;
        }

        private static string? SafeRelativePath(string root, string path)
        {
            string full = Path.GetFullPath(path, root);
            if (full.Equals(root, StringComparison.Ordinal))
                return null;
            string relative = Path.GetRelativePath(root, full)
                .Replace(Path.DirectorySeparatorChar, '/');
            if (relative.Equals(".", StringComparison.Ordinal)
                || relative.Equals("..", StringComparison.Ordinal)
                || relative.StartsWith("../", StringComparison.Ordinal)
                || Path.IsPathRooted(relative))
            {
                return null;
            }

            return relative;
        }

        private static void WriteArchive(
            TarWriter writer,
            string root,
            DockerIgnoreMatcher matcher,
            HashSet<string> includes)
        {
            foreach (string file in EnumerateFiles(root, matcher, includes, CancellationToken.None))
            {
                using var source = File.OpenRead(file);
                writer.WriteEntry(CreateEntry(file, root, source));
            }
        }

        private static async Task WriteArchiveAsync(
            TarWriter writer,
            string root,
            DockerIgnoreMatcher matcher,
            HashSet<string> includes,
            CancellationToken cancellationToken)
        {
            foreach (string file in EnumerateFiles(root, matcher, includes, cancellationToken))
            {
                await using var source = new FileStream(
                    file,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 64 * 1024,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                await writer.WriteEntryAsync(
                    CreateEntry(file, root, source),
                    cancellationToken).ConfigureAwait(false);
            }
        }

        private static IEnumerable<string> EnumerateFiles(
            string root,
            DockerIgnoreMatcher matcher,
            HashSet<string> includes,
            CancellationToken cancellationToken)
        {
            foreach (string directory in Directory.EnumerateDirectories(root).OrderBy(
                value => value,
                StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (new DirectoryInfo(directory).LinkTarget is not null)
                    throw new DockerConfigurationException("Build context symlinks are not supported.");
            }

            return EnumerateFilesInDirectory(root, root, matcher, includes, cancellationToken);
        }

        private static IEnumerable<string> EnumerateFilesInDirectory(
            string current,
            string root,
            DockerIgnoreMatcher matcher,
            HashSet<string> includes,
            CancellationToken cancellationToken)
        {
            foreach (string directory in Directory.EnumerateDirectories(current).OrderBy(
                value => value,
                StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (new DirectoryInfo(directory).LinkTarget is not null)
                    throw new DockerConfigurationException("Build context symlinks are not supported.");
                foreach (string file in EnumerateFilesInDirectory(
                    directory,
                    root,
                    matcher,
                    includes,
                    cancellationToken))
                {
                    yield return file;
                }
            }

            foreach (string file in Directory.EnumerateFiles(current).OrderBy(
                value => value,
                StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (new FileInfo(file).LinkTarget is not null)
                    throw new DockerConfigurationException("Build context symlinks are not supported.");
                string relative = Path.GetRelativePath(root, file)
                    .Replace(Path.DirectorySeparatorChar, '/');
                if (!matcher.IsIgnored(relative, isDirectory: false) || includes.Contains(relative))
                    yield return file;
            }
        }

        private static PaxTarEntry CreateEntry(string file, string root, Stream source)
        {
            string relative = Path.GetRelativePath(root, file)
                .Replace(Path.DirectorySeparatorChar, '/');
            return new PaxTarEntry(TarEntryType.RegularFile, relative)
            {
                DataStream = source,
                ModificationTime = DateTimeOffset.UnixEpoch,
                Mode = (UnixFileMode)Convert.ToInt32("644", 8),
            };
        }

        private sealed class DockerIgnoreMatcher
        {
            private readonly IReadOnlyList<IgnoreRule> rules;

            private DockerIgnoreMatcher(IReadOnlyList<IgnoreRule> rules)
            {
                this.rules = rules;
            }

            public static DockerIgnoreMatcher Load(string root)
            {
                string path = Path.Combine(root, ".dockerignore");
                if (!File.Exists(path))
                    return new([]);
                if (new FileInfo(path).LinkTarget is not null)
                    throw new DockerConfigurationException("Build context symlinks are not supported.");
                List<IgnoreRule> rules = [];
                foreach (string sourceLine in File.ReadAllLines(path))
                {
                    string line = sourceLine.Trim();
                    if (line.Length == 0 || line[0] == '#')
                        continue;
                    bool negated = line[0] == '!';
                    if (negated)
                        line = line[1..];
                    if (line.Length == 0)
                        continue;
                    bool directoryOnly = line.EndsWith('/');
                    line = line.TrimEnd('/');
                    if (line.Length == 0)
                        continue;
                    bool rootRelative = line.StartsWith('/');
                    if (rootRelative)
                        line = line[1..];
                    while (line.StartsWith("./", StringComparison.Ordinal))
                        line = line[2..];

                    rules.Add(new(new IgnorePattern(line, directoryOnly, rootRelative), negated));
                }

                return new(rules);
            }

            public bool IsIgnored(string path, bool isDirectory)
            {
                string[] parts = path.Split('/');
                for (int length = 1; length < parts.Length; length++)
                {
                    if (this.Status(string.Join('/', parts[..length]), isDirectory: true))
                        return true;
                }

                return this.Status(path, isDirectory);
            }

            private bool Status(string path, bool isDirectory)
            {
                bool ignored = false;
                foreach (IgnoreRule rule in this.rules)
                {
                    if (rule.Pattern.Matches(path, isDirectory))
                        ignored = !rule.Negated;
                }

                return ignored;
            }

            private sealed record IgnoreRule(IgnorePattern Pattern, bool Negated);

            private sealed class IgnorePattern
            {
                private readonly bool directoryOnly;
                private readonly bool rootRelative;
                private readonly Regex? pathRegex;
                private readonly Regex? segmentRegex;

                public IgnorePattern(string pattern, bool directoryOnly, bool rootRelative)
                {
                    this.directoryOnly = directoryOnly;
                    this.rootRelative = rootRelative;
                    string value = pattern;
                    if (this.rootRelative || value.Contains('/', StringComparison.Ordinal))
                    {
                        this.pathRegex = new Regex(
                            "^" + GlobRegex(value) + "$",
                            RegexOptions.CultureInvariant);
                    }
                    else
                    {
                        this.segmentRegex = SegmentRegex(value);
                    }
                }

                public bool Matches(string path, bool isDirectory)
                {
                    if (this.directoryOnly && !isDirectory)
                        return false;
                    if (this.rootRelative)
                        return this.pathRegex!.IsMatch(path);
                    if (this.pathRegex is not null)
                        return this.pathRegex.IsMatch(path);
                    return path.Split('/').Any(value => this.segmentRegex!.IsMatch(value));
                }

                private static string GlobRegex(string pattern)
                {
                    StringBuilder result = new();
                    for (int index = 0; index < pattern.Length; index++)
                    {
                        char character = pattern[index];
                        if (character == '*')
                        {
                            if (index + 1 < pattern.Length && pattern[index + 1] == '*')
                            {
                                index++;
                                if (index + 1 < pattern.Length && pattern[index + 1] == '/')
                                {
                                    index++;
                                    result.Append("(?:.*/)?");
                                }
                                else
                                {
                                    result.Append(".*");
                                }
                            }
                            else
                            {
                                result.Append("[^/]*");
                            }
                        }
                        else if (character == '?')
                        {
                            result.Append("[^/]");
                        }
                        else if (character == '[')
                        {
                            int closing = pattern.IndexOf(']', index + 1);
                            if (closing > index)
                            {
                                string characters = pattern[(index + 1)..closing];
                                if (characters.StartsWith('!'))
                                    characters = "^" + characters[1..];
                                result.Append('[');
                                result.Append(characters);
                                result.Append(']');
                                index = closing;
                            }
                            else
                            {
                                result.Append("\\[");
                            }
                        }
                        else if (character == '\\' && index + 1 < pattern.Length)
                        {
                            result.Append(Regex.Escape(pattern[++index].ToString()));
                        }
                        else
                        {
                            result.Append(Regex.Escape(character.ToString()));
                        }
                    }

                    return result.ToString();
                }

                private static Regex SegmentRegex(string pattern)
                {
                    return new Regex(
                        "^" + GlobRegex(pattern) + "$",
                        RegexOptions.CultureInvariant);
                }
            }
        }
    }
}
