using System.Diagnostics;
using System.IO.Pipes;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Neotales.Docker
{

    /// <summary>
    /// Chooses how to reach the Engine for each endpoint scheme, and owns the process it starts.
    /// </summary>
    internal static class DockerTransport
    {
        /// <summary>
        /// Opens the duplex stream one hijacked session runs over, for the endpoint's scheme.
        /// </summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        public static async ValueTask<Stream> ConnectSessionAsync(DockerClientOptions options, CancellationToken cancellationToken)
        {
            var scheme = options.Endpoint.Scheme.ToLowerInvariant();
            return scheme switch
            {
                "unix" => await ConnectUnixAsync(options.Endpoint, cancellationToken).ConfigureAwait(false),
                "npipe" => await ConnectPipeAsync(options.Endpoint, cancellationToken).ConfigureAwait(false),
                "ssh" => await ConnectSshAsync(options, cancellationToken).ConfigureAwait(false),
                "tcp" or "http" or "https" => await ConnectTcpAsync(options, cancellationToken).ConfigureAwait(false),
                _ => throw new DockerConfigurationException($"The Docker endpoint scheme '{options.Endpoint.Scheme}' is not supported."),
            };
        }

        /// <summary>
        /// Builds the HTTP handler that carries requests to this endpoint, with the transport its
        /// scheme needs.
        /// </summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <returns>The value the Engine returned.</returns>
        public static HttpMessageHandler CreateHandler(DockerClientOptions options)
        {
            var scheme = options.Endpoint.Scheme.ToLowerInvariant();
            return scheme switch
            {
                "unix" => CreateSocketsHandler((_, cancellationToken) => ConnectUnixAsync(options.Endpoint, cancellationToken)),
                "npipe" => CreateSocketsHandler((_, cancellationToken) => ConnectPipeAsync(options.Endpoint, cancellationToken)),
                "ssh" => CreateSshSocketsHandler(options),
                "tcp" or "http" or "https" => CreateTcpHandler(options),
                _ => throw new DockerConfigurationException($"The Docker endpoint scheme '{options.Endpoint.Scheme}' is not supported."),
            };
        }

        /// <summary>
        /// The base address requests are written against, which is a placeholder for the socket
        /// schemes.
        /// </summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <returns>The value the Engine returned.</returns>
        public static Uri GetRequestBaseAddress(DockerClientOptions options)
        {
            return options.Endpoint.Scheme.ToLowerInvariant() switch
            {
                "unix" or "npipe" or "ssh" => new Uri("http://docker/"),
                "tcp" => new UriBuilder(options.Endpoint) { Scheme = options.UseTls ? "https" : "http", Port = options.Endpoint.Port }.Uri,
                _ => options.Endpoint,
            };
        }

        /// <summary>
        /// Whether this endpoint's requests go through the configured HTTP proxy.
        /// </summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static bool UsesForwardProxy(DockerClientOptions options)
            => ResolveProxy(options) is not null && !UsesTls(options);

        /// <summary>
        /// The proxy's `Proxy-Authorization` value, or null when there is no proxy to authenticate
        /// to.
        /// </summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static string? GetForwardProxyAuthorization(DockerClientOptions options)
        {
            var proxy = ResolveProxy(options);
            if (proxy is null || !UsesForwardProxy(options))
                return null;
            var credentials = options.Proxy!.Credentials?.GetCredential(proxy, "Basic");
            return credentials is null ? null : $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{credentials.UserName}:{credentials.Password}"))}";
        }

        /// <summary>
        /// Builds the `ssh` invocation that carries `dial-stdio` to a remote Engine.
        /// </summary>
        /// <param name="endpoint">The Engine endpoint this transport dials.</param>
        /// <param name="configurationFile">The OpenSSH configuration file to pass to `ssh -F`,
        ///     or null for the host's own.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static ProcessStartInfo CreateNativeSshStartInfo(
            Uri endpoint,
            string? configurationFile)
        {
            ValidateSshEndpoint(endpoint);
            var start = new ProcessStartInfo("ssh")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add("-T");
            if (!string.IsNullOrWhiteSpace(configurationFile))
            {
                start.ArgumentList.Add("-F");
                start.ArgumentList.Add(configurationFile);
            }

            if (endpoint.Port > 0 && endpoint.Port != 22)
            {
                start.ArgumentList.Add("-p");
                start.ArgumentList.Add(
                    endpoint.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            start.ArgumentList.Add("--");
            var destination = string.IsNullOrEmpty(endpoint.UserInfo)
                ? endpoint.Host
                : $"{Uri.UnescapeDataString(endpoint.UserInfo)}@{endpoint.Host}";
            start.ArgumentList.Add(destination);
            start.ArgumentList.Add("docker");
            start.ArgumentList.Add("system");
            start.ArgumentList.Add("dial-stdio");
            return start;
        }

        /// <summary>
        /// Refuses an `ssh://` endpoint that carries a path, a query or a password.
        /// </summary>
        /// <param name="endpoint">The Engine endpoint this transport dials.</param>
        internal static void ValidateSshEndpoint(Uri endpoint)
        {
            var hasUnexpectedParts = !string.IsNullOrEmpty(endpoint.Query)
                || !string.IsNullOrEmpty(endpoint.Fragment)
                || !string.IsNullOrEmpty(endpoint.AbsolutePath.Trim('/'));
            if (hasUnexpectedParts)
            {
                throw new DockerConfigurationException(
                    "SSH Docker endpoints may contain only a user, host, and port.");
            }

            if (endpoint.UserInfo.Contains(':'))
            {
                throw new DockerConfigurationException(
                    "SSH Docker endpoints must not contain a password.");
            }
        }

        private static SocketsHttpHandler CreateSshSocketsHandler(DockerClientOptions options)
        {
            SocketsHttpHandler handler = CreateSocketsHandler((_, cancellationToken) => ConnectSshAsync(options, cancellationToken));

            // One dial-stdio connection, matching the Docker CLI: a second OpenSSH
            // process would be a second authentication and a second multiplexed
            // connection to the same daemon, so concurrent requests queue on the
            // stream that is already open.
            handler.MaxConnectionsPerServer = 1;
            return handler;
        }

        private static SocketsHttpHandler CreateSocketsHandler(
            Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> connect)
        {
            return new SocketsHttpHandler { ConnectCallback = connect, UseProxy = false };
        }

        private static SocketsHttpHandler CreateTcpHandler(DockerClientOptions options)
        {
            if (!UsesTls(options))
            {
                var plain = new SocketsHttpHandler();
                ConfigureProxy(plain, options);
                return plain;
            }

            var handler = new SocketsHttpHandler();
            ConfigureProxy(handler, options);
            var certificates = LoadCertificates(options.CertificatePath, out var ca);
            handler.SslOptions = new SslClientAuthenticationOptions
            {
                ClientCertificates = certificates,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                RemoteCertificateValidationCallback = (_, certificate, _, errors) => VerifyServerCertificate(certificate, ca, errors),
            };
            return handler;
        }

        private static void ConfigureProxy(SocketsHttpHandler handler, DockerClientOptions options)
        {
            if (options.Proxy is null)
                return;
            handler.UseProxy = true;
            handler.Proxy = options.Proxy;
        }

        private static Uri? ResolveProxy(DockerClientOptions options)
        {
            if (options.Proxy is null || options.Endpoint.Scheme is not ("tcp" or "http" or "https"))
                return null;
            var target = GetRequestBaseAddress(options);
            if (options.Proxy.IsBypassed(target))
                return null;
            var proxy = options.Proxy.GetProxy(target);
            if (proxy is null || !proxy.IsAbsoluteUri || proxy.Scheme != "http")
                throw new DockerConfigurationException("Docker HTTP proxy must be an absolute http URI.");
            return proxy;
        }

        private static bool UsesTls(DockerClientOptions options)
            => options.UseTls || options.Endpoint.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);

        private static X509CertificateCollection LoadCertificates(string? directory, out X509Certificate2 ca)
        {
            directory ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".docker");

            var cert = Path.Combine(directory, "cert.pem");
            var key = Path.Combine(directory, "key.pem");
            var caPath = Path.Combine(directory, "ca.pem");
            if (!File.Exists(cert) || !File.Exists(key) || !File.Exists(caPath))
                throw new DockerConfigurationException($"Docker TLS certificate files ca.pem, cert.pem, and key.pem were not found in '{directory}'.");

            // Docker's ca.pem is a certificate-only PEM. Use the certificate-only
            // loader: CreateFromPemFile's optional key overload can treat a CA PEM
            // as an incomplete key pair on current .NET runtimes.
            ca = X509CertificateLoader.LoadCertificateFromFile(caPath);
            return [X509Certificate2.CreateFromPemFile(cert, key)];
        }

        private static bool VerifyServerCertificate(X509Certificate? certificate, X509Certificate2 ca, SslPolicyErrors errors)
        {
            if (certificate is null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None)
                return false;

            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(ca);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            return chain.Build(new X509Certificate2(certificate));
        }

        private static async ValueTask<Stream> ConnectUnixAsync(Uri endpoint, CancellationToken cancellationToken)
        {
            if (OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Unix Docker sockets are not supported on Windows.");

            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(Uri.UnescapeDataString(endpoint.AbsolutePath)), cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private static async ValueTask<Stream> ConnectTcpAsync(DockerClientOptions options, CancellationToken cancellationToken)
        {
            var endpoint = options.Endpoint;
            var proxy = ResolveProxy(options);
            var port = endpoint.Port > 0 ? endpoint.Port : UsesTls(options) ? 2376 : 2375;
            var connectUri = proxy ?? endpoint;
            var connectPort = connectUri.Port > 0 ? connectUri.Port : connectUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? 443 : 80;
            var socket = new TcpClient();
            try
            {
                await socket.ConnectAsync(connectUri.Host, proxy is null ? port : connectPort, cancellationToken).ConfigureAwait(false);
                Stream stream = socket.GetStream();
                if (proxy is not null && UsesTls(options))
                    await ConnectProxyTunnelAsync(stream, endpoint.Host, port, proxy, options.Proxy!, cancellationToken).ConfigureAwait(false);
                if (!UsesTls(options))
                    return stream;

                var certificates = LoadCertificates(options.CertificatePath, out var ca);
                var tls = new SslStream(stream, leaveInnerStreamOpen: false, (_, certificate, _, errors) => VerifyServerCertificate(certificate, ca, errors));
                await tls.AuthenticateAsClientAsync(
                    new SslClientAuthenticationOptions
                    {
                        TargetHost = endpoint.Host,
                        ClientCertificates = certificates,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    },
                    cancellationToken).ConfigureAwait(false);
                return tls;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private static async Task ConnectProxyTunnelAsync(
            Stream stream,
            string host,
            int port,
            Uri proxy,
            IWebProxy settings,
            CancellationToken cancellationToken)
        {
            var request = new System.Text.StringBuilder()
                .Append("CONNECT ").Append(host).Append(':').Append(port).Append(" HTTP/1.1\r\n")
                .Append("Host: ").Append(host).Append(':').Append(port).Append("\r\n");
            var credentials = settings.Credentials?.GetCredential(proxy, "Basic");
            if (credentials is not null)
            {
                var encoded = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{credentials.UserName}:{credentials.Password}"));
                request.Append("Proxy-Authorization: Basic ").Append(encoded).Append("\r\n");
            }

            request.Append("\r\n");
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(request.ToString()), cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            var response = await ReadHeadersAsync(stream, cancellationToken).ConfigureAwait(false);
            if (!response.StartsWith("HTTP/1.1 200", StringComparison.Ordinal) && !response.StartsWith("HTTP/1.0 200", StringComparison.Ordinal))
                throw new DockerConfigurationException($"Docker HTTP proxy rejected CONNECT: {response.Split("\r\n", 2)[0]}");
        }

        private static async Task<string> ReadHeadersAsync(Stream stream, CancellationToken cancellationToken)
        {
            var bytes = new List<byte>();
            var single = new byte[1];
            while (bytes.Count < 64 * 1024)
            {
                if (await stream.ReadAsync(single, cancellationToken).ConfigureAwait(false) == 0)
                    throw new DockerConfigurationException("Docker HTTP proxy closed CONNECT without a response.");
                bytes.Add(single[0]);
                if (bytes.Count >= 4 && bytes[^4] == '\r' && bytes[^3] == '\n' && bytes[^2] == '\r' && bytes[^1] == '\n')
                    return System.Text.Encoding.ASCII.GetString([.. bytes]);
            }

            throw new DockerConfigurationException("Docker HTTP proxy sent oversized CONNECT headers.");
        }

        private static async ValueTask<Stream> ConnectPipeAsync(Uri endpoint, CancellationToken cancellationToken)
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Windows named-pipe Docker endpoints are only supported on Windows.");

            var pipePath = endpoint.AbsolutePath.Trim('/');
            if (pipePath.StartsWith("pipe/", StringComparison.OrdinalIgnoreCase))
                pipePath = pipePath[5..];
            var pipe = new NamedPipeClientStream(endpoint.Host is "." or "" ? "." : endpoint.Host, pipePath, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(cancellationToken).ConfigureAwait(false);
                return pipe;
            }
            catch
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        /// <remarks>
        /// The system OpenSSH executable is the only backend. The managed SSH client
        /// this could otherwise have used is not part of the published
        /// <c>Neotales.Ssh</c> surface yet; the gap is recorded as item 1 of
        /// <c>.agents/findings-docker-rest.md</c>.
        /// </remarks>
        private static async ValueTask<Stream> ConnectSshAsync(DockerClientOptions options, CancellationToken cancellationToken)
            => await ConnectNativeSshAsync(options.Endpoint, options.NativeSshConfigurationFile, cancellationToken).ConfigureAwait(false);

        private static async ValueTask<Stream> ConnectNativeSshAsync(Uri endpoint, string? configurationFile, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessStartInfo start = CreateNativeSshStartInfo(endpoint, configurationFile);

            var process = Process.Start(start) ?? throw new DockerConfigurationException("Unable to start OpenSSH for the Docker endpoint.");
            var registration = cancellationToken.Register(static state => KillProcess((Process)state!), process);
            try
            {
                await Task.Yield();
                cancellationToken.ThrowIfCancellationRequested();
                return new ProcessDuplexStream(process, registration);
            }
            catch
            {
                registration.Dispose();
                KillProcess(process);
                process.Dispose();
                throw;
            }
        }

        private static void KillProcess(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process may exit between checking and killing it.
            }
        }

        private sealed class ProcessDuplexStream : Stream
        {
            private readonly Process process;
            private readonly CancellationTokenRegistration cancellationRegistration;

            internal ProcessDuplexStream(
                Process process,
                CancellationTokenRegistration cancellationRegistration)
            {
                this.process = process;
                this.cancellationRegistration = cancellationRegistration;
                this.input = process.StandardInput.BaseStream;
                this.output = process.StandardOutput.BaseStream;
                this.stderrDrain = DrainDiagnosticAsync(process.StandardError.BaseStream);
            }

            private readonly Stream input;

            private readonly Stream output;

            private readonly Task<string> stderrDrain;

            public override bool CanRead
                => this.output.CanRead;

            public override bool CanSeek
                => false;

            public override bool CanWrite
                => this.input.CanWrite;

            public override long Length
                => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException(); set => throw new NotSupportedException();
            }

            public override void Flush()
                => this.input.Flush();

            public override Task FlushAsync(CancellationToken cancellationToken)
                => this.input.FlushAsync(cancellationToken);

            public override int Read(byte[] buffer, int offset, int count)
            {
                var read = this.output.Read(buffer, offset, count);
                this.ThrowIfRemoteFailure(read);
                return read;
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                var read = await this.output.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                this.ThrowIfRemoteFailure(read);
                return read;
            }

            public override long Seek(long offset, SeekOrigin origin)
                => throw new NotSupportedException();

            public override void SetLength(long value)
                => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count)
                => this.input.Write(buffer, offset, count);

            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
                => this.input.WriteAsync(buffer, cancellationToken);

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    this.input.Dispose();
                    this.output.Dispose();
                    this.cancellationRegistration.Dispose();
                    KillProcess(this.process);
                    this.process.Dispose();
                }

                base.Dispose(disposing);
            }

            private void ThrowIfRemoteFailure(int read)
            {
                if (read == 0 && this.stderrDrain.IsCompletedSuccessfully && this.stderrDrain.Result is { Length: > 0 } diagnostic)
                    throw new DockerConfigurationException($"OpenSSH Docker transport closed before producing a response: {diagnostic}");
            }
        }

        private static async Task<string> DrainDiagnosticAsync(Stream stderr)
        {
            const int diagnosticLimit = 8192;
            var buffer = new byte[4096];
            var diagnostic = new MemoryStream(capacity: diagnosticLimit);
            try
            {
                while (await stderr.ReadAsync(buffer).ConfigureAwait(false) is var read and > 0)
                {
                    var remaining = diagnosticLimit - checked((int)diagnostic.Length);
                    if (remaining > 0)
                        await diagnostic.WriteAsync(buffer.AsMemory(0, Math.Min(read, remaining))).ConfigureAwait(false);
                }
            }
            catch (ObjectDisposedException)
            {
            }

            return System.Text.Encoding.UTF8.GetString(diagnostic.GetBuffer(), 0, checked((int)diagnostic.Length));
        }
    }
}
