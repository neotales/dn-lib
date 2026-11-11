using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains system information returned by <c>GET /info</c>.
    /// </summary>
    public sealed class DockerSystemInfoResponse
    {
        /// <summary>
        /// Gets the unique Docker Engine ID.
        /// </summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>
        /// Gets the number of containers known to the Docker Engine.
        /// </summary>
        [JsonPropertyName("Containers")]
        public long Containers
        {
            get; init;
        }

        /// <summary>
        /// Gets the number of running containers.
        /// </summary>
        [JsonPropertyName("ContainersRunning")]
        public long ContainersRunning
        {
            get; init;
        }

        /// <summary>
        /// Gets the number of paused containers.
        /// </summary>
        [JsonPropertyName("ContainersPaused")]
        public long ContainersPaused
        {
            get; init;
        }

        /// <summary>
        /// Gets the number of stopped containers.
        /// </summary>
        [JsonPropertyName("ContainersStopped")]
        public long ContainersStopped
        {
            get; init;
        }

        /// <summary>
        /// Gets the number of images known to the Docker Engine.
        /// </summary>
        [JsonPropertyName("Images")]
        public long Images
        {
            get; init;
        }

        /// <summary>
        /// Gets the storage driver name.
        /// </summary>
        [JsonPropertyName("Driver")]
        public string Driver { get; init; } = string.Empty;

        /// <summary>
        /// Gets the operating system on which the Docker Engine runs.
        /// </summary>
        [JsonPropertyName("OperatingSystem")]
        public string OperatingSystem { get; init; } = string.Empty;

        /// <summary>
        /// Gets the Docker Engine architecture.
        /// </summary>
        [JsonPropertyName("Architecture")]
        public string Architecture { get; init; } = string.Empty;

        /// <summary>
        /// Gets the number of CPUs available to the Docker Engine.
        /// </summary>
        [JsonPropertyName("NCPU")]
        public long CpuCount
        {
            get; init;
        }

        /// <summary>
        /// Gets the total memory available to the Docker Engine, in bytes.
        /// </summary>
        [JsonPropertyName("MemTotal")]
        public long MemoryTotal
        {
            get; init;
        }

        /// <summary>
        /// Gets the Docker root directory.
        /// </summary>
        [JsonPropertyName("DockerRootDir")]
        public string DockerRootDirectory { get; init; } = string.Empty;

        /// <summary>
        /// Gets the Docker Engine name.
        /// </summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the Docker Engine server version.
        /// </summary>
        [JsonPropertyName("ServerVersion")]
        public string ServerVersion { get; init; } = string.Empty;

        /// <summary>
        /// Gets the Engine-reported Swarm membership for this node.
        /// </summary>
        [JsonPropertyName("Swarm")]
        public DockerSwarmInfo? Swarm
        {
            get; init;
        }

        /// <summary>Gets the default logging driver.</summary>
        [JsonPropertyName("LoggingDriver")]
        public string LoggingDriver { get; init; } = string.Empty;

        /// <summary>Gets the cgroup driver.</summary>
        [JsonPropertyName("CgroupDriver")]
        public string CgroupDriver { get; init; } = string.Empty;

        /// <summary>Gets the cgroup version.</summary>
        [JsonPropertyName("CgroupVersion")]
        public string CgroupVersion { get; init; } = string.Empty;

        /// <summary>Gets the kernel version.</summary>
        [JsonPropertyName("KernelVersion")]
        public string KernelVersion { get; init; } = string.Empty;

        /// <summary>Gets the operating system type, such as <c>linux</c>.</summary>
        [JsonPropertyName("OSType")]
        public string OsType { get; init; } = string.Empty;

        /// <summary>Gets the default runtime name.</summary>
        [JsonPropertyName("DefaultRuntime")]
        public string DefaultRuntime { get; init; } = string.Empty;

        /// <summary>Gets the init binary name.</summary>
        [JsonPropertyName("InitBinary")]
        public string InitBinary { get; init; } = string.Empty;

        /// <summary>Gets a value indicating whether the daemon is in debug mode.</summary>
        [JsonPropertyName("Debug")]
        public bool Debug
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether experimental features are enabled.</summary>
        [JsonPropertyName("ExperimentalBuild")]
        public bool ExperimentalBuild
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether live restore is enabled.</summary>
        [JsonPropertyName("LiveRestoreEnabled")]
        public bool LiveRestoreEnabled
        {
            get; init;
        }

        /// <summary>Gets daemon security options.</summary>
        [JsonPropertyName("SecurityOptions")]
        public IReadOnlyList<string> SecurityOptions { get; init; } = [];

        /// <summary>Gets named container runtimes.</summary>
        [JsonPropertyName("Runtimes")]
        public JsonElement Runtimes
        {
            get; init;
        }

        /// <summary>Gets plugin names grouped by plugin type.</summary>
        [JsonPropertyName("Plugins")]
        public JsonElement Plugins
        {
            get; init;
        }

        /// <summary>Gets storage-driver status pairs.</summary>
        [JsonPropertyName("DriverStatus")]
        public JsonElement DriverStatus
        {
            get; init;
        }

        /// <summary>Gets registry configuration, including insecure registries.</summary>
        [JsonPropertyName("RegistryConfig")]
        public JsonElement RegistryConfig
        {
            get; init;
        }
    }

    /// <summary>Swarm membership reported by <c>GET /info</c>.</summary>
    public sealed class DockerSwarmInfo
    {
        /// <summary>Gets the local Swarm node identifier when the node is in a cluster.</summary>
        [JsonPropertyName("NodeID")]
        public string NodeId { get; init; } = string.Empty;

        /// <summary>
        /// Gets the local node state, such as <c>inactive</c>, <c>pending</c>,
        /// <c>active</c>, <c>error</c>, or <c>locked</c>.
        /// </summary>
        [JsonPropertyName("LocalNodeState")]
        public string LocalNodeState { get; init; } = string.Empty;

        /// <summary>
        /// Gets a value indicating whether this node can accept manager API calls such as
        /// service create.
        /// </summary>
        [JsonPropertyName("ControlAvailable")]
        public bool ControlAvailable
        {
            get; init;
        }
    }
}
