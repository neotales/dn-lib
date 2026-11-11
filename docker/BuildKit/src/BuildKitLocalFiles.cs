using System.Text;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Local files a BuildKit session can serve. Directory names match the
    /// dockerfile frontend: <c>dockerfile</c> and <c>context</c>.
    /// </summary>
    public sealed class BuildKitLocalFiles
    {
        private readonly Dictionary<string, SortedDictionary<string, byte[]>> directories = new(StringComparer.Ordinal);

        /// <summary>
        /// Creates a file set whose Dockerfile is served as both the dockerfile
        /// and the context directory.
        /// </summary>
        /// <param name="source">The Dockerfile text.</param>
        /// <returns>The file set.</returns>
        public static BuildKitLocalFiles Dockerfile(string source)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(source);
            var files = new BuildKitLocalFiles();
            var bytes = Encoding.UTF8.GetBytes(source);
            files.Add("dockerfile", "Dockerfile", bytes);
            files.Add("context", "Dockerfile", bytes);
            return files;
        }

        /// <summary>Adds one file under a session directory name.</summary>
        /// <param name="directory">The BuildKit local directory name.</param>
        /// <param name="relativePath">A relative file path using <c>/</c> separators.</param>
        /// <param name="content">The file bytes.</param>
        public void Add(string directory, string relativePath, byte[] content)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);
            ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
            ArgumentNullException.ThrowIfNull(content);
            if (directory.Contains('/', StringComparison.Ordinal)
                || directory.Contains('\\', StringComparison.Ordinal))
            {
                throw new BuildKitConfigurationException(
                    $"BuildKit directory '{directory}' must be a single name.");
            }

            if (!IsRelativePath(relativePath))
            {
                throw new BuildKitConfigurationException(
                    $"BuildKit local path '{relativePath}' must stay inside the context.");
            }

            if (!this.directories.TryGetValue(directory, out var files))
            {
                files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
                this.directories[directory] = files;
            }

            files[relativePath] = [.. content];
        }

        /// <summary>Reads one stored file.</summary>
        /// <param name="directory">The BuildKit local directory name.</param>
        /// <param name="relativePath">The relative file path.</param>
        /// <param name="content">The file bytes when present.</param>
        /// <returns><see langword="true"/> when the file is stored.</returns>
        public bool TryRead(string directory, string relativePath, out ReadOnlyMemory<byte> content)
        {
            if (this.directories.TryGetValue(directory, out var files)
                && files.TryGetValue(relativePath, out var found))
            {
                content = found;
                return true;
            }

            content = default;
            return false;
        }

        /// <summary>
        /// Reads back one session directory, or reports that the session never sent it.
        /// </summary>
        /// <param name="directory">The BuildKit session directory name, which is the dockerfile
        ///     or the context.</param>
        /// <param name="files">The local files the session serves over DiffCopy.</param>
        /// <returns>The value the Engine returned.</returns>
        internal bool TryGet(string directory, out IReadOnlyList<(string path, byte[] content)> files)
        {
            if (!this.directories.TryGetValue(directory, out var found))
            {
                files = [];
                return false;
            }

            var copy = new List<(string path, byte[] content)>(found.Count);
            foreach (var pair in found)
                copy.Add((pair.Key, pair.Value));

            files = copy;
            return true;
        }

        private static bool IsRelativePath(string relativePath)
        {
            if (relativePath.Contains('\\', StringComparison.Ordinal)
                || Path.IsPathRooted(relativePath))
                return false;

            var parts = relativePath.Split('/');
            if (parts.Length == 0)
                return false;

            foreach (var part in parts)
            {
                if (part.Length == 0 || part is "." or "..")
                    return false;
            }

            return true;
        }
    }
}
