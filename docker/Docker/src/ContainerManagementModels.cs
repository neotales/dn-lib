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
        /// <summary>Gets the CPU quota in billionths of a CPU, corresponding to --cpus.</summary>
        [JsonPropertyName("NanoCpus")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? NanoCpus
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

        /// <summary>Gets the CFS CPU quota in microseconds; -1 removes the quota.</summary>
        [JsonPropertyName("CpuQuota")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuQuota
        {
            get; init;
        }

        /// <summary>Gets the real-time CPU period in microseconds, when supported by the host.</summary>
        [JsonPropertyName("CpuRealtimePeriod")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuRealtimePeriod
        {
            get; init;
        }

        /// <summary>Gets the real-time CPU runtime in microseconds, when supported by the host.</summary>
        [JsonPropertyName("CpuRealtimeRuntime")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CpuRealtimeRuntime
        {
            get; init;
        }

        /// <summary>Gets the CPUs the container may use, such as 0-3.</summary>
        [JsonPropertyName("CpusetCpus")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CpusetCpus
        {
            get; init;
        }

        /// <summary>Gets the NUMA memory nodes the container may use.</summary>
        [JsonPropertyName("CpusetMems")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CpusetMems
        {
            get; init;
        }

        /// <summary>Gets the soft memory reservation in bytes.</summary>
        [JsonPropertyName("MemoryReservation")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? MemoryReservation
        {
            get; init;
        }

        /// <summary>Gets the combined memory and swap limit in bytes; -1 means unlimited swap.</summary>
        [JsonPropertyName("MemorySwap")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? MemorySwap
        {
            get; init;
        }

        /// <summary>Gets the process count limit; -1 removes the limit.</summary>
        [JsonPropertyName("PidsLimit")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? PidsLimit
        {
            get; init;
        }

        /// <summary>Gets the restart policy applied to the container.</summary>
        [JsonPropertyName("RestartPolicy")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerRestartPolicy? RestartPolicy
        {
            get; init;
        }

        /// <summary>Gets the relative block IO weight, from 10 to 1000.</summary>
        [JsonPropertyName("BlkioWeight")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? BlkioWeight
        {
            get; init;
        }

        /// <summary>Gets per-device block IO weights. Updates require API 1.55 or newer.</summary>
        [JsonPropertyName("BlkioWeightDevice")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerWeightDevice>? BlkioWeightDevice
        {
            get; init;
        }

        /// <summary>Gets per-device block read limits in bytes per second. Updates require API 1.55 or newer.</summary>
        [JsonPropertyName("BlkioDeviceReadBps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceReadBps
        {
            get; init;
        }

        /// <summary>Gets per-device block write limits in bytes per second. Updates require API 1.55 or newer.</summary>
        [JsonPropertyName("BlkioDeviceWriteBps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceWriteBps
        {
            get; init;
        }

        /// <summary>Gets per-device block read limits in operations per second. Updates require API 1.55 or newer.</summary>
        [JsonPropertyName("BlkioDeviceReadIOps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceReadIOps
        {
            get; init;
        }

        /// <summary>Gets per-device block write limits in operations per second. Updates require API 1.55 or newer.</summary>
        [JsonPropertyName("BlkioDeviceWriteIOps")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ContainerThrottleDevice>? BlkioDeviceWriteIOps
        {
            get; init;
        }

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
