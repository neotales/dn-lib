using System.IO.Pipelines;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>
    /// A client for the Docker Engine API.
    /// </summary>
    public sealed class DockerClient : IDisposable
    {
        private readonly HttpClient httpClient;

        private readonly Lazy<Task<Version>> negotiatedApiVersion;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerClient"/> class.
        ///
        /// Creates a client from explicit Docker Engine options.
        /// </summary>
        /// <param name="options">The endpoint, transport, and request options.</param>
        public DockerClient(DockerClientOptions options)
            : this(options, DockerTransport.CreateHandler(options))
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerClient"/> class.
        /// <para>
        /// the client over a handler the transport chose for this endpoint.
        /// </para>
        /// </summary>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <param name="handler">The HTTP handler the client sends its requests through.</param>
        internal DockerClient(DockerClientOptions options, HttpMessageHandler handler)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(handler);

            this.Options = options;
            this.httpClient = new HttpClient(handler, true)
            {
                BaseAddress = DockerTransport.GetRequestBaseAddress(options),
                Timeout = options.Timeout,
            };
            this.negotiatedApiVersion = new Lazy<Task<Version>>(this.NegotiateApiVersionAsync);

            this.System = new SystemOperations(this);
            this.Inspect = new InspectOperations(this);
            this.Containers = new ContainerOperations(this);
            this.Images = new ImageOperations(this);
            this.Exec = new ExecOperations(this);
            this.Networks = new NetworkOperations(this);
            this.Volumes = new VolumeOperations(this);
            this.Configs = new ConfigOperations(this);
            this.Secrets = new SecretOperations(this);
            this.Tasks = new TaskOperations(this);
            this.Distribution = new DistributionOperations(this);
            this.Plugins = new PluginOperations(this);
            this.Swarm = new SwarmOperations(this);
            this.Sessions = new SessionOperations(this);
        }

        /// <summary>
        /// Gets the configured client options.
        /// </summary>
        public DockerClientOptions Options
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Engine system endpoints.
        /// </summary>
        public ISystemOperations System
        {
            get;
        }

        /// <summary>
        /// Gets lossless generic resource inspection operations.
        /// </summary>
        public IInspectOperations Inspect
        {
            get;
        }

        /// <summary>Creates a disposable in-memory session for a registry credential provider.</summary>
        /// <param name="serverAddress">The registry server address, in the form the Docker
        ///     config file uses rather than a URI.</param>
        /// <param name="provider">Supplies the credentials for a registry, so a caller can hold
        ///     them in memory rather than on disk.</param>
        /// <returns>The session, which the caller disposes.</returns>
        public DockerRegistrySession CreateRegistrySession(string serverAddress, IRegistryCredentialProvider provider)
            => new(this, serverAddress, provider);

        /// <summary>
        /// Gets operations for Docker Engine container endpoints.
        /// </summary>
        public IContainerOperations Containers
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Engine image endpoints.
        /// </summary>
        public IImageOperations Images
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker exec instances.
        /// </summary>
        public IExecOperations Exec
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Engine networks.
        /// </summary>
        public INetworkOperations Networks
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Engine volumes.
        /// </summary>
        public IVolumeOperations Volumes
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Swarm configs.
        /// </summary>
        public IConfigOperations Configs
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Swarm secrets.
        /// </summary>
        public ISecretOperations Secrets
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Swarm tasks.
        /// </summary>
        public ITaskOperations Tasks
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker image distribution metadata.
        /// </summary>
        public IDistributionOperations Distribution
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker plugins.
        /// </summary>
        public IPluginOperations Plugins
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Swarm management.
        /// </summary>
        public ISwarmOperations Swarm
        {
            get;
        }

        /// <summary>
        /// Gets operations for Docker Engine h2c sessions.
        /// </summary>
        public ISessionOperations Sessions
        {
            get;
        }

        /// <summary>
        /// Releases resources held by the client.
        /// </summary>
        public void Dispose()
        {
            this.httpClient.Dispose();
        }

        /// <summary>
        /// Fills the buffer or reports that the peer closed, which is how a truncated response is
        /// caught.
        /// </summary>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership
        ///     of it.</param>
        /// <param name="buffer">The caller-owned receive buffer.</param>
        /// <param name="allowEndOfStream">Whether a clean end of stream is a result rather than
        ///     a truncated response.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static async Task<bool> ReadExactAsync(Stream stream, Memory<byte> buffer, bool allowEndOfStream, CancellationToken cancellationToken)
        {
            var offset = 0;
            while (offset < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    if (offset == 0 && allowEndOfStream)
                        return false;

                    throw new DockerConfigurationException("Docker API ended a multiplexed response before completing a frame.");
                }

                offset += read;
            }

            return true;
        }

        /// <summary>
        /// Samples the daemon's statistics endpoint and yields each sample as it arrives.
        /// </summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal IAsyncEnumerable<ContainerStatsSample> GetStatsSamplesAsync(
            string id,
            ContainerStatsParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            return ((ContainerOperations)this.Containers).GetStatsSamplesAsync(
                id,
                parameters,
                cancellationToken);
        }

        /// <summary>
        /// Sends one request and deserializes the response the Engine sends back.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        /// <typeparam name="TResponse">The response type this request deserializes into.</typeparam>
        internal async Task<TResponse> SendAsync<TResponse>(HttpMethod method, string path, CancellationToken cancellationToken)
        {
            return await this.SendAsync<TResponse>(method, path, null, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends one request with a query string and deserializes the response.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        /// <typeparam name="TResponse">The response type this request deserializes into.</typeparam>
        internal async Task<TResponse> SendAsync<TResponse>(
            HttpMethod method,
            string path,
            IEnumerable<KeyValuePair<string, string?>>? query,
            CancellationToken cancellationToken)
        {
            return await this.SendAsync<TResponse>(method, path, query, null, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends one request with a query string and deserializes the response.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="content">The file bytes the session serves over DiffCopy.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        /// <typeparam name="TResponse">The response type this request deserializes into.</typeparam>
        internal async Task<TResponse> SendAsync<TResponse>(
            HttpMethod method,
            string path,
            IEnumerable<KeyValuePair<string, string?>>? query,
            object? content,
            CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            request.Content = content is null ? null : JsonContent.Create(content);
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);

            var result = await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken).ConfigureAwait(false);
            return result ?? throw new DockerConfigurationException($"Docker API returned an empty response for '{path}'.");
        }

        /// <summary>
        /// Sends one request and returns null rather than throwing when the Engine answers 404.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        /// <typeparam name="TResponse">The response type this request deserializes into.</typeparam>
        internal async Task<TResponse?> SendOptionalAsync<TResponse>(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            CancellationToken cancellationToken)
            where TResponse : class
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            try
            {
                using var request = new HttpRequestMessage(
                    method,
                    DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
                using var response = await this.httpClient.SendAsync(
                    request,
                    cancellationToken).ConfigureAwait(false);
                await DockerApiException.ThrowIfErrorAsync(
                    response,
                    cancellationToken).ConfigureAwait(false);

                return await response.Content.ReadFromJsonAsync<TResponse>(
                    cancellationToken).ConfigureAwait(false)
                    ?? throw new DockerConfigurationException(
                        $"Docker API returned an empty response for '{path}'.");
            }
            catch (DockerApiException exception)
                when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
        }

        /// <summary>
        /// Sends one request and deserializes the response the Engine sends back.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task SendAsync(HttpMethod method, string path, CancellationToken cancellationToken)
        {
            await this.SendAsync(method, path, null, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends one request and deserializes the response the Engine sends back.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task SendAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends one request and deserializes the response the Engine sends back.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="content">The file bytes the session serves over DiffCopy.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task SendAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            object content,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(content);

            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query))
            {
                Content = JsonContent.Create(content),
            };
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends one request and deserializes the response the Engine sends back.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="content">The file bytes the session serves over DiffCopy.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task SendAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            HttpContent content,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(content);

            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query))
            {
                Content = content,
            };
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends one request and reports the Engine's state change, without a response body.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task<bool> SendForStateChangeAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return false;
            }

            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);
            return true;
        }

        /// <summary>
        /// Sends one request and yields each item the Engine's newline delimited stream carries.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="headers">The headers the build request carries, which is how the Engine
        ///     takes most of the build options.</param>
        /// <param name="content">The file bytes the session serves over DiffCopy.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        /// <typeparam name="TResponse">The response type this request deserializes into.</typeparam>
        internal async IAsyncEnumerable<TResponse> SendStreamAsync<TResponse>(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            IReadOnlyDictionary<string, string>? headers,
            HttpContent? content,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            request.Content = content;
            if (headers is not null)
            {
                foreach (var (name, value) in headers)
                    request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var reader = PipeReader.Create(stream);
            try
            {
                await foreach (var item in JsonSerializer.DeserializeAsyncEnumerable<TResponse>(reader, topLevelValues: true, cancellationToken: cancellationToken))
                {
                    yield return item ?? throw new DockerConfigurationException($"Docker API returned an empty streaming response item for '{path}'.");
                }
            }
            finally
            {
                await reader.CompleteAsync().ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Sends one request and yields the multiplexed log frames the response carries.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="content">The file bytes the session serves over DiffCopy.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async IAsyncEnumerable<ContainerLogFrame> SendMultiplexedStreamAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            object? content,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            request.Content = content is null ? null : JsonContent.Create(content);
            using var response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            byte[] header = new byte[8];
            byte[] payload = [];
            ContainerLogFrame frame = new();
            while (await ReadExactAsync(stream, header, allowEndOfStream: true, cancellationToken).ConfigureAwait(false))
            {
                if (header[4] > 127)
                    throw new DockerConfigurationException($"Docker API returned an oversized multiplexed response item for '{path}'.");

                var length = (header[4] << 24) | (header[5] << 16) | (header[6] << 8) | header[7];
                if (payload.Length < length)
                    payload = new byte[length];
                await ReadExactAsync(
                    stream,
                    payload.AsMemory(0, length),
                    allowEndOfStream: false,
                    cancellationToken).ConfigureAwait(false);
                frame.Reset((ContainerLogSource)header[0], payload.AsMemory(0, length));
                yield return frame;
            }
        }

        /// <summary>
        /// Sends one request and hands the caller the response body as a stream it owns.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="destination">The path inside the container the archive is written
        ///     to.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task SendRawStreamAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            Stream destination,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(destination);
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            using var response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await stream.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Opens a connection the Engine hijacks, such as an attach or an exec, and returns the
        /// duplex stream.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="content">The file bytes the session serves over DiffCopy.</param>
        /// <param name="multiplexed">Whether Docker prefixes the output with its multiplexed
        ///     frame headers.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task<DockerAttachment> OpenHijackedStreamAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?>? query,
            object? content,
            bool multiplexed,
            CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            var requestUri = DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query);
            var stream = await DockerTransport.ConnectSessionAsync(this.Options, cancellationToken).ConfigureAwait(false);
            try
            {
                var body = content is null ? [] : JsonSerializer.SerializeToUtf8Bytes(content);
                var proxyAuthorization = DockerTransport.GetForwardProxyAuthorization(this.Options);
                var request = new StringBuilder()
                    .Append(method.Method).Append(' ').Append(DockerTransport.UsesForwardProxy(this.Options) ? requestUri.AbsoluteUri : requestUri.PathAndQuery).Append(" HTTP/1.1\r\n")
                    .Append("Host: ").Append(this.httpClient.BaseAddress!.Authority).Append("\r\n")
                    .Append("Connection: Upgrade\r\nUpgrade: tcp\r\n");
                if (proxyAuthorization is not null)
                    request.Append("Proxy-Authorization: ").Append(proxyAuthorization).Append("\r\n");
                if (content is not null)
                    request.Append("Content-Type: application/json\r\n");
                request.Append("Content-Length: ").Append(body.Length).Append("\r\n\r\n");

                await stream.WriteAsync(Encoding.ASCII.GetBytes(request.ToString()), cancellationToken).ConfigureAwait(false);
                if (body.Length > 0)
                    await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

                var response = await ReadRawHeadersAsync(stream, "hijack", cancellationToken).ConfigureAwait(false);
                if (!response.StartsWith("HTTP/1.1 101", StringComparison.Ordinal) && !response.StartsWith("HTTP/1.1 200", StringComparison.Ordinal))
                    throw new DockerConfigurationException($"Docker Engine rejected the stream hijack: {response.Split("\r\n", 2)[0]}");

                return new DockerAttachment(stream, multiplexed);
            }
            catch
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// Opens a connection the Engine upgrades to a WebSocket, and returns the framed stream.
        /// </summary>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="multiplexed">Whether Docker prefixes the output with its multiplexed
        ///     frame headers.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task<DockerAttachment> OpenWebSocketStreamAsync(
            string path,
            IReadOnlyDictionary<string, string?>? query,
            bool multiplexed,
            CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            if (apiVersion < new Version(1, 42))
                throw new DockerConfigurationException("WebSocket container attachment requires Docker Engine API 1.42 or later for stream selection.");
            var requestUri = DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query);
            var stream = await DockerTransport.ConnectSessionAsync(this.Options, cancellationToken).ConfigureAwait(false);
            try
            {
                var keyBytes = RandomNumberGenerator.GetBytes(16);
                var key = Convert.ToBase64String(keyBytes);
                var proxyAuthorization = DockerTransport.GetForwardProxyAuthorization(this.Options);
                var request = new StringBuilder()
                    .Append("GET ").Append(DockerTransport.UsesForwardProxy(this.Options) ? requestUri.AbsoluteUri : requestUri.PathAndQuery).Append(" HTTP/1.1\r\n")
                    .Append("Host: ").Append(this.httpClient.BaseAddress!.Authority).Append("\r\n")
                    .Append("Connection: Upgrade\r\nUpgrade: websocket\r\n")
                    .Append("Sec-WebSocket-Version: 13\r\n")
                    .Append("Sec-WebSocket-Key: ").Append(key).Append("\r\n\r\n");
                if (proxyAuthorization is not null)
                    request.Insert(request.Length - 2, $"Proxy-Authorization: {proxyAuthorization}\r\n");
                await stream.WriteAsync(Encoding.ASCII.GetBytes(request.ToString()), cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

                var response = await ReadRawHeadersAsync(stream, "WebSocket attach", cancellationToken).ConfigureAwait(false);
                var expectedAccept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes($"{key}258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                if (!response.StartsWith("HTTP/1.1 101", StringComparison.Ordinal) ||
                    !HeaderContainsToken(response, "Upgrade", "websocket") ||
                    !HeaderContainsToken(response, "Connection", "Upgrade") ||
                    !string.Equals(HeaderValue(response, "Sec-WebSocket-Accept"), expectedAccept, StringComparison.Ordinal))
                    throw new DockerConfigurationException($"Docker Engine rejected the WebSocket attach: {response.Split("\r\n", 2)[0]}");

                return new DockerAttachment(new DockerWebSocketStream(stream), multiplexed);
            }
            catch
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// Reads a container's filesystem as a tar stream the caller owns.
        /// </summary>
        /// <param name="method">The HTTP method the Engine endpoint expects.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task<ContainerArchiveResponse> GetArchiveAsync(
            HttpMethod method,
            string path,
            IReadOnlyDictionary<string, string?> query,
            CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            var request = new HttpRequestMessage(method, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            var response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            try
            {
                await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);
                var stat = ReadArchiveStat(response);
                var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                return new ContainerArchiveResponse { Stat = stat, Stream = new DockerResponseStream(stream, request, response) };
            }
            catch
            {
                request.Dispose();
                response.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Sends one request and returns the response body as a stream the caller owns.
        /// </summary>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task<Stream> GetResponseStreamAsync(string path, CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            var request = new HttpRequestMessage(HttpMethod.Get, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path));
            var response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            try
            {
                await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);
                var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                return new DockerResponseStream(stream, request, response);
            }
            catch
            {
                request.Dispose();
                response.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Reads the stat the Engine reports for one path inside a container.
        /// </summary>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal async Task<ContainerPathStatResponse> GetArchiveStatAsync(string path, IReadOnlyDictionary<string, string?> query, CancellationToken cancellationToken)
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Head, DockerRequestUri.Build(this.httpClient.BaseAddress!, apiVersion, path, query));
            using var response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            await DockerApiException.ThrowIfErrorAsync(response, cancellationToken).ConfigureAwait(false);
            return ReadArchiveStat(response);
        }

        /// <summary>
        /// Opens a container exec or attach session and returns its duplex stream.
        /// </summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        /// <param name="path">The Engine upgrade endpoint.</param>
        /// <param name="headers">Validated session metadata headers.</param>
        internal async Task<Stream> OpenSessionAsync(CancellationToken cancellationToken, string path = "/session", string headers = "")
        {
            var apiVersion = await this.GetApiVersionAsync().ConfigureAwait(false);
            var stream = await DockerTransport.ConnectSessionAsync(this.Options, cancellationToken).ConfigureAwait(false);
            try
            {
                var host = this.Options.Endpoint.IsDefaultPort ? this.Options.Endpoint.Host : this.Options.Endpoint.Authority;
                var request = $"POST /v{apiVersion}{path} HTTP/1.1\r\nHost: {host}\r\nConnection: Upgrade\r\nUpgrade: h2c\r\n{headers}\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(request), cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

                var response = await ReadRawHeadersAsync(stream, "h2c session", cancellationToken).ConfigureAwait(false);
                if (!response.StartsWith("HTTP/1.1 101", StringComparison.Ordinal) ||
                    !response.Contains("Upgrade: h2c", StringComparison.OrdinalIgnoreCase))
                    throw new DockerConfigurationException($"Docker Engine rejected the h2c session upgrade: {response.Split("\r\n", 2)[0]}");

                return stream;
            }
            catch
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static ContainerPathStatResponse ReadArchiveStat(HttpResponseMessage response)
        {
            if (!response.Headers.TryGetValues("X-Docker-Container-Path-Stat", out var values))
                throw new DockerConfigurationException("Docker API did not return X-Docker-Container-Path-Stat for the archive response.");

            try
            {
                var encoded = values.Single();
                return JsonSerializer.Deserialize<ContainerPathStatResponse>(Convert.FromBase64String(encoded))
                    ?? throw new DockerConfigurationException("Docker API returned an empty archive path stat response.");
            }
            catch (FormatException exception)
            {
                throw new DockerConfigurationException($"Docker API returned an invalid archive path stat header: {exception.Message}");
            }
        }

        private static async Task<string> ReadRawHeadersAsync(Stream stream, string operation, CancellationToken cancellationToken)
        {
            var bytes = new List<byte>();
            var buffer = new byte[1];
            while (bytes.Count < 16384)
            {
                if (await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) == 0)
                    throw new DockerConfigurationException($"Docker Engine closed the connection before responding to the {operation}.");

                bytes.Add(buffer[0]);
                if (bytes.Count >= 4 && bytes[^4] == '\r' && bytes[^3] == '\n' && bytes[^2] == '\r' && bytes[^1] == '\n')
                    return Encoding.ASCII.GetString([.. bytes]);
            }

            throw new DockerConfigurationException($"Docker Engine returned oversized {operation} headers.");
        }

        private static string? HeaderValue(string headers, string name)
        {
            foreach (var line in headers.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1))
            {
                var separator = line.IndexOf(':');
                if (separator > 0 && string.Equals(line[..separator], name, StringComparison.OrdinalIgnoreCase))
                    return line[(separator + 1)..].Trim();
            }

            return null;
        }

        private static bool HeaderContainsToken(string headers, string name, string token)
        {
            foreach (var line in headers.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1))
            {
                var separator = line.IndexOf(':');
                if (separator > 0 && string.Equals(line[..separator], name, StringComparison.OrdinalIgnoreCase) &&
                    line[(separator + 1)..].Split(',').Any(value => string.Equals(value.Trim(), token, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }

            return false;
        }

        private Task<Version> GetApiVersionAsync()
        {
            return this.Options.ApiVersion is { } apiVersion
                ? Task.FromResult(apiVersion)
                : this.negotiatedApiVersion.Value;
        }

        private async Task<Version> NegotiateApiVersionAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, DockerRequestUri.Build(this.httpClient.BaseAddress!, null, "version"));
            using var response = await this.httpClient.SendAsync(request, CancellationToken.None).ConfigureAwait(false);
            await DockerApiException.ThrowIfErrorAsync(response, CancellationToken.None).ConfigureAwait(false);

            var version = await response.Content.ReadFromJsonAsync<DockerVersionResponse>(CancellationToken.None).ConfigureAwait(false)
                ?? throw new DockerConfigurationException("Docker API returned an empty version response.");
            if (!Version.TryParse(version.ApiVersion, out var daemonMaximum))
                throw new DockerConfigurationException($"Docker API returned an invalid version '{version.ApiVersion}'.");

            var selected = daemonMaximum < DockerEngineApiContract.MaximumVersion ? daemonMaximum : DockerEngineApiContract.MaximumVersion;
            if (version.MinimumApiVersion is { Length: > 0 } minimumText &&
                (!Version.TryParse(minimumText, out var daemonMinimum) || selected < daemonMinimum))
                throw new DockerConfigurationException($"Docker API has no mutually supported version (daemon range {version.MinimumApiVersion} to {version.ApiVersion}).");

            return selected;
        }
    }
}
