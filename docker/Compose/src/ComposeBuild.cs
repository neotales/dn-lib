namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Everything a `docker compose build` invocation needs, resolved from a service and
    /// independent of any daemon.
    /// </summary>
    /// <param name="Service">
    /// The service the request was built from.
    /// </param>
    /// <param name="ContextPath">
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
    /// <param name="Tag">
    /// The tag the built image is given, or null to tag nothing.
    /// </param>
    public sealed record ComposeBuildRequest(
        string Service,
        string ContextPath,
        string? Dockerfile = null,
        string? Target = null,
        string? Platform = null,
        bool? Pull = null,
        IReadOnlyDictionary<string, string>? Arguments = null,
        IReadOnlyDictionary<string, string>? Labels = null,
        IReadOnlyList<string>? CacheFrom = null,
        string? Tag = null)
    {
        /// <summary>Gets the advanced BuildKit build settings retained from the service.</summary>
        public ComposeBuildSettings? BuildKitSettings
        {
            get; init;
        }

        /// <summary>Gets secret definitions keyed by Dockerfile secret ID. Values are read only when building.</summary>
        public IReadOnlyDictionary<string, ComposeResource> BuildSecrets { get; init; } = new Dictionary<string, ComposeResource>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Caller-owned limits on what a Compose build may read and whether it may reach the network.
    /// </summary>
    public sealed record ComposeBuildPolicy
    {

        /// <summary>
        /// Gets the directories build contexts and file-backed build secrets may be read from. Empty denies every file input.
        /// </summary>
        public IReadOnlyList<string> ApprovedRoots { get; init; } = [];

        /// <summary>
        /// Gets a value indicating whether the base image may be pulled when it is not present locally.
        /// </summary>
        public bool AllowPull { get; init; } = true;
    }

    /// <summary>
    /// One update from a running Compose build.
    /// </summary>
    /// <param name="Service">
    /// The service whose image is being built.
    /// </param>
    /// <param name="Response">
    /// The Engine's response, whose stream carries the solve output.
    /// </param>
    public sealed record ComposeBuildProgress(string Service, ImageBuildResponse Response)
    {
        /// <summary>Gets the stable correlation identifier for this build operation.</summary>
        public string OperationId { get; init; } = string.Empty;

        /// <summary>
        /// Gets the platforms this build covers, as OCI platform strings. More
        /// than one means the build produced an index rather than one image.
        /// </summary>
        public IReadOnlyList<string> Platforms { get; init; } = [];

        /// <summary>
        /// Maps a build frame to a progress update the caller can render.
        /// </summary>
        /// <returns>
        /// The requested value.
        /// </returns>
        public DockerProgressUpdate ToProgressUpdate()
            => DockerProgressUpdate.FromBuild(this.OperationId, this.Service, this.Response)
                with
            {
                Scope = this.Service,
            };
    }

    /// <summary>
    /// Turns a build request into a tar archive the Engine accepts, after checking the context
    /// stays inside an approved root.
    /// </summary>
    public static class ComposeBuildContext
    {

        /// <summary>
        /// Packs the build context into the tar stream the Engine's build endpoint accepts.
        /// </summary>
        /// <param name="request">
        /// The request the operation acts on.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static MemoryStream CreateArchive(
            ComposeBuildRequest request,
            ComposeBuildPolicy policy)
        {
            string root = ValidateContext(request, policy);
            return BuildContextArchive.CreateArchive(root, ExplicitIncludes(request));
        }

        /// <summary>
        /// Packs the build context to a file, so a large context is never held in memory.
        /// </summary>
        /// <param name="request">
        /// The request the operation acts on.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static async Task<string> CreateArchiveFileAsync(
            ComposeBuildRequest request,
            ComposeBuildPolicy policy,
            CancellationToken cancellationToken)
        {
            string root = ValidateContext(request, policy);
            return await BuildContextArchive.CreateArchiveFileAsync(
                root,
                ExplicitIncludes(request),
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Returns the absolute context path once it is inside an approved root, or throws naming the
        /// root it left.
        /// </summary>
        /// <param name="request">
        /// The request the operation acts on.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static string ValidateContext(
            ComposeBuildRequest request,
            ComposeBuildPolicy policy)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(policy);
            if (request.Pull == true && !policy.AllowPull)
                throw new DockerConfigurationException("Build image pulls are not permitted by policy.");
            var root = Path.GetFullPath(request.ContextPath);
            if (!Directory.Exists(root))
                throw new DockerConfigurationException("Build context is not an approved directory.");
            if (new DirectoryInfo(root).LinkTarget is not null)
                throw new DockerConfigurationException("Build context symlinks are not supported.");
            var allowed = policy.ApprovedRoots.Select(Path.GetFullPath).Any(path => root.StartsWith(path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || root == path);
            if (!allowed)
                throw new DockerConfigurationException("Build context is not permitted by policy.");
            return root;
        }

        private static IReadOnlyCollection<string>? ExplicitIncludes(
            ComposeBuildRequest request)
        {
            return request.Dockerfile is null ? null : [request.Dockerfile];
        }
    }

    /// <summary>
    /// Runs a Compose build through the Engine, so a `build` block becomes an image without
    /// shelling out to a CLI.
    /// </summary>
    public sealed class DockerComposeBuilder
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeBuilder"/> class.
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public DockerComposeBuilder(DockerClient client)
        {
            this.client = client;
        }

        /// <summary>
        /// Builds a build request from a service's `build` block, so a caller can inspect or reuse it
        /// before anything is sent.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeBuildRequest CreateRequest(ComposeProject project, string service)
        {
            var definition = project.Services[service].Build ?? throw new DockerConfigurationException($"Service '{service}' has no build definition.");
            return new(service, definition.Context, definition.Dockerfile, definition.Target, definition.Platform, definition.Pull, definition.Arguments, definition.Labels, definition.CacheFrom, project.Services[service].Image)
            {
                BuildKitSettings = definition,
                BuildSecrets = definition.Secrets.ToDictionary(
                    reference => reference.Target,
                    reference => project.Secrets.TryGetValue(reference.Source, out var secret)
                        ? secret
                        : throw new DockerConfigurationException("A build secret definition was not found."),
                    StringComparer.Ordinal),
            };
        }

        /// <summary>
        /// Builds the image for a service and reports each solve step as it happens.
        /// </summary>
        /// <param name="request">
        /// The request the operation acts on.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeBuildProgress> BuildAsync(
            ComposeBuildRequest request,
            ComposeBuildPolicy policy,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var operationId = Guid.NewGuid().ToString("N");
            if (request.BuildKitSettings is { } settings
                && (settings.Secrets.Count > 0 || settings.Ssh.Count > 0 || settings.CacheTo.Count > 0
                    || settings.AdditionalContexts.Count > 0 || settings.Provenance is not null || settings.Sbom is not null))
                throw new DockerConfigurationException("Advanced build settings require DockerComposeBuildKitBuilder, not POST /build.");
            string archivePath = await ComposeBuildContext
                .CreateArchiveFileAsync(request, policy, cancellationToken)
                .ConfigureAwait(false);
            try
            {
                await using FileStream context = new(
                    archivePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 64 * 1024,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                var parameters = new ImageBuildParameters { Dockerfile = request.Dockerfile, Target = request.Target, Platform = request.Platform, Pull = request.Pull, BuildArguments = request.Arguments, Labels = request.Labels, CacheFrom = request.CacheFrom, Tag = request.Tag };
                await foreach (var response in this.client.Images.BuildImageAsync(context, parameters, cancellationToken).ConfigureAwait(false))
                {
                    yield return new(request.Service, Redact(response, request.Arguments))
                    {
                        OperationId = operationId,
                    };
                }
            }
            finally
            {
                BuildContextArchive.DeleteArchive(archivePath);
            }
        }

        /// <summary>
        /// Returns the request with build arguments replaced, so a request can be logged without the
        /// values in it.
        /// </summary>
        /// <param name="response">
        /// The Engine's response.
        /// </param>
        /// <param name="arguments">
        /// The build arguments. They reach the build and are never written into an image layer.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static ImageBuildResponse Redact(ImageBuildResponse response, IReadOnlyDictionary<string, string>? arguments)
        {
            var values = arguments?.Values.Where(value => value.Length > 0).Distinct(StringComparer.Ordinal).ToArray() ?? [];
            string? RedactText(string? text) => text is null ? null : values.Aggregate(text, (current, value) => current.Replace(value, "<redacted>", StringComparison.Ordinal));
            return new ImageBuildResponse { Stream = RedactText(response.Stream), Status = RedactText(response.Status), Error = RedactText(response.Error) };
        }
    }
}
