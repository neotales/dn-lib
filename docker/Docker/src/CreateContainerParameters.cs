using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies the initial configuration for a Docker container.
    /// </summary>
    public sealed class CreateContainerParameters
    {
        private readonly ContainerNetworkingConfiguration? networkingConfiguration;

        /// <summary>
        /// Gets the optional name for the created container.
        /// </summary>
        [JsonIgnore]
        public string? Name
        {
            get; init;
        }

        /// <summary>
        /// Gets the optional platform for the created container.
        /// </summary>
        [JsonIgnore]
        public string? Platform
        {
            get; init;
        }

        /// <summary>
        /// Gets the image from which to create the container.
        /// </summary>
        [JsonPropertyName("Image")]
        public string Image { get; init; } = string.Empty;

        /// <summary>
        /// Gets the command to run in the container.
        /// </summary>
        [JsonPropertyName("Cmd")]
        public IReadOnlyList<string>? Command
        {
            get; init;
        }

        /// <summary>
        /// Gets environment variables in <c>KEY=value</c> form.
        /// </summary>
        [JsonPropertyName("Env")]
        public IReadOnlyList<string>? Environment
        {
            get; init;
        }

        /// <summary>
        /// Gets the container entrypoint.
        /// </summary>
        [JsonPropertyName("Entrypoint")]
        public IReadOnlyList<string>? Entrypoint
        {
            get; init;
        }

        /// <summary>
        /// Gets the container working directory.
        /// </summary>
        [JsonPropertyName("WorkingDir")]
        public string? WorkingDirectory
        {
            get; init;
        }

        /// <summary>
        /// Gets the container hostname.
        /// </summary>
        [JsonPropertyName("Hostname")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Hostname
        {
            get; init;
        }

        /// <summary>Gets the NIS domain name.</summary>
        [JsonPropertyName("Domainname")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Domainname
        {
            get; init;
        }

        /// <summary>Gets a convenience MAC address for the selected network endpoint. Serialized in NetworkingConfig.EndpointsConfig, never the removed Config.MacAddress field. Multiple endpoints require a matching HostConfig.NetworkMode or explicit endpoint MACs.</summary>
        [JsonIgnore]
        public string? MacAddress
        {
            get; init;
        }

        /// <summary>
        /// Gets whether a TTY is allocated.
        /// </summary>
        [JsonPropertyName("Tty")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Tty
        {
            get; init;
        }

        /// <summary>
        /// Gets whether standard input stays open.
        /// </summary>
        [JsonPropertyName("OpenStdin")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? OpenStdin
        {
            get; init;
        }

        /// <summary>
        /// Gets whether standard input is attached.
        /// </summary>
        [JsonPropertyName("AttachStdin")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? AttachStdin
        {
            get; init;
        }

        /// <summary>
        /// Gets the stop signal sent to the container.
        /// </summary>
        [JsonPropertyName("StopSignal")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? StopSignal
        {
            get; init;
        }

        /// <summary>
        /// Gets the user that runs the container process.
        /// </summary>
        [JsonPropertyName("User")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? User
        {
            get; init;
        }

        /// <summary>
        /// Gets the container health check.
        /// </summary>
        [JsonPropertyName("Healthcheck")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerHealthConfig? Healthcheck
        {
            get; init;
        }

        /// <summary>
        /// Gets whether standard output is attached.
        /// </summary>
        [JsonPropertyName("AttachStdout")]
        public bool? AttachStandardOutput
        {
            get; init;
        }

        /// <summary>
        /// Gets whether standard error is attached.
        /// </summary>
        [JsonPropertyName("AttachStderr")]
        public bool? AttachStandardError
        {
            get; init;
        }

        /// <summary>
        /// Gets the container labels.
        /// </summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }

        /// <summary>Gets ports exposed by the container keyed as <c>port/protocol</c>.</summary>
        [JsonPropertyName("ExposedPorts")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, object>? ExposedPorts
        {
            get; init;
        }

        /// <summary>
        /// Gets host-specific container settings.
        /// </summary>
        [JsonPropertyName("HostConfig")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerHostConfig? HostConfig
        {
            get; init;
        }

        /// <summary>Gets create-time network endpoints. Engine 29 accepts MAC addresses on these endpoints rather than Config.MacAddress.</summary>
        [JsonPropertyName("NetworkingConfig")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerNetworkingConfiguration? NetworkingConfiguration
        {
            get => this.MacAddress is null ? this.networkingConfiguration : this.WithEndpointMacAddress();
            init => this.networkingConfiguration = value;
        }

        /// <summary>
        /// Renders CreateContainerParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["name"] = this.Name,
                ["platform"] = this.Platform,
            };
        }

        private ContainerNetworkingConfiguration WithEndpointMacAddress()
        {
            var mode = this.HostConfig?.NetworkMode;
            if (mode is "host" or "none" || mode?.StartsWith("container:", StringComparison.Ordinal) == true)
                throw new DockerConfigurationException("A MAC address requires an owned container network endpoint.");
            var endpoints = this.networkingConfiguration?.Endpoints ?? new Dictionary<string, NetworkEndpointConfiguration>(StringComparer.Ordinal);
            string name;
            if (mode is not null && endpoints.ContainsKey(mode))
                name = mode;
            else if (endpoints.Count == 1)
                name = endpoints.Keys.Single();
            else if (endpoints.Count == 0)
                name = mode is null or "default" ? "bridge" : mode;
            else
                throw new DockerConfigurationException("Select a network mode for the MAC address or set MAC addresses explicitly on individual endpoints.");
            endpoints.TryGetValue(name, out var endpoint);
            if (endpoint?.MacAddress is not null && endpoint.MacAddress != this.MacAddress)
                throw new DockerConfigurationException("The requested MAC address conflicts with its network endpoint.");
            var merged = endpoints.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            merged[name] = new NetworkEndpointConfiguration
            {
                MacAddress = this.MacAddress,
                Aliases = endpoint?.Aliases,
                Ipv4Address = endpoint?.Ipv4Address,
                Ipv6Address = endpoint?.Ipv6Address,
            };
            return new ContainerNetworkingConfiguration { Endpoints = merged };
        }
    }
}
