using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace Neotales.Ssh
{
    /// <summary>One remote TCP forward. Disposing it cancels the bind.</summary>
    public sealed class SshRemoteForward : IAsyncDisposable
    {
        private readonly SshPacketTransport transport;
        private readonly string bindAddress;
        private readonly uint boundPort;
        private readonly IPEndPoint localEndPoint;
        private readonly ConcurrentDictionary<uint, Forwarded> channels = new();
        private readonly SemaphoreSlim writeLock = new(1, 1);
        private readonly CancellationTokenSource stop = new();
        private readonly TaskCompletionSource<bool> cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Task reading;
        private uint nextChannel;
        private int disposed;

        private SshRemoteForward(
            SshPacketTransport transport,
            string bindAddress,
            uint boundPort,
            IPEndPoint localEndPoint,
            CancellationToken cancellationToken)
        {
            this.transport = transport;
            this.bindAddress = bindAddress;
            this.boundPort = boundPort;
            this.localEndPoint = localEndPoint;
            this.reading = this.ReadLoopAsync(cancellationToken);
        }

        /// <summary>Gets the port the server bound.</summary>
        public int BoundPort => checked((int)this.boundPort);

        /// <summary>Sends <c>cancel-tcpip-forward</c> and stops accepting connections.</summary>
        /// <returns>A task that completes after the cancel is written.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) != 0)
                return;

            try
            {
                await this.WriteAsync(SshForwardRequest.Cancel(this.bindAddress, this.boundPort), CancellationToken.None)
                    .ConfigureAwait(false);
                await this.cancelled.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The server may already have closed. The cancel was still attempted.
            }

            await this.stop.CancelAsync().ConfigureAwait(false);
            try
            {
                await this.reading.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }

            foreach (var channel in this.channels.Values)
                channel.Close();

            this.writeLock.Dispose();
            this.transport.Dispose();
            this.stop.Dispose();
        }

        /// <summary>Binds one remote port and accepts each <c>forwarded-tcpip</c> channel.</summary>
        /// <param name="transport">An authenticated transport.</param>
        /// <param name="bindAddress">The address the server should bind.</param>
        /// <param name="bindPort">The port to bind, or 0 to let the server choose.</param>
        /// <param name="localEndPoint">The local endpoint each connection is copied to.</param>
        /// <param name="cancellationToken">Cancels the bind.</param>
        /// <returns>The live forward, which owns <paramref name="transport"/>.</returns>
        internal static async Task<SshRemoteForward> BindAsync(
            SshPacketTransport transport,
            string bindAddress,
            uint bindPort,
            IPEndPoint localEndPoint,
            CancellationToken cancellationToken)
        {
            await transport.WriteAsync(SshForwardRequest.TcpIpForward(bindAddress, bindPort), cancellationToken)
                .ConfigureAwait(false);
            var bound = await ReadBindAsync(transport, bindPort, cancellationToken).ConfigureAwait(false);
            return new SshRemoteForward(transport, bindAddress, bound, localEndPoint, cancellationToken);
        }

        private static async Task<uint> ReadBindAsync(
            SshPacketTransport transport,
            uint requestedPort,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                var payload = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (payload.Length == 0)
                    throw new InvalidOperationException("SSH server closed before answering tcpip-forward.");
                if (payload[0] is 2 or 3 or 4 or 7 or 53)
                    continue;
                if (payload[0] == 80)
                {
                    var global = new SshBinaryReader(payload);
                    _ = global.ReadByte();
                    _ = global.ReadString();
                    if (global.ReadBoolean())
                        await transport.WriteAsync([82], cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (payload[0] == 1)
                    throw new InvalidOperationException(DisconnectMessage(payload));
                if (payload[0] == 82)
                    throw new InvalidOperationException("SSH server refused tcpip-forward.");
                if (payload[0] != 81)
                    throw new FormatException("Unexpected SSH reply to tcpip-forward: " + payload[0] + ".");
                if (payload.Length < 5)
                {
                    if (requestedPort == 0)
                        throw new FormatException("SSH server did not report the bound port.");

                    return requestedPort;
                }

                var reader = new SshBinaryReader(payload);
                _ = reader.ReadByte();
                return reader.ReadUInt32();
            }
        }

        private static byte[] OpenFailure(uint recipient, uint reason)
        {
            return SshBinaryWriter.Concat(
                [92],
                SshBinaryWriter.UInt32(recipient),
                SshBinaryWriter.UInt32(reason),
                SshBinaryWriter.String("SSH forwarded connection was refused."),
                SshBinaryWriter.String(string.Empty));
        }

        private static string DisconnectMessage(byte[] payload)
        {
            try
            {
                var reader = new SshBinaryReader(payload);
                _ = reader.ReadByte();
                _ = reader.ReadUInt32();
                var description = reader.ReadString();
                return string.IsNullOrWhiteSpace(description)
                    ? "SSH server disconnected while binding tcpip-forward."
                    : "SSH server refused tcpip-forward: " + description;
            }
            catch (FormatException)
            {
                return "SSH server disconnected while binding tcpip-forward.";
            }
        }

        private async Task ReadLoopAsync(CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.stop.Token);
            try
            {
                while (!linked.IsCancellationRequested)
                {
                    byte[] payload;
                    try
                    {
                        payload = await this.transport.ReadAsync(linked.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (IOException)
                    {
                        return;
                    }

                    if (payload.Length == 0 || payload[0] == 1)
                        return;
                    if (payload[0] is 2 or 3 or 4 or 7)
                        continue;
                    if (payload[0] is 81 or 82)
                    {
                        this.cancelled.TrySetResult(payload[0] == 81);
                        continue;
                    }

                    if (payload[0] == 80)
                    {
                        await this.RefuseGlobalAsync(payload).ConfigureAwait(false);
                        continue;
                    }

                    if (payload[0] == 90)
                    {
                        await this.AcceptForwardedAsync(payload).ConfigureAwait(false);
                        continue;
                    }

                    await this.DispatchAsync(payload).ConfigureAwait(false);
                }
            }
            finally
            {
                foreach (var channel in this.channels.Values)
                    channel.Complete();
            }
        }

        private async Task DispatchAsync(byte[] payload)
        {
            if (payload[0] is not (93 or 94 or 95 or 96 or 97) || payload.Length < 5)
                return;

            var recipient = new SshBinaryReader(payload[1..]).ReadUInt32();
            if (!this.channels.TryGetValue(recipient, out var channel))
                return;

            if (payload[0] == 93)
            {
                channel.Window.AddPeer(new SshBinaryReader(payload[5..]).ReadUInt32());
                return;
            }

            if (payload[0] == 94)
            {
                var data = new SshBinaryReader(payload[5..]).ReadStringBytes();
                channel.Window.Receive(data.Length);
                await channel.Incoming.Writer.WriteAsync(data).ConfigureAwait(false);
                return;
            }

            if (payload[0] is 96 or 97)
                channel.Complete();
        }

        private async Task AcceptForwardedAsync(byte[] payload)
        {
            var reader = new SshBinaryReader(payload);
            _ = reader.ReadByte();
            var type = reader.ReadString();
            var sender = reader.ReadUInt32();
            var peerWindow = reader.ReadUInt32();
            var maxPacket = reader.ReadUInt32();
            if (type != "forwarded-tcpip")
            {
                await this.WriteAsync(OpenFailure(sender, type == "direct-tcpip" ? 1u : 3u), CancellationToken.None)
                    .ConfigureAwait(false);
                return;
            }

            _ = reader.ReadString();
            _ = reader.ReadUInt32();
            _ = reader.ReadString();
            _ = reader.ReadUInt32();
            TcpClient? tcp = null;
            try
            {
                tcp = new TcpClient();
                await tcp.ConnectAsync(this.localEndPoint).ConfigureAwait(false);
            }
            catch (SocketException)
            {
                tcp?.Dispose();
                await this.WriteAsync(OpenFailure(sender, 2), CancellationToken.None).ConfigureAwait(false);
                return;
            }

            var ours = this.nextChannel++;
            var forwarded = new Forwarded(ours, sender, peerWindow, maxPacket, tcp);
            this.channels[ours] = forwarded;
            await this.WriteAsync(
                SshBinaryWriter.Concat(
                    [91],
                    SshBinaryWriter.UInt32(sender),
                    SshBinaryWriter.UInt32(ours),
                    SshBinaryWriter.UInt32(1 << 20),
                    SshBinaryWriter.UInt32(32768)),
                CancellationToken.None).ConfigureAwait(false);
            _ = this.CopyAsync(forwarded);
        }

        private async Task CopyAsync(Forwarded forwarded)
        {
            try
            {
                var outbound = this.CopyToChannelAsync(forwarded);
                while (await forwarded.Incoming.Reader.WaitToReadAsync().ConfigureAwait(false))
                {
                    var data = await forwarded.Incoming.Reader.ReadAsync().ConfigureAwait(false);
                    await forwarded.Tcp.GetStream().WriteAsync(data).ConfigureAwait(false);
                    await this.WriteAsync(
                        forwarded.Window.Consume(forwarded.PeerChannel, data.Length),
                        CancellationToken.None).ConfigureAwait(false);
                }

                await outbound.ConfigureAwait(false);
            }
            catch (Exception)
            {
                forwarded.Complete();
            }
        }

        private async Task CopyToChannelAsync(Forwarded forwarded)
        {
            var buffer = new byte[16 * 1024];
            try
            {
                while (true)
                {
                    var read = await forwarded.Tcp.GetStream().ReadAsync(buffer).ConfigureAwait(false);
                    if (read == 0)
                    {
                        await this.WriteAsync(
                            SshBinaryWriter.Concat([96], SshBinaryWriter.UInt32(forwarded.PeerChannel)),
                            CancellationToken.None).ConfigureAwait(false);
                        return;
                    }

                    var offset = 0;
                    while (offset < read)
                    {
                        var granted = await forwarded.Window.ReserveAsync(
                            Math.Min(read - offset, 16 * 1024),
                            CancellationToken.None).ConfigureAwait(false);
                        await this.WriteAsync(
                            SshBinaryWriter.Concat(
                                [94],
                                SshBinaryWriter.ChannelData(
                                    forwarded.PeerChannel,
                                    buffer.AsSpan(offset, granted))),
                            CancellationToken.None).ConfigureAwait(false);
                        offset += granted;
                    }
                }
            }
            catch (Exception)
            {
                forwarded.Complete();
            }
        }

        private async Task RefuseGlobalAsync(byte[] payload)
        {
            var reader = new SshBinaryReader(payload);
            _ = reader.ReadByte();
            _ = reader.ReadString();
            if (reader.ReadBoolean())
                await this.WriteAsync([82], CancellationToken.None).ConfigureAwait(false);
        }

        private async Task WriteAsync(byte[] packet, CancellationToken cancellationToken)
        {
            await this.writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await this.transport.WriteAsync(packet, cancellationToken).ConfigureAwait(false);
                await this.transport.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.writeLock.Release();
            }
        }

        private sealed class Forwarded
        {
            internal Forwarded(uint ours, uint peerChannel, uint peerWindow, uint maxPacket, TcpClient tcp)
            {
                _ = maxPacket;
                this.PeerChannel = peerChannel;
                this.Window = new SshChannelWindow(1 << 20, peerWindow);
                this.Tcp = tcp;
            }

            internal uint PeerChannel
            {
                get;
            }

            internal SshChannelWindow Window
            {
                get;
            }

            internal TcpClient Tcp
            {
                get;
            }

            internal Channel<byte[]> Incoming { get; } = Channel.CreateBounded<byte[]>(8);

            internal void Close()
            {
                this.Complete();
                this.Tcp.Dispose();
            }

            internal void Complete()
            {
                this.Incoming.Writer.TryComplete();
            }
        }
    }

    /// <summary>Encodes the one remote-forward request from RFC 4254 section 7.1.</summary>
    internal static class SshForwardRequest
    {
        /// <summary>Builds a <c>tcpip-forward</c> global request.</summary>
        /// <param name="address">The address the server should bind.</param>
        /// <param name="port">The port to bind, or 0 to let the server choose.</param>
        /// <returns>The request packet.</returns>
        internal static byte[] TcpIpForward(string address, uint port)
        {
            return Global("tcpip-forward", address, port);
        }

        /// <summary>Builds a <c>cancel-tcpip-forward</c> global request.</summary>
        /// <param name="address">The address that was bound.</param>
        /// <param name="port">The port that was bound.</param>
        /// <returns>The request packet.</returns>
        internal static byte[] Cancel(string address, uint port)
        {
            return Global("cancel-tcpip-forward", address, port);
        }

        private static byte[] Global(string name, string address, uint port)
        {
            return SshBinaryWriter.Concat(
                [80],
                SshBinaryWriter.String(name),
                [1],
                SshBinaryWriter.String(address),
                SshBinaryWriter.UInt32(port));
        }
    }
}
