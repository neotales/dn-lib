using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>Identifies how a Docker endpoint was selected.</summary>
    public enum DockerEndpointSource
    {
        /// <summary>The Default value.</summary>
        Default,

        /// <summary>The DockerHost value.</summary>
        DockerHost,

        /// <summary>The Context value.</summary>
        Context,
    }

    /// <summary>Describes a Docker context stored in Docker's configuration directory.</summary>
    public sealed record DockerContext(string Name, Uri Endpoint, string? Description, bool UseTls, string? CertificatePath);

    /// <summary>Describes the endpoint and settings selected by <see cref="DockerContextResolver"/>.</summary>
    public sealed record DockerEndpointResolution(
        Uri Endpoint,
        bool UseTls,
        string? CertificatePath,
        DockerEndpointSource Source,
        string? ContextName);

    /// <summary>Controls deterministic Docker context and environment resolution.</summary>
    public sealed record DockerContextResolverOptions
    {
        /// <summary>Gets the Docker configuration directory. The default is <c>DOCKER_CONFIG</c> or <c>~/.docker</c>.</summary>
        public string? ConfigDirectory
        {
            get; init;
        }

        /// <summary>Gets an explicit context name. A non-default value takes precedence over the Docker host.</summary>
        public string? ContextName
        {
            get; init;
        }

        /// <summary>Gets an explicit Docker host. The default is <c>DOCKER_HOST</c>.</summary>
        public string? DockerHost
        {
            get; init;
        }

        /// <summary>Gets an explicit TLS verification setting. The default is <c>DOCKER_TLS_VERIFY</c>.</summary>
        public bool? UseTls
        {
            get; init;
        }

        /// <summary>Gets an explicit Docker certificate directory. The default is <c>DOCKER_CERT_PATH</c>.</summary>
        public string? CertificatePath
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether unspecified values may be read from the process environment.</summary>
        public bool UseEnvironment { get; init; } = true;
    }

    /// <summary>Reads Docker contexts without changing Docker configuration or process environment.</summary>
    public static class DockerContextResolver
    {
        private static readonly Uri unixDefaultEndpoint = new("unix:///var/run/docker.sock");

        private static readonly Uri windowsDefaultEndpoint = new("npipe://./pipe/docker_engine");

        /// <summary>Lists Docker contexts found in the selected Docker configuration directory.</summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <returns>Every context in the Docker metadata directory, in name order.</returns>
        public static IReadOnlyList<DockerContext> List(DockerContextResolverOptions? options = null)
        {
            options ??= new DockerContextResolverOptions();
            var configDirectory = GetConfigDirectory(options);
            var metadataDirectory = Path.Combine(configDirectory, "contexts", "meta");
            if (!Directory.Exists(metadataDirectory))
                return [];

            var contexts = new List<DockerContext>();
            foreach (var path in Directory.EnumerateFiles(metadataDirectory, "meta.json", SearchOption.AllDirectories))
            {
                var context = ReadContext(path, configDirectory);
                if (context is not null)
                    contexts.Add(context);
            }

            return [.. contexts.OrderBy(context => context.Name, StringComparer.Ordinal)];
        }

        /// <summary>Reads one named context without scanning other metadata.</summary>
        /// <param name="name">The exact context name.</param>
        /// <param name="options">Config directory and environment policy.</param>
        /// <returns>The context, or null when its metadata is absent or invalid.</returns>
        public static DockerContext? Get(
            string name,
            DockerContextResolverOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(name);
            DockerContextResolverOptions resolvedOptions =
                options ?? new DockerContextResolverOptions();
            string configDirectory = GetConfigDirectory(resolvedOptions);
            byte[] hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(name));
            string hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
            string metadataPath = Path.Combine(
                configDirectory,
                "contexts",
                "meta",
                hash,
                "meta.json");
            if (!File.Exists(metadataPath))
                return null;

            return ReadContext(metadataPath, configDirectory);
        }

        /// <summary>
        /// Resolves a Docker endpoint from an explicit context, Docker host, or
        /// platform default.
        /// </summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <returns>The endpoint, whether TLS is required, and where each came from.</returns>
        public static DockerEndpointResolution Resolve(DockerContextResolverOptions? options = null)
        {
            options ??= new DockerContextResolverOptions();
            var contextName = options.ContextName ?? EnvironmentValue(options, "DOCKER_CONTEXT") ?? ReadCurrentContext(GetConfigDirectory(options));
            if (!string.IsNullOrWhiteSpace(contextName) && !string.Equals(contextName, "default", StringComparison.Ordinal))
            {
                var context = Get(contextName, options);
                if (context is null)
                    throw new DockerConfigurationException($"Docker context '{contextName}' was not found or has no Docker endpoint.");
                return new DockerEndpointResolution(context.Endpoint, context.UseTls, context.CertificatePath, DockerEndpointSource.Context, context.Name);
            }

            var host = options.DockerHost ?? EnvironmentValue(options, "DOCKER_HOST");
            if (string.IsNullOrWhiteSpace(host))
            {
                var defaultEndpoint = OperatingSystem.IsWindows()
                    ? windowsDefaultEndpoint
                    : ResolveUnixDefaultEndpoint(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), File.Exists);
                return new DockerEndpointResolution(defaultEndpoint, false, null, DockerEndpointSource.Default, contextName);
            }

            if (!Uri.TryCreate(host, UriKind.Absolute, out var endpoint))
                throw new DockerConfigurationException($"The Docker host '{host}' is invalid.");
            var useTls = options.UseTls ?? IsTrue(EnvironmentValue(options, "DOCKER_TLS_VERIFY"));
            var certificatePath = options.CertificatePath ?? EnvironmentValue(options, "DOCKER_CERT_PATH");
            return new DockerEndpointResolution(endpoint, useTls, certificatePath, DockerEndpointSource.DockerHost, contextName);
        }

        /// <summary>
        /// Docker Desktop on macOS and Linux often exposes only
        /// <c>~/.docker/run/docker.sock</c>. Prefer an existing well-known
        /// socket; if none exist, keep the Engine CLI default so errors match
        /// <c>unix:///var/run/docker.sock</c>.
        /// </summary>
        /// <param name="userProfile">The user's home directory, which is where the Docker
        ///     Desktop socket path is looked for.</param>
        /// <param name="pathExists">Answers whether a path exists, so a caller can resolve an
        ///     endpoint without touching the filesystem.</param>
        /// <returns>The first Docker socket path that exists, per user location first.</returns>
        internal static Uri ResolveUnixDefaultEndpoint(string userProfile, Func<string, bool> pathExists)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userProfile);
            ArgumentNullException.ThrowIfNull(pathExists);

            var desktop = Path.Combine(userProfile, ".docker", "run", "docker.sock");
            foreach (var path in new[]
            {
                "/var/run/docker.sock",
                "/run/docker.sock",
                desktop,
            })
            {
                if (pathExists(path))
                    return new Uri("unix://" + path);
            }

            return unixDefaultEndpoint;
        }

        private static DockerContext? ReadContext(string metadataPath, string configDirectory)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(metadataPath));
            var root = document.RootElement;
            if (!root.TryGetProperty("Name", out var name) || string.IsNullOrWhiteSpace(name.GetString()) ||
                !root.TryGetProperty("Endpoints", out var endpoints) || !endpoints.TryGetProperty("docker", out var docker) ||
                !docker.TryGetProperty("Host", out var host) || !Uri.TryCreate(host.GetString(), UriKind.Absolute, out var endpoint))
                return null;
            if (docker.TryGetProperty("SkipTLSVerify", out var skipTlsVerify) && skipTlsVerify.ValueKind == JsonValueKind.True)
                throw new DockerConfigurationException($"Docker context '{name.GetString()}' requests SkipTLSVerify, which this client does not support.");
            var hash = Path.GetFileName(Path.GetDirectoryName(metadataPath)!);
            var certificatePath = Path.Combine(configDirectory, "contexts", "tls", hash, "docker");
            if (!Directory.Exists(certificatePath))
                certificatePath = null;
            var description = root.TryGetProperty("Metadata", out var metadata) && metadata.TryGetProperty("Description", out var value) ? value.GetString() : null;
            var useTls = certificatePath is not null || endpoint.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);
            return new DockerContext(name.GetString()!, endpoint, description, useTls, certificatePath);
        }

        private static string? ReadCurrentContext(string configDirectory)
        {
            var path = Path.Combine(configDirectory, "config.json");
            if (!File.Exists(path))
                return null;
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("currentContext", out var context) ? context.GetString() : null;
        }

        private static string GetConfigDirectory(DockerContextResolverOptions options)
            => options.ConfigDirectory ?? EnvironmentValue(options, "DOCKER_CONFIG") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".docker");

        private static string? EnvironmentValue(DockerContextResolverOptions options, string name)
            => options.UseEnvironment ? Environment.GetEnvironmentVariable(name) : null;

        private static bool IsTrue(string? value)
            => value is "1" or "true" or "TRUE";
    }

    /// <summary>
    /// Resolves the Engine endpoint, from an explicit URI, the environment, or a named Docker
    /// context.
    /// </summary>
    internal static class DockerEndpointResolver
    {
        /// <summary>
        /// Resolves the endpoint with no configuration at all, which is what a caller with nothing
        /// to say uses.
        /// </summary>
        /// <returns>The value the Engine returned.</returns>
        public static DockerResolvedEndpoint Resolve()
        {
            var value = DockerContextResolver.Resolve();
            return new DockerResolvedEndpoint(value.Endpoint, value.UseTls, value.CertificatePath);
        }
    }

    /// <summary>
    /// The resolved endpoint and whether it needs TLS, kept apart from the record beside it that
    /// says where each part came from.
    /// </summary>
    internal sealed record DockerResolvedEndpoint(Uri Endpoint, bool UseTls, string? CertificatePath);
}
