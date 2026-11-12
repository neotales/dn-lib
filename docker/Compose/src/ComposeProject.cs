using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Neotales.Docker.Compose
{

    /// <summary>Controls treatment of attributes not implemented by this Compose subset.</summary>
    public enum ComposeValidationMode
    {

        /// <summary>
        /// Unsupported attributes are reported as warnings, and the attribute is ignored.
        /// </summary>
        Default,

        /// <summary>
        /// Unsupported attributes are reported as errors, and resolution stops.
        /// </summary>
        Strict,

        /// <summary>
        /// Unsupported attributes are kept in the diagnostics and resolution continues.
        /// </summary>
        Loose,
    }

    /// <summary>
    /// How a mount reaches the container.
    /// </summary>
    public enum ComposeMountType
    {
        /// <summary>
        /// A host path mounted into the container.
        /// </summary>
        Bind,

        /// <summary>
        /// A named volume mounted into the container.
        /// </summary>
        Volume,

        /// <summary>
        /// An in-memory filesystem mounted into the container.
        /// </summary>
        Tmpfs,
    }

    /// <summary>
    /// One port mapping, with the published port already resolved from the short and the long form.
    /// </summary>
    /// <param name="Target">
    /// The container port the mapping targets, or the path inside the container the material is
    /// exposed at.
    /// </param>
    /// <param name="Published">
    /// The host port, or null when the document did not publish one.
    /// </param>
    /// <param name="Protocol">
    /// The transport protocol, `tcp` unless the document said otherwise.
    /// </param>
    /// <param name="HostIp">
    /// The host address the port is published on, or null for every address.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposePort(int Target, int? Published, string Protocol, string? HostIp, ComposeSourceSpan Span);

    /// <summary>
    /// One mount on a service, with the source already classified as a bind, a volume or a tmpfs.
    /// </summary>
    /// <param name="Type">
    /// How the mount or resource reaches the container.
    /// </param>
    /// <param name="Source">
    /// The host path, volume name or resource the value refers to.
    /// </param>
    /// <param name="Target">
    /// The container port the mapping targets, or the path inside the container the material is
    /// exposed at.
    /// </param>
    /// <param name="ReadOnly">
    /// Whether the mount or the material is read-only inside the container.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeMount(ComposeMountType Type, string? Source, string Target, bool ReadOnly, ComposeSourceSpan Span);

    /// <summary>
    /// One `depends_on` edge, with the condition to wait for and whether it is required.
    /// </summary>
    /// <param name="Service">
    /// The service the value belongs to.
    /// </param>
    /// <param name="Condition">
    /// The condition to wait for: `service_started`, `service_healthy` or
    /// `service_completed_successfully`.
    /// </param>
    /// <param name="Required">
    /// False when the document marked the dependency optional, so a missing service is not an
    /// error.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeDependency(string Service, string Condition, bool Required, ComposeSourceSpan Span);

    /// <summary>
    /// One network a service attaches to, with the aliases it answers to there.
    /// </summary>
    /// <param name="Name">
    /// The Compose attribute name, or the name of the resource the value belongs to.
    /// </param>
    /// <param name="Aliases">
    /// The extra names the service answers to on that network.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeServiceNetwork(string Name, IReadOnlyList<string> Aliases, ComposeSourceSpan Span)
    {
        /// <summary>Gets the network-specific MAC address.</summary>
        public string? MacAddress
        {
            get; init;
        }

        /// <summary>Gets the priority used to choose the network receiving a service-level MAC address.</summary>
        public long Priority
        {
            get; init;
        }
    }

    /// <summary>
    /// A service's reference to a config or a secret, with the target path or environment variable
    /// it is exposed as.
    /// </summary>
    /// <param name="Source">
    /// The host path, volume name or resource the value refers to.
    /// </param>
    /// <param name="Target">
    /// The path inside the container, or null for an environment variable.
    /// </param>
    /// <param name="ReadOnly">
    /// Whether the mount or the material is read-only inside the container.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeServiceResourceReference(string Source, string Target, bool ReadOnly, ComposeSourceSpan Span);

    /// <summary>
    /// A network, volume, config or secret the project declares, with the short and long forms
    /// already reconciled.
    /// </summary>
    /// <param name="Key">
    /// The key the resource was declared under.
    /// </param>
    /// <param name="Name">
    /// The Compose attribute name, or the name of the resource the value belongs to.
    /// </param>
    /// <param name="External">
    /// The resource already exists and is referenced rather than created.
    /// </param>
    /// <param name="File">
    /// A host file the material is read from, when the policy permits it.
    /// </param>
    /// <param name="Environment">
    /// The environment variable the material is read from.
    /// </param>
    /// <param name="Content">
    /// The material written inline in the document.
    /// </param>
    /// <param name="Labels">
    /// The labels applied to the created resource or the built image.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeResource(
        string Key,
        string Name,
        bool External,
        string? File,
        string? Environment,
        string? Content,
        IReadOnlyDictionary<string, string> Labels,
        ComposeSourceSpan Span)
    {

        /// <summary>
        /// Gets the driver the resource is created with, for a network or a volume.
        /// </summary>
        public string? Driver
        {
            get; init;
        }

        /// <summary>
        /// Gets the driver options, keyed exactly as the driver spells them.
        /// </summary>
        public IReadOnlyDictionary<string, string> DriverOptions
        {
            get; init;
        }

        =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// Gets a value indicating whether Swarm services may attach to the network.
        /// </summary>
        public bool? Attachable
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the network allocates IPv4 addresses.
        /// </summary>
        public bool? EnableIPv4
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the network allocates IPv6 addresses.
        /// </summary>
        public bool? EnableIPv6
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the network is isolated from the host's external interfaces.
        /// </summary>
        public bool? Internal
        {
            get; init;
        }

        /// <summary>
        /// Gets the address management the network is created with.
        /// </summary>
        public ComposeIpam? Ipam
        {
            get; init;
        }
    }

    /// <summary>
    /// One address pool a network allocates from.
    /// </summary>
    /// <param name="Subnet">
    /// The subnet the pool allocates from.
    /// </param>
    /// <param name="IpRange">
    /// The range inside the subnet that dynamic allocation uses.
    /// </param>
    /// <param name="Gateway">
    /// The gateway address of the pool.
    /// </param>
    /// <param name="AuxiliaryAddresses">
    /// Named addresses the network advertises alongside the gateway.
    /// </param>
    public sealed record ComposeIpamPool(
        string? Subnet,
        string? IpRange,
        string? Gateway,
        IReadOnlyDictionary<string, string> AuxiliaryAddresses);

    /// <summary>
    /// The `ipam` block of a network.
    /// </summary>
    /// <param name="Driver">
    /// The driver the resource or request is created with.
    /// </param>
    /// <param name="Pools">
    /// The pools addresses are allocated from.
    /// </param>
    /// <param name="Options">
    /// The driver or logging options, keyed as the driver spells them.
    /// </param>
    public sealed record ComposeIpam(
        string? Driver,
        IReadOnlyList<ComposeIpamPool> Pools,
        IReadOnlyDictionary<string, string> Options);

    /// <summary>
    /// The `build` block of a service, expanded from every short form the Compose specification
    /// allows.
    /// </summary>
    /// <param name="Context">
    /// The build context path, relative to the project directory.
    /// </param>
    /// <param name="Dockerfile">
    /// The Dockerfile path inside the context, or null for the context's own default.
    /// </param>
    /// <param name="Target">
    /// The build stage to stop at.
    /// </param>
    /// <param name="Platform">
    /// The platform the image is built for or the container runs on.
    /// </param>
    /// <param name="Pull">
    /// Whether the base image is pulled even when it is present.
    /// </param>
    /// <param name="Arguments">
    /// The build arguments. They reach the build and are never written into an image layer.
    /// </param>
    /// <param name="Labels">
    /// The labels stamped on the built image.
    /// </param>
    /// <param name="CacheFrom">
    /// The cache sources the build may import from.
    /// </param>
    public sealed record ComposeBuildSettings(
        string Context,
        string? Dockerfile,
        string? Target,
        string? Platform,
        bool? Pull,
        IReadOnlyDictionary<string, string> Arguments,
        IReadOnlyDictionary<string, string> Labels,
        IReadOnlyList<string> CacheFrom)
    {
        /// <summary>Gets build secret references, with target naming the Dockerfile secret ID.</summary>
        public IReadOnlyList<ComposeServiceResourceReference> Secrets { get; init; } = [];

        /// <summary>Gets SSH mount IDs mapped to agent paths; empty paths use the default agent.</summary>
        public IReadOnlyDictionary<string, string> Ssh { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Gets BuildKit cache exporter specifications.</summary>
        public IReadOnlyList<string> CacheTo { get; init; } = [];

        /// <summary>Gets named build contexts.</summary>
        public IReadOnlyDictionary<string, string> AdditionalContexts { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Gets provenance options, true for defaults, or false to disable.</summary>
        public string? Provenance
        {
            get; init;
        }

        /// <summary>Gets SBOM options, true for defaults, or false to disable.</summary>
        public string? Sbom
        {
            get; init;
        }

        /// <summary>Gets the source document directory for relative build inputs.</summary>
        internal string? SourceDirectory
        {
            get; init;
        }
    }

    /// <summary>
    /// Vetted <c>deploy.update_config</c> / <c>rollback_config</c> fields that
    /// map to Swarm service update policy.
    /// </summary>
    public sealed record ComposeUpdateSettings(
        int? Parallelism,
        long? DelayNanoseconds,
        string? FailureAction,
        long? MonitorNanoseconds,
        double? MaxFailureRatio,
        string? Order,
        ComposeSourceSpan Span);

    /// <summary>
    /// The `deploy` block of a service, reduced to the fields the Swarm planner implements.
    /// </summary>
    /// <param name="Replicas">
    /// The replica count the document asked for.
    /// </param>
    /// <param name="EndpointMode">
    /// How Swarm publishes the service: `vip` or `dnsrr`.
    /// </param>
    /// <param name="PlacementConstraints">
    /// The node attributes or node IDs the service may be placed on.
    /// </param>
    /// <param name="UpdateConfig">
    /// How a rolling update proceeds.
    /// </param>
    /// <param name="RollbackConfig">
    /// How a failed update is rolled back.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeDeploySettings(
        int? Replicas,
        string? EndpointMode,
        IReadOnlyList<string> PlacementConstraints,
        ComposeUpdateSettings? UpdateConfig,
        ComposeUpdateSettings? RollbackConfig,
        ComposeSourceSpan Span)
    {
        /// <summary>Gets resource limits and reservations applied to local containers.</summary>
        public ComposeDeployResources? Resources
        {
            get; init;
        }

        /// <summary>
        /// Gets the `deploy` fields this subset does not implement, kept so a caller can see what was
        /// dropped.
        /// </summary>
        public IReadOnlyDictionary<string, ComposeNode> Preserved
        {
            get; init;
        }

        =
            new Dictionary<string, ComposeNode>(StringComparer.Ordinal);
    }

    /// <summary>Local-applicable deploy resource settings. CPU reservations remain descriptive because Engine HostConfig has no CPU reservation field.</summary>
    /// <param name="CpuLimit">The CPU limit in cores.</param>
    /// <param name="MemoryLimit">The memory limit in bytes.</param>
    /// <param name="PidsLimit">The process limit.</param>
    /// <param name="CpuReservation">The CPU reservation in cores.</param>
    /// <param name="MemoryReservation">The memory reservation in bytes.</param>
    /// <param name="Devices">Device reservations, mapped to Engine device requests.</param>
    public sealed record ComposeDeployResources(decimal? CpuLimit, long? MemoryLimit, long? PidsLimit, decimal? CpuReservation, long? MemoryReservation, IReadOnlyList<ComposeGpuRequest> Devices);

    /// <summary>Defines the supported action for a Compose <c>develop.watch</c> rule.</summary>
    public enum ComposeWatchAction
    {
        /// <summary>
        /// Copy the host path into the container.
        /// </summary>
        Sync,

        /// <summary>
        /// Rebuild the service image and recreate the container.
        /// </summary>
        Rebuild,

        /// <summary>
        /// Restart the container so it re-reads its inputs.
        /// </summary>
        Restart,

        /// <summary>
        /// Copy the host path in and then restart the container.
        /// </summary>
        SyncAndRestart,
    }

    /// <summary>An immutable file-change rule declared by a service's <c>develop.watch</c> section.</summary>
    public sealed record ComposeWatchRule(
        string Path,
        string? Target,
        ComposeWatchAction Action,
        IReadOnlyList<string> Ignore,
        bool InitialSync,
        ComposeSourceSpan Span);

    /// <summary>An immutable, validated Compose service with all supported short forms expanded.</summary>
    public sealed record ComposeUlimit(string Name, long Soft, long Hard);

    /// <summary>
    /// The `logging` block of a service.
    /// </summary>
    /// <param name="Driver">
    /// The driver the resource or request is created with.
    /// </param>
    /// <param name="Options">
    /// The driver or logging options, keyed as the driver spells them.
    /// </param>
    public sealed record ComposeLogging(string? Driver, IReadOnlyDictionary<string, string> Options);

    /// <summary>
    /// One `gpus` reservation, as the Compose specification expresses it.
    /// </summary>
    /// <param name="Driver">
    /// The driver the resource or request is created with.
    /// </param>
    /// <param name="Count">
    /// How many devices to reserve, or null for all of them.
    /// </param>
    /// <param name="DeviceIds">
    /// The specific device identifiers to reserve.
    /// </param>
    /// <param name="Capabilities">
    /// The GPU capabilities to require.
    /// </param>
    /// <param name="Options">
    /// The driver or logging options, keyed as the driver spells them.
    /// </param>
    public sealed record ComposeGpuRequest(
        string? Driver,
        int? Count,
        IReadOnlyList<string> DeviceIds,
        IReadOnlyList<string> Capabilities,
        IReadOnlyDictionary<string, string> Options);

    /// <summary>
    /// The `restart` policy of a service, as a name and, for `on-failure`, a ceiling.
    /// </summary>
    /// <param name="Name">
    /// The Compose attribute name, or the name of the resource the value belongs to.
    /// </param>
    /// <param name="MaximumRetryCount">
    /// The retry ceiling for `on-failure`, or null for the engine default.
    /// </param>
    public sealed record ComposeRestartPolicy(string Name, int? MaximumRetryCount);

    /// <summary>
    /// The `healthcheck` block of a service, with every duration in nanoseconds because that is the
    /// unit the Engine takes.
    /// </summary>
    /// <param name="Test">
    /// The health check command, as the document spelled it, string or list.
    /// </param>
    /// <param name="IntervalNanoseconds">
    /// The interval between checks, in nanoseconds.
    /// </param>
    /// <param name="TimeoutNanoseconds">
    /// The time one check may take, in nanoseconds.
    /// </param>
    /// <param name="StartPeriodNanoseconds">
    /// The grace period before a failure counts, in nanoseconds.
    /// </param>
    /// <param name="StartIntervalNanoseconds">
    /// The check interval during the start period, in nanoseconds.
    /// </param>
    /// <param name="Retries">
    /// How many consecutive failures make a container unhealthy.
    /// </param>
    /// <param name="Disable">
    /// Whether the document turned the health check off.
    /// </param>
    public sealed record ComposeHealthcheck(
        IReadOnlyList<string> Test,
        long? IntervalNanoseconds,
        long? TimeoutNanoseconds,
        long? StartPeriodNanoseconds,
        long? StartIntervalNanoseconds,
        int? Retries,
        bool Disable);

    /// <summary>
    /// One block IO limit for a device path.
    /// </summary>
    /// <param name="Path">
    /// The JSON path of the attribute, as a dotted path such as `$.services.web.ports`.
    /// </param>
    /// <param name="Rate">
    /// The bytes-per-second or operations-per-second ceiling.
    /// </param>
    /// <param name="Weight">
    /// The proportional share of the parent's limit.
    /// </param>
    public sealed record ComposeBlockIODevice(string Path, long? Rate, long? Weight);

    /// <summary>
    /// The `blkio_config` limits and shares for a service.
    /// </summary>
    /// <param name="Weight">
    /// The proportional share of the parent's limit.
    /// </param>
    /// <param name="WeightDevices">
    /// Per-device proportional shares.
    /// </param>
    /// <param name="DeviceReadBps">
    /// Per-device read ceilings in bytes per second.
    /// </param>
    /// <param name="DeviceWriteBps">
    /// Per-device write ceilings in bytes per second.
    /// </param>
    /// <param name="DeviceReadIOps">
    /// Per-device read ceilings in operations per second.
    /// </param>
    /// <param name="DeviceWriteIOps">
    /// Per-device write ceilings in operations per second.
    /// </param>
    public sealed record ComposeBlockIOConfig(
        long? Weight,
        IReadOnlyList<ComposeBlockIODevice> WeightDevices,
        IReadOnlyList<ComposeBlockIODevice> DeviceReadBps,
        IReadOnlyList<ComposeBlockIODevice> DeviceWriteBps,
        IReadOnlyList<ComposeBlockIODevice> DeviceReadIOps,
        IReadOnlyList<ComposeBlockIODevice> DeviceWriteIOps);

    /// <summary>
    /// The `credential_spec` of a service, which names where a registry credential comes from.
    /// </summary>
    /// <param name="Config">
    /// The credential spec document itself.
    /// </param>
    /// <param name="File">
    /// A host file the material is read from, when the policy permits it.
    /// </param>
    /// <param name="Registry">
    /// The registry the credential spec is fetched from.
    /// </param>
    public sealed record ComposeCredentialSpec(
        string? Config,
        string? File,
        string? Registry);

    /// <summary>
    /// The `deploy.resources` limits of a service.
    /// </summary>
    /// <param name="BlockIO">
    /// The block IO limits and shares.
    /// </param>
    /// <param name="CredentialSpec">
    /// The credential spec the container is given.
    /// </param>
    /// <param name="DeviceCgroupRules">
    /// The device cgroup rules the container is given.
    /// </param>
    /// <param name="CpuCount">
    /// The number of CPUs the container may use.
    /// </param>
    /// <param name="CpuPercent">
    /// The share of CPU time the container may use.
    /// </param>
    /// <param name="CpuRealTimePeriod">
    /// The real-time period, in microseconds.
    /// </param>
    /// <param name="CpuRealTimeRuntime">
    /// The real-time runtime, in microseconds.
    /// </param>
    /// <param name="Cgroup">
    /// The cgroup namespace mode.
    /// </param>
    /// <param name="StorageOptions">
    /// The storage driver options for the container's writable layer.
    /// </param>
    /// <param name="MemorySwapLimit">
    /// The combined memory and swap limit in bytes.
    /// </param>
    /// <param name="MemorySwappiness">
    /// How eagerly the container swaps, from 0 to 100.
    /// </param>
    public sealed record ComposeServiceResources(
        ComposeBlockIOConfig? BlockIO,
        ComposeCredentialSpec? CredentialSpec,
        IReadOnlyList<string> DeviceCgroupRules,
        long? CpuCount,
        long? CpuPercent,
        long? CpuRealTimePeriod,
        long? CpuRealTimeRuntime,
        string? Cgroup,
        IReadOnlyDictionary<string, string> StorageOptions,
        long? MemorySwapLimit,
        long? MemorySwappiness);

    /// <summary>
    /// The `extends`, `include` and model fields, kept so a caller can see what was composed and
    /// what was not expanded.
    /// </summary>
    /// <param name="Provider">
    /// The compose provider a model is declared under.
    /// </param>
    /// <param name="ProviderOptions">
    /// The provider options, keyed as the provider spells them.
    /// </param>
    /// <param name="Models">
    /// The model definitions the service declares.
    /// </param>
    /// <param name="ExtendSource">
    /// A named service in another document the service is extended from.
    /// </param>
    /// <param name="ExtendFile">
    /// A separate file the service is extended from.
    /// </param>
    /// <param name="ExtendType">
    /// How the extension is applied, as a mapping or as a list.
    /// </param>
    /// <param name="Links">
    /// The legacy links between services, kept so a caller can see them.
    /// </param>
    public sealed record ComposeComposition(
        string? Provider,
        IReadOnlyDictionary<string, string> ProviderOptions,
        IReadOnlyList<string> Models,
        string? ExtendSource,
        string? ExtendFile,
        string? ExtendType,
        IReadOnlyList<string> Links);

    /// <summary>
    /// One lifecycle hook, with the command, the identity it runs as and the environment it runs
    /// with.
    /// </summary>
    /// <param name="Command">
    /// The command the container runs, as the document spelled it.
    /// </param>
    /// <param name="User">
    /// The `user[:group]` the command runs as.
    /// </param>
    /// <param name="WorkingDirectory">
    /// The directory the container or hook starts in.
    /// </param>
    /// <param name="Environment">
    /// The environment variables the service is given.
    /// </param>
    /// <param name="Privileged">
    /// Whether the hook runs with extended privileges.
    /// </param>
    public sealed record ComposeLifecycleHook(
        IReadOnlyList<string> Command,
        string? User,
        string? WorkingDirectory,
        IReadOnlyDictionary<string, string?> Environment,
        bool Privileged);

    /// <summary>
    /// The three hook points a service declares, each already validated against the attributes this
    /// subset implements.
    /// </summary>
    /// <param name="PreStart">
    /// Hooks that run after the container is created and before it is started.
    /// </param>
    /// <param name="PostStart">
    /// Hooks that run after the container is started.
    /// </param>
    /// <param name="PreStop">
    /// Hooks that run before the container is stopped.
    /// </param>
    public sealed record ComposeLifecycleHooks(
        IReadOnlyList<ComposeLifecycleHook> PreStart,
        IReadOnlyList<ComposeLifecycleHook> PostStart,
        IReadOnlyList<ComposeLifecycleHook> PreStop);

    /// <summary>
    /// An immutable, validated Compose service with all supported short forms expanded.
    /// </summary>
    /// <param name="Name">
    /// The Compose attribute name, or the name of the resource the value belongs to.
    /// </param>
    /// <param name="Image">
    /// The image reference, including any tag or digest.
    /// </param>
    /// <param name="Command">
    /// The command the container runs, as the document spelled it.
    /// </param>
    /// <param name="Entrypoint">
    /// The command the container runs before its own command.
    /// </param>
    /// <param name="Environment">
    /// The environment variables the service is given.
    /// </param>
    /// <param name="Ports">
    /// The port mappings the service declares.
    /// </param>
    /// <param name="Mounts">
    /// The mounts the service declares.
    /// </param>
    /// <param name="DependsOn">
    /// The services this one waits for.
    /// </param>
    /// <param name="Networks">
    /// The networks the service attaches to.
    /// </param>
    /// <param name="Configs">
    /// The configs the service consumes.
    /// </param>
    /// <param name="Secrets">
    /// The secrets the service consumes.
    /// </param>
    /// <param name="Labels">
    /// The labels applied to the created resource or the built image.
    /// </param>
    /// <param name="Annotations">
    /// The `x-` fields the document declared for the service.
    /// </param>
    /// <param name="Profiles">
    /// The profiles the service belongs to.
    /// </param>
    /// <param name="ContainerName">
    /// A `container_name` from the document, which replaces the generated name.
    /// </param>
    /// <param name="Replicas">
    /// The replica count the document asked for.
    /// </param>
    /// <param name="Privileged">
    /// Whether the hook runs with extended privileges.
    /// </param>
    /// <param name="Devices">
    /// The host devices the container is given.
    /// </param>
    /// <param name="WorkingDirectory">
    /// The directory the container or hook starts in.
    /// </param>
    /// <param name="User">
    /// The `user[:group]` the command runs as.
    /// </param>
    /// <param name="Restart">
    /// The restart policy the service declares.
    /// </param>
    /// <param name="Dns">
    /// The resolvers the container uses.
    /// </param>
    /// <param name="EnvFiles">
    /// The env files whose values are read for the service.
    /// </param>
    /// <param name="Hostname">
    /// The container's host name.
    /// </param>
    /// <param name="ExtraHosts">
    /// Extra host-to-address mappings the container resolves.
    /// </param>
    /// <param name="Expose">
    /// The ports the container makes available without publishing them.
    /// </param>
    /// <param name="Tty">
    /// Whether a pseudo-terminal is allocated.
    /// </param>
    /// <param name="StdinOpen">
    /// Whether stdin stays open after the container starts.
    /// </param>
    /// <param name="CapAdd">
    /// Kernel capabilities added to the container.
    /// </param>
    /// <param name="CapDrop">
    /// Kernel capabilities removed from the container.
    /// </param>
    /// <param name="ReadOnly">
    /// Whether the mount or the material is read-only inside the container.
    /// </param>
    /// <param name="Init">
    /// Whether an init process is injected ahead of the container's command.
    /// </param>
    /// <param name="ShmSize">
    /// The size of the container's `/dev/shm`, in bytes.
    /// </param>
    /// <param name="StopSignal">
    /// The signal sent to stop the container.
    /// </param>
    /// <param name="StopGracePeriodNanoseconds">
    /// How long the container is given to stop, in nanoseconds.
    /// </param>
    /// <param name="Tmpfs">
    /// The in-memory paths the container is given.
    /// </param>
    /// <param name="Ulimits">
    /// The rlimits the container is given.
    /// </param>
    /// <param name="GroupAdd">
    /// Additional groups the container's process joins.
    /// </param>
    /// <param name="Sysctls">
    /// Kernel parameters set inside the container.
    /// </param>
    /// <param name="SecurityOpt">
    /// Security options, as the Engine spells them.
    /// </param>
    /// <param name="Platform">
    /// The platform the image is built for or the container runs on.
    /// </param>
    /// <param name="DnsSearch">
    /// The resolver search domains the container uses.
    /// </param>
    /// <param name="Logging">
    /// The `logging` block the service declares.
    /// </param>
    /// <param name="NetworkMode">
    /// The network namespace mode, which is how a service joins a network it is not attached to.
    /// </param>
    /// <param name="Ipc">
    /// The IPC namespace mode.
    /// </param>
    /// <param name="Pid">
    /// The PID namespace mode.
    /// </param>
    /// <param name="UsernsMode">
    /// The user namespace mode.
    /// </param>
    /// <param name="Cpus">
    /// The CPU limit, as a fraction or a count as the document wrote it.
    /// </param>
    /// <param name="MemoryLimit">
    /// The hard memory limit in bytes.
    /// </param>
    /// <param name="MemoryReservation">
    /// The soft memory limit in bytes.
    /// </param>
    /// <param name="PidsLimit">
    /// The maximum number of processes in the container.
    /// </param>
    /// <param name="CpuShares">
    /// The relative CPU weight.
    /// </param>
    /// <param name="CpuPeriod">
    /// The CPU time period, in microseconds.
    /// </param>
    /// <param name="CpuQuota">
    /// The CPU time quota, in microseconds.
    /// </param>
    /// <param name="CpuSet">
    /// The CPUs the container is pinned to, such as `0-3` or `0,1`.
    /// </param>
    /// <param name="MacAddress">
    /// The MAC address assigned to the container.
    /// </param>
    /// <param name="Domainname">
    /// The container's domain name.
    /// </param>
    /// <param name="DnsOpt">
    /// The resolver options the container uses.
    /// </param>
    /// <param name="Uts">
    /// The UTS namespace mode.
    /// </param>
    /// <param name="VolumesFrom">
    /// The services whose volumes this service mounts.
    /// </param>
    /// <param name="PullPolicy">
    /// When the image is pulled: `always`, `missing`, `never` or a build policy.
    /// </param>
    /// <param name="Gpus">
    /// The GPU reservations the service asks for.
    /// </param>
    /// <param name="Attach">
    /// Whether the container's streams are attached by default.
    /// </param>
    /// <param name="Isolation">
    /// The isolation technology the container uses.
    /// </param>
    /// <param name="Runtime">
    /// The runtime the container uses.
    /// </param>
    /// <param name="OomKillDisable">
    /// Whether the kernel may OOM-kill the container's process.
    /// </param>
    /// <param name="OomScoreAdj">
    /// The OOM score adjustment applied to the container's process.
    /// </param>
    /// <param name="LabelFiles">
    /// The files whose lines are read as `key=value` labels.
    /// </param>
    /// <param name="Healthcheck">
    /// The `healthcheck` block the service declares.
    /// </param>
    /// <param name="Build">
    /// The `build` block the service declares.
    /// </param>
    /// <param name="Deploy">
    /// The `deploy` block the service declares.
    /// </param>
    /// <param name="DevelopWatch">
    /// The `develop.watch` rules the service declares.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeService(
        string Name,
        string? Image,
        IReadOnlyList<string>? Command,
        IReadOnlyList<string>? Entrypoint,
        IReadOnlyDictionary<string, string?> Environment,
        IReadOnlyList<ComposePort> Ports,
        IReadOnlyList<ComposeMount> Mounts,
        IReadOnlyList<ComposeDependency> DependsOn,
        IReadOnlyList<ComposeServiceNetwork> Networks,
        IReadOnlyList<ComposeServiceResourceReference> Configs,
        IReadOnlyList<ComposeServiceResourceReference> Secrets,
        IReadOnlyDictionary<string, string> Labels,
        IReadOnlyDictionary<string, string> Annotations,
        IReadOnlyList<string> Profiles,
        string? ContainerName,
        int Replicas,
        bool Privileged,
        IReadOnlyList<string> Devices,
        string? WorkingDirectory,
        string? User,
        ComposeRestartPolicy? Restart,
        IReadOnlyList<string> Dns,
        IReadOnlyList<string> EnvFiles,
        string? Hostname,
        IReadOnlyList<string> ExtraHosts,
        IReadOnlyList<string> Expose,
        bool Tty,
        bool StdinOpen,
        IReadOnlyList<string> CapAdd,
        IReadOnlyList<string> CapDrop,
        bool ReadOnly,
        bool Init,
        long? ShmSize,
        string? StopSignal,
        long? StopGracePeriodNanoseconds,
        IReadOnlyDictionary<string, string> Tmpfs,
        IReadOnlyList<ComposeUlimit> Ulimits,
        IReadOnlyList<string> GroupAdd,
        IReadOnlyDictionary<string, string> Sysctls,
        IReadOnlyList<string> SecurityOpt,
        string? Platform,
        IReadOnlyList<string> DnsSearch,
        ComposeLogging? Logging,
        string? NetworkMode,
        string? Ipc,
        string? Pid,
        string? UsernsMode,
        decimal? Cpus,
        long? MemoryLimit,
        long? MemoryReservation,
        long? PidsLimit,
        long? CpuShares,
        long? CpuPeriod,
        long? CpuQuota,
        string? CpuSet,
        string? MacAddress,
        string? Domainname,
        IReadOnlyList<string> DnsOpt,
        string? Uts,
        IReadOnlyList<string> VolumesFrom,
        string? PullPolicy,
        IReadOnlyList<ComposeGpuRequest> Gpus,
        bool Attach,
        string? Isolation,
        string? Runtime,
        bool OomKillDisable,
        int? OomScoreAdj,
        IReadOnlyList<string> LabelFiles,
        ComposeHealthcheck? Healthcheck,
        ComposeBuildSettings? Build,
        ComposeDeploySettings? Deploy,
        IReadOnlyList<ComposeWatchRule> DevelopWatch,
        ComposeSourceSpan Span)
    {
        /// <summary>Gets a value indicating whether the Engine socket is mounted into this service.</summary>
        public bool UseApiSocket
        {
            get; init;
        }

        /// <summary>
        /// Gets the `deploy.resources` limits, or null when the service declares none.
        /// </summary>
        public ComposeServiceResources? Resources
        {
            get; init;
        }

        /// <summary>
        /// Gets the `extends`, `include` and model fields, or null when the service declares none.
        /// </summary>
        public ComposeComposition? Composition
        {
            get; init;
        }

        /// <summary>
        /// Gets the three hook points, each already validated.
        /// </summary>
        public ComposeLifecycleHooks Lifecycle { get; init; } = new([], [], []);
    }

    /// <summary>Typed Compose application model, produced entirely without a Docker daemon.</summary>
    public sealed record ComposeProject(
        string Name,
        IReadOnlyDictionary<string, ComposeService> Services,
        IReadOnlyDictionary<string, ComposeResource> Networks,
        IReadOnlyDictionary<string, ComposeResource> Volumes,
        IReadOnlyDictionary<string, ComposeResource> Configs,
        IReadOnlyDictionary<string, ComposeResource> Secrets,
        IReadOnlyDictionary<string, ComposeNode> Extensions,
        IReadOnlyList<string> DependencyOrder,
        IReadOnlyList<ComposeDiagnostic> Diagnostics)
    {
        /// <summary>
        /// Gets the `models` definitions the document declared, kept as syntax nodes because a model is
        /// not a service.
        /// </summary>
        public IReadOnlyDictionary<string, ComposeNode> Models
        {
            get; init;
        }

        =
            new Dictionary<string, ComposeNode>(StringComparer.Ordinal);

        /// <summary>Gets the resolved source model, retained for standards-compatible publication.</summary>
        internal ComposeMappingNode? PublishSource
        {
            get; init;
        }

        private static readonly HashSet<string> implementedTopLevelAttributes = new(StringComparer.Ordinal)
        {
            "name", "version", "services", "networks", "volumes", "configs", "secrets",
            "include", "models",
        };

        private static readonly HashSet<string> serviceAttributes = new(StringComparer.Ordinal)
        {
            "annotations", "attach", "blkio_config", "build",
            "cap_add", "cap_drop", "cgroup", "cgroup_parent", "command", "configs",
            "container_name", "cpu_count", "cpu_percent", "cpu_period", "cpu_quota",
            "cpu_rt_period", "cpu_rt_runtime", "cpu_shares", "cpus", "cpuset",
            "credential_spec", "depends_on", "deploy", "develop", "device_cgroup_rules",
            "devices", "dns", "dns_opt", "dns_search", "domainname", "entrypoint",
            "env_file", "environment", "expose", "extends", "external_links",
            "extra_hosts", "gpus", "group_add", "healthcheck", "hostname", "image",
            "init", "ipc", "isolation", "label_file", "labels", "links", "logging",
            "mac_address", "mem_limit", "mem_reservation", "mem_swappiness",
            "memswap_limit", "models", "network_mode", "networks", "oom_kill_disable",
            "oom_score_adj", "pid", "pids_limit", "platform", "ports", "post_start",
            "pre_start", "pre_stop", "privileged", "profiles", "provider",
            "pull_policy", "read_only", "restart", "runtime", "scale", "secrets",
            "security_opt", "shm_size", "stdin_open", "stop_grace_period",
            "stop_signal", "storage_opt", "sysctls", "tmpfs", "tty", "ulimits",
            "use_api_socket", "user", "userns_mode", "uts", "volumes", "volumes_from",
            "working_dir",
        };

        private static readonly HashSet<string> implementedServiceAttributes = new(StringComparer.Ordinal)
        {
            "image", "command", "entrypoint", "environment", "ports", "volumes",
            "depends_on", "networks", "configs", "secrets", "labels", "annotations",
            "profiles", "container_name", "scale", "develop", "privileged", "devices",
            "healthcheck", "restart", "working_dir", "user", "dns", "env_file",
            "hostname", "extra_hosts", "expose", "tty", "stdin_open",
            "cap_add", "cap_drop", "read_only", "init", "shm_size",
            "tmpfs", "ulimits", "stop_signal", "stop_grace_period",
            "group_add", "sysctls", "security_opt",
            "logging", "platform", "dns_search",
            "network_mode", "ipc", "pid", "userns_mode",
            "cpus", "mem_limit", "mem_reservation", "pids_limit",
            "cpu_shares", "cpu_period", "cpu_quota", "cpuset",
            "mac_address", "domainname",
            "dns_opt", "uts",
            "volumes_from",
            "pull_policy",
            "gpus",
            "attach", "isolation", "runtime", "oom_kill_disable", "oom_score_adj",
            "label_file", "build", "models", "provider", "extends", "links",
            "pre_start", "post_start", "pre_stop", "blkio_config", "credential_spec",
            "device_cgroup_rules", "cpu_count", "cpu_percent", "cpu_rt_period",
            "cpu_rt_runtime", "cgroup", "storage_opt", "mem_swappiness", "memswap_limit",
            "deploy", "use_api_socket",
        };

        private static readonly HashSet<string> pullPolicies = new(StringComparer.Ordinal)
        {
            "always",
            "never",
            "missing",
            "if_not_present",
            "build",
            "daily",
        };

        private static readonly Regex projectNamePattern = new("^[a-z0-9][a-z0-9_-]*$", RegexOptions.CultureInvariant);

        private static readonly Regex cpuSetPattern = new("^[0-9]+([,-][0-9]+)*$", RegexOptions.CultureInvariant);

        /// <summary>
        /// Resolves a merged document into a project, with a diagnostic for every attribute this subset
        /// does not implement.
        /// </summary>
        /// <param name="document">
        /// The parsed document the operation acts on.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeProject Resolve(ComposeResolvedDocument document, ComposeResolveOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(document);
            options ??= new ComposeResolveOptions();
            var diagnostics = new List<ComposeDiagnostic>(document.Diagnostics);
            var root = document.Root;
            CheckAttributes(root, "$", ComposeTopLevelKeys.Known, implementedTopLevelAttributes, options.ValidationMode, diagnostics);

            var specifiedName = options.ProjectName ?? Scalar(root, "name");
            var name = specifiedName ?? DefaultName(root.Span.FilePath);
            if (!projectNamePattern.IsMatch(name))
                diagnostics.Add(Error("CP3001", "Project name must use lowercase letters, digits, hyphens, or underscores and start with a letter or digit.", root.Span, "$.name"));

            var networks = Resources(root, "networks", diagnostics, options.ValidationMode);
            var volumes = Resources(root, "volumes", diagnostics, options.ValidationMode);
            var configs = Resources(root, "configs", diagnostics, options.ValidationMode);
            var secrets = Resources(root, "secrets", diagnostics, options.ValidationMode);
            var allServices = NormalizeServices(root, diagnostics, options.ValidationMode, options.EnableSwarmDeploy);
            ValidateReferences(allServices, networks, volumes, configs, secrets, diagnostics);
            var selected = SelectServices(allServices, options, diagnostics);
            var order = CalculateDependencyOrder(selected, diagnostics);
            return new ComposeProject(name, Readonly(selected), Readonly(networks), Readonly(volumes), Readonly(configs), Readonly(secrets), DocumentExtensions(root), order, diagnostics)
            {
                Models = ModelDefinitions(root, diagnostics, options.ValidationMode),
                PublishSource = root,
            };
        }

        /// <summary>
        /// The service name a Swarm service is created with, which carries the stack namespace prefix.
        /// </summary>
        /// <param name="mode">
        /// The read or write mode a volume is mounted with.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static string? NamespaceServiceName(string? mode)
        {
            const string prefix = "service:";
            if (mode is not { Length: > 0 }
                || !mode.StartsWith(prefix, StringComparison.Ordinal))
            {
                return null;
            }

            return mode[prefix.Length..];
        }

        /// <summary>
        /// The service a `volumes_from` entry names, or null when the entry names a container instead.
        /// </summary>
        /// <param name="entry">
        /// The mapping entry the value is read from.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static string? VolumesFromServiceName(string? entry)
        {
            if (entry is not { Length: > 0 }
                || entry.StartsWith("container:", StringComparison.Ordinal))
            {
                return null;
            }

            SplitVolumesFrom(entry, out var source, out _);
            return source;
        }

        /// <summary>
        /// Splits a `volumes_from` entry into the service it names and the mode it asks for.
        /// </summary>
        /// <param name="entry">
        /// The mapping entry the value is read from.
        /// </param>
        /// <param name="source">
        /// The document, node or file the operation reads.
        /// </param>
        /// <param name="access">
        /// The access mode the volume is mounted with.
        /// </param>
        internal static void SplitVolumesFrom(string entry, out string source, out string? access)
        {
            access = null;
            source = entry;
            var colon = entry.LastIndexOf(':');
            if (colon <= 0)
                return;

            var suffix = entry[(colon + 1)..];
            if (suffix is not ("ro" or "rw"))
                return;

            access = suffix;
            source = entry[..colon];
        }

        /// <summary>
        /// Whether a namespace attribute means the host's namespace rather than a container's.
        /// </summary>
        /// <param name="mode">
        /// The read or write mode a volume is mounted with.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static bool IsHostNamespace(string? mode)
            =>
            string.Equals(mode, "host", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Whether the project plans a pull for this service, given its image and its pull policy.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static bool PlansImagePull(ComposeService service)
            =>
            service.Image is { Length: > 0 }
            && service.PullPolicy is not "never"
            && (service.PullPolicy is not "build" || service.Build is null);

        private static IReadOnlyDictionary<string, ComposeNode> DocumentExtensions(ComposeMappingNode root)
            => new ReadOnlyDictionary<string, ComposeNode>(root.Entries
            .Where(entry => entry.Key.Value.StartsWith("x-", StringComparison.Ordinal))
            .ToDictionary(entry => entry.Key.Value, entry => entry.Value, StringComparer.Ordinal));

        private static Dictionary<string, ComposeService> NormalizeServices(
            ComposeMappingNode root,
            List<ComposeDiagnostic> diagnostics,
            ComposeValidationMode mode,
            bool enableSwarmDeploy)
        {
            var services = new Dictionary<string, ComposeService>(StringComparer.Ordinal);
            if (Node(root, "services") is not ComposeMappingNode map)
                return services;
            foreach (var entry in map.Entries)
            {
                var name = entry.Key.Value;
                if (!IsReferenceName(name))
                    diagnostics.Add(Error("CP3002", $"Service name '{name}' is invalid.", entry.Key.Span, "$.services"));
                if (entry.Value is not ComposeMappingNode value)
                {
                    diagnostics.Add(Error("CP3003", $"Service '{name}' must be a mapping.", entry.Value.Span, $"$.services.{name}"));
                    continue;
                }

                var supported = new HashSet<string>(implementedServiceAttributes, StringComparer.Ordinal);
                CheckAttributes(value, $"$.services.{name}", serviceAttributes, supported, mode, diagnostics);
                var networkMode = Scalar(value, "network_mode");
                var ipc = Scalar(value, "ipc");
                var pid = Scalar(value, "pid");
                var usernsMode = Scalar(value, "userns_mode");
                var volumesFrom = ParseVolumesFrom(Node(value, "volumes_from"), diagnostics, $"$.services.{name}.volumes_from");
                var deploy = DeploySettings(Node(value, "deploy"), diagnostics, $"$.services.{name}.deploy", mode, enableSwarmDeploy);
                var memoryLimit = ParseByteSize(Scalar(value, "mem_limit"), diagnostics, value.Span, $"$.services.{name}.mem_limit", "CP3066", "mem_limit must be a byte count such as 64m or 67108864.") ?? deploy?.Resources?.MemoryLimit;
                var memoryReservation = ParseByteSize(Scalar(value, "mem_reservation"), diagnostics, value.Span, $"$.services.{name}.mem_reservation", "CP3082", "mem_reservation must be a byte count such as 64m or 67108864.") ?? deploy?.Resources?.MemoryReservation;
                var pidsLimit = ParsePidsLimit(Scalar(value, "pids_limit"), diagnostics, value.Span, $"$.services.{name}.pids_limit") ?? deploy?.Resources?.PidsLimit;
                services[name] = new ComposeService(
                    name,
                    Scalar(value, "image"),
                    Strings(Node(value, "command")),
                    Strings(Node(value, "entrypoint")),
                    MergeEnvironment(value, name, diagnostics, mode),
                    Ports(Node(value, "ports"), diagnostics, $"$.services.{name}.ports"),
                    Mounts(Node(value, "volumes"), diagnostics, $"$.services.{name}.volumes"),
                    MergeNamespaceDependencies(
                        Dependencies(Node(value, "depends_on"), diagnostics, $"$.services.{name}.depends_on"),
                        value.Span,
                        volumesFrom.Select(VolumesFromServiceName),
                        networkMode,
                        ipc,
                        pid),
                    ServiceNetworks(Node(value, "networks"), diagnostics, $"$.services.{name}.networks"),
                    ResourceReferences(Node(value, "configs"), diagnostics, $"$.services.{name}.configs"),
                    ResourceReferences(Node(value, "secrets"), diagnostics, $"$.services.{name}.secrets", "/run/secrets/"),
                    MergeLabels(value, name, diagnostics, mode),
                    StringMap(Node(value, "annotations"), diagnostics, $"$.services.{name}.annotations"),
                    Strings(Node(value, "profiles")) ?? [],
                    Scalar(value, "container_name"),
                    deploy?.Replicas ?? Replicas(value, name, diagnostics),
                    Boolean(Node(value, "privileged")),
                    Strings(Node(value, "devices")) ?? [],
                    Scalar(value, "working_dir"),
                    Scalar(value, "user"),
                    RestartPolicy(value, name, diagnostics),
                    Strings(Node(value, "dns")) ?? [],
                    EnvFilePaths(Node(value, "env_file"), diagnostics, $"$.services.{name}.env_file"),
                    Scalar(value, "hostname"),
                    ExtraHosts(Node(value, "extra_hosts"), diagnostics, $"$.services.{name}.extra_hosts"),
                    ExposePorts(Node(value, "expose"), diagnostics, $"$.services.{name}.expose"),
                    Boolean(Node(value, "tty")),
                    Boolean(Node(value, "stdin_open")),
                    Strings(Node(value, "cap_add")) ?? [],
                    Strings(Node(value, "cap_drop")) ?? [],
                    Boolean(Node(value, "read_only")),
                    Boolean(Node(value, "init")),
                    ParseByteSize(
                        Scalar(value, "shm_size"),
                        diagnostics,
                        value.Span,
                        $"$.services.{name}.shm_size",
                        "CP3057"),
                    Scalar(value, "stop_signal"),
                    ParseDuration(
                        Scalar(value, "stop_grace_period"),
                        diagnostics,
                        value.Span,
                        $"$.services.{name}.stop_grace_period",
                        "CP3060",
                        "stop_grace_period must be a Go duration such as 10s."),
                    TmpfsMounts(Node(value, "tmpfs"), diagnostics, $"$.services.{name}.tmpfs"),
                    Ulimits(Node(value, "ulimits"), diagnostics, $"$.services.{name}.ulimits"),
                    Strings(Node(value, "group_add")) ?? [],
                    StringMap(Node(value, "sysctls"), diagnostics, $"$.services.{name}.sysctls"),
                    Strings(Node(value, "security_opt")) ?? [],
                    Scalar(value, "platform"),
                    Strings(Node(value, "dns_search")) ?? [],
                    LoggingSettings(Node(value, "logging"), diagnostics, $"$.services.{name}.logging", mode),
                    networkMode,
                    ipc,
                    pid,
                    usernsMode,
                    ParseCpus(Scalar(value, "cpus"), diagnostics, value.Span, $"$.services.{name}.cpus") ?? deploy?.Resources?.CpuLimit,
                    memoryLimit,
                    memoryReservation,
                    pidsLimit,
                    ParsePositiveInt64(
                        Scalar(value, "cpu_shares"),
                        diagnostics,
                        value.Span,
                        $"$.services.{name}.cpu_shares",
                        "CP3073",
                        "cpu_shares must be a positive integer."),
                    ParsePositiveInt64(
                        Scalar(value, "cpu_period"),
                        diagnostics,
                        value.Span,
                        $"$.services.{name}.cpu_period",
                        "CP3074",
                        "cpu_period must be a positive integer."),
                    ParsePositiveInt64(
                        Scalar(value, "cpu_quota"),
                        diagnostics,
                        value.Span,
                        $"$.services.{name}.cpu_quota",
                        "CP3075",
                        "cpu_quota must be a positive integer."),
                    ParseCpuSet(Scalar(value, "cpuset"), diagnostics, value.Span, $"$.services.{name}.cpuset"),
                    Scalar(value, "mac_address"),
                    Scalar(value, "domainname"),
                    Strings(Node(value, "dns_opt")) ?? [],
                    Scalar(value, "uts"),
                    volumesFrom,
                    ParsePullPolicy(
                        Scalar(value, "pull_policy"),
                        diagnostics,
                        value.Span,
                        $"$.services.{name}.pull_policy"),
                    ParseGpus(Node(value, "gpus"), diagnostics, $"$.services.{name}.gpus").Concat(deploy?.Resources?.Devices ?? []).ToArray(),
                    Boolean(Node(value, "attach")),
                    Scalar(value, "isolation"),
                    Scalar(value, "runtime"),
                    Boolean(Node(value, "oom_kill_disable")),
                    ParseOomScoreAdj(
                        Scalar(value, "oom_score_adj"),
                        diagnostics,
                        value.Span,
                        $"$.services.{name}.oom_score_adj"),
                    EnvFilePaths(Node(value, "label_file"), diagnostics, $"$.services.{name}.label_file"),
                    Healthcheck(Node(value, "healthcheck"), diagnostics, $"$.services.{name}.healthcheck", mode),
                    BuildSettings(Node(value, "build"), diagnostics, $"$.services.{name}.build", mode),
                    deploy,
                    DevelopWatch(Node(value, "develop"), diagnostics, $"$.services.{name}.develop", mode),
                    value.Span)
                {
                    Resources = ServiceResources(value, diagnostics, mode, name),
                    Composition = Composition(value, diagnostics, mode, name),
                    Lifecycle = LifecycleHooks(value, diagnostics, mode, name),
                    UseApiSocket = Boolean(Node(value, "use_api_socket")),
                };
                if (deploy?.Resources is { } limits)
                {
                    var service = services[name];
                    if ((limits.CpuLimit is not null && service.Cpus != limits.CpuLimit)
                        || (limits.MemoryLimit is not null && service.MemoryLimit != limits.MemoryLimit)
                        || (limits.MemoryReservation is not null && service.MemoryReservation != limits.MemoryReservation)
                        || (limits.PidsLimit is not null && service.PidsLimit != limits.PidsLimit))
                        diagnostics.Add(Error("CP3116", "Service resource settings must match deploy.resources when both are set.", value.Span, $"$.services.{name}.deploy.resources"));
                }
            }

            return services;
        }

        private static Dictionary<string, ComposeResource> Resources(
            ComposeMappingNode root,
            string key,
            List<ComposeDiagnostic> diagnostics,
            ComposeValidationMode mode)
        {
            var resources = new Dictionary<string, ComposeResource>(StringComparer.Ordinal);
            if (Node(root, key) is not ComposeMappingNode map)
                return resources;
            foreach (var entry in map.Entries)
            {
                if (!IsReferenceName(entry.Key.Value))
                    diagnostics.Add(Error("CP3004", $"{key} resource name '{entry.Key.Value}' is invalid.", entry.Key.Span, $"$.{key}"));
                var value = entry.Value as ComposeMappingNode;
                if (value is null)
                {
                    diagnostics.Add(Error("CP3005", $"{key} resource '{entry.Key.Value}' must be a mapping.", entry.Value.Span, $"$.{key}.{entry.Key.Value}"));
                    continue;
                }

                var (known, supported) = ResourceAttributes(key);
                CheckAttributes(value, $"$.{key}.{entry.Key.Value}", known, supported, mode, diagnostics);
                resources[entry.Key.Value] = new ComposeResource(
                    entry.Key.Value,
                    Scalar(value, "name") ?? entry.Key.Value,
                    Boolean(Node(value, "external")),
                    Scalar(value, "file"),
                    Scalar(value, "environment"),
                    Scalar(value, "content"),
                    StringMap(Node(value, "labels"), diagnostics, $"$.{key}.{entry.Key.Value}.labels"),
                    value.Span)
                {
                    Driver = Scalar(value, "driver"),
                    DriverOptions = StringMap(Node(value, "driver_opts"), diagnostics, $"$.{key}.{entry.Key.Value}.driver_opts"),
                    Attachable = key == "networks" ? Boolean(Node(value, "attachable")) : null,
                    EnableIPv4 = key == "networks" && Node(value, "enable_ipv4") is { } ipv4 ? Boolean(ipv4) : null,
                    EnableIPv6 = key == "networks" && Node(value, "enable_ipv6") is { } ipv6 ? Boolean(ipv6) : null,
                    Internal = key == "networks" ? Boolean(Node(value, "internal")) : null,
                    Ipam = key == "networks" ? ParseIpam(Node(value, "ipam"), diagnostics, $"$.{key}.{entry.Key.Value}.ipam") : null,
                };
            }

            return resources;
        }

        private static IReadOnlyDictionary<string, string?> MergeEnvironment(
                    ComposeMappingNode service,
                    string name,
                    List<ComposeDiagnostic> diagnostics,
                    ComposeValidationMode mode)
        {
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            LoadEnvFiles(
                Node(service, "env_file"),
                service.Span.FilePath,
                values,
                diagnostics,
                $"$.services.{name}.env_file",
                mode);
            foreach (var pair in Environment(Node(service, "environment"), diagnostics, $"$.services.{name}.environment"))
            {
                values[pair.Key] = pair.Value;
            }

            return Readonly(values);
        }

        private static IReadOnlyDictionary<string, string> MergeLabels(
                    ComposeMappingNode service,
                    string name,
                    List<ComposeDiagnostic> diagnostics,
                    ComposeValidationMode mode)
        {
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            LoadEnvFiles(
                Node(service, "label_file"),
                service.Span.FilePath,
                values,
                diagnostics,
                $"$.services.{name}.label_file",
                mode);
            foreach (var pair in StringMap(Node(service, "labels"), diagnostics, $"$.services.{name}.labels"))
            {
                values[pair.Key] = pair.Value;
            }

            return Readonly(
                values.ToDictionary(pair => pair.Key, pair => pair.Value ?? string.Empty, StringComparer.Ordinal));
        }

        private static (HashSet<string> known, HashSet<string> supported) ResourceAttributes(
            string key)
        {
            var identity = new HashSet<string>(["name", "external", "labels"], StringComparer.Ordinal);
            return key switch
            {
                "networks" => (
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "driver",
                        "driver_opts",
                        "attachable",
                        "enable_ipv4",
                        "enable_ipv6",
                        "ipam",
                        "internal",
                    },
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "driver",
                        "driver_opts",
                        "attachable",
                        "enable_ipv4",
                        "enable_ipv6",
                        "ipam",
                        "internal",
                    }),
                "volumes" => (
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "driver",
                        "driver_opts",
                    },
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "driver",
                        "driver_opts",
                    }),
                "configs" => (
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "file",
                        "environment",
                        "content",
                        "template_driver",
                    },
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "file",
                        "environment",
                        "content",
                    }),
                "secrets" => (
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "file",
                        "environment",
                        "driver",
                        "driver_opts",
                        "template_driver",
                    },
                    new HashSet<string>(identity, StringComparer.Ordinal)
                    {
                        "file",
                        "environment",
                    }),
                _ => (identity, identity),
            };
        }

        private static IReadOnlyList<string> EnvFilePaths(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            if (node is null)
                return [];

            var paths = new List<string>();
            if (node is ComposeScalarNode scalar)
            {
                paths.Add(scalar.Value);
                return paths;
            }

            if (node is not ComposeSequenceNode sequence)
            {
                diagnostics.Add(Error("CP3052", "env_file must be a scalar or sequence.", node.Span, path));
                return paths;
            }

            foreach (var item in sequence.Items)
            {
                if (item is ComposeScalarNode file)
                {
                    paths.Add(file.Value);
                }
                else if (item is ComposeMappingNode map
                    && Scalar(map, "path") is { Length: > 0 } mapped)
                {
                    paths.Add(mapped);
                }
            }

            return paths;
        }

        private static void LoadEnvFiles(
            ComposeNode? node,
            string composeFile,
            Dictionary<string, string?> values,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode)
        {
            if (node is null)
                return;

            if (node is ComposeScalarNode scalar)
            {
                ReadEnvFile(scalar.Value, true, composeFile, values, diagnostics, path, scalar.Span);
                return;
            }

            if (node is not ComposeSequenceNode sequence)
                return;

            foreach (var item in sequence.Items)
            {
                if (item is ComposeScalarNode file)
                {
                    ReadEnvFile(file.Value, true, composeFile, values, diagnostics, path, file.Span);
                    continue;
                }

                if (item is ComposeMappingNode map)
                {
                    var known = new HashSet<string>(["path", "required"], StringComparer.Ordinal);
                    CheckAttributes(map, path, known, known, mode, diagnostics);
                    if (Scalar(map, "path") is not { Length: > 0 } mapped)
                    {
                        diagnostics.Add(Error("CP3053", "env_file.path is required.", map.Span, $"{path}.path"));
                        continue;
                    }

                    ReadEnvFile(
                        mapped,
                        !HasFalse(map, "required"),
                        composeFile,
                        values,
                        diagnostics,
                        path,
                        map.Span);
                    continue;
                }

                diagnostics.Add(Error("CP3053", "Invalid env_file entry.", item.Span, path));
            }
        }

        private static void ReadEnvFile(
            string relative,
            bool required,
            string composeFile,
            Dictionary<string, string?> values,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeSourceSpan span)
        {
            var directory = Path.GetDirectoryName(composeFile);
            var file = Path.IsPathRooted(relative)
                ? relative
                : Path.Combine(string.IsNullOrEmpty(directory) ? "." : directory, relative);
            if (!File.Exists(file))
            {
                if (required)
                {
                    diagnostics.Add(Error("CP3054", $"env_file '{relative}' was not found.", span, path));
                }

                return;
            }

            foreach (var raw in File.ReadAllLines(file))
            {
                var line = raw.Trim();
                if (line.StartsWith("export ", StringComparison.Ordinal))
                    line = line[7..].TrimStart();

                if (line.Length == 0 || line.StartsWith('#'))
                    continue;

                var split = line.IndexOf('=');
                if (split < 0)
                {
                    values[line] = null;
                    continue;
                }

                values[line[..split]] = line[(split + 1)..];
            }
        }

        private static IReadOnlyList<string> ExtraHosts(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            if (node is null)
                return [];

            var hosts = new List<string>();
            if (node is ComposeMappingNode map)
            {
                foreach (var entry in map.Entries)
                {
                    if (entry.Value is ComposeScalarNode address
                        && address.Value.Length > 0)
                    {
                        hosts.Add($"{entry.Key.Value}:{address.Value}");
                        continue;
                    }

                    diagnostics.Add(Error("CP3055", "Invalid extra_hosts mapping.", entry.Value.Span, path));
                }

                return hosts;
            }

            if (node is not ComposeSequenceNode sequence)
            {
                diagnostics.Add(Error("CP3055", "extra_hosts must be a mapping or sequence.", node.Span, path));
                return hosts;
            }

            foreach (var item in sequence.Items)
            {
                if (item is not ComposeScalarNode scalar
                    || !TryHostAlias(scalar.Value, out var alias))
                {
                    diagnostics.Add(Error("CP3055", "Invalid extra_hosts entry.", item.Span, path));
                    continue;
                }

                hosts.Add(alias);
            }

            return hosts;
        }

        private static bool TryHostAlias(string value, out string alias)
        {
            var colon = value.IndexOf(':');
            var equals = value.IndexOf('=');
            var split = colon >= 0 && (equals < 0 || colon < equals) ? colon : equals;
            if (split <= 0 || split == value.Length - 1)
            {
                alias = string.Empty;
                return false;
            }

            alias = $"{value[..split]}:{value[(split + 1)..]}";
            return true;
        }

        private static IReadOnlyList<string> ExposePorts(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            if (node is null)
                return [];

            if (node is ComposeSequenceNode sequence)
            {
                return sequence.Items
                    .OfType<ComposeScalarNode>()
                    .Select(item => item.Value)
                    .ToArray();
            }

            diagnostics.Add(Error("CP3056", "expose must be a sequence.", node.Span, path));
            return [];
        }

        private static IReadOnlyDictionary<string, string> TmpfsMounts(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var mounts = new Dictionary<string, string>(StringComparer.Ordinal);
            if (node is null)
                return Readonly(mounts);

            if (node is ComposeSequenceNode sequence)
            {
                foreach (var item in sequence.Items)
                {
                    if (item is not ComposeScalarNode scalar || scalar.Value.Length == 0)
                    {
                        diagnostics.Add(Error("CP3058", "Invalid tmpfs entry.", item.Span, path));
                        continue;
                    }

                    var split = scalar.Value.IndexOf(':');
                    if (split <= 0)
                        mounts[scalar.Value] = string.Empty;
                    else
                        mounts[scalar.Value[..split]] = scalar.Value[(split + 1)..];
                }

                return Readonly(mounts);
            }

            if (node is ComposeMappingNode map)
            {
                foreach (var entry in map.Entries)
                {
                    mounts[entry.Key.Value] = TmpfsOptions(entry.Value);
                }

                return Readonly(mounts);
            }

            diagnostics.Add(Error("CP3058", "tmpfs must be a sequence or mapping.", node.Span, path));
            return Readonly(mounts);
        }

        private static string TmpfsOptions(ComposeNode? node)
        {
            if (node is ComposeScalarNode scalar)
                return scalar.Value;
            if (node is not ComposeMappingNode map)
                return string.Empty;

            return string.Join(
                ',',
                map.Entries.Select(entry =>
                    entry.Value is ComposeScalarNode value
                        ? $"{entry.Key.Value}={value.Value}"
                        : entry.Key.Value));
        }

        private static IReadOnlyList<ComposeUlimit> Ulimits(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var limits = new List<ComposeUlimit>();
            if (node is null)
                return limits;

            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3059", "ulimits must be a mapping.", node.Span, path));
                return limits;
            }

            foreach (var entry in map.Entries)
            {
                if (entry.Value is ComposeScalarNode scalar
                    && long.TryParse(scalar.Value, CultureInfo.InvariantCulture, out var both))
                {
                    limits.Add(new(entry.Key.Value, both, both));
                    continue;
                }

                if (entry.Value is ComposeMappingNode detail
                    && TryInt64(detail, "soft", out var soft)
                    && TryInt64(detail, "hard", out var hard))
                {
                    limits.Add(new(entry.Key.Value, soft, hard));
                    continue;
                }

                diagnostics.Add(Error("CP3059", "Invalid ulimits entry.", entry.Value.Span, $"{path}.{entry.Key.Value}"));
            }

            return limits;
        }

        private static bool TryInt64(ComposeMappingNode map, string key, out long value)
        {
            value = 0;
            return Scalar(map, key) is { } text
                && long.TryParse(text, CultureInfo.InvariantCulture, out value);
        }

        private static ComposeLogging? LoggingSettings(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode)
        {
            if (node is null)
                return null;

            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3062", "logging must be a mapping.", node.Span, path));
                return null;
            }

            var known = new HashSet<string>(["driver", "options"], StringComparer.Ordinal);
            CheckAttributes(map, path, known, known, mode, diagnostics);
            return new(Scalar(map, "driver"), StringMap(Node(map, "options"), diagnostics, $"{path}.options"));
        }

        private static IReadOnlyDictionary<string, string?> Environment(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            if (node is ComposeMappingNode map)
            {
                foreach (var entry in map.Entries)
                    values[entry.Key.Value] = (entry.Value as ComposeScalarNode)?.Value;
            }
            else if (node is ComposeSequenceNode sequence)
            {
                foreach (var item in sequence.Items.OfType<ComposeScalarNode>())
                {
                    var split = item.Value.IndexOf('=');
                    values[split < 0 ? item.Value : item.Value[..split]] = split < 0 ? null : item.Value[(split + 1)..];
                }
            }
            else if (node is not null)
            {
                diagnostics.Add(Error("CP3006", "environment must be a mapping or sequence.", node.Span, path));
            }

            return Readonly(values);
        }

        private static IReadOnlyList<ComposePort> Ports(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var ports = new List<ComposePort>();
            if (node is not ComposeSequenceNode sequence)
            {
                if (node is not null)
                    diagnostics.Add(Error("CP3007", "ports must be a sequence.", node.Span, path));
                return ports;
            }

            foreach (var item in sequence.Items)
            {
                if (item is ComposeScalarNode scalar && TryPort(scalar.Value, scalar.Span, out var port))
                    ports.Add(port);
                else if (item is ComposeMappingNode map && TryLongPort(map, out port))
                    ports.Add(port);
                else
                    diagnostics.Add(Error("CP3008", "Invalid port mapping.", item.Span, path));
            }

            return ports;
        }

        private static bool TryPort(string value, ComposeSourceSpan span, out ComposePort port)
        {
            var slash = value.LastIndexOf('/');
            var protocol = slash < 0 ? "tcp" : value[(slash + 1)..];
            var address = slash < 0 ? value : value[..slash];
            var pieces = address.Split(':');
            var targetText = pieces[^1];
            if (!int.TryParse(targetText, CultureInfo.InvariantCulture, out var target) || target is < 1 or > 65535)
            {
                port = default!;
                return false;
            }

            int? published = null;

            string? hostIp = null;
            if (pieces.Length >= 2 && pieces[^2].Length > 0)
            {
                if (!int.TryParse(pieces[^2], CultureInfo.InvariantCulture, out var parsedPublished))
                {
                    port = default!;
                    return false;
                }

                published = parsedPublished;
            }

            if (pieces.Length > 2)
                hostIp = string.Join(':', pieces[..^2]);
            port = new(target, published, protocol, hostIp, span);
            return protocol is "tcp" or "udp";
        }

        private static bool TryLongPort(ComposeMappingNode map, out ComposePort port)
        {
            var target = Scalar(map, "target");
            var published = Scalar(map, "published");
            if (!int.TryParse(target, CultureInfo.InvariantCulture, out var parsedTarget) || parsedTarget is < 1 or > 65535 || (published is not null && !int.TryParse(published, CultureInfo.InvariantCulture, out var _)))
            {
                port = default!;
                return false;
            }

            port = new(parsedTarget, published is null ? null : int.Parse(published, CultureInfo.InvariantCulture), Scalar(map, "protocol") ?? "tcp", Scalar(map, "host_ip"), map.Span);
            return true;
        }

        private static IReadOnlyList<ComposeMount> Mounts(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var mounts = new List<ComposeMount>();
            if (node is not ComposeSequenceNode sequence)
            {
                if (node is not null)
                    diagnostics.Add(Error("CP3009", "volumes must be a sequence.", node.Span, path));
                return mounts;
            }

            foreach (var item in sequence.Items)
            {
                if (item is ComposeScalarNode scalar)
                {
                    var pieces = scalar.Value.Split(':');
                    if (pieces.Length is < 2 or > 3)
                    {
                        diagnostics.Add(Error("CP3010", "Invalid volume mount.", scalar.Span, path));
                        continue;
                    }

                    var source = pieces[0];
                    var type = source.StartsWith('/') || source.StartsWith('.') || source.StartsWith('~') ? ComposeMountType.Bind : ComposeMountType.Volume;
                    mounts.Add(new(type, source, pieces[1], pieces.Length == 3 && pieces[2].Split(',').Contains("ro", StringComparer.Ordinal), scalar.Span));
                }
                else if (item is ComposeMappingNode map && Scalar(map, "target") is { Length: > 0 } target)
                {
                    var type = Enum.TryParse<ComposeMountType>(Scalar(map, "type"), true, out var parsed) ? parsed : ComposeMountType.Volume;
                    mounts.Add(new(type, Scalar(map, "source"), target, Boolean(Node(map, "read_only")), map.Span));
                }
                else
                {
                    diagnostics.Add(Error("CP3010", "Invalid volume mount.", item.Span, path));
                }
            }

            return mounts;
        }

        private static IReadOnlyList<ComposeDependency> Dependencies(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var dependencies = new List<ComposeDependency>();
            if (node is ComposeSequenceNode list)
            {
                foreach (var item in list.Items.OfType<ComposeScalarNode>())
                    dependencies.Add(new(item.Value, "service_started", true, item.Span));
            }
            else if (node is ComposeMappingNode map)
            {
                foreach (var entry in map.Entries)
                {
                    var config = entry.Value as ComposeMappingNode;
                    dependencies.Add(new(entry.Key.Value, config is null ? "service_started" : Scalar(config, "condition") ?? "service_started", config is null || !HasFalse(config, "required"), entry.Value.Span));
                }
            }
            else if (node is not null)
            {
                diagnostics.Add(Error("CP3011", "depends_on must be a sequence or mapping.", node.Span, path));
            }

            return dependencies;
        }

        private static IReadOnlyList<ComposeDependency> MergeNamespaceDependencies(
                    IReadOnlyList<ComposeDependency> dependencies,
                    ComposeSourceSpan span,
                    IEnumerable<string?> extraServices,
                    params string?[] modes)
        {
            var merged = dependencies.ToList();
            foreach (var target in modes.Select(NamespaceServiceName).Concat(extraServices))
            {
                if (target is not { Length: > 0 })
                    continue;
                if (merged.Any(dependency =>
                    string.Equals(dependency.Service, target, StringComparison.Ordinal)))
                {
                    continue;
                }

                merged.Add(new(target, "service_started", true, span));
            }

            return merged;
        }

        private static IReadOnlyList<ComposeServiceNetwork> ServiceNetworks(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var networks = new List<ComposeServiceNetwork>();
            if (node is ComposeSequenceNode list)
            {
                foreach (var item in list.Items.OfType<ComposeScalarNode>())
                    networks.Add(new(item.Value, [], item.Span));
            }
            else if (node is ComposeMappingNode map)
            {
                foreach (var entry in map.Entries)
                {
                    var config = entry.Value as ComposeMappingNode;
                    networks.Add(new(entry.Key.Value, Strings(config is null ? null : Node(config, "aliases")) ?? [], entry.Value.Span)
                    {
                        MacAddress = config is null ? null : Scalar(config, "mac_address"),
                        Priority = config is not null && long.TryParse(Scalar(config, "priority"), CultureInfo.InvariantCulture, out var priority) ? priority : 0,
                    });
                }
            }
            else if (node is not null)
            {
                diagnostics.Add(Error("CP3012", "networks must be a sequence or mapping.", node.Span, path));
            }

            return networks;
        }

        private static IReadOnlyList<ComposeServiceResourceReference> ResourceReferences(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path, string targetPrefix = "/")
        {
            var result = new List<ComposeServiceResourceReference>();
            if (node is not ComposeSequenceNode list)
            {
                if (node is not null)
                    diagnostics.Add(Error("CP3013", "resource references must be a sequence.", node.Span, path));
                return result;
            }

            foreach (var item in list.Items)
            {
                if (item is ComposeScalarNode scalar)
                {
                    result.Add(new(scalar.Value, targetPrefix + scalar.Value, true, scalar.Span));
                }
                else if (item is ComposeMappingNode map && Scalar(map, "source") is { } source)
                {
                    if (map.Entries.Any(entry => entry.Key.Value is "uid" or "gid" or "mode"))
                        diagnostics.Add(new("CP3027", "uid, gid, and mode are not supported for local Compose materialization.", ComposeDiagnosticSeverity.Warning, map.Span, path));
                    var target = Scalar(map, "target") ?? targetPrefix + source;
                    if (targetPrefix == "/run/secrets/" && !target.StartsWith('/'))
                        target = targetPrefix + target;
                    result.Add(new(source, target, !HasFalse(map, "read_only"), map.Span));
                }
                else
                {
                    diagnostics.Add(Error("CP3014", "Invalid resource reference.", item.Span, path));
                }
            }

            return result;
        }

        private static IReadOnlyDictionary<string, string> StringMap(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (node is ComposeMappingNode values)
            {
                foreach (var entry in values.Entries)
                    map[entry.Key.Value] = (entry.Value as ComposeScalarNode)?.Value ?? string.Empty;
            }
            else if (node is ComposeSequenceNode sequence)
            {
                foreach (var scalar in sequence.Items.OfType<ComposeScalarNode>())
                {
                    var index = scalar.Value.IndexOf('=');
                    map[index < 0 ? scalar.Value : scalar.Value[..index]] = index < 0 ? string.Empty : scalar.Value[(index + 1)..];
                }
            }
            else if (node is not null)
            {
                diagnostics.Add(Error("CP3015", "labels must be a mapping or sequence.", node.Span, path));
            }

            return Readonly(map);
        }

        private static ComposeBuildSettings? BuildSettings(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode)
        {
            if (node is ComposeScalarNode scalar)
            {
                return new(scalar.Value, null, null, null, null, new Dictionary<string, string>(), new Dictionary<string, string>(), [])
                {
                    SourceDirectory = Path.GetFullPath(Path.GetDirectoryName(scalar.Span.FilePath) is { Length: > 0 } directory ? directory : "."),
                };
            }

            if (node is not ComposeMappingNode map || Scalar(map, "context") is not { } context)
                return null;
            var supported = new HashSet<string>(
                ["context", "dockerfile", "target", "platform", "pull", "args", "labels", "cache_from", "secrets", "ssh", "cache_to", "additional_contexts", "provenance", "sbom"],
                StringComparer.Ordinal);
            var known = new HashSet<string>(supported, StringComparer.Ordinal)
            {
                "additional_contexts",
                "dockerfile_inline",
                "ssh",
                "secrets",
                "cache_to",
                "extra_hosts",
                "isolation",
                "no_cache",
                "shm_size",
                "privileged",
                "tags",
                "ulimits",
                "platforms",
                "network",
                "entitlements",
                "provenance",
                "sbom",
            };
            CheckAttributes(map, path, known, supported, mode, diagnostics);
            return new(context, Scalar(map, "dockerfile"), Scalar(map, "target"), Scalar(map, "platform"), Node(map, "pull") is null ? null : Boolean(Node(map, "pull")), StringMap(Node(map, "args"), diagnostics, $"{path}.args"), StringMap(Node(map, "labels"), diagnostics, $"{path}.labels"), Strings(Node(map, "cache_from")) ?? [])
            {
                Secrets = ResourceReferences(Node(map, "secrets"), diagnostics, $"{path}.secrets", string.Empty),
                Ssh = StringMap(Node(map, "ssh"), diagnostics, $"{path}.ssh"),
                CacheTo = Strings(Node(map, "cache_to")) ?? [],
                AdditionalContexts = StringMap(Node(map, "additional_contexts"), diagnostics, $"{path}.additional_contexts"),
                Provenance = Scalar(map, "provenance"),
                Sbom = Scalar(map, "sbom"),
                SourceDirectory = Path.GetFullPath(Path.GetDirectoryName(map.Span.FilePath) is { Length: > 0 } mapDirectory ? mapDirectory : "."),
            };
        }

        private static ComposeServiceResources? ServiceResources(
            ComposeMappingNode service,
            List<ComposeDiagnostic> diagnostics,
            ComposeValidationMode mode,
            string name)
        {
            var attributes = new HashSet<string>(
                [
                    "blkio_config",
                    "credential_spec",
                    "device_cgroup_rules",
                    "cpu_count",
                    "cpu_percent",
                    "cpu_rt_period",
                    "cpu_rt_runtime",
                    "cgroup",
                    "storage_opt",
                    "mem_swappiness",
                    "memswap_limit",
                ],
                StringComparer.Ordinal);
            var resource = new ComposeServiceResources(
                BlockIO(Node(service, "blkio_config"), diagnostics, $"$.services.{name}.blkio_config", mode),
                CredentialSpec(Node(service, "credential_spec"), diagnostics, $"$.services.{name}.credential_spec", mode),
                Strings(Node(service, "device_cgroup_rules")) ?? [],
                ParsePositiveInt64(Scalar(service, "cpu_count"), diagnostics, service.Span, $"$.services.{name}.cpu_count", "CP3090", "cpu_count must be a positive integer."),
                ParsePositiveInt64(Scalar(service, "cpu_percent"), diagnostics, service.Span, $"$.services.{name}.cpu_percent", "CP3091", "cpu_percent must be a positive integer."),
                ParsePositiveInt64(Scalar(service, "cpu_rt_period"), diagnostics, service.Span, $"$.services.{name}.cpu_rt_period", "CP3092", "cpu_rt_period must be a positive integer."),
                ParsePositiveInt64(Scalar(service, "cpu_rt_runtime"), diagnostics, service.Span, $"$.services.{name}.cpu_rt_runtime", "CP3093", "cpu_rt_runtime must be a positive integer."),
                Scalar(service, "cgroup"),
                StringMap(Node(service, "storage_opt"), diagnostics, $"$.services.{name}.storage_opt"),
                ParseByteSize(Scalar(service, "memswap_limit"), diagnostics, service.Span, $"$.services.{name}.memswap_limit", "CP3094", "memswap_limit must be a byte count such as 128m or 134217728."),
                ParseMemorySwappiness(Scalar(service, "mem_swappiness"), diagnostics, service.Span, $"$.services.{name}.mem_swappiness"));
            if (resource.BlockIO is null
                && resource.CredentialSpec is null
                && resource.DeviceCgroupRules.Count == 0
                && resource.CpuCount is null
                && resource.CpuPercent is null
                && resource.CpuRealTimePeriod is null
                && resource.CpuRealTimeRuntime is null
                && resource.Cgroup is null
                && resource.StorageOptions.Count == 0
                && resource.MemorySwapLimit is null
                && resource.MemorySwappiness is null)
            {
                return null;
            }

            return resource;
        }

        private static ComposeBlockIOConfig? BlockIO(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode)
        {
            if (node is null)
                return null;
            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3095", "blkio_config must be a mapping.", node.Span, path));
                return null;
            }

            var attributes = new HashSet<string>(["weight", "weight_device", "device_read_bps", "device_write_bps", "device_read_iops", "device_write_iops"], StringComparer.Ordinal);
            CheckAttributes(map, path, attributes, attributes, mode, diagnostics);
            return new(
                ParsePositiveInt64(Scalar(map, "weight"), diagnostics, map.Span, $"{path}.weight", "CP3096", "blkio weight must be a positive integer."),
                BlockIODevices(Node(map, "weight_device"), diagnostics, $"{path}.weight_device", weight: true),
                BlockIODevices(Node(map, "device_read_bps"), diagnostics, $"{path}.device_read_bps", weight: false),
                BlockIODevices(Node(map, "device_write_bps"), diagnostics, $"{path}.device_write_bps", weight: false),
                BlockIODevices(Node(map, "device_read_iops"), diagnostics, $"{path}.device_read_iops", weight: false),
                BlockIODevices(Node(map, "device_write_iops"), diagnostics, $"{path}.device_write_iops", weight: false));
        }

        private static IReadOnlyList<ComposeBlockIODevice> BlockIODevices(
                    ComposeNode? node,
                    List<ComposeDiagnostic> diagnostics,
                    string path,
                    bool weight)
        {
            if (node is null)
                return [];
            if (node is not ComposeSequenceNode sequence)
            {
                diagnostics.Add(Error("CP3097", "blkio device entries must be a sequence.", node.Span, path));
                return [];
            }

            var devices = new List<ComposeBlockIODevice>();
            foreach (var item in sequence.Items)
            {
                if (item is not ComposeMappingNode map || Scalar(map, "path") is not { Length: > 0 } devicePath)
                {
                    diagnostics.Add(Error("CP3097", "blkio device entries require a path.", item.Span, path));
                    continue;
                }

                var value = weight
                    ? ParsePositiveInt64(Scalar(map, "weight"), diagnostics, map.Span, $"{path}.weight", "CP3096", "blkio device weight must be a positive integer.")
                    : ParsePositiveInt64(Scalar(map, "rate"), diagnostics, map.Span, $"{path}.rate", "CP3097", "blkio device rate must be a positive integer.");
                devices.Add(new(devicePath, value, weight ? value : null));
            }

            return devices;
        }

        private static ComposeCredentialSpec? CredentialSpec(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode)
        {
            if (node is null)
                return null;
            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3098", "credential_spec must be a mapping.", node.Span, path));
                return null;
            }

            var attributes = new HashSet<string>(["config", "file", "registry"], StringComparer.Ordinal);
            CheckAttributes(map, path, attributes, attributes, mode, diagnostics);
            return new(Scalar(map, "config"), Scalar(map, "file"), Scalar(map, "registry"));
        }

        private static long? ParseMemorySwappiness(
            string? value,
            List<ComposeDiagnostic> diagnostics,
            ComposeSourceSpan span,
            string path)
        {
            if (value is null)
                return null;
            if (long.TryParse(value, CultureInfo.InvariantCulture, out var parsed) && parsed is >= 0 and <= 100)
                return parsed;
            diagnostics.Add(Error("CP3099", "mem_swappiness must be between 0 and 100.", span, path));
            return null;
        }

        private static IReadOnlyDictionary<string, ComposeNode> ModelDefinitions(
                    ComposeMappingNode root,
                    List<ComposeDiagnostic> diagnostics,
                    ComposeValidationMode mode)
        {
            if (Node(root, "models") is not ComposeMappingNode map)
            {
                if (Node(root, "models") is not null)
                    diagnostics.Add(Error("CP3024", "models must be a mapping of model definitions.", Node(root, "models")!.Span, "$.models"));
                return Readonly(new Dictionary<string, ComposeNode>(StringComparer.Ordinal));
            }

            var result = new Dictionary<string, ComposeNode>(StringComparer.Ordinal);
            foreach (var entry in map.Entries)
            {
                if (entry.Value is not ComposeMappingNode definition)
                {
                    diagnostics.Add(Error("CP3024", "Model definitions must be mappings.", entry.Value.Span, $"$.models.{entry.Key.Value}"));
                    continue;
                }

                result[entry.Key.Value] = entry.Value;
            }

            diagnostics.Add(new(
                "CP3024",
                "Models are preserved for provider-aware tooling but are not applied by the local Docker Compose executor.",
                ComposeDiagnosticSeverity.Warning,
                map.Span,
                "$.models"));
            return Readonly(result);
        }

        private static ComposeComposition? Composition(
            ComposeMappingNode service,
            List<ComposeDiagnostic> diagnostics,
            ComposeValidationMode mode,
            string name)
        {
            var provider = Node(service, "provider");
            var models = Node(service, "models");
            var extends = Node(service, "extends");
            var links = Node(service, "links");
            if (provider is null && models is null && extends is null && links is null)
                return null;

            string? providerName = null;
            var providerOptions = Readonly(new Dictionary<string, string>(StringComparer.Ordinal));
            if (provider is ComposeMappingNode providerMap)
            {
                providerName = Scalar(providerMap, "type") ?? Scalar(providerMap, "name");
                providerOptions = StringMap(Node(providerMap, "options"), diagnostics, $"$.services.{name}.provider.options");
            }
            else if (provider is not null)
            {
                diagnostics.Add(Error("CP3100", "provider must be a mapping.", provider.Span, $"$.services.{name}.provider"));
            }

            var modelReferences = Strings(models) ?? [];
            if (models is not null && modelReferences.Count == 0)
                diagnostics.Add(Error("CP3101", "models must be a scalar or sequence of model names.", models.Span, $"$.services.{name}.models"));
            var extendsSource = (extends as ComposeMappingNode) is { } extendsMap ? Scalar(extendsMap, "service") : null;
            var extendsFile = (extends as ComposeMappingNode) is { } extendsMap2 ? Scalar(extendsMap2, "file") : null;
            var linkValues = Strings(links) ?? [];
            foreach (var unsupported in new[] { (Key: "provider", Node: provider), (Key: "models", Node: models), (Key: "extends", Node: extends), (Key: "links", Node: links) })
            {
                if (unsupported.Node is null)
                    continue;
                var severity = mode == ComposeValidationMode.Strict
                    ? ComposeDiagnosticSeverity.Error
                    : ComposeDiagnosticSeverity.Warning;
                diagnostics.Add(new(
                    "CP3024",
                    $"Compose '{unsupported.Key}' is preserved but is not applied by the local Docker Compose executor.",
                    severity,
                    unsupported.Node.Span,
                    $"$.services.{name}.{unsupported.Key}"));
            }

            return new(providerName, providerOptions, modelReferences, extendsSource, extendsFile, null, linkValues);
        }

        private static ComposeLifecycleHooks LifecycleHooks(
            ComposeMappingNode service,
            List<ComposeDiagnostic> diagnostics,
            ComposeValidationMode mode,
            string name)
        {
            var preStart = Lifecycle("pre_start", service, diagnostics, mode, name);
            var postStart = Lifecycle("post_start", service, diagnostics, mode, name);
            var preStop = Lifecycle("pre_stop", service, diagnostics, mode, name);
            if (preStart.Count > 0 && mode != ComposeValidationMode.Loose)
            {
                var severity = mode == ComposeValidationMode.Strict
                    ? ComposeDiagnosticSeverity.Error
                    : ComposeDiagnosticSeverity.Warning;
                diagnostics.Add(new(
                    "CP3024",
                    "pre_start is preserved but cannot run before a container starts through the Docker Exec API; use post_start or pre_stop.",
                    severity,
                    service.Span,
                    $"$.services.{name}.pre_start"));
            }

            return new(preStart, postStart, preStop);
        }

        private static IReadOnlyList<ComposeLifecycleHook> Lifecycle(
                    string key,
                    ComposeMappingNode service,
                    List<ComposeDiagnostic> diagnostics,
                    ComposeValidationMode mode,
                    string name)
        {
            if (Node(service, key) is not ComposeSequenceNode sequence)
            {
                if (Node(service, key) is not null)
                    diagnostics.Add(Error("CP3102", $"{key} must be a sequence.", Node(service, key)!.Span, $"$.services.{name}.{key}"));
                return [];
            }

            var hooks = new List<ComposeLifecycleHook>();
            foreach (var item in sequence.Items)
            {
                if (item is not ComposeMappingNode map || Strings(Node(map, "command")) is not { Count: > 0 } command)
                {
                    diagnostics.Add(Error("CP3103", $"{key} entries require a command sequence.", item.Span, $"$.services.{name}.{key}"));
                    continue;
                }

                var attributes = new HashSet<string>(["command", "user", "working_dir", "environment", "privileged"], StringComparer.Ordinal);
                CheckAttributes(map, $"$.services.{name}.{key}", attributes, attributes, mode, diagnostics);
                var environment = Environment(Node(map, "environment"), diagnostics, $"$.services.{name}.{key}.environment");
                var privileged = Boolean(Node(map, "privileged"));
                if (environment.Count > 0 || privileged)
                {
                    var severity = mode == ComposeValidationMode.Strict
                        ? ComposeDiagnosticSeverity.Error
                        : ComposeDiagnosticSeverity.Warning;
                    diagnostics.Add(new(
                        "CP3104",
                        "Lifecycle hook environment and privileged settings are not exposed by Docker Exec and are not applied.",
                        severity,
                        map.Span,
                        $"$.services.{name}.{key}"));
                }

                hooks.Add(new(command, Scalar(map, "user"), Scalar(map, "working_dir"), environment, privileged));
            }

            return hooks;
        }

        private static ComposeIpam? ParseIpam(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path)
        {
            if (node is null)
                return null;
            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3105", "ipam must be a mapping.", node.Span, path));
                return null;
            }

            var attributes = new HashSet<string>(["driver", "config", "options"], StringComparer.Ordinal);
            CheckAttributes(map, path, attributes, attributes, mode: ComposeValidationMode.Default, diagnostics);
            var pools = new List<ComposeIpamPool>();
            foreach (var item in Node(map, "config") is ComposeSequenceNode sequence ? sequence.Items : [])
            {
                if (item is not ComposeMappingNode pool)
                {
                    diagnostics.Add(Error("CP3106", "ipam config entries must be mappings.", item.Span, $"{path}.config"));
                    continue;
                }

                pools.Add(new(Scalar(pool, "subnet"), Scalar(pool, "ip_range"), Scalar(pool, "gateway"), StringMap(Node(pool, "aux_addresses"), diagnostics, $"{path}.config.aux_addresses")));
            }

            return new(Scalar(map, "driver"), pools, StringMap(Node(map, "options"), diagnostics, $"{path}.options"));
        }

        private static ComposeDeploySettings? DeploySettings(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode,
            bool enabled)
        {
            if (node is null)
                return null;
            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3034", "deploy must be a mapping.", node.Span, path));
                return null;
            }

            if (!enabled && map.Entries.Any(entry => entry.Key.Value is "endpoint_mode" or "placement" or "update_config" or "rollback_config"))
            {
                diagnostics.Add(new(
                    "CP3024",
                    "Local Compose retains deploy settings, but endpoint_mode, placement, update, and rollback are Swarm-only and are not applied locally.",
                    ComposeDiagnosticSeverity.Warning,
                    map.Span,
                    path));
            }

            var attributes = new HashSet<string>(["replicas", "endpoint_mode", "placement", "update_config", "rollback_config", "resources"], StringComparer.Ordinal);
            var preserved = map.Entries.ToDictionary(entry => entry.Key.Value, entry => entry.Value, StringComparer.Ordinal);
            CheckAttributes(map, path, new HashSet<string>(["replicas", "mode", "endpoint_mode", "placement", "update_config", "rollback_config", "resources", "restart_policy", "labels"], StringComparer.Ordinal), attributes, mode, diagnostics);
            var replicas = Scalar(map, "replicas");
            var endpointMode = Scalar(map, "endpoint_mode");
            if (endpointMode is not null && endpointMode is not ("vip" or "dnsrr"))
                diagnostics.Add(Error("CP3036", "deploy.endpoint_mode must be vip or dnsrr.", map.Span, $"{path}.endpoint_mode"));
            var normalizedEndpointMode = endpointMode is "vip" or "dnsrr" ? endpointMode : null;
            var placementConstraints = PlacementConstraints(Node(map, "placement"), diagnostics, $"{path}.placement", mode);
            var update = UpdateSettings(Node(map, "update_config"), diagnostics, $"{path}.update_config", mode);
            var rollback = UpdateSettings(Node(map, "rollback_config"), diagnostics, $"{path}.rollback_config", mode);
            var resources = DeployResources(Node(map, "resources"), diagnostics, $"{path}.resources", mode);
            if (replicas is null)
            {
                return new(null, normalizedEndpointMode, placementConstraints, update, rollback, map.Span)
                {
                    Preserved = preserved,
                    Resources = resources,
                };
            }

            if (!int.TryParse(replicas, CultureInfo.InvariantCulture, out var parsed) || parsed < 0)
            {
                diagnostics.Add(Error("CP3035", "deploy.replicas must be a non-negative integer.", map.Span, $"{path}.replicas"));
                return new(null, normalizedEndpointMode, placementConstraints, update, rollback, map.Span)
                {
                    Preserved = preserved,
                    Resources = resources,
                };
            }

            return new(parsed, normalizedEndpointMode, placementConstraints, update, rollback, map.Span)
            {
                Preserved = preserved,
                Resources = resources,
            };
        }

        private static ComposeDeployResources? DeployResources(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path, ComposeValidationMode mode)
        {
            if (node is null)
                return null;
            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3117", "deploy.resources must be a mapping.", node.Span, path));
                return null;
            }

            var allowed = new HashSet<string>(["limits", "reservations"], StringComparer.Ordinal);
            CheckAttributes(map, path, allowed, allowed, mode, diagnostics);
            var limits = Node(map, "limits") as ComposeMappingNode;
            var reservations = Node(map, "reservations") as ComposeMappingNode;
            if ((Node(map, "limits") is not null && limits is null) || (Node(map, "reservations") is not null && reservations is null))
                diagnostics.Add(Error("CP3117", "Resource limits and reservations must be mappings.", map.Span, path));
            if (limits is not null)
            {
                var keys = new HashSet<string>(["cpus", "memory", "pids"], StringComparer.Ordinal);
                CheckAttributes(limits, path + ".limits", keys, keys, mode, diagnostics);
            }

            if (reservations is not null)
            {
                var keys = new HashSet<string>(["cpus", "memory", "devices"], StringComparer.Ordinal);
                CheckAttributes(reservations, path + ".reservations", keys, keys, mode, diagnostics);
            }

            return new(
                ParseCpus(limits is null ? null : Scalar(limits, "cpus"), diagnostics, map.Span, path + ".limits.cpus"),
                ParseByteSize(limits is null ? null : Scalar(limits, "memory"), diagnostics, map.Span, path + ".limits.memory", "CP3117", "Resource memory must be a byte count such as 64m."),
                ParsePidsLimit(limits is null ? null : Scalar(limits, "pids"), diagnostics, map.Span, path + ".limits.pids"),
                ParseCpus(reservations is null ? null : Scalar(reservations, "cpus"), diagnostics, map.Span, path + ".reservations.cpus"),
                ParseByteSize(reservations is null ? null : Scalar(reservations, "memory"), diagnostics, map.Span, path + ".reservations.memory", "CP3117", "Resource memory must be a byte count such as 64m."),
                ParseGpus(reservations is null ? null : Node(reservations, "devices"), diagnostics, path + ".reservations.devices"));
        }

        private static IReadOnlyList<string> PlacementConstraints(
                    ComposeNode? node,
                    List<ComposeDiagnostic> diagnostics,
                    string path,
                    ComposeValidationMode mode)
        {
            if (node is null)
                return [];
            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3039", "deploy.placement must be a mapping.", node.Span, path));
                return [];
            }

            var attributes = new HashSet<string>(["constraints"], StringComparer.Ordinal);
            CheckAttributes(map, path, new HashSet<string>(["constraints", "preferences", "max_replicas_per_node"], StringComparer.Ordinal), attributes, mode, diagnostics);
            var constraints = Strings(Node(map, "constraints"));
            if (Node(map, "constraints") is not null && constraints is null)
            {
                diagnostics.Add(Error("CP3040", "deploy.placement.constraints must be a scalar or sequence of scalars.", Node(map, "constraints")!.Span, $"{path}.constraints"));
                return [];
            }

            foreach (var constraint in constraints ?? [])
            {
                if (!constraint.Contains("==", StringComparison.Ordinal) && !constraint.Contains("!=", StringComparison.Ordinal))
                    diagnostics.Add(Error("CP3041", "deploy placement constraints must use == or !=.", map.Span, $"{path}.constraints"));
            }

            return constraints ?? [];
        }

        private static ComposeUpdateSettings? UpdateSettings(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode)
        {
            if (node is null)
                return null;

            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3037", "deploy update configuration must be a mapping.", node.Span, path));
                return null;
            }

            var keys = new HashSet<string>(
                [
                    "parallelism",
                    "delay",
                    "failure_action",
                    "monitor",
                    "max_failure_ratio",
                    "order",
                ],
                StringComparer.Ordinal);
            CheckAttributes(map, path, keys, keys, mode, diagnostics);

            int? parallelism = null;
            var parallelismText = Scalar(map, "parallelism");
            if (parallelismText is not null)
            {
                if (!int.TryParse(parallelismText, CultureInfo.InvariantCulture, out var parsed) ||
                    parsed < 0)
                {
                    diagnostics.Add(Error(
                        "CP3038",
                        "deploy update parallelism must be a non-negative integer.",
                        map.Span,
                        $"{path}.parallelism"));
                }
                else
                {
                    parallelism = parsed;
                }
            }

            var delay = ParseDuration(Scalar(map, "delay"), diagnostics, map.Span, $"{path}.delay", "CP3042");
            var monitor = ParseDuration(Scalar(map, "monitor"), diagnostics, map.Span, $"{path}.monitor", "CP3043");
            var failureAction = ParseEnumerated(
                Scalar(map, "failure_action"),
                ["continue", "pause", "rollback"],
                diagnostics,
                map.Span,
                $"{path}.failure_action",
                "CP3044",
                "deploy update failure_action must be continue, pause, or rollback.");
            var order = ParseEnumerated(
                Scalar(map, "order"),
                ["stop-first", "start-first"],
                diagnostics,
                map.Span,
                $"{path}.order",
                "CP3045",
                "deploy update order must be stop-first or start-first.");
            double? maxFailureRatio = null;
            var ratioText = Scalar(map, "max_failure_ratio");
            if (ratioText is not null)
            {
                if (!double.TryParse(ratioText, CultureInfo.InvariantCulture, out var ratio) ||
                    ratio < 0 ||
                    ratio > 1)
                {
                    diagnostics.Add(Error(
                        "CP3046",
                        "deploy update max_failure_ratio must be between 0 and 1.",
                        map.Span,
                        $"{path}.max_failure_ratio"));
                }
                else
                {
                    maxFailureRatio = ratio;
                }
            }

            return new(parallelism, delay, failureAction, monitor, maxFailureRatio, order, map.Span);
        }

        private static string? ParseEnumerated(
            string? value,
            string[] allowed,
            List<ComposeDiagnostic> diagnostics,
            ComposeSourceSpan span,
            string path,
            string code,
            string message)
        {
            if (value is null)
                return null;

            if (allowed.Contains(value, StringComparer.Ordinal))
                return value;

            diagnostics.Add(Error(code, message, span, path));
            return null;
        }

        private static long? ParseDuration(
            string? value,
            List<ComposeDiagnostic> diagnostics,
            ComposeSourceSpan span,
            string path,
            string code,
            string? message = null)
        {
            if (value is null)
                return null;

            if (TryParseGoDuration(value, out var nanoseconds))
                return nanoseconds;

            diagnostics.Add(Error(
                code,
                message ?? "deploy update duration must be a Go duration such as 10s or 1m30s.",
                span,
                path));
            return null;
        }

        private static long? ParseByteSize(
            string? value,
            List<ComposeDiagnostic> diagnostics,
            ComposeSourceSpan span,
            string path,
            string code,
            string? message = null)
        {
            if (value is null)
                return null;

            if (TryParseByteSize(value, out var bytes))
                return bytes;

            diagnostics.Add(Error(code, message ?? "shm_size must be a byte count such as 64m or 67108864.", span, path));
            return null;
        }

        private static decimal? ParseCpus(string? value, List<ComposeDiagnostic> diagnostics, ComposeSourceSpan span, string path)
        {
            if (value is null)
                return null;

            if (decimal.TryParse(value, CultureInfo.InvariantCulture, out var cpus)
                && cpus >= 0)
            {
                return cpus;
            }

            diagnostics.Add(Error("CP3065", "cpus must be a non-negative decimal such as 0.5.", span, path));
            return null;
        }

        private static long? ParsePidsLimit(string? value, List<ComposeDiagnostic> diagnostics, ComposeSourceSpan span, string path)
        {
            if (value is null)
                return null;

            if (long.TryParse(value, CultureInfo.InvariantCulture, out var limit)
                && limit >= -1)
            {
                return limit;
            }

            diagnostics.Add(Error("CP3067", "pids_limit must be -1 (unlimited) or a non-negative integer.", span, path));
            return null;
        }

        private static long? ParsePositiveInt64(
            string? value,
            List<ComposeDiagnostic> diagnostics,
            ComposeSourceSpan span,
            string path,
            string code,
            string message)
        {
            if (value is null)
                return null;

            if (long.TryParse(value, CultureInfo.InvariantCulture, out var parsed)
                && parsed > 0)
            {
                return parsed;
            }

            diagnostics.Add(Error(code, message, span, path));
            return null;
        }

        private static string? ParseCpuSet(string? value, List<ComposeDiagnostic> diagnostics, ComposeSourceSpan span, string path)
        {
            if (value is null)
                return null;

            if (cpuSetPattern.IsMatch(value))
                return value;

            diagnostics.Add(Error("CP3076", "cpuset must list CPUs such as 0-3 or 0,1.", span, path));
            return null;
        }

        private static IReadOnlyList<string> ParseVolumesFrom(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            if (node is null)
                return [];

            if (node is not ComposeSequenceNode sequence)
            {
                diagnostics.Add(Error(
                    "CP3077",
                    "volumes_from must be a sequence of service or container references.",
                    node.Span,
                    path));
                return [];
            }

            var values = new List<string>();
            foreach (var item in sequence.Items)
            {
                if (item is not ComposeScalarNode scalar
                    || !IsValidVolumesFrom(scalar.Value))
                {
                    diagnostics.Add(Error(
                        "CP3077",
                        "volumes_from entries must be service[:ro|rw] or container:name[:ro|rw].",
                        item.Span,
                        path));
                    continue;
                }

                values.Add(scalar.Value);
            }

            return values;
        }

        private static bool IsValidVolumesFrom(string value)
        {
            if (value.Length == 0)
                return false;

            SplitVolumesFrom(value, out var source, out _);
            if (source.StartsWith("container:", StringComparison.Ordinal))
                return source.Length > "container:".Length;

            return IsReferenceName(source);
        }

        private static string? ParsePullPolicy(string? value, List<ComposeDiagnostic> diagnostics, ComposeSourceSpan span, string path)
        {
            if (value is null)
                return null;

            if (pullPolicies.Contains(value))
                return value;

            diagnostics.Add(Error(
                "CP3079",
                "pull_policy must be always, never, missing, if_not_present, build, or daily.",
                span,
                path));
            return null;
        }

        private static int? ParseOomScoreAdj(string? value, List<ComposeDiagnostic> diagnostics, ComposeSourceSpan span, string path)
        {
            if (value is null)
                return null;

            if (int.TryParse(value, CultureInfo.InvariantCulture, out var parsed)
                && parsed is >= -1000 and <= 1000)
            {
                return parsed;
            }

            diagnostics.Add(Error("CP3083", "oom_score_adj must be an integer between -1000 and 1000.", span, path));
            return null;
        }

        private static IReadOnlyList<ComposeGpuRequest> ParseGpus(ComposeNode? node, List<ComposeDiagnostic> diagnostics, string path)
        {
            if (node is null)
                return [];

            if (node is ComposeScalarNode scalar)
            {
                var request = GpuFromCount(scalar.Value, diagnostics, scalar.Span, path);
                return request is null ? [] : [request];
            }

            if (node is not ComposeSequenceNode sequence)
            {
                diagnostics.Add(Error(
                    "CP3080",
                    "gpus must be all, a count, or a sequence of device requests.",
                    node.Span,
                    path));
                return [];
            }

            var requests = new List<ComposeGpuRequest>();
            foreach (var item in sequence.Items)
            {
                if (item is ComposeScalarNode count)
                {
                    var request = GpuFromCount(count.Value, diagnostics, count.Span, path);
                    if (request is not null)
                        requests.Add(request);
                    continue;
                }

                if (item is not ComposeMappingNode map)
                {
                    diagnostics.Add(Error(
                        "CP3080",
                        "gpus entries must be mappings with driver, count, device_ids, or capabilities.",
                        item.Span,
                        path));
                    continue;
                }

                var parsed = GpuFromMapping(map, diagnostics, path);
                if (parsed is not null)
                    requests.Add(parsed);
            }

            return requests;
        }

        private static ComposeGpuRequest? GpuFromCount(string value, List<ComposeDiagnostic> diagnostics, ComposeSourceSpan span, string path)
        {
            if (value is "all")
                return new("nvidia", -1, [], ["gpu"], Readonly(new Dictionary<string, string>(StringComparer.Ordinal)));

            if (int.TryParse(value, CultureInfo.InvariantCulture, out var count)
                && count > 0)
            {
                return new(
                    "nvidia",
                    count,
                    [],
                    ["gpu"],
                    Readonly(new Dictionary<string, string>(StringComparer.Ordinal)));
            }

            diagnostics.Add(Error("CP3080", "gpus count must be all or a positive integer.", span, path));
            return null;
        }

        private static ComposeGpuRequest? GpuFromMapping(ComposeMappingNode map, List<ComposeDiagnostic> diagnostics, string path)
        {
            var countText = Scalar(map, "count");
            var deviceIds = Strings(Node(map, "device_ids")) ?? [];
            int? count = null;
            if (countText is "all")
            {
                count = -1;
            }
            else if (countText is not null)
            {
                if (!int.TryParse(countText, CultureInfo.InvariantCulture, out var parsed)
                    || parsed <= 0)
                {
                    diagnostics.Add(Error("CP3080", "gpus count must be all or a positive integer.", map.Span, path));
                    return null;
                }

                count = parsed;
            }

            if (count is not null && deviceIds.Count > 0)
            {
                diagnostics.Add(Error("CP3081", "gpus count and device_ids cannot be set together.", map.Span, path));
                return null;
            }

            var capabilities = Strings(Node(map, "capabilities")) ?? [];
            if (capabilities.Count == 0)
                capabilities = ["gpu"];

            return new(
                Scalar(map, "driver") ?? "nvidia",
                count,
                deviceIds,
                capabilities,
                StringMap(Node(map, "options"), diagnostics, $"{path}.options"));
        }

        private static bool TryParseByteSize(string value, out long bytes)
        {
            bytes = 0;
            var text = value.Trim();
            if (text.Length == 0)
                return false;

            var index = 0;
            while (index < text.Length && char.IsDigit(text[index]))
                index++;

            if (index == 0 ||
                !long.TryParse(text[..index], CultureInfo.InvariantCulture, out var amount))
            {
                return false;
            }

            var unit = text[index..].Trim();
            var multiplier = unit.ToLowerInvariant() switch
            {
                "" or "b" => 1L,
                "k" or "kb" or "ki" or "kib" => 1024L,
                "m" or "mb" or "mi" or "mib" => 1024L * 1024L,
                "g" or "gb" or "gi" or "gib" => 1024L * 1024L * 1024L,
                _ => 0L,
            };
            if (multiplier == 0)
                return false;

            try
            {
                bytes = checked(amount * multiplier);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        private static bool TryParseGoDuration(string value, out long nanoseconds)
        {
            nanoseconds = 0;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var remaining = value.Trim();
            var total = 0L;
            while (remaining.Length > 0)
            {
                var index = 0;
                while (index < remaining.Length &&
                    (char.IsDigit(remaining[index]) || remaining[index] is '.'))
                {
                    index++;
                }

                if (index == 0 ||
                    !double.TryParse(remaining[..index], CultureInfo.InvariantCulture, out var amount))
                {
                    return false;
                }

                remaining = remaining[index..];
                string unit;
                if (remaining.StartsWith("ms", StringComparison.Ordinal))
                {
                    unit = "ms";
                }
                else if (remaining.StartsWith("us", StringComparison.Ordinal) ||
                    remaining.StartsWith("µs", StringComparison.Ordinal))
                {
                    unit = remaining.StartsWith("us", StringComparison.Ordinal)
                        ? "us"
                        : "µs";
                }
                else if (remaining.StartsWith("ns", StringComparison.Ordinal))
                {
                    unit = "ns";
                }
                else if (remaining.Length > 0 && remaining[0] is 'h' or 'm' or 's')
                {
                    unit = remaining[0].ToString();
                }
                else
                {
                    return false;
                }

                remaining = remaining[unit.Length..];
                var scale = unit switch
                {
                    "ns" => 1L,
                    "us" or "µs" => 1_000L,
                    "ms" => 1_000_000L,
                    "s" => 1_000_000_000L,
                    "m" => 60L * 1_000_000_000L,
                    "h" => 3600L * 1_000_000_000L,
                    _ => 0L,
                };
                if (scale == 0)
                    return false;

                total += (long)(amount * scale);
            }

            nanoseconds = total;
            return true;
        }

        private static IReadOnlyList<ComposeWatchRule> DevelopWatch(
                    ComposeNode? node,
                    List<ComposeDiagnostic> diagnostics,
                    string path,
                    ComposeValidationMode mode)
        {
            var rules = new List<ComposeWatchRule>();
            if (node is null)
                return rules;
            if (node is not ComposeMappingNode develop)
            {
                diagnostics.Add(Error("CP3028", "develop must be a mapping.", node.Span, path));
                return rules;
            }

            var developAttributes = new HashSet<string>(["watch"], StringComparer.Ordinal);
            CheckAttributes(develop, path, developAttributes, developAttributes, mode, diagnostics);
            if (Node(develop, "watch") is not ComposeSequenceNode watch)
            {
                diagnostics.Add(Error("CP3029", "develop.watch must be a sequence.", develop.Span, $"{path}.watch"));
                return rules;
            }

            foreach (var item in watch.Items)
            {
                if (item is not ComposeMappingNode rule)
                {
                    diagnostics.Add(Error("CP3030", "develop.watch entries must be mappings.", item.Span, $"{path}.watch"));
                    continue;
                }

                var attributes = new HashSet<string>(["path", "target", "action", "ignore", "initial_sync"], StringComparer.Ordinal);
                CheckAttributes(rule, $"{path}.watch", attributes, attributes, mode, diagnostics);
                var source = Scalar(rule, "path");
                var action = Scalar(rule, "action");
                if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(action) || !TryWatchAction(action, out var parsedAction))
                {
                    diagnostics.Add(Error("CP3031", "develop.watch requires a non-empty path and an action of sync, rebuild, restart, or sync+restart.", rule.Span, $"{path}.watch"));
                    continue;
                }

                var target = Scalar(rule, "target");
                if ((parsedAction is ComposeWatchAction.Sync or ComposeWatchAction.SyncAndRestart) && string.IsNullOrWhiteSpace(target))
                {
                    diagnostics.Add(Error("CP3032", "A sync develop.watch action requires a non-empty target.", rule.Span, $"{path}.watch"));
                    continue;
                }

                var ignore = Strings(Node(rule, "ignore"));
                if (Node(rule, "ignore") is not null && ignore is null)
                {
                    diagnostics.Add(Error("CP3033", "develop.watch ignore must be a scalar or sequence of scalars.", Node(rule, "ignore")!.Span, $"{path}.watch.ignore"));
                    continue;
                }

                rules.Add(new(source, target, parsedAction, ignore ?? [], Boolean(Node(rule, "initial_sync")), rule.Span));
            }

            return rules;
        }

        private static bool TryWatchAction(string value, out ComposeWatchAction action)
        {
            action = value switch
            {
                "sync" => ComposeWatchAction.Sync,
                "rebuild" => ComposeWatchAction.Rebuild,
                "restart" => ComposeWatchAction.Restart,
                "sync+restart" => ComposeWatchAction.SyncAndRestart,
                _ => default,
            };
            return value is "sync" or "rebuild" or "restart" or "sync+restart";
        }

        private static ComposeRestartPolicy? RestartPolicy(ComposeMappingNode service, string name, List<ComposeDiagnostic> diagnostics)
        {
            var text = Scalar(service, "restart");
            if (text is null)
                return null;

            if (text is "no" or "always" or "unless-stopped" or "on-failure")
                return new(text, null);

            const string prefix = "on-failure:";
            if (text.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(text[prefix.Length..], CultureInfo.InvariantCulture, out var retries)
                && retries >= 0)
            {
                return new("on-failure", retries);
            }

            diagnostics.Add(Error(
                "CP3047",
                $"Service '{name}' restart must be no, always, unless-stopped, or on-failure[:N].",
                service.Span,
                $"$.services.{name}.restart"));
            return null;
        }

        private static ComposeHealthcheck? Healthcheck(
            ComposeNode? node,
            List<ComposeDiagnostic> diagnostics,
            string path,
            ComposeValidationMode mode)
        {
            if (node is null)
                return null;

            if (node is not ComposeMappingNode map)
            {
                diagnostics.Add(Error("CP3048", "healthcheck must be a mapping.", node.Span, path));
                return null;
            }

            var keys = new HashSet<string>(
                [
                    "test",
                    "interval",
                    "timeout",
                    "retries",
                    "start_period",
                    "start_interval",
                    "disable",
                ],
                StringComparer.Ordinal);
            CheckAttributes(map, path, keys, keys, mode, diagnostics);

            var disable = Boolean(Node(map, "disable"));
            IReadOnlyList<string> test = disable
                ? ["NONE"]
                : Strings(Node(map, "test")) ?? [];
            if (!disable && Node(map, "test") is not null && test.Count == 0)
            {
                diagnostics.Add(Error(
                    "CP3049",
                    "healthcheck.test must be a scalar or sequence of scalars.",
                    Node(map, "test")!.Span,
                    $"{path}.test"));
            }

            if (Node(map, "test") is ComposeScalarNode scalar)
                test = disable ? ["NONE"] : ["CMD-SHELL", scalar.Value];

            int? retries = null;
            var retriesText = Scalar(map, "retries");
            if (retriesText is not null)
            {
                if (!int.TryParse(retriesText, CultureInfo.InvariantCulture, out var parsed)
                    || parsed < 0)
                {
                    diagnostics.Add(Error(
                        "CP3050",
                        "healthcheck.retries must be a non-negative integer.",
                        map.Span,
                        $"{path}.retries"));
                }
                else
                {
                    retries = parsed;
                }
            }

            return new(
                test,
                ParseDuration(
                    Scalar(map, "interval"),
                    diagnostics,
                    map.Span,
                    $"{path}.interval",
                    "CP3051",
                    "healthcheck interval must be a Go duration such as 5s."),
                ParseDuration(
                    Scalar(map, "timeout"),
                    diagnostics,
                    map.Span,
                    $"{path}.timeout",
                    "CP3051",
                    "healthcheck timeout must be a Go duration such as 1s."),
                ParseDuration(
                    Scalar(map, "start_period"),
                    diagnostics,
                    map.Span,
                    $"{path}.start_period",
                    "CP3051",
                    "healthcheck start_period must be a Go duration such as 10s."),
                ParseDuration(
                    Scalar(map, "start_interval"),
                    diagnostics,
                    map.Span,
                    $"{path}.start_interval",
                    "CP3051",
                    "healthcheck start_interval must be a Go duration such as 5s."),
                retries,
                disable);
        }

        private static int Replicas(ComposeMappingNode service, string name, List<ComposeDiagnostic> diagnostics)
        {
            var scale = Scalar(service, "scale");
            if (scale is null)
                return 1;
            if (!int.TryParse(scale, CultureInfo.InvariantCulture, out var replicas) || replicas < 0)
            {
                diagnostics.Add(Error("CP3025", $"Service '{name}' scale must be a non-negative integer.", service.Span, $"$.services.{name}.scale"));
                return 1;
            }

            if (replicas > 1 && Scalar(service, "container_name") is not null)
                diagnostics.Add(Error("CP3026", $"Service '{name}' cannot use container_name when scaled above one replica.", service.Span, $"$.services.{name}"));
            return replicas;
        }

        private static Dictionary<string, ComposeService> SelectServices(
            Dictionary<string, ComposeService> services,
            ComposeResolveOptions options,
            List<ComposeDiagnostic> diagnostics)
        {
            var names = options.Services.Count > 0 ? new HashSet<string>(options.Services, StringComparer.Ordinal) : services.Values.Where(service => service.Profiles.Count == 0 || service.Profiles.Any(options.Profiles.Contains)).Select(service => service.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var name in names.ToArray())
            {
                if (!services.ContainsKey(name))
                    diagnostics.Add(Error("CP3016", $"Selected service '{name}' does not exist.", new("compose.yaml", 1, 1, 1, 1), "$.services"));
            }

            names.RemoveWhere(name => !services.ContainsKey(name));
            var pending = new Queue<string>(names);
            while (pending.TryDequeue(out var name))
            {
                foreach (var dependency in services[name].DependsOn.Where(dependency => dependency.Required && services.ContainsKey(dependency.Service) && names.Add(dependency.Service)))
                    pending.Enqueue(dependency.Service);
            }

            return services.Where(pair => names.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        }

        private static IReadOnlyList<string> CalculateDependencyOrder(Dictionary<string, ComposeService> services, List<ComposeDiagnostic> diagnostics)
        {
            var order = new List<string>();
            var permanent = new HashSet<string>(StringComparer.Ordinal);
            var active = new HashSet<string>(StringComparer.Ordinal);
            void Visit(string name)
            {
                if (permanent.Contains(name))
                    return;
                if (!active.Add(name))
                {
                    diagnostics.Add(Error("CP3017", $"Dependency cycle includes '{name}'.", services[name].Span, $"$.services.{name}.depends_on"));
                    return;
                }

                foreach (var dependency in services[name].DependsOn.Where(dependency => dependency.Required && services.ContainsKey(dependency.Service)).OrderBy(dependency => dependency.Service, StringComparer.Ordinal))
                    Visit(dependency.Service);
                active.Remove(name);
                permanent.Add(name);
                order.Add(name);
            }

            foreach (var name in services.Keys.OrderBy(name => name, StringComparer.Ordinal))
                Visit(name);
            return order;
        }

        private static void ValidateReferences(
            Dictionary<string, ComposeService> services,
            Dictionary<string, ComposeResource> networks,
            Dictionary<string, ComposeResource> volumes,
            Dictionary<string, ComposeResource> configs,
            Dictionary<string, ComposeResource> secrets,
            List<ComposeDiagnostic> diagnostics)
        {
            foreach (var service in services.Values)
            {
                foreach (var dependency in service.DependsOn.Where(dependency => !services.ContainsKey(dependency.Service)))
                    diagnostics.Add(Error("CP3018", $"Service '{service.Name}' depends on unknown service '{dependency.Service}'.", dependency.Span, $"$.services.{service.Name}.depends_on"));
                foreach (var network in service.Networks.Where(network => !networks.ContainsKey(network.Name)))
                    diagnostics.Add(Error("CP3019", $"Service '{service.Name}' references unknown network '{network.Name}'.", network.Span, $"$.services.{service.Name}.networks"));
                foreach (var mount in service.Mounts.Where(mount => mount.Type == ComposeMountType.Volume && mount.Source is not null && !volumes.ContainsKey(mount.Source)))
                    diagnostics.Add(Error("CP3020", $"Service '{service.Name}' references unknown volume '{mount.Source}'.", mount.Span, $"$.services.{service.Name}.volumes"));
                foreach (var reference in service.Configs.Where(reference => !configs.ContainsKey(reference.Source)))
                    diagnostics.Add(Error("CP3021", $"Service '{service.Name}' references unknown config '{reference.Source}'.", reference.Span, $"$.services.{service.Name}.configs"));
                foreach (var reference in service.Secrets.Where(reference => !secrets.ContainsKey(reference.Source)))
                    diagnostics.Add(Error("CP3022", $"Service '{service.Name}' references unknown secret '{reference.Source}'.", reference.Span, $"$.services.{service.Name}.secrets"));
                foreach (var (mode, field) in new (string? mode, string field)[]
                {
                    (service.NetworkMode, "network_mode"),
                    (service.Ipc, "ipc"),
                    (service.Pid, "pid"),
                })
                {
                    var target = NamespaceServiceName(mode);
                    if (target is null)
                        continue;
                    if (target.Length == 0 || !services.ContainsKey(target))
                    {
                        diagnostics.Add(Error(
                            "CP3063",
                            $"Service '{service.Name}' {field} references unknown service '{target}'.",
                            service.Span,
                            $"$.services.{service.Name}.{field}"));
                    }
                }

                foreach (var entry in service.VolumesFrom)
                {
                    var target = VolumesFromServiceName(entry);
                    if (target is null)
                        continue;
                    if (!services.ContainsKey(target))
                    {
                        diagnostics.Add(Error(
                            "CP3078",
                            $"Service '{service.Name}' volumes_from references unknown service '{target}'.",
                            service.Span,
                            $"$.services.{service.Name}.volumes_from"));
                    }
                }

                if (service.NetworkMode is { Length: > 0 } && service.Networks.Count > 0)
                {
                    diagnostics.Add(Error(
                        "CP3064",
                        $"Service '{service.Name}' cannot combine network_mode with networks.",
                        service.Span,
                        $"$.services.{service.Name}.network_mode"));
                }
            }
        }

        private static void CheckAttributes(
            ComposeMappingNode map,
            string path,
            HashSet<string> known,
            HashSet<string>? supported,
            ComposeValidationMode mode,
            List<ComposeDiagnostic> diagnostics)
        {
            foreach (var entry in map.Entries)
            {
                if (entry.Key.Value.StartsWith("x-", StringComparison.Ordinal))
                    continue;
                var unknown = !known.Contains(entry.Key.Value);
                var unsupported = !unknown && supported is not null && !supported.Contains(entry.Key.Value);
                if ((!unknown || mode != ComposeValidationMode.Loose) && (unknown || unsupported))
                {
                    var severity = mode == ComposeValidationMode.Strict ? ComposeDiagnosticSeverity.Error : ComposeDiagnosticSeverity.Warning;
                    diagnostics.Add(new(unknown ? "CP3023" : "CP3024", unknown ? $"Unknown Compose attribute '{entry.Key.Value}'." : $"Compose attribute '{entry.Key.Value}' is not supported by this target.", severity, entry.Key.Span, $"{path}.{entry.Key.Value}"));
                }
            }
        }

        private static ComposeNode? Node(ComposeMappingNode map, string key)
            => map.Entries.LastOrDefault(entry => entry.Key.Value == key)?.Value;

        private static string? Scalar(ComposeMappingNode map, string key)
            => Node(map, key) is ComposeScalarNode scalar ? scalar.Value : null;

        private static IReadOnlyList<string>? Strings(ComposeNode? node)
                    => node switch
                    {
                        null => null,
                        ComposeScalarNode scalar => [scalar.Value],
                        ComposeSequenceNode sequence
                            => sequence.Items
                                .OfType<ComposeScalarNode>()
                                .Select(item => item.Value)
                                .ToArray(),
                        _ => null,
                    };

        private static bool Boolean(ComposeNode? node)
            => node is ComposeScalarNode { Value: var value }
                && bool.TryParse(value, out var result)
                && result;

        private static bool HasFalse(ComposeMappingNode map, string key)
            => Node(map, key) is ComposeScalarNode { Value: var value }
                && bool.TryParse(value, out var result)
                && !result;

        private static bool IsReferenceName(string name)
            => name.Length > 0
                && !name.Contains('/')
                && !char.IsWhiteSpace(name[0]);

        private static string DefaultName(string filePath)
        {
            var name = Path.GetFileNameWithoutExtension(filePath);
            if (name.Equals("compose", StringComparison.OrdinalIgnoreCase)
                || name.Equals("docker-compose", StringComparison.OrdinalIgnoreCase))
            {
                return "default";
            }

            return ComposeProjectName.Sanitize(name);
        }

        private static ComposeDiagnostic Error(string code, string message, ComposeSourceSpan span, string path)
            => new(code, message, ComposeDiagnosticSeverity.Error, span, path);

        private static IReadOnlyDictionary<string, T> Readonly<T>(Dictionary<string, T> values)
            => new ReadOnlyDictionary<string, T>(values);
    }
}
