using System.Threading.Channels;

namespace Neotales.Ssh
{
    /// <summary>
    /// Enforces one RFC 4254 channel window in both directions. The sender blocks
    /// when the peer window is exhausted. A window adjust is sent only after the
    /// local application consumes bytes, which is what lets the excess through.
    /// </summary>
    internal sealed class SshChannelWindow
    {
        private readonly object gate = new();
        private readonly uint localWindow;
        private uint localRemaining;
        private uint peerWindow;
        private TaskCompletionSource<bool> peerReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Initializes a new instance of the <see cref="SshChannelWindow"/> class.</summary>
        /// <param name="localWindow">The window this side advertises.</param>
        /// <param name="peerWindow">The window the peer advertised.</param>
        internal SshChannelWindow(uint localWindow, uint peerWindow)
        {
            if (localWindow == 0 || peerWindow == 0)
                throw new ArgumentOutOfRangeException(nameof(localWindow));

            this.localWindow = localWindow;
            this.localRemaining = localWindow;
            this.peerWindow = peerWindow;
        }

        /// <summary>Gets how many window-adjust messages this side has sent.</summary>
        internal int AdjustsSent
        {
            get;
            private set;
        }

        /// <summary>Accounts for bytes the peer sent. Does not replenish the window.</summary>
        /// <param name="count">The data length, which must fit in the remaining local window.</param>
        internal void Receive(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            lock (this.gate)
            {
                if ((uint)count > this.localRemaining)
                    throw new FormatException("SSH peer exceeded the channel window.");

                this.localRemaining -= (uint)count;
            }
        }

        /// <summary>Builds the window adjust for bytes the application has consumed.</summary>
        /// <param name="recipient">The peer channel.</param>
        /// <param name="count">The consumed length.</param>
        /// <returns>The CHANNEL_WINDOW_ADJUST packet.</returns>
        internal byte[] Consume(uint recipient, int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            lock (this.gate)
            {
                var sum = (ulong)this.localRemaining + (uint)count;
                this.localRemaining = sum > this.localWindow ? this.localWindow : (uint)sum;
                this.AdjustsSent++;
            }

            return SshBinaryWriter.Concat(
                [93],
                SshBinaryWriter.UInt32(recipient),
                SshBinaryWriter.UInt32((uint)count));
        }

        /// <summary>Adds a received window adjust to the peer window and wakes a blocked sender.</summary>
        /// <param name="bytes">The adjustment.</param>
        internal void AddPeer(uint bytes)
        {
            lock (this.gate)
            {
                var sum = (ulong)this.peerWindow + bytes;
                this.peerWindow = sum > uint.MaxValue ? uint.MaxValue : (uint)sum;
                this.peerReady.TrySetResult(true);
            }
        }

        /// <summary>Blocks until the peer window can take at least one byte, then reserves up to <paramref name="wanted"/>.</summary>
        /// <param name="wanted">The maximum number of bytes to reserve.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>The reserved length, which is never more than the peer window.</returns>
        internal async Task<int> ReserveAsync(int wanted, CancellationToken cancellationToken)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(wanted, 1);

            while (true)
            {
                Task wait;
                lock (this.gate)
                {
                    if (this.peerWindow > 0)
                    {
                        var granted = (int)Math.Min((uint)wanted, this.peerWindow);
                        this.peerWindow -= (uint)granted;
                        return granted;
                    }

                    if (this.peerReady.Task.IsCompleted)
                    {
                        this.peerReady = new TaskCompletionSource<bool>(
                            TaskCreationOptions.RunContinuationsAsynchronously);
                    }

                    wait = this.peerReady.Task;
                }

                await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>One session channel whose both directions share <see cref="SshChannelWindow"/>.</summary>
    internal sealed class SshChannelMux : IDisposable
    {
        private readonly SshPacketTransport transport;
        private readonly SshChannelWindow window;
        private readonly Channel<byte[]> incoming = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(32)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true,
        });

        private readonly SemaphoreSlim writeLock = new(1, 1);
        private readonly CancellationTokenSource stop = new();
        private readonly uint peerChannel;
        private readonly uint peerMaxPacket;
        private Task? reading;

        private SshChannelMux(
            SshPacketTransport transport,
            SshChannelWindow window,
            uint peerChannel,
            uint peerMaxPacket)
        {
            this.transport = transport;
            this.window = window;
            this.peerChannel = peerChannel;
            this.peerMaxPacket = peerMaxPacket;
        }

        /// <summary>Stops the read loop.</summary>
        public void Dispose()
        {
            this.incoming.Writer.TryComplete();
            this.stop.Cancel();
            this.writeLock.Dispose();
            this.stop.Dispose();
        }

        /// <summary>Starts reading data and window adjusts. Call after channel requests that must be read inline.</summary>
        /// <param name="cancellationToken">Cancels the loop.</param>
        internal void Start(CancellationToken cancellationToken)
        {
            this.reading ??= this.ReadLoopAsync(cancellationToken);
        }

        /// <summary>Gets how many window adjusts this side has sent.</summary>
        internal int AdjustsSent => this.window.AdjustsSent;

        /// <summary>Gets the peer channel id from the open or confirmation.</summary>
        internal uint PeerChannel => this.peerChannel;

        /// <summary>Opens a session channel and starts the shared read loop.</summary>
        /// <param name="transport">The transport, positioned after userauth success.</param>
        /// <param name="localWindow">The initial window to advertise.</param>
        /// <param name="cancellationToken">Cancels the open.</param>
        /// <returns>The open channel.</returns>
        internal static async Task<SshChannelMux> OpenAsync(
            SshPacketTransport transport,
            uint localWindow,
            CancellationToken cancellationToken)
        {
            await transport.WriteAsync(
                SshBinaryWriter.Concat(
                    [90],
                    SshBinaryWriter.String("session"),
                    SshBinaryWriter.UInt32(0),
                    SshBinaryWriter.UInt32(localWindow),
                    SshBinaryWriter.UInt32(32768)),
                cancellationToken).ConfigureAwait(false);
            var confirmation = new SshBinaryReader(await transport.ReadAsync(cancellationToken).ConfigureAwait(false));
            if (confirmation.ReadByte() != 91 || confirmation.ReadUInt32() != 0)
                throw new FormatException("SSH channel confirmation is invalid.");

            var peerChannel = confirmation.ReadUInt32();
            var peerWindow = confirmation.ReadUInt32();
            var peerMaxPacket = confirmation.ReadUInt32();
            return new SshChannelMux(
                transport,
                new SshChannelWindow(localWindow, peerWindow),
                peerChannel,
                peerMaxPacket);
        }

        /// <summary>Accepts one session channel and starts the shared read loop.</summary>
        /// <param name="transport">The transport, positioned at the peer's channel open.</param>
        /// <param name="localWindow">The initial window to advertise.</param>
        /// <param name="cancellationToken">Cancels the accept.</param>
        /// <returns>The accepted channel.</returns>
        internal static async Task<SshChannelMux> AcceptAsync(
            SshPacketTransport transport,
            uint localWindow,
            CancellationToken cancellationToken)
        {
            var open = new SshBinaryReader(await transport.ReadAsync(cancellationToken).ConfigureAwait(false));
            if (open.ReadByte() != 90 || open.ReadString() != "session")
                throw new FormatException("SSH channel open is not a session.");

            var peerChannel = open.ReadUInt32();
            var peerWindow = open.ReadUInt32();
            var peerMaxPacket = open.ReadUInt32();
            await transport.WriteAsync(
                SshBinaryWriter.Concat(
                    [91],
                    SshBinaryWriter.UInt32(peerChannel),
                    SshBinaryWriter.UInt32(0),
                    SshBinaryWriter.UInt32(localWindow),
                    SshBinaryWriter.UInt32(32768)),
                cancellationToken).ConfigureAwait(false);
            return new SshChannelMux(
                transport,
                new SshChannelWindow(localWindow, peerWindow),
                peerChannel,
                peerMaxPacket);
        }

        /// <summary>Sends bytes, blocking when the peer window is exhausted.</summary>
        /// <param name="data">The bytes to send.</param>
        /// <param name="cancellationToken">Cancels the send.</param>
        /// <returns>A task that completes after every byte has been reserved and written.</returns>
        internal async Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            var offset = 0;
            while (offset < data.Length)
            {
                var wanted = Math.Min(data.Length - offset, this.ChunkSize());
                var granted = await this.window.ReserveAsync(wanted, cancellationToken).ConfigureAwait(false);
                await this.WritePacketAsync(
                    SshBinaryWriter.Concat(
                        [94],
                        SshBinaryWriter.ChannelData(this.peerChannel, data.Span.Slice(offset, granted))),
                    cancellationToken).ConfigureAwait(false);
                offset += granted;
            }
        }

        /// <summary>Reads the next chunk and sends the window adjust before returning it.</summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The chunk, or null at EOF.</returns>
        internal async Task<byte[]?> ReadAsync(CancellationToken cancellationToken)
        {
            if (!await this.incoming.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            var data = await this.incoming.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (data.Length > 0)
            {
                await this.WritePacketAsync(
                    this.window.Consume(this.peerChannel, data.Length),
                    cancellationToken).ConfigureAwait(false);
            }

            return data;
        }

        private async Task ReadLoopAsync(CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.stop.Token);
            try
            {
                while (!linked.IsCancellationRequested)
                {
                    var payload = await this.transport.ReadAsync(linked.Token).ConfigureAwait(false);
                    if (payload.Length == 0)
                        return;
                    if (payload[0] is 2 or 3 or 4 or 7 or 98 or 99 or 100)
                        continue;
                    if (payload[0] == 93)
                    {
                        var reader = new SshBinaryReader(payload);
                        _ = reader.ReadByte();
                        _ = reader.ReadUInt32();
                        this.window.AddPeer(reader.ReadUInt32());
                        continue;
                    }

                    if (payload[0] == 94)
                    {
                        var reader = new SshBinaryReader(payload);
                        _ = reader.ReadByte();
                        _ = reader.ReadUInt32();
                        var data = reader.ReadStringBytes();
                        this.window.Receive(data.Length);
                        await this.incoming.Writer.WriteAsync(data, linked.Token).ConfigureAwait(false);
                        continue;
                    }

                    if (payload[0] is 96 or 97 or 1)
                        return;
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                this.incoming.Writer.TryComplete();
            }
        }

        private int ChunkSize()
        {
            var limit = this.peerMaxPacket > 64 ? (int)Math.Min(this.peerMaxPacket - 64, 16384) : 16;
            return Math.Max(1, limit);
        }

        private async Task WritePacketAsync(byte[] packet, CancellationToken cancellationToken)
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
    }
}
