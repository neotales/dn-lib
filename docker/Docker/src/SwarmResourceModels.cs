using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies filters for Docker Swarm resource lists.</summary>
    public abstract class SwarmResourceListParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders SwarmResourceListParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
        }
    }

    /// <summary>Specifies filters for Docker Swarm config lists.</summary>
    public sealed class ConfigListParameters : SwarmResourceListParameters;

    /// <summary>Specifies a Docker Swarm config.</summary>
    public sealed class ConfigCreateParameters
    {
        /// <summary>Gets the config name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets config labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }

        /// <summary>Gets the config data. Docker serializes this as base64.</summary>
        [JsonPropertyName("Data")]
        public byte[]? Data
        {
            get; init;
        }
    }

    /// <summary>Contains a Docker Swarm config creation response.</summary>
    public sealed class ConfigCreateResponse
    {
        /// <summary>Gets the created config ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;
    }

    /// <summary>Contains Docker Swarm config metadata and data.</summary>
    public sealed class ConfigResponse
    {
        /// <summary>Gets the config ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the config version index.</summary>
        [JsonPropertyName("Version")]
        public DockerResourceVersion? Version
        {
            get; init;
        }

        /// <summary>Gets the config specification.</summary>
        [JsonPropertyName("Spec")]
        public ConfigCreateParameters? Specification
        {
            get; init;
        }

        /// <summary>Gets when the config was created.</summary>
        [JsonIgnore]
        public DateTimeOffset? CreatedAt
        {
            get;
            private set;
        }

        /// <summary>Gets when the config was last updated.</summary>
        [JsonIgnore]
        public DateTimeOffset? UpdatedAt
        {
            get;
            private set;
        }

        [JsonPropertyName("CreatedAt")]
        [JsonInclude]
        private DateTimeOffset? CreatedAtWire
        {
            init
            {
                this.CreatedAt = value;
            }
        }

        [JsonPropertyName("UpdatedAt")]
        [JsonInclude]
        private DateTimeOffset? UpdatedAtWire
        {
            init
            {
                this.UpdatedAt = value;
            }
        }
    }

    /// <summary>Specifies filters for Docker Swarm secret lists.</summary>
    public sealed class SecretListParameters : SwarmResourceListParameters;

    /// <summary>Specifies a Docker Swarm secret.</summary>
    public sealed class SecretCreateParameters
    {
        /// <summary>Gets the secret name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets secret labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }

        /// <summary>Gets the secret data. Docker serializes this as base64.</summary>
        [JsonPropertyName("Data")]
        public byte[]? Data
        {
            get; init;
        }

        /// <summary>Gets the external secret driver, when one is set.</summary>
        [JsonPropertyName("Driver")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SwarmDriverSpec? Driver
        {
            get; init;
        }
    }

    /// <summary>Names a Swarm secret or plugin driver.</summary>
    public sealed class SwarmDriverSpec
    {
        /// <summary>Gets the driver name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets driver-specific options.</summary>
        [JsonPropertyName("Options")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? Options
        {
            get; init;
        }
    }

    /// <summary>Contains a Docker Swarm secret creation response.</summary>
    public sealed class SecretCreateResponse
    {
        /// <summary>Gets the created secret ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;
    }

    /// <summary>Contains Docker Swarm secret metadata.</summary>
    public sealed class SecretResponse
    {
        /// <summary>Gets the secret ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the secret version index.</summary>
        [JsonPropertyName("Version")]
        public DockerResourceVersion? Version
        {
            get; init;
        }

        /// <summary>Gets the secret specification.</summary>
        [JsonPropertyName("Spec")]
        public SecretCreateParameters? Specification
        {
            get; init;
        }

        /// <summary>Gets when the secret was created.</summary>
        [JsonIgnore]
        public DateTimeOffset? CreatedAt
        {
            get;
            private set;
        }

        /// <summary>Gets when the secret was last updated.</summary>
        [JsonIgnore]
        public DateTimeOffset? UpdatedAt
        {
            get;
            private set;
        }

        [JsonPropertyName("CreatedAt")]
        [JsonInclude]
        private DateTimeOffset? CreatedAtWire
        {
            init
            {
                this.CreatedAt = value;
            }
        }

        [JsonPropertyName("UpdatedAt")]
        [JsonInclude]
        private DateTimeOffset? UpdatedAtWire
        {
            init
            {
                this.UpdatedAt = value;
            }
        }
    }

    /// <summary>Contains a Docker Swarm object version.</summary>
    public sealed class DockerResourceVersion
    {
        /// <summary>Gets the monotonically increasing version index.</summary>
        [JsonPropertyName("Index")]
        public long Index
        {
            get; init;
        }
    }
}
