using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies a process listing in a container.</summary>
    public sealed class ContainerProcessesParameters
    {
        /// <summary>Gets the ps-format argument.</summary>
        public string? PsArguments
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerProcessesParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["ps_args"] = this.PsArguments };
    }

    /// <summary>Contains a container process listing.</summary>
    public sealed class ContainerProcessesResponse
    {
        /// <summary>Gets process table titles.</summary>
        [JsonPropertyName("Titles")]
        public IReadOnlyList<string> Titles { get; init; } = [];

        /// <summary>Gets process table rows.</summary>
        [JsonPropertyName("Processes")]
        public IReadOnlyList<IReadOnlyList<string>> Processes { get; init; } = [];
    }

    /// <summary>Contains a container filesystem change.</summary>
    public sealed class ContainerFileSystemChangeResponse
    {
        /// <summary>Gets the changed path.</summary>
        [JsonPropertyName("Path")]
        public string Path { get; init; } = string.Empty;

        /// <summary>Gets the Docker change kind.</summary>
        [JsonPropertyName("Kind")]
        public int Kind
        {
            get; init;
        }
    }

    /// <summary>Specifies container resource settings to update.</summary>
    public sealed class ContainerUpdateParameters
    {
        /// <summary>Gets the CPU share weight.</summary>
        [JsonPropertyName("CpuShares")]
        public long? CpuShares
        {
            get; init;
        }

        /// <summary>Gets the memory limit in bytes.</summary>
        [JsonPropertyName("Memory")]
        public long? Memory
        {
            get; init;
        }
    }

    /// <summary>Contains warnings returned by a container update.</summary>
    public sealed class ContainerUpdateResponse
    {
        /// <summary>Gets Docker Engine warnings.</summary>
        [JsonPropertyName("Warnings")]
        public IReadOnlyList<string> Warnings { get; init; } = [];
    }

    /// <summary>Specifies a container TTY size.</summary>
    public sealed class ContainerResizeParameters
    {
        /// <summary>Gets the terminal height.</summary>
        public uint? Height
        {
            get; init;
        }

        /// <summary>Gets the terminal width.</summary>
        public uint? Width
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerResizeParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["h"] = this.Height?.ToString(CultureInfo.InvariantCulture),
                ["w"] = this.Width?.ToString(CultureInfo.InvariantCulture),
            };
    }

    /// <summary>Specifies Docker container prune filters.</summary>
    public sealed class ContainerPruneParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerPruneParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
    }

    /// <summary>Contains Docker container prune results.</summary>
    public sealed class ContainerPruneResponse
    {
        /// <summary>Gets removed container IDs.</summary>
        [JsonPropertyName("ContainersDeleted")]
        public IReadOnlyList<string> ContainersDeleted { get; init; } = [];

        /// <summary>Gets reclaimed space in bytes.</summary>
        [JsonPropertyName("SpaceReclaimed")]
        public long SpaceReclaimed
        {
            get; init;
        }
    }
}
