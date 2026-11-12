using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

using Neotales.Crypto;

namespace Neotales.Ssh.Tests
{
    public static class SshChannelWindowTests
    {
        // Critical window codec: excess in either direction must wait for a window adjust.
        [Fact]
        public static async Task Each_direction_adjusts_before_delivering_past_the_initial_window()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (leftStream, rightStream) = Pipe.Pair();
            using var leftTransport = new SshPacketTransport(leftStream);
            using var rightTransport = new SshPacketTransport(rightStream);
            const int window = 8;
            var opening = SshChannelMux.OpenAsync(leftTransport, window, cancellationToken);
            var accepting = SshChannelMux.AcceptAsync(rightTransport, window, cancellationToken);
            using var left = await opening;
            using var right = await accepting;
            left.Start(cancellationToken);
            right.Start(cancellationToken);

            await AssertAdjustBeforeExcessAsync(left, right, window, cancellationToken);
            await AssertAdjustBeforeExcessAsync(right, left, window, cancellationToken);
        }

        [Fact]
        public static async Task Client_and_server_exchange_bytes_on_one_channel()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var cancellationToken = deadline.Token;
            var hostPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            var clientPem = Ed25519PrivateKey.GeneratePrivateKeyPem();
            using var hostKey = SshPrivateKey.Parse(hostPem);
            using var clientKey = SshPrivateKey.Parse(clientPem);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var accepted = listener.AcceptTcpClientAsync(cancellationToken);
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
            using var server = await accepted;
            var seen = new StringBuilder();
            var serverTask = SshServer.ServeShellAsync(
                server.GetStream(),
                hostPem,
                "ssh-ed25519 " + Convert.ToBase64String(clientKey.PublicKeyBlob),
                async (session, token) =>
                {
                    while (await session.ReadAsync(token) is byte[] chunk)
                    {
                        seen.Append(Encoding.UTF8.GetString(chunk));
                        if (seen.ToString().Contains("ping"))
                            break;
                    }

                    await session.WriteAsync("pong"u8.ToArray(), token);
                },
                cancellationToken);
            string? reply = null;
            var exchanged = await SshClient.ExchangeSessionAsync(
                client.GetStream(),
                "ssh-ed25519 " + Convert.ToBase64String(hostKey.PublicKeyBlob),
                "user",
                clientPem,
                async (session, token) =>
                {
                    await session.WriteAsync("ping"u8.ToArray(), token);
                    var chunk = await session.ReadAsync(token);
                    reply = Encoding.UTF8.GetString(chunk ?? []);
                },
                cancellationToken);

            Assert.True(exchanged);
            Assert.Equal("ping", seen.ToString());
            Assert.Equal("pong", reply);
            Assert.True(await serverTask);
        }

        private static async Task AssertAdjustBeforeExcessAsync(
            SshChannelMux sender,
            SshChannelMux receiver,
            int window,
            CancellationToken cancellationToken)
        {
            var payload = new byte[window * 2];
            var writing = sender.WriteAsync(payload, cancellationToken);
            var first = await receiver.ReadAsync(cancellationToken);
            Assert.Equal(window, first!.Length);
            Assert.True(receiver.AdjustsSent >= 1);
            var excess = await receiver.ReadAsync(cancellationToken);
            Assert.Equal(window, excess!.Length);
            await writing;
        }
    }

    internal sealed class Pipe : Stream
    {
        private readonly Channel<byte[]> incoming = Channel.CreateUnbounded<byte[]>();
        private Pipe? peer;
        private byte[] pending = [];
        private int pendingOffset;

        private Pipe()
        {
        }

        public static (Pipe Left, Pipe Right) Pair()
        {
            var left = new Pipe();
            var right = new Pipe();
            left.peer = right;
            right.peer = left;
            return (left, right);
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return this.ReadChunkAsync(buffer, cancellationToken);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            this.WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return new ValueTask(this.peer!.incoming.Writer.WriteAsync(buffer.ToArray(), cancellationToken).AsTask());
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        private async ValueTask<int> ReadChunkAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            if (this.pendingOffset >= this.pending.Length)
            {
                if (!await this.incoming.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                    return 0;

                this.pending = await this.incoming.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                this.pendingOffset = 0;
            }

            var count = Math.Min(buffer.Length, this.pending.Length - this.pendingOffset);
            this.pending.AsSpan(this.pendingOffset, count).CopyTo(buffer.Span);
            this.pendingOffset += count;
            return count;
        }
    }
}
