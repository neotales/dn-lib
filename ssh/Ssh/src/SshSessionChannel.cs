using System.Net.Sockets;
using System.Threading.Channels;

namespace Neotales.Ssh
{
    /// <summary>
    /// Decides session requests and records the PTY. Exec, subsystem, TCP forwarding,
    /// and agent requests are refused; anything else uses the deny policy.
    /// </summary>
    internal static class SshSessionProtocol
    {
        /// <summary>Gets whether this ticket accepts the request or channel type.</summary>
        /// <param name="type">The SSH request or channel type.</param>
        /// <param name="shellAllowed">Whether the app supplied a shell callback.</param>
        /// <returns><see langword="true"/> for a PTY, a window change, or an allowed shell.</returns>
        internal static bool IsAccepted(string type, bool shellAllowed)
        {
            if (type is "pty-req" or "window-change")
                return true;

            return type == "shell" && shellAllowed;
        }

        /// <summary>Builds a channel success or failure reply.</summary>
        /// <param name="recipient">The peer channel.</param>
        /// <param name="accepted">Whether the request is accepted.</param>
        /// <returns>The reply packet.</returns>
        internal static byte[] RequestReply(uint recipient, bool accepted)
        {
            return SshBinaryWriter.Concat(
                [accepted ? (byte)99 : (byte)100],
                SshBinaryWriter.UInt32(recipient));
        }

        /// <summary>Decodes a pty-req body through <see cref="SshTerminalOptions"/>.</summary>
        /// <param name="reader">A reader positioned at the terminal type.</param>
        /// <returns>The decoded terminal.</returns>
        internal static SshTerminalOptions DecodePty(SshBinaryReader reader)
        {
            var terminalType = reader.ReadString();
            var columns = Cell(reader.ReadUInt32(), "columns");
            var rows = Cell(reader.ReadUInt32(), "rows");
            var width = Pixels(reader.ReadUInt32(), "width");
            var height = Pixels(reader.ReadUInt32(), "height");
            var modes = SshTerminalOptions.DecodeTerminalModes(reader);
            return new SshTerminalOptions(terminalType, columns, rows, width, height, modes);
        }

        /// <summary>Applies a window-change body, preserving the terminal type and modes.</summary>
        /// <param name="current">The terminal recorded by pty-req, if one arrived.</param>
        /// <param name="reader">A reader positioned at the new columns.</param>
        /// <returns>The updated terminal.</returns>
        internal static SshTerminalOptions Resize(SshTerminalOptions? current, SshBinaryReader reader)
        {
            return new SshTerminalOptions(
                current?.TerminalType ?? "xterm-256color",
                Cell(reader.ReadUInt32(), "columns"),
                Cell(reader.ReadUInt32(), "rows"),
                Pixels(reader.ReadUInt32(), "width"),
                Pixels(reader.ReadUInt32(), "height"),
                current?.Modes);
        }

        private static int Cell(uint value, string name)
        {
            // A pipe has no winsize, so OpenSSH sends zero. The terminal type
            // rejects zero; record that as its own 80 by 24 default.
            if (value == 0)
                return name == "columns" ? 80 : 24;
            if (value > int.MaxValue)
                throw new FormatException($"SSH terminal {name} is invalid.");

            return (int)value;
        }

        private static int Pixels(uint value, string name)
        {
            if (value > int.MaxValue)
                throw new FormatException($"SSH terminal {name} is invalid.");

            return (int)value;
        }
    }

    /// <summary>Owns one session channel and the byte queue for its shell callback.</summary>
    internal sealed class SshShellServer : IDisposable
    {
        private readonly SshPacketTransport transport;
        private readonly Channel<byte[]> incoming = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(32)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true,
        });

        private readonly TaskCompletionSource<bool> shellAccepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly SemaphoreSlim writeLock = new(1, 1);
        private readonly object windowGate = new();
        private readonly SshShellSession session;
        private TaskCompletionSource windowReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private uint peerChannel;
        private uint peerWindow;
        private uint peerMaxPacket;
        private bool open;
        private bool shellStarted;
        private bool peerClosed;

        private SshShellServer(SshPacketTransport transport)
        {
            this.transport = transport;
            this.session = new SshShellSession(this);
        }

        /// <summary>Releases the write lock.</summary>
        public void Dispose()
        {
            this.writeLock.Dispose();
        }

        /// <summary>Runs the channel until the shell callback returns and exit-status 0 is sent.</summary>
        /// <param name="transport">The encrypted transport, positioned after userauth success.</param>
        /// <param name="shell">The app callback. It is not a process.</param>
        /// <param name="cancellationToken">Cancels the exchange and the callback.</param>
        /// <returns><see langword="true"/> after exit-status 0; <see langword="false"/> if no shell starts.</returns>
        internal static async Task<bool> RunAsync(
            SshPacketTransport transport,
            Func<SshShellSession, CancellationToken, Task> shell,
            CancellationToken cancellationToken)
        {
            var server = new SshShellServer(transport);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var reading = server.ReadLoopAsync(stop.Token);
            try
            {
                if (!await server.shellAccepted.Task.WaitAsync(cancellationToken).ConfigureAwait(false))
                    return false;

                await shell(server.session, cancellationToken).ConfigureAwait(false);
                try
                {
                    await server.CloseAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (IOException)
                {
                }

                return true;
            }
            finally
            {
                server.incoming.Writer.TryComplete();
                await stop.CancelAsync().ConfigureAwait(false);
                try
                {
                    await reading.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }

                server.Dispose();
            }
        }

        /// <summary>Reads the next shell input chunk.</summary>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>The chunk, or null at EOF.</returns>
        internal async Task<byte[]?> ReadAsync(CancellationToken cancellationToken)
        {
            if (!await this.incoming.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            return await this.incoming.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Writes shell output as channel data.</summary>
        /// <param name="data">The bytes to send.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>A task that completes after the bytes are written.</returns>
        internal async Task WriteDataAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            var offset = 0;
            while (offset < data.Length)
            {
                var count = Math.Min(data.Length - offset, this.ChunkSize());
                await this.ReserveWindowAsync(count, cancellationToken).ConfigureAwait(false);
                await this.WritePacketAsync(
                    SshBinaryWriter.Concat(
                        [94],
                        SshBinaryWriter.ChannelData(this.peerChannel, data.Span.Slice(offset, count))),
                    cancellationToken).ConfigureAwait(false);
                offset += count;
            }

            await this.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task ReadLoopAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested && !this.peerClosed)
                {
                    byte[] payload;
                    try
                    {
                        payload = await this.transport.ReadAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (IOException)
                    {
                        this.shellAccepted.TrySetResult(false);
                        return;
                    }
                    catch (SocketException)
                    {
                        this.shellAccepted.TrySetResult(false);
                        return;
                    }

                    if (payload.Length == 0)
                        throw new FormatException("SSH session packet is empty.");
                    if (payload[0] is 2 or 3 or 4 or 7)
                        continue;
                    if (payload[0] == 1)
                    {
                        this.shellAccepted.TrySetResult(false);
                        return;
                    }

                    switch (payload[0])
                    {
                        case 80:
                            await this.RefuseGlobalAsync(payload, cancellationToken).ConfigureAwait(false);
                            break;
                        case 90:
                            await this.WritePacketAsync(this.Open(payload), cancellationToken).ConfigureAwait(false);
                            break;
                        case 93:
                            this.AdjustPeerWindow(payload);
                            break;
                        case 94:
                            await this.AcceptDataAsync(payload, cancellationToken).ConfigureAwait(false);
                            break;
                        case 95:
                            await this.DiscardExtendedAsync(payload, cancellationToken).ConfigureAwait(false);
                            break;
                        case 96:
                            this.incoming.Writer.TryComplete();
                            break;
                        case 97:
                            this.peerClosed = true;
                            this.incoming.Writer.TryComplete();
                            this.shellAccepted.TrySetResult(false);
                            return;
                        case 98:
                            await this.RequestAsync(payload, cancellationToken).ConfigureAwait(false);
                            break;
                        default:
                            throw new FormatException("Unexpected SSH session message.");
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                this.shellAccepted.TrySetException(exception);
                this.incoming.Writer.TryComplete(exception);
                throw;
            }
            finally
            {
                this.incoming.Writer.TryComplete();
                this.shellAccepted.TrySetResult(false);
            }
        }

        private async Task RequestAsync(byte[] payload, CancellationToken cancellationToken)
        {
            var reader = new SshBinaryReader(payload);
            if (reader.ReadByte() != 98)
                throw new FormatException("Unexpected SSH channel request.");
            if (!this.open || reader.ReadUInt32() != 0)
                throw new FormatException("SSH channel request is for an unknown channel.");

            var type = reader.ReadString();
            var wantReply = reader.ReadBoolean();
            var accepted = SshSessionProtocol.IsAccepted(type, shellAllowed: true);
            if (type is "exec" or "subsystem" or "direct-tcpip" or "forwarded-tcpip" or "auth-agent-req@openssh.com")
                accepted = false;
            if (accepted && type == "pty-req")
                this.session.ReplaceTerminal(SshSessionProtocol.DecodePty(reader));
            else if (accepted && type == "window-change")
                this.session.ReplaceTerminal(SshSessionProtocol.Resize(this.session.Terminal, reader));
            else if (!accepted && type is not ("exec" or "subsystem" or "direct-tcpip" or "forwarded-tcpip" or "auth-agent-req@openssh.com"))
                accepted = await this.DeniedAsync(type, cancellationToken).ConfigureAwait(false);

            if (type == "shell" && accepted && this.shellStarted)
                accepted = false;
            if (!reader.Remaining.IsEmpty && accepted)
                throw new FormatException("SSH channel request has trailing data.");
            if (wantReply)
            {
                await this.WritePacketAsync(
                    SshSessionProtocol.RequestReply(this.peerChannel, accepted),
                    cancellationToken).ConfigureAwait(false);
            }

            if (type == "shell" && accepted)
            {
                this.shellStarted = true;
                this.shellAccepted.TrySetResult(true);
            }
        }

        private async Task<bool> DeniedAsync(string type, CancellationToken cancellationToken)
        {
            var request = new SshServerSessionRequest(
                "user",
                type,
                null,
                null,
                new Dictionary<string, string>(),
                this.session.Terminal);
            return await DenySessionPolicy.Instance.AuthorizeAsync(request, cancellationToken)
                .ConfigureAwait(false);
        }

        private byte[] Open(byte[] payload)
        {
            var reader = new SshBinaryReader(payload);
            if (reader.ReadByte() != 90)
                throw new FormatException("Unexpected SSH channel open.");

            var type = reader.ReadString();
            var sender = reader.ReadUInt32();
            var window = reader.ReadUInt32();
            var maxPacket = reader.ReadUInt32();
            if (type != "session" || this.open)
            {
                var reason = type is "direct-tcpip" or "forwarded-tcpip" || this.open ? 1u : 3u;
                return SshBinaryWriter.Concat(
                    [92],
                    SshBinaryWriter.UInt32(sender),
                    SshBinaryWriter.UInt32(reason),
                    SshBinaryWriter.String("SSH channel is not available."),
                    SshBinaryWriter.String(string.Empty));
            }

            if (window == 0 || maxPacket < 64 || !reader.Remaining.IsEmpty)
                throw new FormatException("SSH session open is invalid.");

            this.open = true;
            this.peerChannel = sender;
            this.peerWindow = window;
            this.peerMaxPacket = maxPacket;
            return SshBinaryWriter.Concat(
                [91],
                SshBinaryWriter.UInt32(sender),
                SshBinaryWriter.UInt32(0),
                SshBinaryWriter.UInt32(1 << 20),
                SshBinaryWriter.UInt32(32768));
        }

        private async Task AcceptDataAsync(byte[] payload, CancellationToken cancellationToken)
        {
            var reader = new SshBinaryReader(payload);
            if (reader.ReadByte() != 94 || !this.open || reader.ReadUInt32() != 0)
                throw new FormatException("SSH channel data is for an unknown channel.");

            var data = reader.ReadStringBytes();
            if (!reader.Remaining.IsEmpty)
                throw new FormatException("SSH channel data has trailing data.");

            await this.WritePacketAsync(this.WindowAdjust((uint)data.Length), cancellationToken).ConfigureAwait(false);
            await this.incoming.Writer.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        }

        private async Task DiscardExtendedAsync(byte[] payload, CancellationToken cancellationToken)
        {
            var reader = new SshBinaryReader(payload);
            _ = reader.ReadByte();
            _ = reader.ReadUInt32();
            _ = reader.ReadUInt32();
            var data = reader.ReadStringBytes();
            await this.WritePacketAsync(this.WindowAdjust((uint)data.Length), cancellationToken).ConfigureAwait(false);
        }

        private void AdjustPeerWindow(byte[] payload)
        {
            var reader = new SshBinaryReader(payload);
            if (reader.ReadByte() != 93 || reader.ReadUInt32() != 0)
                throw new FormatException("SSH window adjustment is for an unknown channel.");

            var added = reader.ReadUInt32();
            lock (this.windowGate)
            {
                var sum = (ulong)this.peerWindow + added;
                this.peerWindow = sum > uint.MaxValue ? uint.MaxValue : (uint)sum;
                this.windowReady.TrySetResult();
            }
        }

        private async Task RefuseGlobalAsync(byte[] payload, CancellationToken cancellationToken)
        {
            var reader = new SshBinaryReader(payload);
            _ = reader.ReadByte();
            _ = reader.ReadString();
            if (reader.ReadBoolean())
                await this.WritePacketAsync([82], cancellationToken).ConfigureAwait(false);
        }

        private async Task CloseAsync(CancellationToken cancellationToken)
        {
            if (!this.open)
                return;

            await this.WritePacketAsync(
                SshBinaryWriter.Concat(
                    [98],
                    SshBinaryWriter.UInt32(this.peerChannel),
                    SshBinaryWriter.String("exit-status"),
                    [0],
                    SshBinaryWriter.UInt32(0)),
                cancellationToken).ConfigureAwait(false);
            await this.WritePacketAsync(
                SshBinaryWriter.Concat([96], SshBinaryWriter.UInt32(this.peerChannel)),
                cancellationToken).ConfigureAwait(false);
            await this.WritePacketAsync(
                SshBinaryWriter.Concat([97], SshBinaryWriter.UInt32(this.peerChannel)),
                cancellationToken).ConfigureAwait(false);
            await this.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private byte[] WindowAdjust(uint bytes)
        {
            return SshBinaryWriter.Concat(
                [93],
                SshBinaryWriter.UInt32(this.peerChannel),
                SshBinaryWriter.UInt32(bytes));
        }

        private int ChunkSize()
        {
            var limit = this.peerMaxPacket > 64 ? (int)Math.Min(this.peerMaxPacket - 64, 16384) : 16;
            return Math.Max(1, limit);
        }

        private async Task ReserveWindowAsync(int count, CancellationToken cancellationToken)
        {
            while (true)
            {
                Task wait;
                lock (this.windowGate)
                {
                    if (this.peerWindow >= (uint)count)
                    {
                        this.peerWindow -= (uint)count;
                        return;
                    }

                    if (this.windowReady.Task.IsCompleted)
                    {
                        this.windowReady = new TaskCompletionSource(
                            TaskCreationOptions.RunContinuationsAsynchronously);
                    }

                    wait = this.windowReady.Task;
                }

                await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task WritePacketAsync(byte[] packet, CancellationToken cancellationToken)
        {
            await this.writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await this.transport.WriteAsync(packet, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.writeLock.Release();
            }
        }

        private async Task FlushAsync(CancellationToken cancellationToken)
        {
            await this.writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await this.transport.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.writeLock.Release();
            }
        }
    }
}
