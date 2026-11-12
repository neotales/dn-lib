using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies Docker network list filters.</summary>
    public sealed class NetworkListParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders NetworkListParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
        }
    }

    /// <summary>Specifies a Docker network to create.</summary>
    public sealed class NetworkCreateParameters
    {
        /// <summary>Gets the network name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets the network driver.</summary>
        [JsonPropertyName("Driver")]
        public string? Driver
        {
            get; init;
        }

        /// <summary>Gets whether the network is internal.</summary>
        [JsonPropertyName("Internal")]
        public bool? Internal
        {
            get; init;
        }

        /// <summary>Gets whether containers may attach to the network.</summary>
        [JsonPropertyName("Attachable")]
        public bool? Attachable
        {
            get; init;
        }

        /// <summary>Gets network driver options.</summary>
        [JsonPropertyName("Options")]
        public IReadOnlyDictionary<string, string>? Options
        {
            get; init;
        }

        /// <summary>Gets network labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }

        /// <summary>
        /// Gets whether the network allocates IPv4 addresses.
        /// </summary>
        [JsonPropertyName("EnableIPv4")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? EnableIPv4
        {
            get; init;
        }

        /// <summary>
        /// Gets whether the network allocates IPv6 addresses.
        /// </summary>
        [JsonPropertyName("EnableIPv6")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? EnableIPv6
        {
            get; init;
        }

        /// <summary>
        /// Gets the address management the network allocates from.
        /// </summary>
        [JsonPropertyName("IPAM")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public NetworkIpam? Ipam
        {
            get; init;
        }
    }

    /// <summary>
    /// How a network allocates addresses.
    /// </summary>
    public sealed class NetworkIpam
    {
        /// <summary>
        /// Gets the IPAM driver, such as default or none.
        /// </summary>
        [JsonPropertyName("Driver")]
        public string? Driver
        {
            get; init;
        }

        /// <summary>
        /// Gets the pools the driver allocates from.
        /// </summary>
        [JsonPropertyName("Config")]
        public IReadOnlyList<NetworkIpamPool>? Config
        {
            get; init;
        }

        /// <summary>
        /// Gets driver specific options, passed through verbatim.
        /// </summary>
        [JsonPropertyName("Options")]
        public IReadOnlyDictionary<string, string>? Options
        {
            get; init;
        }
    }

    /// <summary>
    /// One range of addresses a network allocates from.
    /// </summary>
    public sealed class NetworkIpamPool
    {
        /// <summary>
        /// Gets the CIDR the pool allocates from.
        /// </summary>
        [JsonPropertyName("Subnet")]
        public string? Subnet
        {
            get; init;
        }

        /// <summary>
        /// Gets the dynamic pool inside the subnet that is handed out automatically.
        /// </summary>
        [JsonPropertyName("IPRange")]
        public string? IpRange
        {
            get; init;
        }

        /// <summary>
        /// Gets the gateway address for the subnet.
        /// </summary>
        [JsonPropertyName("Gateway")]
        public string? Gateway
        {
            get; init;
        }

        /// <summary>
        /// Gets the address the network name resolves to, per auxiliary name.
        /// </summary>
        [JsonPropertyName("AuxiliaryAddresses")]
        public IReadOnlyDictionary<string, string>? AuxiliaryAddresses
        {
            get; init;
        }
    }

    /// <summary>Contains a Docker network creation response.</summary>
    public sealed class NetworkCreateResponse
    {
        /// <summary>Gets the created network ID.</summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets a warning returned by the Docker Engine.</summary>
        [JsonPropertyName("Warning")]
        public string? Warning
        {
            get; init;
        }
    }

    /// <summary>Contains Docker network information.</summary>
    public sealed class NetworkResponse
    {
        /// <summary>Gets the network name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets the network ID.</summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the network driver.</summary>
        [JsonPropertyName("Driver")]
        public string Driver { get; init; } = string.Empty;

        /// <summary>Gets the network scope.</summary>
        [JsonPropertyName("Scope")]
        public string Scope { get; init; } = string.Empty;

        /// <summary>Gets network labels.</summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }
    }

    /// <summary>Specifies a container connection to a Docker network.</summary>
    public sealed class NetworkConnectParameters
    {
        /// <summary>Gets the container ID or name.</summary>
        [JsonPropertyName("Container")]
        public string Container { get; init; } = string.Empty;

        /// <summary>Gets endpoint configuration, including aliases and IP addresses.</summary>
        [JsonPropertyName("EndpointConfig")]
        public NetworkEndpointConfiguration? EndpointConfiguration
        {
            get; init;
        }
    }

    /// <summary>Specifies a container disconnection from a Docker network.</summary>
    public sealed class NetworkDisconnectParameters
    {
        /// <summary>Gets the container ID or name.</summary>
        [JsonPropertyName("Container")]
        public string Container { get; init; } = string.Empty;

        /// <summary>Gets whether Docker should force disconnection.</summary>
        [JsonPropertyName("Force")]
        public bool? Force
        {
            get; init;
        }
    }

    /// <summary>Specifies Docker network endpoint settings.</summary>
    public sealed class NetworkEndpointConfiguration
    {
        /// <summary>Gets the endpoint MAC address, including at container creation.</summary>
        [JsonPropertyName("MacAddress")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? MacAddress
        {
            get; init;
        }

        /// <summary>Gets endpoint aliases.</summary>
        [JsonPropertyName("Aliases")]
        public IReadOnlyList<string>? Aliases
        {
            get; init;
        }

        /// <summary>Gets the requested IPv4 address.</summary>
        [JsonPropertyName("IPv4Address")]
        public string? Ipv4Address
        {
            get; init;
        }

        /// <summary>Gets the requested IPv6 address.</summary>
        [JsonPropertyName("IPv6Address")]
        public string? Ipv6Address
        {
            get; init;
        }
    }

    /// <summary>Create-time container network attachments.</summary>
    public sealed class ContainerNetworkingConfiguration
    {
        /// <summary>Gets endpoint settings keyed by Engine network name.</summary>
        [JsonPropertyName("EndpointsConfig")]
        public IReadOnlyDictionary<string, NetworkEndpointConfiguration> Endpoints { get; init; } = new Dictionary<string, NetworkEndpointConfiguration>(StringComparer.Ordinal);
    }

    /// <summary>Specifies Docker network prune filters.</summary>
    public sealed class NetworkPruneParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders NetworkPruneParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
        }
    }

    /// <summary>Contains Docker network prune results.</summary>
    public sealed class NetworkPruneResponse
    {
        /// <summary>Gets removed network names.</summary>
        [JsonPropertyName("NetworksDeleted")]
        public IReadOnlyList<string> NetworksDeleted { get; init; } = [];
    }
}
