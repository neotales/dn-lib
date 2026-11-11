using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Filters and bounds a Docker daemon event stream.</summary>
    public sealed class DockerEventsParameters
    {
        /// <summary>Gets the earliest event time accepted by Docker.</summary>
        public string? Since
        {
            get; init;
        }

        /// <summary>Gets the latest event time accepted by Docker.</summary>
        public string? Until
        {
            get; init;
        }

        /// <summary>Gets docker event filters, such as <c>type</c> or <c>event</c>.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders DockerEventsParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["since"] = this.Since,
                ["until"] = this.Until,
                ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters),
            };
    }

    /// <summary>Represents one event emitted by Docker Engine.</summary>
    public sealed class DockerEventResponse
    {
        /// <summary>Gets the event resource type.</summary>
        public string Type { get; init; } = string.Empty;

        /// <summary>Gets the event action.</summary>
        public string Action { get; init; } = string.Empty;

        /// <summary>Gets the resource involved in the event.</summary>
        public DockerEventActor Actor { get; init; } = new();

        /// <summary>Gets the event scope.</summary>
        public string Scope { get; init; } = string.Empty;

        /// <summary>Gets the Unix event time in seconds.</summary>
        [JsonPropertyName("time")]
        public long Time
        {
            get; init;
        }

        /// <summary>Gets the Unix event time in nanoseconds.</summary>
        [JsonPropertyName("timeNano")]
        public long TimeNanoseconds
        {
            get; init;
        }
    }

    /// <summary>Identifies the resource involved in a Docker event.</summary>
    public sealed class DockerEventActor
    {
        /// <summary>Gets the resource ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets resource attributes provided by Docker.</summary>
        public IReadOnlyDictionary<string, string> Attributes { get; init; } = new Dictionary<string, string>();
    }

    /// <summary>Contains Docker Engine disk-usage data.</summary>
    public sealed class DockerDiskUsageResponse
    {
        /// <summary>Gets total image layer size in bytes.</summary>
        public long LayersSize
        {
            get; init;
        }

        /// <summary>Gets image summaries reported by Docker.</summary>
        public IReadOnlyList<ImagesListResponse> Images { get; init; } = [];

        /// <summary>Gets container summaries reported by Docker.</summary>
        public IReadOnlyList<ContainerListResponse> Containers { get; init; } = [];

        /// <summary>Gets volume records reported by Docker, including any daemon-specific usage fields.</summary>
        public IReadOnlyList<JsonElement> Volumes { get; init; } = [];

        /// <summary>Gets build-cache records reported by Docker.</summary>
        public IReadOnlyList<BuildCacheRecord> BuildCache { get; init; } = [];
    }

    /// <summary>Describes a Docker build-cache record.</summary>
    public sealed class BuildCacheRecord
    {
        /// <summary>Gets the cache record ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the parent cache record ID.</summary>
        [JsonPropertyName("Parent")]
        public string? Parent
        {
            get; init;
        }

        /// <summary>Gets the cache record type.</summary>
        [JsonPropertyName("Type")]
        public string Type { get; init; } = string.Empty;

        /// <summary>Gets the cache record description.</summary>
        [JsonPropertyName("Description")]
        public string? Description
        {
            get; init;
        }

        /// <summary>Gets the cache record size in bytes.</summary>
        [JsonPropertyName("Size")]
        public long Size
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the record is currently in use.</summary>
        [JsonPropertyName("InUse")]
        public bool InUse
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the record is shared.</summary>
        [JsonPropertyName("Shared")]
        public bool Shared
        {
            get; init;
        }

        /// <summary>Gets how many times the record has been used.</summary>
        [JsonPropertyName("UsageCount")]
        public long UsageCount
        {
            get; init;
        }

        /// <summary>Gets when the record was created.</summary>
        [JsonPropertyName("CreatedAt")]
        public DateTimeOffset CreatedAt
        {
            get; init;
        }

        /// <summary>Gets when the record was last used.</summary>
        [JsonPropertyName("LastUsedAt")]
        public DateTimeOffset? LastUsedAt
        {
            get; init;
        }
    }

    /// <summary>Contains the result of Docker registry authentication.</summary>
    public sealed class RegistryAuthenticationResponse
    {
        /// <summary>Gets Docker's status message.</summary>
        public string Status { get; init; } = string.Empty;

        /// <summary>Gets an identity token returned by the registry, when present.</summary>
        public string? IdentityToken
        {
            get; init;
        }
    }

    /// <summary>Specifies Docker build-cache pruning options.</summary>
    public sealed class BuilderPruneParameters
    {
        /// <summary>Gets whether all unused cache may be removed.</summary>
        public bool? All
        {
            get; init;
        }

        /// <summary>Gets the amount of cache storage Docker should retain, in bytes.</summary>
        public long? KeepStorage
        {
            get; init;
        }

        /// <summary>Gets docker build-cache filters.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders BuilderPruneParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["all"] = this.All?.ToString().ToLowerInvariant(),
                ["keep-storage"] = this.KeepStorage?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters),
            };
    }

    /// <summary>Contains Docker build-cache prune results.</summary>
    public sealed class BuilderPruneResponse
    {
        /// <summary>Gets cache records removed by Docker.</summary>
        public IReadOnlyList<BuildCacheRecord> CachesDeleted { get; init; } = [];

        /// <summary>Gets reclaimed storage in bytes.</summary>
        public long SpaceReclaimed
        {
            get; init;
        }
    }

    /// <summary>Specifies filters for pruning unused Docker system resources.</summary>
    public sealed class SystemPruneParameters
    {
        /// <summary>Gets whether all unused images should be pruned.</summary>
        public bool? All
        {
            get; init;
        }

        /// <summary>Gets whether unused volumes should be pruned.</summary>
        public bool? Volumes
        {
            get; init;
        }

        /// <summary>Gets docker prune filters, such as <c>until</c> or <c>label</c>.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders SystemPruneParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["all"] = this.All?.ToString().ToLowerInvariant(),
                ["volumes"] = this.Volumes?.ToString().ToLowerInvariant(),
                ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters),
            };
    }

    /// <summary>Contains resources deleted by Docker's daemon-wide prune operation.</summary>
    public sealed class SystemPruneResponse
    {
        /// <summary>Gets removed container identifiers.</summary>
        public IReadOnlyList<string> ContainersDeleted { get; init; } = [];

        /// <summary>Gets removed image identifiers.</summary>
        public IReadOnlyList<string> ImagesDeleted { get; init; } = [];

        /// <summary>Gets removed network identifiers.</summary>
        public IReadOnlyList<string> NetworksDeleted { get; init; } = [];

        /// <summary>Gets removed volume names when the daemon reports them.</summary>
        public IReadOnlyList<string> VolumesDeleted { get; init; } = [];

        /// <summary>Gets total storage reclaimed in bytes.</summary>
        public long SpaceReclaimed
        {
            get; init;
        }
    }
}
