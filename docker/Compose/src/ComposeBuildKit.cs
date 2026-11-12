using System.Threading.Channels;

using Neotales.Docker.BuildKit;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Loads a filtered Compose build context into BuildKit local files.
    /// <see cref="DockerComposeBuilder.BuildAsync"/> still uses Engine
    /// <c>POST /build</c>. This type does not select a Buildx builder.
    /// </summary>
    public static class ComposeBuildKitContext
    {
        /// <summary>
        /// Copies a context directory into <c>context</c> and the Dockerfile into
        /// <c>dockerfile/Dockerfile</c>. <c>.dockerignore</c> rules apply.
        /// </summary>
        /// <param name="root">The build context directory.</param>
        /// <param name="dockerfile">The Dockerfile path relative to <paramref name="root"/>.</param>
        /// <returns>Local files a BuildKit session can serve over DiffCopy.</returns>
        public static BuildKitLocalFiles Capture(string root, string? dockerfile = null)
        {
            var selected = NormalizeRelative(dockerfile ?? "Dockerfile");
            var files = new BuildKitLocalFiles();
            byte[]? dockerfileBytes = null;
            foreach (var full in BuildContextArchive.EnumerateContextFiles(root, [selected]))
            {
                var relative = Path.GetRelativePath(root, full)
                    .Replace(Path.DirectorySeparatorChar, '/');
                var bytes = File.ReadAllBytes(full);
                files.Add("context", relative, bytes);
                if (string.Equals(relative, selected, StringComparison.Ordinal))
                    dockerfileBytes = bytes;
            }

            if (dockerfileBytes is null)
            {
                throw new DockerConfigurationException(
                    $"Dockerfile '{selected}' is not inside the build context.");
            }

            files.Add("dockerfile", "Dockerfile", dockerfileBytes);
            return files;
        }

        private static string NormalizeRelative(string path)
        {
            if (path.Contains('\\', StringComparison.Ordinal))
            {
                throw new DockerConfigurationException(
                    $"Dockerfile '{path}' is not a context-relative path.");
            }

            var normalized = path.Replace(Path.DirectorySeparatorChar, '/');
            while (normalized.StartsWith("./", StringComparison.Ordinal))
                normalized = normalized[2..];

            var parts = normalized.Split('/');
            foreach (var part in parts)
            {
                if (part.Length == 0 || part == ".")
                    continue;

                if (part == "..")
                {
                    throw new DockerConfigurationException(
                        $"Dockerfile '{path}' escapes the build context.");
                }
            }

            if (normalized.Length == 0 || normalized.StartsWith('/'))
            {
                throw new DockerConfigurationException(
                    $"Dockerfile '{path}' is not a context-relative path.");
            }

            return normalized;
        }
    }

    /// <summary>
    /// Loads a BuildKit docker exporter archive into the Engine image store.
    /// </summary>
    public static class ComposeBuildKitHandoff
    {
        /// <summary>
        /// Passes a docker exporter tar to <see cref="IImageOperations.LoadImageAsync"/>.
        /// The caller keeps ownership of <paramref name="dockerTar"/>.
        /// </summary>
        /// <param name="images">The Engine image API.</param>
        /// <param name="dockerTar">The archive captured from a docker exporter.</param>
        /// <param name="cancellationToken">Cancels the load.</param>
        /// <returns>Engine load progress.</returns>
        public static IAsyncEnumerable<ImageLoadResponse> LoadDockerExportAsync(
            IImageOperations images,
            Stream dockerTar,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(images);
            ArgumentNullException.ThrowIfNull(dockerTar);
            return images.LoadImageAsync(
                dockerTar,
                new ImageLoadParameters(),
                cancellationToken);
        }
    }

    /// <summary>BuildKit providers and status settings for a Compose BuildKit build.</summary>
    public sealed record ComposeBuildKitOptions
    {
        /// <summary>Gets secrets made available to Dockerfile secret mounts.</summary>
        public IReadOnlyList<BuildKitSecret> Secrets { get; init; } = [];

        /// <summary>Gets SSH agents made available to Dockerfile SSH mounts.</summary>
        public IReadOnlyList<BuildKitSshMount> SshMounts { get; init; } = [];

        /// <summary>Gets cache exporters requested from BuildKit.</summary>
        public IReadOnlyList<BuildKitCacheExport> CacheExports { get; init; } = [];

        /// <summary>Gets the maximum time to drain the live BuildKit status stream.</summary>
        public TimeSpan StatusDrainTimeout { get; init; } = TimeSpan.FromSeconds(5);
    }

    /// <summary>Builds Compose services through the default docker driver or an explicit BuildKit endpoint.</summary>
    public sealed class DockerComposeBuildKitBuilder
    {
        private readonly DockerClient client;

        private readonly BuildKitEndpoint? endpoint;

        /// <summary>Initializes a new instance of the <see cref="DockerComposeBuildKitBuilder"/> class. Initializes a BuildKit Compose builder.</summary>
        /// <param name="client">The Docker Engine client used to load the export.</param>
        /// <param name="endpoint">The explicit buildkitd endpoint; no builder name is resolved.</param>
        public DockerComposeBuildKitBuilder(DockerClient client, BuildKitEndpoint endpoint)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(endpoint);
            this.client = client;
            this.endpoint = endpoint;
        }

        /// <summary>Initializes a new instance of the <see cref="DockerComposeBuildKitBuilder"/> class using the Engine's default docker driver.</summary>
        /// <param name="client">The caller-owned Engine client.</param>
        public DockerComposeBuildKitBuilder(DockerClient client)
        {
            ArgumentNullException.ThrowIfNull(client);
            this.client = client;
        }

        /// <summary>Gets the explicit BuildKit endpoint, or null for the default docker driver.</summary>
        public BuildKitEndpoint? Endpoint
            => this.endpoint;

        /// <summary>Builds services then applies the local Compose plan, like up --build. Built images remain if apply fails.</summary>
        /// <param name="project">The resolved, filtered project. It is not mutated.</param>
        /// <param name="policy">Approved build context roots.</param>
        /// <param name="cancellationToken">Cancels builds and apply; cancellation does not remove built images.</param>
        /// <returns>A task completing after local apply finishes.</returns>
        public async Task ApplyWithBuildAsync(ComposeProject project, ComposeBuildPolicy policy, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(policy);
            var services = project.Services.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            foreach (var name in project.DependencyOrder)
            {
                var service = services[name];
                if (service.Build is null)
                    continue;
                var tag = service.Image ?? $"{project.Name}-{name}";
                var request = DockerComposeBuilder.CreateRequest(project, name) with
                {
                    Tag = tag,
                };
                await foreach (var unused in this.BuildAsync(request, policy, cancellationToken: cancellationToken).ConfigureAwait(false))
                {
                    if (!string.IsNullOrEmpty(unused.Response.Error))
                        throw new BuildKitException("A Compose build failed before apply.");
                }

                services[name] = service with
                {
                    Image = tag,
                    PullPolicy = "never",
                };
            }

            await new DockerComposeExecutor(this.client).ApplyAsync(
                project with
                {
                    Services = services,
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Builds a Compose service with the Dockerfile frontend and loads the resulting docker
        /// exporter archive into the Engine image store.
        /// </summary>
        /// <param name="request">
        /// The request the operation acts on.
        /// </param>
        /// <param name="policy">
        /// The policy the request is checked against before anything is sent.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public IAsyncEnumerable<ComposeBuildProgress> BuildAsync(
            ComposeBuildRequest request,
            ComposeBuildPolicy policy,
            ComposeBuildKitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(policy);
            options ??= new ComposeBuildKitOptions();
            if (options.StatusDrainTimeout <= TimeSpan.Zero)
            {
                throw new DockerConfigurationException(
                    "The BuildKit status drain timeout must be positive.");
            }

            return new ComposeBuildKitEnumerable(
                this,
                request,
                policy,
                options,
                cancellationToken);
        }

        private async Task ExecuteAsync(
            ComposeBuildRequest request,
            ComposeBuildPolicy policy,
            ComposeBuildKitOptions options,
            ChannelWriter<ComposeBuildProgress> updates,
            CancellationToken cancellationToken)
        {
            var operationId = Guid.NewGuid().ToString("N");
            if (request.BuildKitSettings?.SourceDirectory is { } directory)
            {
                request = request with
                {
                    ContextPath = Path.GetFullPath(request.ContextPath, directory),
                };
            }

            string root = ComposeBuildContext.ValidateContext(request, policy);
            var files = ComposeBuildKitContext.Capture(root, request.Dockerfile);
            var contexts = Providers.CaptureAdditionalContexts(request, policy, files);
            var capture = new BuildKitExportCapture();
            var sessionOptions = new BuildKitSessionOptions
            {
                Files = files,
                Secrets = await Providers.ResolveSecretsAsync(request, policy, options.Secrets, cancellationToken).ConfigureAwait(false),
                SshMounts = options.SshMounts.Count > 0 ? options.SshMounts : (request.BuildKitSettings?.Ssh ?? new Dictionary<string, string>())
                    .Select(pair => new BuildKitSshMount(pair.Key, pair.Value.Length == 0 ? [] : [Path.GetFullPath(pair.Value, request.BuildKitSettings?.SourceDirectory ?? root)])).ToArray(),
                ExportCapture = capture,
            };
            var platforms = ParsePlatforms(request.Platform);
            var names = platforms.Select(platform => platform.ToString()).ToArray();
            var index = platforms.Count > 1;
            var solveOptions = new BuildKitSolveOptions
            {
                Reference = operationId,
                FrontendAttributes = FrontendAttributes(request),
                CacheExports = options.CacheExports.Count > 0 ? options.CacheExports : (request.BuildKitSettings?.CacheTo ?? []).Select(Providers.ParseCacheExport).ToArray(),
                Attestations = Providers.Attestations(request.BuildKitSettings),
                AdditionalContexts = contexts,

                // The docker exporter refuses a manifest list, so a multi-platform
                // build asks the oci exporter for an index the Engine can load.
                ImageExports = this.endpoint is null
                    ? [new BuildKitImageExport("moby", new Dictionary<string, string>(StringComparer.Ordinal) { ["name"] = request.Tag ?? string.Empty })]
                    : index
                    ? [BuildKitImageExport.Oci(request.Tag)]
                    : [BuildKitImageExport.Docker(request.Tag)],
                Platforms = platforms,
            };

            IReadOnlyList<ComposeBuildProgress> status;
            byte[] archive;
            await using (var buildKit = this.endpoint is null ? BuildKitClient.ConnectDocker(this.client) : BuildKitClient.Connect(this.endpoint))
            await using (var session = await buildKit
                .OpenSessionAsync(sessionOptions, cancellationToken)
                .ConfigureAwait(false))
            {
                using var statusCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken);
                var statusTask = CollectStatusAsync(
                    buildKit,
                    operationId,
                    request,
                    statusCancellation.Token);
                try
                {
                    var result = await buildKit
                        .SolveDockerfileAsync(session, solveOptions, cancellationToken)
                        .ConfigureAwait(false);
                    if (result.ExporterResponse.Count == 0)
                    {
                        throw new BuildKitException(
                            "BuildKit returned no docker exporter response.");
                    }

                    // The solve response can land before the last bytes of the
                    // archive reach the session, and the session owns the stream
                    // that carries them. Read it before the session closes.
                    archive = this.endpoint is null ? [] : await capture.WaitForArchiveAsync(cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    statusCancellation.Cancel();
                    status = (await DrainStatusAsync(
                        statusTask,
                        options.StatusDrainTimeout).ConfigureAwait(false))
                        .Select(update => update with { Platforms = names })
                        .ToArray();
                }
                catch
                {
                    statusCancellation.Cancel();
                    try
                    {
                        await DrainStatusAsync(
                            statusTask,
                            options.StatusDrainTimeout).ConfigureAwait(false);
                    }
                    catch (BuildKitException)
                    {
                    }

                    throw;
                }
            }

            foreach (var update in status)
                await updates.WriteAsync(update, cancellationToken).ConfigureAwait(false);

            if (this.endpoint is null)
                return;

            if (archive.Length == 0)
            {
                throw new BuildKitException(
                    index
                        ? "BuildKit returned an empty index archive."
                        : "BuildKit returned an empty docker exporter archive.");
            }

            var loadSeen = false;
            await using var tar = new MemoryStream(archive, writable: false);
            await foreach (var response in ComposeBuildKitHandoff
                .LoadDockerExportAsync(this.client.Images, tar, cancellationToken)
                .ConfigureAwait(false))
            {
                loadSeen = true;
                await updates.WriteAsync(
                    new ComposeBuildProgress(
                        request.Service,
                        DockerComposeBuilder.Redact(
                            new ImageBuildResponse
                            {
                                Stream = response.Stream,
                                Error = response.Error,
                            },
                            request.Arguments))
                    {
                        OperationId = operationId,
                        Platforms = names,
                    },
                    cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(response.Error))
                {
                    // A single-platform build loads one image. A multi-platform one
                    // hands the Engine an index, which it only accepts with the
                    // containerd image store, so the message says which it was.
                    throw new BuildKitException(
                        index
                            ? $"The Engine failed to load the BuildKit index for "
                                + $"'{string.Join(',', names)}'. Loading a manifest list " +
                                "needs the containerd image store."
                            : "The Engine failed to load the BuildKit docker export.");
                }
            }

            if (!loadSeen)
            {
                throw new BuildKitException(
                    index
                        ? "The Engine returned no image load response for the index."
                        : "The Engine returned no image load response.");
            }
        }

        private static class Providers
        {
            internal static async Task<IReadOnlyList<BuildKitSecret>> ResolveSecretsAsync(ComposeBuildRequest request, ComposeBuildPolicy policy, IReadOnlyList<BuildKitSecret> supplied, CancellationToken cancellationToken)
            {
                var secrets = supplied.ToDictionary(secret => secret.Id, StringComparer.Ordinal);
                foreach (var pair in request.BuildSecrets)
                {
                    if (secrets.ContainsKey(pair.Key))
                        continue;
                    var resource = pair.Value;
                    if (resource.External)
                        throw new DockerConfigurationException("External build secrets require a caller-supplied provider.");
                    byte[] bytes;
                    if (resource.File is { } file)
                    {
                        var root = Path.GetDirectoryName(resource.Span.FilePath) is { Length: > 0 } directory ? directory : Directory.GetCurrentDirectory();
                        var path = Path.GetFullPath(file, Path.GetFullPath(root));
                        var allowed = policy.ApprovedRoots.Select(Path.GetFullPath).Any(approved => path.StartsWith(approved.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal));
                        var info = new FileInfo(path);
                        if (!allowed || info.LinkTarget is not null)
                            throw new DockerConfigurationException("Build secret file is not permitted by policy.");
                        if (info.Length > 500 * 1024)
                            throw new DockerConfigurationException("A BuildKit secret cannot exceed 500 KiB.");
                        bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
                    }
                    else if (resource.Environment is { } variable)
                    {
                        var value = Environment.GetEnvironmentVariable(variable)
                            ?? throw new DockerConfigurationException("A required build secret environment variable is missing.");
                        bytes = System.Text.Encoding.UTF8.GetBytes(value);
                    }
                    else
                    {
                        throw new DockerConfigurationException("A build secret needs a file, environment variable, or caller-supplied provider.");
                    }

                    try
                    {
                        secrets.Add(pair.Key, new BuildKitSecret(pair.Key, bytes));
                    }
                    finally
                    {
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                    }
                }

                return secrets.Values.ToArray();
            }

            internal static BuildKitCacheExport ParseCacheExport(string specification)
            {
                var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var item in specification.Split(','))
                {
                    var split = item.IndexOf('=');
                    if (split < 1)
                        throw new DockerConfigurationException("Cache exporters must use type=TYPE,key=value syntax.");
                    attributes.Add(item[..split], item[(split + 1)..]);
                }

                if (!attributes.Remove("type", out var type))
                    throw new DockerConfigurationException("Cache exporters require a type.");
                return new BuildKitCacheExport(type, attributes);
            }

            internal static IReadOnlyDictionary<string, string> Attestations(ComposeBuildSettings? settings)
            {
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                Add("provenance", settings?.Provenance);
                Add("sbom", settings?.Sbom);
                return values;

                void Add(string type, string? value)
                {
                    if (value is null or "false")
                        return;
                    values[type] = value switch
                    {
                        "true" => string.Empty,
                        _ => value,
                    };
                }
            }

            internal static IReadOnlyDictionary<string, string> CaptureAdditionalContexts(ComposeBuildRequest request, ComposeBuildPolicy policy, BuildKitLocalFiles files)
            {
                var contexts = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var pair in request.BuildKitSettings?.AdditionalContexts ?? new Dictionary<string, string>())
                {
                    if (pair.Value.Contains("://", StringComparison.Ordinal) || pair.Value.StartsWith("docker-image:", StringComparison.Ordinal))
                    {
                        contexts.Add(pair.Key, pair.Value);
                        continue;
                    }

                    var path = Path.GetFullPath(pair.Value, request.BuildKitSettings?.SourceDirectory ?? Path.GetFullPath(request.ContextPath));
                    ComposeBuildContext.ValidateContext(new ComposeBuildRequest(request.Service, path), policy);
                    foreach (var file in BuildContextArchive.EnumerateContextFiles(path))
                        files.Add(pair.Key, Path.GetRelativePath(path, file).Replace(Path.DirectorySeparatorChar, '/'), File.ReadAllBytes(file));
                    contexts.Add(pair.Key, $"local:{pair.Key}");
                }

                return contexts;
            }
        }

        private sealed class ComposeBuildKitEnumerable : IAsyncEnumerable<ComposeBuildProgress>
        {
            private readonly DockerComposeBuildKitBuilder owner;
            private readonly ComposeBuildRequest request;
            private readonly ComposeBuildPolicy policy;
            private readonly ComposeBuildKitOptions options;
            private readonly CancellationToken cancellationToken;

            internal ComposeBuildKitEnumerable(
                DockerComposeBuildKitBuilder owner,
                ComposeBuildRequest request,
                ComposeBuildPolicy policy,
                ComposeBuildKitOptions options,
                CancellationToken cancellationToken)
            {
                this.owner = owner;
                this.request = request;
                this.policy = policy;
                this.options = options;
                this.cancellationToken = cancellationToken;
            }

            public IAsyncEnumerator<ComposeBuildProgress> GetAsyncEnumerator(
                CancellationToken cancellationToken = default)
            {
                return new ComposeBuildKitEnumerator(
                    this.owner,
                    this.request,
                    this.policy,
                    this.options,
                    CancellationTokenSource.CreateLinkedTokenSource(
                        this.cancellationToken,
                        cancellationToken));
            }
        }

        private sealed class ComposeBuildKitEnumerator : IAsyncEnumerator<ComposeBuildProgress>
        {
            private readonly DockerComposeBuildKitBuilder owner;
            private readonly ComposeBuildRequest request;
            private readonly ComposeBuildPolicy policy;
            private readonly ComposeBuildKitOptions options;
            private readonly CancellationTokenSource lifetime;
            private readonly Channel<ComposeBuildProgress> updates;
            private Task? operation;
            private int disposed;

            internal ComposeBuildKitEnumerator(
                DockerComposeBuildKitBuilder owner,
                ComposeBuildRequest request,
                ComposeBuildPolicy policy,
                ComposeBuildKitOptions options,
                CancellationTokenSource lifetime)
            {
                this.owner = owner;
                this.request = request;
                this.policy = policy;
                this.options = options;
                this.lifetime = lifetime;
                this.updates = Channel.CreateUnbounded<ComposeBuildProgress>(
                    new UnboundedChannelOptions
                    {
                        SingleReader = true,
                        SingleWriter = true,
                    });
            }

            public ComposeBuildProgress Current { get; private set; } = null!;

            public ValueTask<bool> MoveNextAsync()
            {
                ObjectDisposedException.ThrowIf(
                    Volatile.Read(ref this.disposed) != 0,
                    this);
                this.operation ??= this.RunAsync();
                return this.ReadAsync();
            }

            public async ValueTask DisposeAsync()
            {
                if (Interlocked.Exchange(ref this.disposed, 1) != 0)
                    return;

                await this.lifetime.CancelAsync().ConfigureAwait(false);
                if (this.operation is not null)
                    await this.operation.ConfigureAwait(false);

                this.lifetime.Dispose();
            }

            private async Task RunAsync()
            {
                try
                {
                    await this.owner.ExecuteAsync(
                        this.request,
                        this.policy,
                        this.options,
                        this.updates.Writer,
                        this.lifetime.Token).ConfigureAwait(false);
                    this.updates.Writer.TryComplete();
                }
                catch (Exception exception)
                {
                    this.updates.Writer.TryComplete(exception);
                }
            }

            private async ValueTask<bool> ReadAsync()
            {
                try
                {
                    this.Current = await this.updates.Reader
                        .ReadAsync(this.lifetime.Token)
                        .ConfigureAwait(false);
                    return true;
                }
                catch (ChannelClosedException)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Parses the Compose <c>build.platform</c> value. Compose allows a
        /// comma-separated list, which is a multi-platform build.
        /// </summary>
        /// <param name="platform">The requested platform list.</param>
        /// <returns>The parsed platforms, or none when the request named none.</returns>
        internal static IReadOnlyList<BuildKitPlatform> ParsePlatforms(string? platform)
            => string.IsNullOrWhiteSpace(platform)
                ? []
                : BuildKitPlatform.ParseList(platform);

        /// <summary>
        /// The frontend attributes a BuildKit solve is given, keyed as the frontend spells them.
        /// </summary>
        /// <param name="request">
        /// The request the operation acts on.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static IReadOnlyDictionary<string, string> FrontendAttributes(
            ComposeBuildRequest request)
        {
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["filename"] = "Dockerfile",
            };
            if (!string.IsNullOrWhiteSpace(request.Target))
                attributes["target"] = request.Target;
            if (!string.IsNullOrWhiteSpace(request.Platform))
                attributes["platform"] = request.Platform;
            if (request.Pull == true)
            {
                // The frontend takes the pull choice as a resolve mode. "pull"
                // forces a fresh base image, which is what Compose
                // `build.pull: true` asks for. The default mode keeps whatever the
                // daemon already has.
                attributes["image-resolve-mode"] = "pull";
            }

            var cacheFrom = (request.CacheFrom ?? []).Where(entry => !string.IsNullOrWhiteSpace(entry)).ToArray();
            if (cacheFrom.Length > 0)
            {
                // The frontend reads cache sources as one entry per line, in the
                // same syntax as `buildctl --cache-from`.
                attributes["cache-from"] = string.Join("\n", cacheFrom);
            }

            foreach (var argument in request.Arguments ?? new Dictionary<string, string>())
                attributes[$"build-arg:{argument.Key}"] = argument.Value;
            foreach (var label in request.Labels ?? new Dictionary<string, string>())
                attributes[$"label:{label.Key}"] = label.Value;
            return attributes;
        }

        private static async Task<IReadOnlyList<ComposeBuildProgress>> CollectStatusAsync(
            BuildKitClient buildKit,
            string operationId,
            ComposeBuildRequest request,
            CancellationToken cancellationToken)
        {
            var updates = new List<ComposeBuildProgress>();
            await foreach (var update in buildKit
                .WatchStatusAsync(operationId, cancellationToken)
                .ConfigureAwait(false))
            {
                var response = new ImageBuildResponse
                {
                    Status = update.Name,
                    Stream = update.Text,
                    Error = update.Error,
                };
                updates.Add(new ComposeBuildProgress(
                    request.Service,
                    DockerComposeBuilder.Redact(response, request.Arguments))
                {
                    OperationId = operationId,
                });
            }

            return updates;
        }

        private static async Task<IReadOnlyList<ComposeBuildProgress>> DrainStatusAsync(
            Task<IReadOnlyList<ComposeBuildProgress>> statusTask,
            TimeSpan timeout)
        {
            // A cancellation source rather than Task.Delay, so a solve that
            // finishes first does not leave a timer running behind it.
            using var expiry = new CancellationTokenSource(timeout);
            var completed = await Task.WhenAny(statusTask, Task.Delay(Timeout.InfiniteTimeSpan, expiry.Token)).ConfigureAwait(false);
            if (completed != statusTask)
                return [];
            try
            {
                return await statusTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return [];
            }
            catch (Exception exception)
            {
                throw new BuildKitException("The BuildKit status stream failed.", exception);
            }
        }
    }
}
