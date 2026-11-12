using System.Net;
using System.Net.Sockets;

namespace Neotales.Docker.BuildKit
{

    /// <summary>Dials an explicit buildkitd or the default Engine docker driver.</summary>
    public sealed class BuildKitClient : IDisposable, IAsyncDisposable
    {
        private readonly BuildKitEndpoint endpoint;

        private readonly HttpClient httpClient;

        private readonly Func<CancellationToken, ValueTask<Stream>> dialer;

        private readonly CancellationTokenSource lifetime = new();

        private readonly List<BuildKitSession> sessions = [];

        private readonly Lock gate = new();

        private DockerClient? engine;

        private int disposed;

        static BuildKitClient()
        {
            AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
        }

        private BuildKitClient(
            BuildKitEndpoint endpoint,
            HttpClient httpClient,
            Func<CancellationToken, ValueTask<Stream>> dialer)
        {
            this.endpoint = endpoint;
            this.httpClient = httpClient;
            this.dialer = dialer;
        }

        /// <summary>Gets the buildkitd address, or the synthetic docker:// authority for the Engine driver.</summary>
        public BuildKitEndpoint Endpoint
            => this.endpoint;

        /// <summary>Creates a client. The TCP or Unix connection opens on the first call.</summary>
        /// <param name="endpoint">An explicit buildkitd endpoint.</param>
        /// <returns>The client.</returns>
        public static BuildKitClient Connect(BuildKitEndpoint endpoint)
        {
            ArgumentNullException.ThrowIfNull(endpoint);
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(5),
                UseProxy = false,
            };
            Func<CancellationToken, ValueTask<Stream>> dialer;
            if (endpoint.UnixSocketPath is not null)
            {
                var path = endpoint.UnixSocketPath;
                dialer = (cancellationToken) => ConnectUnixAsync(path, cancellationToken);
            }
            else
            {
                var target = endpoint.HttpTarget;
                dialer = (cancellationToken) => ConnectTcpAsync(target, cancellationToken);
            }

            handler.ConnectCallback = (_, token) => dialer(token);

            var httpClient = new HttpClient(handler, disposeHandler: true)
            {
                DefaultRequestVersion = HttpVersion.Version20,
                DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Timeout = Timeout.InfiniteTimeSpan,
            };
            return new BuildKitClient(endpoint, httpClient, dialer);
        }

        /// <summary>Creates a client on the default Engine docker driver. The caller retains ownership of the Engine client.</summary>
        /// <param name="client">The Engine whose embedded BuildKit is used.</param>
        /// <returns>A disposable BuildKit client. Connections open lazily.</returns>
        public static BuildKitClient ConnectDocker(DockerClient client)
        {
            ArgumentNullException.ThrowIfNull(client);
            return ConnectStream(token => new ValueTask<Stream>(client.Sessions.OpenBuildKitAsync(token)), client);
        }

        /// <summary>Creates a control client on upgraded Engine streams. Each dial must return a fresh caller-transferred stream.</summary>
        /// <param name="dialer">Opens an HTTP/2 control stream after the Engine h2c upgrade.</param>
        /// <param name="engine">The Engine used for callback sessions; owned by the caller.</param>
        /// <returns>A client that disposes streams it opens, but not the Engine.</returns>
        public static BuildKitClient ConnectStream(Func<CancellationToken, ValueTask<Stream>> dialer, DockerClient engine)
        {
            ArgumentNullException.ThrowIfNull(dialer);
            ArgumentNullException.ThrowIfNull(engine);
            var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                ConnectCallback = (_, token) => dialer(token),
            };
            return new BuildKitClient(
                BuildKitEndpoint.DockerDriver,
                new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan },
                dialer)
            {
                engine = engine,
            };
        }

        /// <summary>Calls <c>Control.Info</c> and returns the daemon version.</summary>
        /// <param name="cancellationToken">Cancels the probe.</param>
        /// <returns>The reported BuildKit package, version, and revision.</returns>
        public async Task<BuildKitCapability> ProbeAsync(CancellationToken cancellationToken = default)
        {
            this.ThrowIfDisposed();
            using var request = this.CreateRequest(GrpcFrames.InfoPath, new ByteArrayContent(GrpcFrames.Empty.ToArray()));
            HttpResponseMessage response;
            try
            {
                response = await this.httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new BuildKitException(
                    $"BuildKit at '{this.endpoint.Address}' did not answer a capability probe.",
                    exception);
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new BuildKitException(
                        $"BuildKit capability probe returned HTTP {(int)response.StatusCode}.");
                }

                var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                var status = GrpcFrames.Status(response);
                if (status is not null && status != "0")
                {
                    throw new BuildKitException(
                        $"BuildKit capability probe failed with grpc-status {status}{GrpcFrames.StatusDetail(response)}.");
                }

                return BuildKitInfo.Read(GrpcFrames.DecodeMessage(body));
            }
        }

        /// <summary>
        /// Opens a <c>Control.Session</c> on this buildkitd.
        /// </summary>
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
        public Task<BuildKitSession> OpenSessionAsync(
            BuildKitSessionOptions? options = null,
            CancellationToken cancellationToken = default)
            => this.OpenSessionCoreAsync(options ?? new BuildKitSessionOptions(), cancellationToken);

        /// <summary>
        /// Solves a Dockerfile already served by <paramref name="session"/>.
        /// </summary>
        /// <remarks>The docker driver defaults to the moby exporter, loading the result into its Engine. Standalone buildkitd has no default exporter. Cache/attestation support depends on the daemon image store.</remarks>
        /// <param name="session">
        /// The open BuildKit session the call belongs to.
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
        public async Task<BuildKitSolveResult> SolveDockerfileAsync(
            BuildKitSession session,
            BuildKitSolveOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(session);
            this.ThrowIfDisposed();
            if (this.engine is not null && (options?.UseDefaultExporter ?? true) && (options?.ImageExports.Count ?? 0) == 0)
            {
                options = (options ?? new BuildKitSolveOptions()) with
                {
                    ImageExports = [new BuildKitImageExport("moby", new Dictionary<string, string>())],
                };
            }

            if (!session.HasLocalFiles)
            {
                throw new BuildKitConfigurationException(
                    "Open the BuildKit session with a Dockerfile before solving.");
            }

            if (session.Completion.IsCompleted)
                throw new BuildKitException("BuildKit session is closed.");

            if (NeedsExportCapture(options) && !session.CapturesExports)
            {
                throw new BuildKitConfigurationException(
                    "Open the BuildKit session with an export capture before requesting " +
                    "a docker, oci, or tar exporter.");
            }

            var reference = options?.Reference;
            if (string.IsNullOrWhiteSpace(reference))
                reference = Guid.NewGuid().ToString("N");

            var payload = BuildKitSolve.Dockerfile(reference, session.Id, options);
            using var request = this.CreateRequest(
                GrpcFrames.SolvePath,
                new ByteArrayContent(GrpcFrames.EncodeMessage(payload)));
            HttpResponseMessage response;
            try
            {
                response = await this.httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new BuildKitException(
                    $"BuildKit at '{this.endpoint.Address}' did not accept a Dockerfile solve.",
                    exception);
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new BuildKitException(
                        $"BuildKit Dockerfile solve returned HTTP {(int)response.StatusCode}.");
                }

                var body = await response.Content.ReadAsByteArrayAsync(cancellationToken)
                    .ConfigureAwait(false);
                var status = GrpcFrames.Status(response);
                if (status is not null && status != "0")
                {
                    throw new BuildKitException(
                        $"BuildKit Dockerfile solve failed with grpc-status {status}{GrpcFrames.StatusDetail(response)}.");
                }

                var responseMap = body.Length == 0
                    ? new Dictionary<string, string>(StringComparer.Ordinal)
                    : BuildKitSolve.ReadResponse(GrpcFrames.DecodeMessage(body));
                return new BuildKitSolveResult(reference, responseMap, options?.Platforms);
            }

            static bool NeedsExportCapture(BuildKitSolveOptions? options)
            {
                if (options is null)
                    return false;

                foreach (var export in options.ImageExports)
                {
                    if (BuildKitImageExport.RequiresSessionCapture(export.Type))
                        return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Reads <c>Control.Status</c> for a solve reference until the stream ends.
        /// </summary>
        /// <param name="reference">The solve reference.</param>
        /// <param name="cancellationToken">Cancels the status stream.</param>
        /// <returns>Vertex, status, and log updates.</returns>
        public async IAsyncEnumerable<BuildKitStatusUpdate> WatchStatusAsync(
            string reference,
            [System.Runtime.CompilerServices.EnumeratorCancellation]
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reference);
            this.ThrowIfDisposed();
            var requestMessage = new List<byte>();
            Protobuf.AppendString(requestMessage, 1, reference);
            using var request = this.CreateRequest(
                GrpcFrames.StatusPath,
                new ByteArrayContent(GrpcFrames.EncodeMessage([.. requestMessage])));
            HttpResponseMessage response;
            try
            {
                response = await this.httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new BuildKitException(
                    $"BuildKit at '{this.endpoint.Address}' did not open a status stream.",
                    exception);
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new BuildKitException(
                        $"BuildKit status stream returned HTTP {(int)response.StatusCode}.");
                }

                var stream = await response.Content.ReadAsStreamAsync(cancellationToken)
                    .ConfigureAwait(false);
                while (true)
                {
                    var message = await GrpcFrames.ReadMessageAsync(stream, cancellationToken)
                        .ConfigureAwait(false);
                    if (message is null)
                        break;

                    foreach (var update in BuildKitStatus.Parse(message))
                        yield return update;
                }

                var status = GrpcFrames.Status(response);
                if (status is null)
                {
                    throw new BuildKitException(
                        "BuildKit status stream ended without a grpc-status trailer.");
                }

                if (status != "0")
                {
                    var detail = GrpcFrames.StatusDetail(response);
                    throw new BuildKitException(
                        $"BuildKit status stream failed with grpc-status {status}{detail}.");
                }
            }
        }

        /// <summary>Cancels open sessions and closes the connection.</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) != 0)
                return;

            this.lifetime.Cancel();
            this.httpClient.Dispose();
            this.lifetime.Dispose();
        }

        /// <summary>Cancels open sessions and closes the connection.</summary>
        /// <returns>A task that completes when tracked sessions have closed.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) != 0)
                return;

            await this.lifetime.CancelAsync().ConfigureAwait(false);
            foreach (var session in this.Snapshot())
                await session.DisposeAsync().ConfigureAwait(false);

            this.httpClient.Dispose();
            this.lifetime.Dispose();
        }

        /// <inheritdoc />
        public override string ToString()
            => $"BuildKit {this.endpoint.Address}";

        /// <summary>
        /// Lists the session methods this client serves. buildkitd matches one
        /// method URL per header field, so each entry becomes its own field.
        /// </summary>
        /// <param name="options">The session options.</param>
        /// <returns>The method URLs in the order they should be advertised.</returns>
        private static List<string> SessionMethods(BuildKitSessionOptions options)
        {
            var methods = new List<string>(5);
            if (options.Files is not null)
                methods.Add(GrpcFrames.FileSyncDiffCopyPath);

            if (options.ExportCapture is not null)
                methods.Add(GrpcFrames.FileSendDiffCopyPath);

            if (options.Secrets.Count > 0)
                methods.Add(GrpcFrames.SecretsGetPath);

            if (options.SshMounts.Count > 0)
            {
                methods.Add(GrpcFrames.SshCheckAgentPath);
                methods.Add(GrpcFrames.SshForwardAgentPath);
            }

            return methods;
        }

        private static async ValueTask<Stream> ConnectUnixAsync(string socketPath, CancellationToken cancellationToken)
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), cancellationToken)
                    .ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private static async ValueTask<Stream> ConnectTcpAsync(Uri target, CancellationToken cancellationToken)
        {
            var client = new TcpClient();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                await client.ConnectAsync(target.Host, target.Port, timeout.Token).ConfigureAwait(false);
                client.NoDelay = true;
                return new NetworkStream(client.Client, ownsSocket: true);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        private async Task<BuildKitSession> OpenSessionCoreAsync(
            BuildKitSessionOptions options,
            CancellationToken cancellationToken)
        {
            this.ThrowIfDisposed();
            var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.lifetime.Token);
            var id = Guid.NewGuid().ToString("N");
            var methods = SessionMethods(options);
            if (this.engine is not null)
            {
                Stream stream;
                try
                {
                    stream = await this.engine.Sessions.OpenBuildKitSessionAsync(id, methods, linked.Token).ConfigureAwait(false);
                }
                catch
                {
                    linked.Dispose();
                    throw;
                }

                var callbackLoop = new BuildKitSessionLoop(stream, stream, options, linked.Token, rawStream: true);
                var callbackSession = new BuildKitSession(id, options, linked, stream, callbackLoop);
                callbackLoop.Start();
                try
                {
                    this.Track(callbackSession);
                    await callbackSession.Ready.WaitAsync(linked.Token).ConfigureAwait(false);
                    return callbackSession;
                }
                catch
                {
                    await callbackSession.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }

            BuildKitSessionTransport transport;
            try
            {
                transport = await BuildKitSessionTransport.ConnectAsync(
                    this.dialer,
                    this.endpoint.HttpTarget.Authority,
                    GrpcFrames.SessionPath,
                    id,
                    Guid.NewGuid().ToString("N"),
                    methods,
                    linked.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                linked.Dispose();
                throw new BuildKitException(
                    $"BuildKit at '{this.endpoint.Address}' did not open a session.",
                    exception);
            }

            int status;
            try
            {
                status = await transport.ResponseStatus.WaitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (Exception) when (linked.IsCancellationRequested)
            {
                CancellationToken canceledToken = linked.Token;
                await transport.DisposeAsync().ConfigureAwait(false);
                linked.Dispose();
                throw new OperationCanceledException(canceledToken);
            }
            catch
            {
                await transport.DisposeAsync().ConfigureAwait(false);
                linked.Dispose();
                throw;
            }

            if (status != 200)
            {
                await transport.DisposeAsync().ConfigureAwait(false);
                linked.Dispose();
                throw new BuildKitException($"BuildKit session returned HTTP {status}.");
            }

            var loop = new BuildKitSessionLoop(
                transport.RequestBody,
                transport.ResponseBody,
                options,
                linked.Token);
            var session = new BuildKitSession(id, options, linked, transport, loop);
            loop.Start();
            try
            {
                this.Track(session);
                await session.Ready.WaitAsync(linked.Token).ConfigureAwait(false);
            }
            catch
            {
                await session.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            return session;
        }

        private HttpRequestMessage CreateRequest(string path, HttpContent content)
        {
            content.Headers.TryAddWithoutValidation("Content-Type", "application/grpc");
            var request = new HttpRequestMessage(HttpMethod.Post, this.endpoint.CreateUri(path))
            {
                Content = content,
                Version = HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            };
            request.Headers.TryAddWithoutValidation("TE", "trailers");
            return request;
        }

        private void Track(BuildKitSession session)
        {
            lock (this.gate)
            {
                ObjectDisposedException.ThrowIf(this.disposed != 0, this);
                this.sessions.Add(session);
            }
        }

        private BuildKitSession[] Snapshot()
        {
            lock (this.gate)
                return [.. this.sessions];
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref this.disposed) != 0, this);
        }
    }
}
