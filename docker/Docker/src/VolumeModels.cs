using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies Docker volume list filters.</summary>
    public sealed class VolumeListParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders VolumeListParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
        }
    }

    /// <summary>Specifies a Docker volume to create.</summary>
    public sealed class VolumeCreateParameters
    {
        /// <summary>Gets the optional volume name.</summary>
        [JsonPropertyName("Name")]
        public string? Name
        {
            get; init;
        }

        /// <summary>Gets the volume driver.</summary>
        [JsonPropertyName("Driver")]
        public string? Driver
        {
            get; init;
        }

        /// <summary>Gets volume driver options.</summary>
        [JsonPropertyName("DriverOpts")]
        public IReadOnlyDictionary<string, string>? DriverOptions
        {
            get; init;
        }

        /// <summary>Gets volume labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }
    }

    /// <summary>Contains Docker volume information.</summary>
    public sealed class VolumeResponse
    {
        /// <summary>Gets the volume name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets the volume driver.</summary>
        [JsonPropertyName("Driver")]
        public string Driver { get; init; } = string.Empty;

        /// <summary>Gets the mount point.</summary>
        [JsonPropertyName("Mountpoint")]
        public string MountPoint { get; init; } = string.Empty;

        /// <summary>Gets the volume scope.</summary>
        [JsonPropertyName("Scope")]
        public string Scope { get; init; } = string.Empty;

        /// <summary>Gets volume labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }
    }

    /// <summary>Contains the Docker volume list response.</summary>
    public sealed class VolumeListResponse
    {
        /// <summary>Gets matching volumes.</summary>
        [JsonPropertyName("Volumes")]
        public IReadOnlyList<VolumeResponse> Volumes { get; init; } = [];

        /// <summary>Gets Docker Engine warnings.</summary>
        [JsonPropertyName("Warnings")]
        public IReadOnlyList<string> Warnings { get; init; } = [];
    }

    /// <summary>Specifies Docker volume prune filters.</summary>
    public sealed class VolumePruneParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders VolumePruneParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
        }
    }

    /// <summary>Contains Docker volume prune results.</summary>
    public sealed class VolumePruneResponse
    {
        /// <summary>Gets removed volume names.</summary>
        [JsonPropertyName("VolumesDeleted")]
        public IReadOnlyList<string> VolumesDeleted { get; init; } = [];

        /// <summary>Gets reclaimed space in bytes.</summary>
        [JsonPropertyName("SpaceReclaimed")]
        public long SpaceReclaimed
        {
            get; init;
        }
    }
}
