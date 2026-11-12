using System.Globalization;

namespace Neotales.Docker.BuildKit
{

    /// <summary>An explicit buildkitd address. This type never resolves a Buildx builder.</summary>
    public sealed class BuildKitEndpoint
    {
        private BuildKitEndpoint(string address, Uri httpTarget, string? unixSocketPath)
        {
            this.Address = address;
            this.HttpTarget = httpTarget;
            this.UnixSocketPath = unixSocketPath;
        }

        /// <summary>Gets the canonical <c>tcp://</c>, <c>unix://</c>, or <c>docker://</c> driver address.</summary>
        public string Address
        {
            get;
        }

        /// <summary>Gets the HTTP/2 target used for the gRPC connection.</summary>
        public Uri HttpTarget
        {
            get;
        }

        /// <summary>Gets the Unix socket path when <see cref="Address"/> uses <c>unix://</c>.</summary>
        public string? UnixSocketPath
        {
            get;
        }

        /// <summary>Gets the synthetic control authority for the Engine driver; it is never resolved through DNS.</summary>
        internal static BuildKitEndpoint DockerDriver { get; } = new("docker://", new Uri("http://docker"), null);

        /// <summary>
        /// Parses a buildkitd address. A `docker-container://` builder is refused unless the caller
        /// asks for one, because this package does not manage builders.
        /// </summary>
        /// <param name="address">
        /// The buildkitd address, as `host:port` or a `unix://` path.
        /// </param>
        /// <param name="allowDeveloperBuilder">
        /// Whether a `docker-container://` builder address is accepted. Off refuses it, because this
        /// package does not manage a builder.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static BuildKitEndpoint Parse(string address, bool allowDeveloperBuilder = false)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new BuildKitConfigurationException(
                    "A BuildKit address is required. The client does not select a Buildx builder.");
            }

            var trimmed = address.Trim();
            var schemeSplit = trimmed.IndexOf("://", StringComparison.Ordinal);
            if (schemeSplit <= 0)
            {
                throw new BuildKitConfigurationException(
                    $"BuildKit address '{trimmed}' is not a tcp or unix buildkitd endpoint.");
            }

            var scheme = trimmed[..schemeSplit];
            var rest = trimmed[(schemeSplit + 3)..];
            if (scheme.Equals("tcp", StringComparison.OrdinalIgnoreCase))
                return ParseTcp(rest);

            if (scheme.Equals("unix", StringComparison.OrdinalIgnoreCase))
                return ParseUnix(rest, allowDeveloperBuilder);

            throw new BuildKitConfigurationException(
                $"BuildKit address '{trimmed}' is not a tcp or unix buildkitd endpoint. " +
                "The client does not attach to a Buildx builder.");
        }

        /// <inheritdoc />
        public override string ToString()
            => this.Address;

        /// <summary>
        /// Builds the absolute request URI for one gRPC path on this endpoint.
        /// </summary>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <returns>The value the Engine returned.</returns>
        internal Uri CreateUri(string path)
        {
            var builder = new UriBuilder(this.HttpTarget)
            {
                Path = path,
            };
            return builder.Uri;
        }

        private static BuildKitEndpoint ParseTcp(string rest)
        {
            if (rest.Contains('/', StringComparison.Ordinal)
                || rest.Contains('?', StringComparison.Ordinal)
                || rest.Contains('@', StringComparison.Ordinal)
                || rest.Contains('#', StringComparison.Ordinal))
            {
                throw new BuildKitConfigurationException(
                    $"BuildKit tcp address '{rest}' must be host:port with no path or user info.");
            }

            string host;
            string portText;
            if (rest.StartsWith('['))
            {
                var end = rest.IndexOf("]:", StringComparison.Ordinal);
                if (end <= 1)
                {
                    throw new BuildKitConfigurationException(
                        $"BuildKit tcp address '{rest}' must be [host]:port.");
                }

                host = rest[1..end];
                portText = rest[(end + 2)..];
            }
            else
            {
                var colon = rest.LastIndexOf(':');
                if (colon <= 0 || colon == rest.Length - 1)
                {
                    throw new BuildKitConfigurationException(
                        $"BuildKit tcp address '{rest}' must be host:port.");
                }

                host = rest[..colon];
                portText = rest[(colon + 1)..];
            }

            if (host.Length == 0
                || !int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
                || port is < 1 or > 65535)
            {
                throw new BuildKitConfigurationException(
                    $"BuildKit tcp address '{rest}' must be host:port.");
            }

            var httpHost = host.Contains(':') ? $"[{host}]" : host;
            return new BuildKitEndpoint(
                $"tcp://{httpHost}:{port.ToString(CultureInfo.InvariantCulture)}",
                new Uri($"http://{httpHost}:{port.ToString(CultureInfo.InvariantCulture)}"),
                unixSocketPath: null);
        }

        private static BuildKitEndpoint ParseUnix(string rest, bool allowDeveloperBuilder)
        {
            if (!rest.StartsWith('/') || rest.Contains('\0'))
            {
                throw new BuildKitConfigurationException(
                    "BuildKit unix address must be an absolute path.");
            }

            if (!allowDeveloperBuilder && IsDeveloperSocket(rest))
            {
                throw new BuildKitConfigurationException(
                    $"BuildKit unix address '{rest}' is a developer Docker socket or Buildx builder path. " +
                    "Pass an isolated buildkitd socket, or set allowDeveloperBuilder.");
            }

            // A unix socket has no authority to speak of, and the client only
            // carries this one for the request line, so it is a name rather than
            // a loopback address: RFC 2606 reserves `.invalid`, and nothing
            // resolves it.
            var authority = new Uri("http://buildkit.invalid");
            return new BuildKitEndpoint(
                "unix://" + rest,
                authority,
                rest);
        }

        private static bool IsDeveloperSocket(string path)
        {
            var full = path.Replace('\\', '/');
            var slash = full.LastIndexOf('/');
            var file = slash < 0 ? full : full[(slash + 1)..];
            if (file.Equals("docker.sock", StringComparison.Ordinal))
                return true;

            if (full.Contains("/.docker/", StringComparison.Ordinal))
                return true;

            if (full.Contains("/buildx/", StringComparison.Ordinal))
                return true;

            return full.EndsWith("/buildkit/buildkitd.sock", StringComparison.Ordinal);
        }
    }
}
