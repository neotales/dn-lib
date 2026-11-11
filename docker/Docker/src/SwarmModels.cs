using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies a Swarm initialization request.</summary>
    public sealed class SwarmInitializeParameters
    {
        /// <summary>Gets the manager listen address.</summary>
        [JsonPropertyName("ListenAddr")]
        public string ListenAddress { get; init; } = string.Empty;

        /// <summary>Gets the advertised manager address.</summary>
        [JsonPropertyName("AdvertiseAddr")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AdvertiseAddress
        {
            get; init;
        }
    }

    /// <summary>Specifies a Swarm join request.</summary>
    public sealed class SwarmJoinParameters
    {
        /// <summary>Gets the Swarm join token.</summary>
        [JsonPropertyName("JoinToken")]
        public string JoinToken { get; init; } = string.Empty;

        /// <summary>Gets the local listen address used while joining.</summary>
        [JsonPropertyName("ListenAddr")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ListenAddress
        {
            get; init;
        }

        /// <summary>Gets the advertised address used while joining.</summary>
        [JsonPropertyName("AdvertiseAddr")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AdvertiseAddress
        {
            get; init;
        }

        /// <summary>Gets a remote manager address.</summary>
        [JsonPropertyName("RemoteAddrs")]
        public IReadOnlyList<string> RemoteAddresses { get; init; } = [];

        /// <summary>Gets the first configured remote manager address.</summary>
        [JsonIgnore]
        public string? RemoteAddress
            => this.RemoteAddresses[0];
    }

    /// <summary>Specifies a Swarm leave request.</summary>
    public sealed class SwarmLeaveParameters
    {
        /// <summary>Gets whether to force leaving the Swarm.</summary>
        [JsonPropertyName("Force")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Force
        {
            get; init;
        }
    }

    /// <summary>Specifies a Swarm unlock request.</summary>
    public sealed class SwarmUnlockParameters
    {
        /// <summary>Gets the Swarm unlock key.</summary>
        [JsonPropertyName("UnlockKey")]
        public string UnlockKey { get; init; } = string.Empty;
    }

    /// <summary>Contains a Swarm unlock key.</summary>
    public sealed class SwarmUnlockResponse
    {
        /// <summary>Gets the unlock key.</summary>
        [JsonPropertyName("UnlockKey")]
        public string UnlockKey { get; init; } = string.Empty;
    }

    /// <summary>Contains the Docker Engine's Swarm metadata.</summary>
    public sealed class SwarmInspectResponse
    {
        /// <summary>Gets the Swarm ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the Swarm version.</summary>
        [JsonPropertyName("Version")]
        public DockerResourceVersion? Version
        {
            get; init;
        }

        /// <summary>Gets the raw Swarm specification.</summary>
        [JsonPropertyName("Spec")]
        public JsonElement Specification
        {
            get; init;
        }

        /// <summary>Gets the manager and worker join tokens.</summary>
        [JsonPropertyName("JoinTokens")]
        public SwarmJoinTokens? JoinTokens
        {
            get; init;
        }
    }

    /// <summary>Contains Swarm join tokens from <c>GET /swarm</c>.</summary>
    public sealed class SwarmJoinTokens
    {
        /// <summary>Gets the worker join token.</summary>
        [JsonPropertyName("Worker")]
        public string Worker { get; init; } = string.Empty;

        /// <summary>Gets the manager join token.</summary>
        [JsonPropertyName("Manager")]
        public string Manager { get; init; } = string.Empty;
    }

    /// <summary>Specifies a Swarm configuration update.</summary>
    public sealed class SwarmUpdateParameters
    {
        /// <summary>Gets the Swarm name.</summary>
        [JsonPropertyName("Name")]
        public string? Name
        {
            get; init;
        }

        /// <summary>Gets custom Swarm labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }
    }

    /// <summary>Specifies a Swarm service.</summary>
    public sealed class SwarmServiceCreateParameters
    {
        /// <summary>Gets the service name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets service labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }

        /// <summary>Gets the Docker task template.</summary>
        [JsonPropertyName("TaskTemplate")]
        public JsonElement? TaskTemplate
        {
            get; init;
        }

        /// <summary>Gets the raw replicated or global service mode.</summary>
        [JsonPropertyName("Mode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? Mode
        {
            get; init;
        }

        /// <summary>Gets the raw service endpoint specification.</summary>
        [JsonPropertyName("EndpointSpec")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? EndpointSpec
        {
            get; init;
        }

        /// <summary>Gets the raw service network attachments.</summary>
        [JsonPropertyName("Networks")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? Networks
        {
            get; init;
        }

        /// <summary>Gets the raw service update configuration.</summary>
        [JsonPropertyName("UpdateConfig")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? UpdateConfig
        {
            get; init;
        }

        /// <summary>Gets the raw service rollback configuration.</summary>
        [JsonPropertyName("RollbackConfig")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? RollbackConfig
        {
            get; init;
        }
    }

    /// <summary>Specifies Docker Swarm service list filters.</summary>
    public sealed class SwarmServiceListParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders SwarmServiceListParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
    }

    /// <summary>Contains a created Swarm service ID.</summary>
    public sealed class SwarmServiceCreateResponse
    {
        /// <summary>Gets the created service ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;
    }

    /// <summary>Contains Docker Swarm service metadata.</summary>
    public sealed class SwarmServiceResponse
    {
        /// <summary>Gets the service ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the service version.</summary>
        [JsonPropertyName("Version")]
        public DockerResourceVersion? Version
        {
            get; init;
        }

        /// <summary>Gets the raw service specification.</summary>
        [JsonPropertyName("Spec")]
        public JsonElement Specification
        {
            get; init;
        }

        /// <summary>Gets published ports and virtual IPs.</summary>
        [JsonPropertyName("Endpoint")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? Endpoint
        {
            get; init;
        }

        /// <summary>Gets running and desired task counts.</summary>
        [JsonPropertyName("ServiceStatus")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? ServiceStatus
        {
            get; init;
        }
    }

    /// <summary>Contains a Swarm service update response.</summary>
    public sealed class SwarmServiceUpdateResponse
    {
        /// <summary>Gets whether Docker reported any warnings.</summary>
        [JsonPropertyName("Warnings")]
        public IReadOnlyList<string> Warnings { get; init; } = [];
    }

    /// <summary>Specifies a Swarm node update.</summary>
    public sealed class SwarmNodeUpdateParameters
    {
        /// <summary>Gets the node availability.</summary>
        [JsonPropertyName("Availability")]
        public string? Availability
        {
            get; init;
        }

        /// <summary>Gets the node role.</summary>
        [JsonPropertyName("Role")]
        public string? Role
        {
            get; init;
        }

        /// <summary>Gets node labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }
    }

    /// <summary>Contains Docker Swarm node metadata.</summary>
    public sealed class SwarmNodeResponse
    {
        /// <summary>Gets the node ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the node version.</summary>
        [JsonPropertyName("Version")]
        public DockerResourceVersion? Version
        {
            get; init;
        }

        /// <summary>Gets the raw node specification.</summary>
        [JsonPropertyName("Spec")]
        public JsonElement Specification
        {
            get; init;
        }

        /// <summary>Gets the raw node status.</summary>
        [JsonIgnore]
        public JsonElement Status
        {
            get;
            private set;
        }

        /// <summary>Gets the raw node description.</summary>
        [JsonIgnore]
        public JsonElement Description
        {
            get;
            private set;
        }

        /// <summary>Gets the raw manager status.</summary>
        [JsonIgnore]
        public JsonElement ManagerStatus
        {
            get;
            private set;
        }

        [JsonPropertyName("Status")]
        [JsonInclude]
        private JsonElement StatusWire
        {
            init
            {
                this.Status = value;
            }
        }

        [JsonPropertyName("Description")]
        [JsonInclude]
        private JsonElement DescriptionWire
        {
            init
            {
                this.Description = value;
            }
        }

        [JsonPropertyName("ManagerStatus")]
        [JsonInclude]
        private JsonElement ManagerStatusWire
        {
            init
            {
                this.ManagerStatus = value;
            }
        }
    }
}
