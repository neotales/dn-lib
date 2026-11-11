namespace Neotales.Docker
{

    /// <summary>
    /// Builds a <see cref="DockerClient"/>.
    /// </summary>
    public sealed class DockerClientBuilder
    {
        private Uri? endpoint;

        private Version? apiVersion;

        private TimeSpan timeout = TimeSpan.FromSeconds(100);

        private string? nativeSshConfigurationFile;

        private DockerContextResolverOptions? contextResolverOptions;

        /// <summary>
        /// Selects the Docker Engine endpoint.
        /// </summary>
        /// <param name="endpoint">The Docker Engine endpoint.</param>
        /// <returns>The builder instance.</returns>
        public DockerClientBuilder WithEndpoint(Uri endpoint)
        {
            ArgumentNullException.ThrowIfNull(endpoint);
            this.endpoint = endpoint;
            return this;
        }

        /// <summary>Selects a Docker context without modifying Docker configuration or environment variables.</summary>
        /// <param name="contextName">The Docker context name.</param>
        /// <param name="configDirectory">Optional Docker configuration directory containing the context.</param>
        /// <returns>The builder instance.</returns>
        public DockerClientBuilder WithContext(string contextName, string? configDirectory = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(contextName);
            this.contextResolverOptions = new DockerContextResolverOptions { ContextName = contextName, ConfigDirectory = configDirectory };
            return this;
        }

        /// <summary>Selects endpoint resolution behavior for a client built without an explicit endpoint.</summary>
        /// <param name="options">The context resolution options.</param>
        /// <returns>The builder instance.</returns>
        public DockerClientBuilder WithContextResolution(DockerContextResolverOptions options)
        {
            this.contextResolverOptions = options ?? throw new ArgumentNullException(nameof(options));
            return this;
        }

        /// <summary>
        /// Selects an explicit Docker Engine API version.
        /// </summary>
        /// <param name="apiVersion">The API version to request.</param>
        /// <returns>The builder instance.</returns>
        public DockerClientBuilder WithApiVersion(Version? apiVersion)
        {
            this.apiVersion = apiVersion;
            return this;
        }

        /// <summary>
        /// Selects the maximum duration of an individual request.
        /// </summary>
        /// <param name="timeout">The request timeout.</param>
        /// <returns>The builder instance.</returns>
        public DockerClientBuilder WithTimeout(TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout));
            }

            this.timeout = timeout;
            return this;
        }

        /// <summary>Uses an explicit OpenSSH configuration file for an <c>ssh://</c> Docker endpoint.</summary>
        /// <param name="configurationFile">Path passed to <c>ssh -F</c>, or null to use the normal OpenSSH defaults.</param>
        /// <returns>The builder instance.</returns>
        public DockerClientBuilder WithNativeSshConfigurationFile(string? configurationFile)
        {
            this.nativeSshConfigurationFile = configurationFile;
            return this;
        }

        /// <summary>
        /// Creates a client with the configured endpoint and options.
        /// </summary>
        /// <returns>A configured Docker client.</returns>
        public DockerClient Build()
        {
            var resolved = this.endpoint is null
                ? DockerContextResolver.Resolve(this.contextResolverOptions)
                : new DockerEndpointResolution(this.endpoint, false, null, DockerEndpointSource.Default, null);
            var options = new DockerClientOptions
            {
                Endpoint = resolved.Endpoint,
                ApiVersion = this.apiVersion ?? ResolveApiVersionOverride(),
                Timeout = this.timeout,
                UseTls = resolved.UseTls,
                CertificatePath = resolved.CertificatePath,
                NativeSshConfigurationFile = this.nativeSshConfigurationFile,
            };

            return new DockerClient(options);
        }

        private static Version? ResolveApiVersionOverride()
        {
            var value = Environment.GetEnvironmentVariable("DOCKER_API_VERSION");
            if (string.IsNullOrWhiteSpace(value))
                return null;
            if (Version.TryParse(value, out var version))
                return version;

            throw new DockerConfigurationException($"The Docker API version '{value}' is invalid.");
        }
    }
}
