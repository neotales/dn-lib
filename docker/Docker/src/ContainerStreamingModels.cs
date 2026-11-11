using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Selects the opt-in transport used for an interactive container attachment.</summary>
    public enum ContainerAttachTransport
    {
        /// <summary>Docker's established HTTP connection-hijack protocol.</summary>
        Hijack,

        /// <summary>Docker's WebSocket attachment endpoint (Engine API 1.42 or later for stream selection). Available only when the configured transport supports equivalent duplex semantics.</summary>
        WebSocket,
    }

    /// <summary>Specifies which streams to attach to a container.</summary>
    public sealed class ContainerAttachParameters
    {
        /// <summary>Gets the attachment transport. Hijack remains the compatibility default.</summary>
        public ContainerAttachTransport Transport { get; init; } = ContainerAttachTransport.Hijack;

        /// <summary>Gets whether to keep the attachment open.</summary>
        public bool? Stream
        {
            get; init;
        }

        /// <summary>Gets whether standard input is attached.</summary>
        public bool? StandardInput
        {
            get; init;
        }

        /// <summary>Gets whether standard output is attached.</summary>
        public bool? StandardOutput
        {
            get; init;
        }

        /// <summary>Gets whether standard error is attached.</summary>
        public bool? StandardError
        {
            get; init;
        }

        /// <summary>Gets whether to include previous log output.</summary>
        public bool? Logs
        {
            get; init;
        }

        /// <summary>Gets the detach key sequence.</summary>
        public string? DetachKeys
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerAttachParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["stream"] = this.Stream?.ToString().ToLowerInvariant(),
                ["stdin"] = this.StandardInput?.ToString().ToLowerInvariant(),
                ["stdout"] = this.StandardOutput?.ToString().ToLowerInvariant(),
                ["stderr"] = this.StandardError?.ToString().ToLowerInvariant(),
                ["logs"] = this.Logs?.ToString().ToLowerInvariant(),
                ["detachKeys"] = this.DetachKeys,
            };
    }

    /// <summary>Specifies an archive path inside a container.</summary>
    public sealed class ContainerArchiveParameters
    {
        /// <summary>Gets the absolute container path.</summary>
        public string Path { get; init; } = string.Empty;

        /// <summary>
        /// Renders ContainerArchiveParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["path"] = this.Path };
    }

    /// <summary>Specifies how a tar archive is extracted into a container.</summary>
    public sealed class ContainerArchiveExtractParameters
    {
        /// <summary>Gets the destination directory inside the container.</summary>
        public string Path { get; init; } = string.Empty;

        /// <summary>Gets whether a directory may be replaced by a non-directory.</summary>
        public bool? AllowOverwriteDirectoryWithFile
        {
            get; init;
        }

        /// <summary>Gets whether to preserve archive UID and GID values.</summary>
        public bool? CopyUserAndGroup
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerArchiveExtractParameters as the query string the Engine expects,
        /// omitting anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["path"] = this.Path,
                ["noOverwriteDirNonDir"] = this.AllowOverwriteDirectoryWithFile?.ToString().ToLowerInvariant(),
                ["copyUIDGID"] = this.CopyUserAndGroup?.ToString().ToLowerInvariant(),
            };
    }

    /// <summary>Contains metadata for a container path returned with an archive.</summary>
    public sealed class ContainerPathStatResponse
    {
        /// <summary>Gets the path's name.</summary>
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets the path size in bytes.</summary>
        [JsonPropertyName("size")]
        public long Size
        {
            get; init;
        }

        /// <summary>Gets the Unix file mode.</summary>
        [JsonPropertyName("mode")]
        public uint Mode
        {
            get; init;
        }

        /// <summary>Gets the modification time.</summary>
        [JsonPropertyName("mtime")]
        public DateTimeOffset ModifiedAt
        {
            get; init;
        }

        /// <summary>Gets the symbolic-link target, if any.</summary>
        [JsonPropertyName("linkTarget")]
        public string LinkTarget { get; init; } = string.Empty;
    }

    /// <summary>Contains a tar archive and its Docker path metadata.</summary>
    public sealed class ContainerArchiveResponse : IDisposable, IAsyncDisposable
    {
        /// <summary>Gets the archive path metadata.</summary>
        public ContainerPathStatResponse Stat { get; init; } = new();

        /// <summary>Gets the tar archive stream. Disposing this response disposes the stream.</summary>
        public Stream Stream { get; init; } = Stream.Null;

        /// <inheritdoc />
        public void Dispose()
            => this.Stream.Dispose();

        /// <inheritdoc />
        public ValueTask DisposeAsync()
            => this.Stream.DisposeAsync();
    }
}
