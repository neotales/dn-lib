using System.IO.Pipes;
using System.Net.Sockets;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// The agent side of one relayed SSH mount: a real agent socket the host runs,
    /// relayed rather than terminated, so the key material never passes through this
    /// process.
    /// </summary>
    internal interface IBuildKitSshAgent : IAsyncDisposable
    {
        /// <summary>Ends the write side so the agent sees end of input.</summary>
        void CloseWrite();

        /// <summary>Reads agent output for the pump that forwards it to buildkitd.</summary>
        /// <param name="buffer">The caller-owned receive buffer.</param>
        /// <returns>The bytes read, or zero at end of stream.</returns>
        Task<int> ReadAsync(Memory<byte> buffer);

        /// <summary>Copies daemon bytes to the agent.</summary>
        /// <param name="bytes">Bytes from a <c>BytesMessage</c>.</param>
        /// <returns>A task that completes when the agent accepted the bytes.</returns>
        Task WriteAsync(ReadOnlyMemory<byte> bytes);
    }

    /// <summary>
    /// Dials the SSH agent socket for one session mount. Upstream relays these
    /// sockets, so this client does the same instead of terminating the agent
    /// protocol.
    /// </summary>
    internal sealed class BuildKitSshAgent : IBuildKitSshAgent
    {
        /// <summary>The copy chunk upstream uses between the agent and the session.</summary>
        public const int ChunkSize = 32 * 1024;

        private readonly Stream connection;

        private readonly SemaphoreSlim socketGate = new(1, 1);

        private readonly CancellationToken cancellationToken;

        private readonly Socket? socket;

        private int disposed;

        private BuildKitSshAgent(
            Stream connection,
            Socket? socket,
            CancellationToken cancellationToken)
        {
            this.connection = connection;
            this.socket = socket;
            this.cancellationToken = cancellationToken;
        }

        /// <summary>Closes both sides of the agent connection.</summary>
        /// <returns>A task that completes when the connection is closed.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) != 0)
                return;

            await this.connection.DisposeAsync().ConfigureAwait(false);
        }

        /// <summary>Closes the write side so the agent sees end of input.</summary>
        public void CloseWrite()
        {
            if (this.socket is not null)
                this.socket.Shutdown(SocketShutdown.Send);
            else
                this.connection.Dispose();
        }

        /// <summary>Reads agent output for the pump that forwards it to buildkitd.</summary>
        /// <param name="buffer">The caller-owned receive buffer.</param>
        /// <returns>The bytes read, or zero at end of stream.</returns>
        public async Task<int> ReadAsync(Memory<byte> buffer)
            => await this.connection.ReadAsync(buffer, this.cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Copies daemon bytes to the agent. Upstream closes only the write side of
        /// the agent connection when the daemon half-closes its stream.
        /// </summary>
        /// <param name="bytes">Bytes from a <c>BytesMessage</c>.</param>
        /// <returns>A task that completes when the agent accepted the bytes.</returns>
        public async Task WriteAsync(ReadOnlyMemory<byte> bytes)
        {
            await this.socketGate.WaitAsync(this.cancellationToken).ConfigureAwait(false);
            try
            {
                await this.connection.WriteAsync(bytes, this.cancellationToken).ConfigureAwait(false);
                await this.connection.FlushAsync(this.cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.socketGate.Release();
            }
        }

        /// <summary>
        /// Opens the agent. A Unix socket path is used on Unix and a Windows named
        /// pipe path is used on Windows, matching the upstream provider.
        /// </summary>
        /// <param name="path">The agent socket or pipe path.</param>
        /// <param name="cancellationToken">Cancels the dial.</param>
        /// <returns>The connected agent.</returns>
        internal static async Task<BuildKitSshAgent> DialAsync(
            string path,
            CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (IsWindowsPipe(path))
            {
                var pipe = new NamedPipeClientStream(".", path, PipeDirection.InOut, PipeOptions.Asynchronous);
                try
                {
                    await pipe.ConnectAsync(cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    await pipe.DisposeAsync().ConfigureAwait(false);
                    throw;
                }

                return new BuildKitSshAgent(pipe, socket: null, cancellationToken);
            }

            if (OperatingSystem.IsWindows())
            {
                throw new BuildKitConfigurationException(
                    $"BuildKit SSH agent path '{path}' is not a Windows named pipe.");
            }

            var unix = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await unix.ConnectAsync(new UnixDomainSocketEndPoint(path), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch
            {
                unix.Dispose();
                throw;
            }

            return new BuildKitSshAgent(
                new NetworkStream(unix, ownsSocket: true),
                unix,
                cancellationToken);
        }

        private static bool IsWindowsPipe(string path)
        {
            if (!OperatingSystem.IsWindows())
                return false;

            return path.StartsWith(@"\\.\pipe\", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(@"\\.\", StringComparison.OrdinalIgnoreCase);
        }
    }
}
