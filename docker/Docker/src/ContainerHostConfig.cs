using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies host-specific settings for a container.
    /// </summary>
    public sealed class ContainerHostConfig
    {
        /// <summary>Gets structured mount specifications, corresponding to docker run --mount. Bind sources refer to paths on the daemon host.</summary>
        [JsonPropertyName("Mounts")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerMount>? Mounts
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the daemon removes the container when its process exits, corresponding to docker run --rm.</summary>
        [JsonPropertyName("AutoRemove")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? AutoRemove
        {
            get; init;
        }

        /// <summary>Gets bind and named-volume mounts in Docker bind syntax.</summary>
        [JsonPropertyName("Binds")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? Binds
        {
            get; init;
        }

        /// <summary>Gets published-port bindings keyed by container port and protocol.</summary>
        [JsonPropertyName("PortBindings")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, IReadOnlyList<ContainerPortBinding>>? PortBindings
        {
            get; init;
        }

        /// <summary>
        /// Gets the initial umask for a Unix container.
        /// </summary>
        [JsonPropertyName("Umask")]
        public string? Umask
        {
            get; init;
        }

        /// <summary>Gets whether the container runs privileged.</summary>
        [JsonPropertyName("Privileged")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Privileged
        {
            get; init;
        }

        /// <summary>Gets host DNS servers for the container.</summary>
        [JsonPropertyName("Dns")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? Dns
        {
            get; init;
        }

        /// <summary>Gets the container restart policy.</summary>
        [JsonPropertyName("RestartPolicy")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerRestartPolicy? RestartPolicy
        {
            get; init;
        }

        /// <summary>Gets host devices exposed to the container.</summary>
        [JsonPropertyName("Devices")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerDeviceMapping>? Devices
        {
            get; init;
        }

        /// <summary>Gets extra host entries as <c>hostname:ip</c>.</summary>
        [JsonPropertyName("ExtraHosts")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? ExtraHosts
        {
            get; init;
        }

        /// <summary>Gets linux capabilities to add.</summary>
        [JsonPropertyName("CapAdd")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? CapAdd
        {
            get; init;
        }

        /// <summary>Gets linux capabilities to drop.</summary>
        [JsonPropertyName("CapDrop")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? CapDrop
        {
            get; init;
        }

        /// <summary>Gets a read-only root filesystem.</summary>
        [JsonPropertyName("ReadonlyRootfs")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ReadonlyRootfs
        {
            get; init;
        }

        /// <summary>Gets whether an init process is used.</summary>
        [JsonPropertyName("Init")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Init
        {
            get; init;
        }

        /// <summary>Gets <c>/dev/shm</c> size in bytes.</summary>
        [JsonPropertyName("ShmSize")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? ShmSize
        {
            get; init;
        }

        /// <summary>Gets stop timeout in seconds.</summary>
        [JsonPropertyName("StopTimeout")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? StopTimeout
        {
            get; init;
        }

        /// <summary>Gets tmpfs mounts keyed by container path.</summary>
        [JsonPropertyName("Tmpfs")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? Tmpfs
        {
            get; init;
        }

        /// <summary>Gets container ulimits.</summary>
        [JsonPropertyName("Ulimits")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerUlimit>? Ulimits
        {
            get; init;
        }

        /// <summary>Gets supplementary group IDs or names.</summary>
        [JsonPropertyName("GroupAdd")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? GroupAdd
        {
            get; init;
        }

        /// <summary>Gets kernel parameters for the container.</summary>
        [JsonPropertyName("Sysctls")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? Sysctls
        {
            get; init;
        }

        /// <summary>Gets security options such as seccomp or apparmor.</summary>
        [JsonPropertyName("SecurityOpt")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? SecurityOpt
        {
            get; init;
        }

        /// <summary>Gets extra DNS search domains.</summary>
        [JsonPropertyName("DnsSearch")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? DnsSearch
        {
            get; init;
        }

        /// <summary>Gets the container log driver.</summary>
        [JsonPropertyName("LogConfig")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerLogConfig? LogConfig
        {
            get; init;
        }

        /// <summary>Gets the container network mode.</summary>
        [JsonPropertyName("NetworkMode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? NetworkMode
        {
            get; init;
        }

        /// <summary>Gets the IPC namespace mode.</summary>
        [JsonPropertyName("IpcMode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? IpcMode
        {
            get; init;
        }

        /// <summary>Gets the PID namespace mode.</summary>
        [JsonPropertyName("PidMode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PidMode
        {
            get; init;
        }

        /// <summary>Gets the user namespace mode.</summary>
        [JsonPropertyName("UsernsMode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? UsernsMode
        {
            get; init;
        }

        /// <summary>Gets cPU quota in units of 10^-9 CPUs.</summary>
        [JsonPropertyName("NanoCpus")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? NanoCpus
        {
            get; init;
        }

        /// <summary>Gets the memory limit in bytes.</summary>
        [JsonPropertyName("Memory")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? Memory
        {
            get; init;
        }

        /// <summary>Gets the memory reservation in bytes.</summary>
        [JsonPropertyName("MemoryReservation")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? MemoryReservation
        {
            get; init;
        }

        /// <summary>Gets the PID count limit.</summary>
        [JsonPropertyName("PidsLimit")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? PidsLimit
        {
            get; init;
        }

        /// <summary>Gets the relative CPU weight.</summary>
        [JsonPropertyName("CpuShares")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuShares
        {
            get; init;
        }

        /// <summary>Gets the CFS CPU period in microseconds.</summary>
        [JsonPropertyName("CpuPeriod")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuPeriod
        {
            get; init;
        }

        /// <summary>Gets the CFS CPU quota in microseconds.</summary>
        [JsonPropertyName("CpuQuota")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuQuota
        {
            get; init;
        }

        /// <summary>Gets the CPUs the container may run on.</summary>
        [JsonPropertyName("CpusetCpus")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CpusetCpus
        {
            get; init;
        }

        /// <summary>Gets resolver options passed to the container DNS.</summary>
        [JsonPropertyName("DnsOptions")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? DnsOptions
        {
            get; init;
        }

        /// <summary>Gets the UTS namespace mode.</summary>
        [JsonPropertyName("UTSMode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? UTSMode
        {
            get; init;
        }

        /// <summary>Gets containers whose volumes are reused.</summary>
        [JsonPropertyName("VolumesFrom")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? VolumesFrom
        {
            get; init;
        }

        /// <summary>Gets gPU and other CDI device requests.</summary>
        [JsonPropertyName("DeviceRequests")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerDeviceRequest>? DeviceRequests
        {
            get; init;
        }

        /// <summary>Gets the container isolation technology.</summary>
        [JsonPropertyName("Isolation")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Isolation
        {
            get; init;
        }

        /// <summary>Gets the OCI runtime.</summary>
        [JsonPropertyName("Runtime")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Runtime
        {
            get; init;
        }

        /// <summary>Gets whether the OOM killer is disabled.</summary>
        [JsonPropertyName("OomKillDisable")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? OomKillDisable
        {
            get; init;
        }

        /// <summary>Gets the OOM score adjustment.</summary>
        [JsonPropertyName("OomScoreAdj")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? OomScoreAdj
        {
            get; init;
        }

        /// <summary>
        /// Gets the parent cgroup the container's cgroup is created under.
        /// </summary>
        [JsonPropertyName("CgroupParent")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CgroupParent
        {
            get; init;
        }

        /// <summary>
        /// Gets per driver storage options passed to the storage driver verbatim.
        /// </summary>
        [JsonPropertyName("StorageOpt")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? StorageOpt
        {
            get; init;
        }

        /// <summary>
        /// Gets the cgroup device rules applied to the container, in the Engine's own syntax.
        /// </summary>
        [JsonPropertyName("DeviceCgroupRules")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? DeviceCgroupRules
        {
            get; init;
        }

        /// <summary>
        /// Gets the block IO weight, between 10 and 1000.
        /// </summary>
        [JsonPropertyName("BlkioWeight")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? BlkioWeight
        {
            get; init;
        }

        /// <summary>
        /// Gets the per device block IO weights.
        /// </summary>
        [JsonPropertyName("BlkioWeightDevice")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerWeightDevice>? BlkioWeightDevice
        {
            get; init;
        }

        /// <summary>
        /// Gets the per device block IO read rate limits.
        /// </summary>
        [JsonPropertyName("BlkioDeviceReadBps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceReadBps
        {
            get; init;
        }

        /// <summary>
        /// Gets the per device block IO write rate limits.
        /// </summary>
        [JsonPropertyName("BlkioDeviceWriteBps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceWriteBps
        {
            get; init;
        }

        /// <summary>
        /// Gets the per device block IO read operation limits.
        /// </summary>
        [JsonPropertyName("BlkioDeviceReadIOps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceReadIOps
        {
            get; init;
        }

        /// <summary>
        /// Gets the per device block IO write operation limits.
        /// </summary>
        [JsonPropertyName("BlkioDeviceWriteIOps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceWriteIOps
        {
            get; init;
        }

        /// <summary>
        /// Gets the number of CPUs the container may use.
        /// </summary>
        [JsonPropertyName("CpuCount")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuCount
        {
            get; init;
        }

        /// <summary>
        /// Gets the percentage of the host CPU the container may use.
        /// </summary>
        [JsonPropertyName("CpuPercent")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuPercent
        {
            get; init;
        }

        /// <summary>
        /// Gets the real time scheduler period, in microseconds.
        /// </summary>
        [JsonPropertyName("CpuRtPeriod")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuRtPeriod
        {
            get; init;
        }

        /// <summary>
        /// Gets the real time scheduler runtime, in microseconds.
        /// </summary>
        [JsonPropertyName("CpuRtRuntime")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuRtRuntime
        {
            get; init;
        }

        /// <summary>
        /// Gets how eagerly the kernel swaps this container's anonymous pages, from 0 to 100.
        /// </summary>
        [JsonPropertyName("MemorySwappiness")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? MemorySwappiness
        {
            get; init;
        }

        /// <summary>
        /// Gets the combined memory and swap limit, where -1 means no swap limit at all.
        /// </summary>
        [JsonPropertyName("MemorySwap")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? MemorySwap
        {
            get; init;
        }

        /// <summary>
        /// Gets the Windows credential spec the container's process runs under.
        /// </summary>
        [JsonPropertyName("CredentialSpec")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerCredentialSpec? CredentialSpec
        {
            get; init;
        }
    }

    /// <summary>
    /// A block IO weight for one device.
    /// </summary>
    public sealed class ContainerWeightDevice
    {
        /// <summary>
        /// Gets the device path the weight applies to.
        /// </summary>
        [JsonPropertyName("Path")]
        public string? Path
        {
            get; init;
        }

        /// <summary>
        /// Gets the relative weight, from 10 to 1000.
        /// </summary>
        [JsonPropertyName("Weight")]
        public long? Weight
        {
            get; init;
        }
    }

    /// <summary>
    /// A block IO rate limit for one device.
    /// </summary>
    public sealed class ContainerThrottleDevice
    {
        /// <summary>
        /// Gets the device path the rate applies to.
        /// </summary>
        [JsonPropertyName("Path")]
        public string? Path
        {
            get; init;
        }

        /// <summary>
        /// Gets the rate limit, in bytes per second or operations per second.
        /// </summary>
        [JsonPropertyName("Rate")]
        public long? Rate
        {
            get; init;
        }
    }

    /// <summary>
    /// Where a Windows container's process credentials come from. Exactly one of the three is used.
    /// </summary>
    public sealed class ContainerCredentialSpec
    {
        /// <summary>
        /// Gets the credential spec written inline, as a JSON document.
        /// </summary>
        [JsonPropertyName("Config")]
        public string? Config
        {
            get; init;
        }

        /// <summary>
        /// Gets the path to a credential spec file on the host.
        /// </summary>
        [JsonPropertyName("File")]
        public string? File
        {
            get; init;
        }

        /// <summary>
        /// Gets the registry to fetch the credential spec from.
        /// </summary>
        [JsonPropertyName("Registry")]
        public string? Registry
        {
            get; init;
        }
    }

    /// <summary>Specifies the container log driver.</summary>
    public sealed class ContainerLogConfig
    {
        /// <summary>
        /// Gets the logging driver, such as json-file, journald or none.
        /// </summary>
        [JsonPropertyName("Type")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Type
        {
            get; init;
        }

        /// <summary>
        /// Gets the logging driver options, which are the driver's own key and value pairs.
        /// </summary>
        [JsonPropertyName("Config")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? Config
        {
            get; init;
        }
    }

    /// <summary>Specifies a container resource limit.</summary>
    public sealed class ContainerUlimit
    {
        /// <summary>
        /// Gets the rlimit name, such as nofile or nproc.
        /// </summary>
        [JsonPropertyName("Name")]
        public string? Name
        {
            get; init;
        }

        /// <summary>
        /// Gets the soft limit.
        /// </summary>
        [JsonPropertyName("Soft")]
        public long Soft
        {
            get; init;
        }

        /// <summary>
        /// Gets the hard limit.
        /// </summary>
        [JsonPropertyName("Hard")]
        public long Hard
        {
            get; init;
        }
    }

    /// <summary>Specifies how Docker restarts a container.</summary>
    public sealed class ContainerRestartPolicy
    {
        /// <summary>
        /// Gets the restart policy name, such as always, on-failure or no.
        /// </summary>
        [JsonPropertyName("Name")]
        public string? Name
        {
            get; init;
        }

        /// <summary>
        /// Gets how many times an on-failure policy retries before giving up.
        /// </summary>
        [JsonPropertyName("MaximumRetryCount")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? MaximumRetryCount
        {
            get; init;
        }
    }

    /// <summary>Maps a host device into a container.</summary>
    public sealed class ContainerDeviceMapping
    {
        /// <summary>
        /// Gets the device path on the host.
        /// </summary>
        [JsonPropertyName("PathOnHost")]
        public string? PathOnHost
        {
            get; init;
        }

        /// <summary>
        /// Gets the path the device appears at inside the container.
        /// </summary>
        [JsonPropertyName("PathInContainer")]
        public string? PathInContainer
        {
            get; init;
        }

        /// <summary>
        /// Gets the cgroup permissions the device is granted, such as rwm.
        /// </summary>
        [JsonPropertyName("CgroupPermissions")]
        public string? CgroupPermissions
        {
            get; init;
        }
    }

    /// <summary>Requests GPUs or other CDI devices for a container.</summary>
    public sealed class ContainerDeviceRequest
    {
        /// <summary>
        /// Gets the driver the request is made against, when a specific device driver is wanted.
        /// </summary>
        [JsonPropertyName("Driver")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Driver
        {
            get; init;
        }

        /// <summary>
        /// Gets how many of the requested devices to allocate, or -1 for all of them.
        /// </summary>
        [JsonPropertyName("Count")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Count
        {
            get; init;
        }

        /// <summary>
        /// Gets the device ids to allocate, in the driver's own form.
        /// </summary>
        [JsonPropertyName("DeviceIDs")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? DeviceIds
        {
            get; init;
        }

        /// <summary>
        /// Gets the capability groups the request needs, such as compute or utility.
        /// </summary>
        [JsonPropertyName("Capabilities")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<IReadOnlyList<string>>? Capabilities
        {
            get; init;
        }

        /// <summary>
        /// Gets driver specific options, passed through verbatim.
        /// </summary>
        [JsonPropertyName("Options")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? Options
        {
            get; init;
        }
    }

    /// <summary>Specifies a container health check sent on create.</summary>
    public sealed class ContainerHealthConfig
    {
        /// <summary>
        /// Gets the health check command, as the argument list the Engine runs.
        /// </summary>
        [JsonPropertyName("Test")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? Test
        {
            get; init;
        }

        /// <summary>
        /// Gets how often the health check runs, in nanoseconds.
        /// </summary>
        [JsonPropertyName("Interval")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? Interval
        {
            get; init;
        }

        /// <summary>
        /// Gets how long one health check may run, in nanoseconds.
        /// </summary>
        [JsonPropertyName("Timeout")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? Timeout
        {
            get; init;
        }

        /// <summary>
        /// Gets how long after start the first failure counts, in nanoseconds.
        /// </summary>
        [JsonPropertyName("StartPeriod")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? StartPeriod
        {
            get; init;
        }

        /// <summary>
        /// Gets the interval used during the start period, in nanoseconds.
        /// </summary>
        [JsonPropertyName("StartInterval")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? StartInterval
        {
            get; init;
        }

        /// <summary>
        /// Gets how many consecutive failures make the container unhealthy.
        /// </summary>
        [JsonPropertyName("Retries")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Retries
        {
            get; init;
        }
    }

    /// <summary>Specifies one host binding for an exposed container port.</summary>
    public sealed class ContainerPortBinding
    {
        /// <summary>
        /// Gets the host address the port is published on. Null publishes on every address.
        /// </summary>
        [JsonPropertyName("HostIp")]
        public string? HostIp
        {
            get; init;
        }

        /// <summary>
        /// Gets the host port, or null to let the Engine choose one.
        /// </summary>
        [JsonPropertyName("HostPort")]
        public string? HostPort
        {
            get; init;
        }
    }
}
