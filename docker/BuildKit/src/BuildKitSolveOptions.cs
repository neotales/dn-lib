namespace Neotales.Docker.BuildKit
{

    /// <summary>A secret made available to a BuildKit session.</summary>
    public sealed class BuildKitSecret
    {
        private readonly byte[] value;

        /// <summary>Initializes a new instance of the <see cref="BuildKitSecret"/> class. Initializes a secret from a caller-owned value.</summary>
        /// <param name="id">The Dockerfile secret ID.</param>
        /// <param name="value">The secret bytes.</param>
        public BuildKitSecret(string id, ReadOnlySpan<byte> value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            if (value.Length > 500 * 1024)
                throw new BuildKitConfigurationException("A BuildKit secret cannot exceed 500 KiB.");

            this.Id = id;
            this.value = value.ToArray();
        }

        /// <summary>Gets the Dockerfile secret ID.</summary>
        public string Id
        {
            get;
        }

        /// <summary>Gets a read-only view of the secret value.</summary>
        public ReadOnlyMemory<byte> Value
            => this.value;

        /// <summary>Returns only the non-sensitive secret ID.</summary>
        /// <returns>The BuildKit package, version and revision, as the daemon reported
        ///     them.</returns>
        public override string ToString()
            => this.Id;
    }

    /// <summary>
    /// An SSH mount for a BuildKit session, relayed from an ssh agent socket the
    /// host already runs, which is what the upstream provider does.
    /// </summary>
    /// <remarks>
    /// A mount that named a private key file and served it from an in-process agent
    /// was in this package before the move and is not in it now: the key reader it
    /// needs is internal to <c>Neotales.Ssh</c> and has no public surface. The gap
    /// is recorded as item 1 of <c>.agents/findings-docker-rest.md</c> and carries a
    /// <c>Not supported</c> row in the compatibility table. A caller whose agent
    /// cannot hold the key forwards the key with <c>SSH_AUTH_SOCK</c> and an agent
    /// that has it, which is the arrangement the upstream provider expects anyway.
    /// </remarks>
    public sealed class BuildKitSshMount
    {
        private readonly string[] paths;

        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitSshMount"/> class. Creates a mount that
        /// relays an SSH agent socket into the build, so the build can use a key the agent already
        /// holds.
        /// </summary>
        /// <param name="id">
        /// The identifier the engine or the caller assigned.
        /// </param>
        /// <param name="paths">
        /// The host paths the mount exposes to the build.
        /// </param>
        public BuildKitSshMount(string id, IReadOnlyList<string> paths)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            this.Id = id;
            this.paths = CopyPaths(id, paths);
        }

        /// <summary>Gets the Dockerfile SSH mount ID.</summary>
        public string Id
        {
            get;
        }

        /// <summary>Gets the agent socket or pipe paths.</summary>
        public IReadOnlyList<string> Paths => this.paths;

        /// <summary>
        /// Gets the single agent path, falling back to <c>SSH_AUTH_SOCK</c> the
        /// way the upstream provider does.
        /// </summary>
        /// <exception cref="BuildKitConfigurationException">
        /// No path was supplied and <c>SSH_AUTH_SOCK</c> is empty.
        /// </exception>
        internal string AgentPath
        {
            get
            {
                if (this.paths.Length == 1)
                    return this.paths[0];

                var fromEnvironment = Environment.GetEnvironmentVariable("SSH_AUTH_SOCK");
                if (!string.IsNullOrEmpty(fromEnvironment))
                    return fromEnvironment;

                // Upstream falls back to the OpenSSH default pipe on Windows.
                if (OperatingSystem.IsWindows())
                    return @"\\.\pipe\openssh-ssh-agent";

                throw new BuildKitConfigurationException(
                    $"BuildKit SSH mount '{this.Id}' has no agent path and SSH_AUTH_SOCK is empty.");
            }
        }

        private static string[] CopyPaths(string id, IReadOnlyList<string> paths)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(paths);
            var copy = paths.ToArray();
            if (copy.Any(string.IsNullOrWhiteSpace))
            {
                throw new BuildKitConfigurationException(
                    "A BuildKit SSH mount cannot have an empty agent path.");
            }

            if (copy.Length > 1)
            {
                throw new BuildKitConfigurationException(
                    "A BuildKit SSH mount accepts exactly one agent socket or pipe.");
            }

            return copy;
        }
    }

    /// <summary>A BuildKit cache exporter configuration.</summary>
    public sealed class BuildKitCacheExport
    {
        /// <summary>Initializes a new instance of the <see cref="BuildKitCacheExport"/> class. Initializes a cache exporter.</summary>
        /// <param name="type">The BuildKit exporter type, such as local or registry.</param>
        /// <param name="attributes">Exporter-specific attributes.</param>
        public BuildKitCacheExport(string type, IReadOnlyDictionary<string, string> attributes)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(type);
            ArgumentNullException.ThrowIfNull(attributes);
            var copy = attributes.ToDictionary(
                pair => pair.Key,
                pair => pair.Value,
                StringComparer.Ordinal);
            if (copy.Keys.Any(string.IsNullOrWhiteSpace))
            {
                throw new BuildKitConfigurationException(
                    "BuildKit cache exporter attributes cannot have empty names.");
            }

            this.Type = type;
            this.Attributes = copy;
        }

        /// <summary>Gets the BuildKit exporter type.</summary>
        public string Type
        {
            get;
        }

        /// <summary>Gets exporter-specific attributes.</summary>
        public IReadOnlyDictionary<string, string> Attributes
        {
            get;
        }
    }

    /// <summary>An image or archive exporter requested on a BuildKit solve.</summary>
    public sealed class BuildKitImageExport
    {
        /// <summary>Initializes a new instance of the <see cref="BuildKitImageExport"/> class. Initializes an image exporter.</summary>
        /// <param name="type">The BuildKit exporter type, such as docker, oci, tar, or image.</param>
        /// <param name="attributes">Exporter attributes such as name.</param>
        public BuildKitImageExport(string type, IReadOnlyDictionary<string, string> attributes)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(type);
            ArgumentNullException.ThrowIfNull(attributes);
            var copy = attributes.ToDictionary(
                pair => pair.Key,
                pair => pair.Value,
                StringComparer.Ordinal);
            if (copy.Keys.Any(string.IsNullOrWhiteSpace))
            {
                throw new BuildKitConfigurationException(
                    "BuildKit image exporter attributes cannot have empty names.");
            }

            this.Type = type;
            this.Attributes = copy;
        }

        /// <summary>
        /// Creates a docker exporter that writes a loadable image tar to the session.
        /// </summary>
        /// <param name="name">The image name stored in the tar, when one is required.</param>
        /// <returns>The exporter.</returns>
        public static BuildKitImageExport Docker(string? name = null)
        {
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(name))
                attributes["name"] = name;

            return new BuildKitImageExport("docker", attributes);
        }

        /// <summary>
        /// Creates an OCI archive exporter, which is the exporter that can write a
        /// multi-platform index. The docker exporter refuses a manifest list.
        /// </summary>
        /// <param name="name">The image name stored in the index, when one is required.</param>
        /// <returns>The exporter.</returns>
        public static BuildKitImageExport Oci(string? name = null)
        {
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(name))
                attributes["name"] = name;

            return new BuildKitImageExport("oci", attributes);
        }

        /// <summary>
        /// Creates the image exporter Buildx uses to push a multi-platform index.
        /// The result is a manifest list, not one image.
        /// </summary>
        /// <param name="name">The image reference the index is pushed under.</param>
        /// <returns>The exporter.</returns>
        public static BuildKitImageExport Index(string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return new BuildKitImageExport(
                "image",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["name"] = name,
                });
        }

        /// <summary>Gets the BuildKit exporter type.</summary>
        public string Type
        {
            get;
        }

        /// <summary>Gets exporter attributes.</summary>
        public IReadOnlyDictionary<string, string> Attributes
        {
            get;
        }

        /// <summary>
        /// Whether an exporter type writes its bytes over the session rather than in the solve
        /// response.
        /// </summary>
        /// <param name="type">The exporter, driver or log type name, in the Engine's own
        ///     spelling.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static bool RequiresSessionCapture(string type)
            => type is "docker" or "oci" or "tar";

        /// <summary>
        /// Whether an exporter can carry a manifest list. The image exporter writes
        /// an index to a registry and the oci exporter writes an index archive the
        /// session can hand over. The docker exporter refuses a manifest list, and a
        /// tar exporter is one root filesystem.
        /// </summary>
        /// <param name="type">The exporter type.</param>
        /// <returns>Whether the exporter result can hold more than one platform.</returns>
        internal static bool CarriesIndex(string type)
            => type is "image" or "oci" or "moby";
    }

    /// <summary>Options for a BuildKit Dockerfile solve.</summary>
    public sealed record BuildKitSolveOptions
    {
        /// <summary>Gets cache sources passed to both the solver and Dockerfile frontend.</summary>
        public IReadOnlyList<BuildKitCacheImport> CacheImports { get; init; } = [];

        /// <summary>Gets a value indicating whether an empty exporter list loads into the Engine on the docker driver. Set false for a cache-only solve.</summary>
        public bool UseDefaultExporter { get; init; } = true;

        /// <summary>Gets attestation types mapped to frontend options, such as provenance to mode=max and sbom to an empty string for defaults.</summary>
        /// <remarks>Encoded as attest:provenance and attest:sbom frontend attributes on both the default Engine driver and standalone BuildKit. Retaining attestations in the Engine requires the containerd image store; exporter/daemon errors are not converted to success.</remarks>
        public IReadOnlyDictionary<string, string> Attestations { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Gets named contexts mapped to frontend sources, such as local:assets or docker-image:alpine.</summary>
        public IReadOnlyDictionary<string, string> AdditionalContexts { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Gets the optional solve reference used to correlate status.</summary>
        public string? Reference
        {
            get; init;
        }

        /// <summary>Gets frontend attributes for the Dockerfile frontend.</summary>
        /// <remarks>
        /// Attributes are encoded in the SolveRequest <c>frontendAttrs</c> map.
        /// The Compose BuildKit builder uses <c>filename</c>, <c>target</c>,
        /// <c>platform</c>, <c>build-arg:*</c>, and <c>label:*</c> entries.
        /// </remarks>
        public IReadOnlyDictionary<string, string> FrontendAttributes
        {
            get; init;
        }

        =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Gets cache exporters to request in the BuildKit solve.</summary>
        public IReadOnlyList<BuildKitCacheExport> CacheExports { get; init; } = [];

        /// <summary>Gets image or archive exporters to request in the BuildKit solve.</summary>
        public IReadOnlyList<BuildKitImageExport> ImageExports { get; init; } = [];

        /// <summary>
        /// Gets the platforms to solve for. More than one platform produces an
        /// index, which needs an exporter that can carry one.
        /// </summary>
        /// <remarks>
        /// The list is encoded in the <c>platform</c> frontend attribute the way
        /// Buildx encodes <c>--platform</c>, and it overrides any <c>platform</c>
        /// entry in <see cref="FrontendAttributes"/>.
        /// </remarks>
        public IReadOnlyList<BuildKitPlatform> Platforms { get; init; } = [];
    }
}
