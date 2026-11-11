namespace Neotales.Docker
{

    /// <summary>
    /// Configures a <see cref="DockerClient"/>.
    /// </summary>
    public sealed record DockerClientOptions
    {
        /// <summary>
        /// Gets the Docker Engine endpoint.
        /// </summary>
        public required Uri Endpoint
        {
            get; init;
        }

        /// <summary>
        /// Gets the optional Docker Engine API version requested by the client.
        /// </summary>
        public Version? ApiVersion
        {
            get; init;
        }

        /// <summary>
        /// Gets the maximum duration of a request.
        /// </summary>
        public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(100);

        /// <summary>
        /// Gets a value indicating whether TLS is required for a TCP Docker endpoint.
        /// </summary>
        public bool UseTls
        {
            get; init;
        }

        /// <summary>
        /// Gets the optional directory containing Docker TLS certificates.
        /// </summary>
        public string? CertificatePath
        {
            get; init;
        }

        /// <summary>
        /// Gets the optional HTTP proxy used for TCP Docker endpoints. Local Unix,
        /// named-pipe, and SSH endpoints never use an HTTP proxy.
        /// </summary>
        /// <remarks>
        /// The proxy is applied to normal HTTP requests and raw duplex operations
        /// such as WebSocket attach and session upgrade. Its credentials are sent
        /// only to the configured proxy, never to the Docker Engine.
        /// </remarks>
        public System.Net.IWebProxy? Proxy
        {
            get; init;
        }

        /// <summary>
        /// Gets an optional OpenSSH configuration file used for an <c>ssh://</c>
        /// Docker endpoint.
        /// </summary>
        /// <remarks>
        /// An <c>ssh://</c> endpoint is reached through the system OpenSSH
        /// executable, matching the Docker CLI, so the host's own configuration,
        /// agent, connection multiplexing and proxy behaviour are the ones a
        /// <c>docker context create</c> would have used. This is the file passed to
        /// <c>ssh -F</c>, which is how a caller supplies one without putting
        /// credentials in an endpoint URI.
        /// <para>
        /// There is no in-process SSH backend. The managed SSH client this package
        /// would have used is not part of the published <c>Neotales.Ssh</c> surface
        /// yet; the gap is recorded as item 1 of
        /// <c>.agents/findings-docker-rest.md</c> and carries a
        /// <c>Not supported</c> row in the compatibility table.
        /// </para>
        /// </remarks>
        public string? NativeSshConfigurationFile
        {
            get; init;
        }
    }
}
