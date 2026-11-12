using System.Text.Json.Serialization;

namespace Neotales.Docker
{
    /// <summary>A structured Engine mount, serialized in HostConfig.Mounts rather than the legacy Binds syntax.</summary>
    public sealed class ContainerMount
    {
        /// <summary>Gets the Engine mount type: bind, volume, tmpfs, npipe, cluster, or image.</summary>
        [JsonPropertyName("Type")]
        public string Type { get; init; } = string.Empty;

        /// <summary>Gets the daemon-host bind path, named volume, or image reference. Omit for tmpfs.</summary>
        [JsonPropertyName("Source")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Source
        {
            get; init;
        }

        /// <summary>Gets the mount destination inside the container.</summary>
        [JsonPropertyName("Target")]
        public string Target { get; init; } = string.Empty;

        /// <summary>Gets a value indicating whether the mount is read-only.</summary>
        [JsonPropertyName("ReadOnly")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ReadOnly
        {
            get; init;
        }

        /// <summary>Gets the platform-specific consistency mode, such as consistent, cached, or delegated.</summary>
        [JsonPropertyName("Consistency")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Consistency
        {
            get; init;
        }

        /// <summary>Gets bind-mount behavior.</summary>
        [JsonPropertyName("BindOptions")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerBindOptions? BindOptions
        {
            get; init;
        }

        /// <summary>Gets named-volume behavior.</summary>
        [JsonPropertyName("VolumeOptions")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerVolumeOptions? VolumeOptions
        {
            get; init;
        }

        /// <summary>Gets tmpfs size, permissions, and mount options.</summary>
        [JsonPropertyName("TmpfsOptions")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerTmpfsOptions? TmpfsOptions
        {
            get; init;
        }

        /// <summary>Gets image-mount behavior, when supported by the Engine.</summary>
        [JsonPropertyName("ImageOptions")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerImageMountOptions? ImageOptions
        {
            get; init;
        }
    }

    /// <summary>Options for a structured bind mount.</summary>
    public sealed class ContainerBindOptions
    {
        /// <summary>Gets mount propagation, such as rprivate, rshared, or rslave.</summary>
        [JsonPropertyName("Propagation")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Propagation
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether recursive binding is disabled.</summary>
        [JsonPropertyName("NonRecursive")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? NonRecursive
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether the daemon creates a missing source directory.</summary>
        [JsonPropertyName("CreateMountpoint")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? CreateMountpoint
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether only the top-level bind is made read-only.</summary>
        [JsonPropertyName("ReadOnlyNonRecursive")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ReadOnlyNonRecursive
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether recursive read-only support is required, failing otherwise.</summary>
        [JsonPropertyName("ReadOnlyForceRecursive")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ReadOnlyForceRecursive
        {
            get; init;
        }
    }

    /// <summary>Options for a structured volume mount.</summary>
    public sealed class ContainerVolumeOptions
    {
        /// <summary>Gets a value indicating whether copying existing container data into an empty volume is disabled.</summary>
        [JsonPropertyName("NoCopy")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? NoCopy
        {
            get; init;
        }

        /// <summary>Gets labels for a volume created by this mount.</summary>
        [JsonPropertyName("Labels")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }

        /// <summary>Gets the volume driver and its driver-specific options.</summary>
        [JsonPropertyName("DriverConfig")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ContainerVolumeDriverConfiguration? DriverConfiguration
        {
            get; init;
        }

        /// <summary>Gets an existing relative subdirectory of the volume to mount.</summary>
        [JsonPropertyName("Subpath")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Subpath
        {
            get; init;
        }
    }

    /// <summary>Driver selection for a structured volume mount.</summary>
    public sealed class ContainerVolumeDriverConfiguration
    {
        /// <summary>Gets the volume driver name.</summary>
        [JsonPropertyName("Name")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Name
        {
            get; init;
        }

        /// <summary>Gets options consumed by the selected volume driver.</summary>
        [JsonPropertyName("Options")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, string>? Options
        {
            get; init;
        }
    }

    /// <summary>Options for a structured tmpfs mount.</summary>
    public sealed class ContainerTmpfsOptions
    {
        /// <summary>Gets the tmpfs size limit in bytes.</summary>
        [JsonPropertyName("SizeBytes")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? SizeBytes
        {
            get; init;
        }

        /// <summary>Gets the numeric Unix permission bits, for example 448 for octal 0700.</summary>
        [JsonPropertyName("Mode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public uint? Mode
        {
            get; init;
        }

        /// <summary>Gets mount options as one-element flag arrays or two-element key/value arrays.</summary>
        [JsonPropertyName("Options")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<IReadOnlyList<string>>? Options
        {
            get; init;
        }
    }

    /// <summary>Options for mounting a subdirectory from an image.</summary>
    public sealed class ContainerImageMountOptions
    {
        /// <summary>Gets a relative subdirectory inside the image.</summary>
        [JsonPropertyName("Subpath")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Subpath
        {
            get; init;
        }
    }
}
