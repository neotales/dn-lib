namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Builds a <see cref="DockerClient"/> from CLI host and context options.
    /// </summary>
    public static class DockerClients
    {
        /// <summary>
        /// Creates a client for an explicit host, a named context, or the
        /// default Docker endpoint resolution.
        /// </summary>
        /// <param name="host">
        /// Absolute daemon URI. When set, it wins over
        /// <paramref name="context"/>.
        /// </param>
        /// <param name="context">
        /// Docker context name used when <paramref name="host"/> is omitted.
        /// </param>
        /// <returns>A client that has not contacted the daemon.</returns>
        /// <exception cref="ArgumentException">
        /// <paramref name="host"/> is set and is not an absolute URI.
        /// </exception>
        public static DockerClient Create(string? host, string? context)
        {
            if (!string.IsNullOrWhiteSpace(host))
            {
                return RequireManagedTransport(new DockerClientBuilder()
                    .WithEndpoint(AbsoluteHost(host))
                    .Build());
            }

            if (!string.IsNullOrWhiteSpace(context))
                return RequireManagedTransport(new DockerClientBuilder().WithContext(context).Build());

            return RequireManagedTransport(new DockerClientBuilder().Build());
        }

        private static DockerClient RequireManagedTransport(DockerClient client)
        {
            if (client.Options.Endpoint.Scheme == "ssh")
            {
                client.Dispose();
                throw new DockerConfigurationException("ndocker does not start ssh. Select a Unix socket, named pipe, or TCP/TLS Engine endpoint.");
            }

            return client;
        }

        private static Uri AbsoluteHost(string host)
        {
            if (Uri.TryCreate(host, UriKind.Absolute, out Uri? endpoint)
                && endpoint.IsAbsoluteUri)
                return endpoint;

            throw new ArgumentException(
                $"Host '{host}' is not an absolute URI.",
                nameof(host));
        }
    }
}
