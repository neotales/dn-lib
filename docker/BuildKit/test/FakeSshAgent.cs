using System.Net.Sockets;
using System.Text;

namespace Neotales.Docker.BuildKit.Tests
{

    /// <summary>
    /// A minimal SSH-agent-shaped endpoint. It is not a real ssh-agent, it just
    /// proves the session relays bytes both ways and that a Unix socket or a
    /// Windows named pipe is dialed.
    /// </summary>
    internal sealed class FakeSshAgent : IAsyncDisposable
    {
        private readonly Socket listener;

        private readonly CancellationTokenSource lifetime = new();

        private Socket? accepted;

        internal FakeSshAgent(string path)
        {
            this.Path = path;
            this.listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            this.listener.Bind(new UnixDomainSocketEndPoint(path));
            this.listener.Listen(1);
            _ = this.AcceptAsync();
        }

        internal string Path
        {
            get;
        }

        internal TaskCompletionSource Connected
        {
            get;
        } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Eof
        {
            get;
        } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal byte[] Received { get; private set; } = [];

        public async ValueTask DisposeAsync()
        {
            await this.lifetime.CancelAsync().ConfigureAwait(false);
            this.accepted?.Dispose();
            this.listener.Dispose();
            this.lifetime.Dispose();
        }

        internal static string NewSocketPath()
            => System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "neotales-agent-" + Guid.NewGuid().ToString("N") + ".sock");

        /// <summary>Writes bytes the session should forward to the daemon.</summary>
        /// <param name="bytes">Bytes to send to the session.</param>
        internal async Task SendAsync(byte[] bytes)
        {
            var connection = await this.WaitForConnectionAsync().ConfigureAwait(false);
            await connection.SendAsync(bytes, SocketFlags.None).ConfigureAwait(false);
        }

        /// <summary>Gets the bytes the session has relayed into the agent.</summary>
        internal string ReceivedText
            => Encoding.ASCII.GetString(this.Received);

        /// <summary>Closes the agent side so the session pump sees end of stream.</summary>
        internal void CloseClient()
            => this.accepted?.Shutdown(SocketShutdown.Both);

        /// <summary>Reads until the session half-closes the agent write side.</summary>
        /// <returns>The bytes the session relayed in.</returns>
        internal async Task<byte[]> ReadToEndAsync()
        {
            var connection = await this.WaitForConnectionAsync().ConfigureAwait(false);
            var buffer = new List<byte>();
            var chunk = new byte[4096];
            while (true)
            {
                var read = await connection.ReceiveAsync(chunk, SocketFlags.None).ConfigureAwait(false);
                if (read == 0)
                    break;

                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
            }

            this.Received = [.. buffer];
            this.Eof.TrySetResult();
            return this.Received;
        }

        private async Task<Socket> WaitForConnectionAsync()
        {
            while (this.accepted is null)
                await Task.Delay(10, this.lifetime.Token).ConfigureAwait(false);

            return this.accepted;
        }

        private async Task AcceptAsync()
        {
            try
            {
                this.accepted = await this.listener
                    .AcceptAsync(this.lifetime.Token)
                    .ConfigureAwait(false);
                this.Connected.TrySetResult();
                await this.EchoAsync(this.accepted).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
            }
            catch (SocketException)
            {
            }
            finally
            {
                // A real agent closes the connection when the peer half-closes, so
                // the session's agent-to-daemon direction ends.
                this.accepted?.Dispose();
            }
        }

        /// <summary>Echoes every byte so the test can assert a two-way relay.</summary>
        private async Task EchoAsync(Socket connection)
        {
            var chunk = new byte[4096];
            while (true)
            {
                var read = await connection.ReceiveAsync(chunk, SocketFlags.None).ConfigureAwait(false);
                if (read <= 0)
                    return;

                this.Received = [.. this.Received.AsSpan().ToArray().Concat(chunk.AsSpan(0, read).ToArray())];
                await connection
                    .SendAsync(chunk.AsMemory(0, read), SocketFlags.None)
                    .ConfigureAwait(false);
            }
        }
    }
}
