#pragma warning disable SA1204

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// The read and write halves of one BuildKit control session.
    /// </summary>
    internal sealed class BuildKitSessionLoop : IDisposable
    {
        private const int EndStream = 0x1;

        private const int EndHeaders = 0x4;

        private const int Padded = 0x8;

        private const int Priority = 0x20;

        private static ReadOnlySpan<byte> Preface => "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"u8;

        private static ReadOnlySpan<byte> Serving => [0, 0, 0, 0, 2, 0x08, 0x01];

        private const int DefaultWindow = 65535;

        private const int SettingInitialWindowSize = 4;

        private const string DefaultSshId = "default";

        private readonly Stream requestBody;

        private readonly Stream responseBody;

        private readonly BuildKitLocalFiles? files;

        private readonly BuildKitSessionOptions options;

        private readonly CancellationToken cancellationToken;

        private readonly bool rawStream;

        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly HpackDecoder hpack = new();

        private readonly List<byte> inbound = [];

        private readonly ConcurrentDictionary<int, HeaderStream> streams = new();

        private readonly SemaphoreSlim writeGate = new(1, 1);

        private readonly SemaphoreSlim outboundGate = new(1, 1);

        private readonly List<string> sshFailures = [];

        /// <summary>Gets SSH relay failures observed by this session.</summary>
        internal IReadOnlyList<string> SshFailures
        {
            get
            {
                lock (this.sshFailures)
                    return [.. this.sshFailures];
            }
        }

        private int connectionSendCredit = DefaultWindow;

        private int released;

        private int peerInitialWindow = DefaultWindow;

        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitSessionLoop"/> class.
        /// <para>
        /// the loop over the two halves of a session connection.
        /// </para>
        /// </summary>
        /// <param name="requestBody">The half of the connection requests are written to.</param>
        /// <param name="responseBody">The body the Engine returned, kept so a caller can read a
        ///     field the exception does not model.</param>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <param name="rawStream">Whether the Engine session carries raw HTTP/2 instead of gRPC BytesMessages.</param>
        internal BuildKitSessionLoop(
            Stream requestBody,
            Stream responseBody,
            BuildKitSessionOptions options,
            CancellationToken cancellationToken,
            bool rawStream = false)
        {
            this.rawStream = rawStream;
            this.requestBody = requestBody;
            this.responseBody = responseBody;
            this.files = options.Files;
            this.options = options;
            this.cancellationToken = cancellationToken;
        }

        /// <summary>
        /// Releases the two gates that serialise writes. A loop that has stopped
        /// never writes again, and a <see cref="SemaphoreSlim"/> holds a wait handle
        /// once anything has waited on it, so the handle is what has to be released.
        /// Called by the session that owns the loop, once the loop's completion task
        /// has finished.
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref this.released, 1) != 0)
                return;

            this.writeGate.Dispose();
            this.outboundGate.Dispose();
        }

        /// <summary>
        /// Gets a value indicating whether the session is open and its input pump has started.
        /// </summary>
        internal Task Ready
            => this.ready.Task;

        /// <summary>
        /// Gets a value indicating whether the session ended on its own rather than being torn down.
        /// </summary>
        internal Task Completed
            => this.completed.Task;

        /// <summary>
        /// Starts pumping the connection. Nothing is written until this is called.
        /// </summary>
        internal void Start()
            => _ = this.RunAsync();

        private async Task RunAsync()
        {
            try
            {
                await this.PumpAsync().ConfigureAwait(false);
                this.completed.TrySetResult();
            }
            catch (Exception exception) when (IsStop(exception, this.cancellationToken))
            {
                this.ready.TrySetCanceled(this.cancellationToken);
                this.completed.TrySetResult();
            }
            catch (Exception exception)
            {
                this.ready.TrySetException(exception);
                this.completed.TrySetException(exception);
            }
            finally
            {
                await this.DisposeSshStreamsAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Closes any SSH relays still open when the session ends.</summary>
        private async Task DisposeSshStreamsAsync()
        {
            foreach (var stream in this.streams.Values)
            {
                var ssh = stream.Ssh;
                if (ssh is null)
                    continue;

                stream.Ssh = null;
                await ssh.DisposeAsync().ConfigureAwait(false);
            }
        }

        private async Task PumpAsync()
        {
            if (!await this.TakeAsync(Preface.Length).ConfigureAwait(false)
                || !this.Consume(Preface.Length).AsSpan().SequenceEqual(Preface))
            {
                throw new BuildKitException("BuildKit session did not send an HTTP/2 preface.");
            }

            await this.SendAsync(Frame(4, 0, 0, [])).ConfigureAwait(false);
            await this.ReceiveWindowAsync(0, 1 << 20).ConfigureAwait(false);
            this.ready.TrySetResult();

            while (true)
            {
                if (!await this.TakeAsync(9).ConfigureAwait(false))
                    return;

                var header = this.Consume(9);
                var length = (header[0] << 16) | (header[1] << 8) | header[2];
                if (length > 1024 * 1024)
                    throw new BuildKitException("BuildKit session sent an HTTP/2 frame that is too large.");

                if (!await this.TakeAsync(length).ConfigureAwait(false))
                    throw new BuildKitException("BuildKit session closed in the middle of an HTTP/2 frame.");

                var stop = await this.HandleAsync(header[3], header[4], StreamId(header), this.Consume(length))
                    .ConfigureAwait(false);
                if (stop)
                    return;
            }
        }

        private async Task<bool> HandleAsync(int type, int flags, int streamId, byte[] payload)
        {
            switch (type)
            {
                case 0:
                    await this.DataAsync(flags, streamId, payload).ConfigureAwait(false);
                    return false;
                case 1:
                case 9:
                    await this.HeadersAsync(type, flags, streamId, payload).ConfigureAwait(false);
                    return false;
                case 3:
                    this.streams.TryRemove(streamId, out _);
                    return false;
                case 4:
                    if ((flags & 0x1) == 0)
                    {
                        await this.SettingsAsync(payload).ConfigureAwait(false);
                        await this.SendAsync(Frame(4, 0x1, 0, [])).ConfigureAwait(false);
                    }

                    return false;
                case 6:
                    if ((flags & 0x1) == 0)
                    {
                        if (payload.Length != 8)
                            throw new BuildKitException("BuildKit session sent a short HTTP/2 ping.");

                        await this.SendAsync(Frame(6, 0x1, 0, payload)).ConfigureAwait(false);
                    }

                    return false;
                case 7:
                    return true;
                case 8:
                    await this.WindowUpdateAsync(streamId, payload).ConfigureAwait(false);
                    return false;
                case 2:
                    return false;
                default:
                    return false;
            }
        }

        private async Task HeadersAsync(int type, int flags, int streamId, byte[] payload)
        {
            if (!this.streams.TryGetValue(streamId, out var stream))
            {
                if (type == 9)
                    throw new BuildKitException("BuildKit session sent HTTP/2 continuation without headers.");

                stream = new HeaderStream
                {
                    StreamId = streamId,
                    SendCredit = this.peerInitialWindow,
                };
                this.streams[streamId] = stream;
            }

            if ((flags & EndStream) != 0)
                stream.EndStream = true;

            var fragment = HeaderFragment(flags, payload);
            stream.Block.AddRange(fragment);
            if ((flags & EndHeaders) == 0)
                return;

            stream.Headers = this.hpack.Decode(stream.Block.ToArray());
            stream.Block.Clear();
            var path = Header(stream, ":path");
            if (string.Equals(path, GrpcFrames.FileSyncDiffCopyPath, StringComparison.Ordinal))
            {
                await this.BeginFileSyncAsync(streamId, stream).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, GrpcFrames.SecretsGetPath, StringComparison.Ordinal))
            {
                stream.Secret = new BuildKitSecretSync(this.options.Secrets);
                await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, GrpcFrames.FileSendDiffCopyPath, StringComparison.Ordinal))
            {
                await this.BeginFileSendAsync(streamId, stream).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, GrpcFrames.SshForwardAgentPath, StringComparison.Ordinal))
            {
                await this.ForwardAgentAsync(streamId, stream).ConfigureAwait(false);
                return;
            }

            if ((flags & EndStream) != 0 || stream.EndStream)
                await this.RespondAsync(streamId, stream).ConfigureAwait(false);
        }

        private async Task DataAsync(int flags, int streamId, byte[] payload)
        {
            if (!this.streams.TryGetValue(streamId, out var stream))
            {
                // A sub-call can finish while the daemon still has bytes in flight,
                // for example a probe sent before it read a refusal. The stream is
                // gone, so the late bytes are dropped rather than faulting the
                // whole session. Credit is still returned so the peer can finish.
                if (payload.Length > 0)
                    await this.ReceiveWindowAsync(streamId, payload.Length).ConfigureAwait(false);

                return;
            }

            var data = DataPayload(flags, payload);
            if (payload.Length > 0)
                await this.ReceiveWindowAsync(streamId, payload.Length).ConfigureAwait(false);

            if (stream.Ssh is not null)
            {
                await BuildKitSessionLoop.SshDataAsync(streamId, stream, flags, data).ConfigureAwait(false);
                return;
            }

            if (data.Length > 0)
                stream.Request.AddRange(data);

            if (stream.Sync is not null)
            {
                if (data.Length > 0 || (flags & EndStream) != 0)
                {
                    foreach (var packet in stream.Sync.Accept(data))
                        await this.SendDataAsync(streamId, stream, packet).ConfigureAwait(false);
                }

                if (stream.Sync.Completed)
                {
                    // The trailers HEADERS frame ends this response. A DATA frame
                    // with END_STREAM would forbid the trailers that must follow.
                    await this.SendControlAsync(streamId, TrailerFrame(streamId, "0"), closing: true)
                        .ConfigureAwait(false);
                    return;
                }
            }

            if (stream.Receive is not null)
            {
                stream.Receive.Accept(data);
                if ((flags & EndStream) == 0)
                    return;

                stream.Receive.Finish();
                this.CompleteExport(stream);
                await this.SendControlAsync(streamId, TrailerFrame(streamId, "0"), closing: true)
                    .ConfigureAwait(false);
                return;
            }

            if (stream.Secret is not null)
            {
                var packets = stream.Secret.Accept(data, out var status);
                foreach (var packet in packets)
                    await this.SendDataAsync(streamId, stream, packet).ConfigureAwait(false);

                if (stream.Secret.Completed)
                {
                    await this.SendControlAsync(streamId, TrailerFrame(streamId, status), closing: true)
                        .ConfigureAwait(false);
                    return;
                }
            }

            if ((flags & EndStream) == 0)
                return;

            stream.EndStream = true;
            if (stream.Headers is not null && stream.Sync is null && stream.Receive is null)
                await this.RespondAsync(streamId, stream).ConfigureAwait(false);
        }

        private async Task SettingsAsync(byte[] payload)
        {
            var offset = 0;
            while (offset + 6 <= payload.Length)
            {
                var id = (int)BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(offset, 2));
                var value = (int)BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan(offset + 2, 4));
                offset += 6;
                if (id != SettingInitialWindowSize)
                    continue;

                var delta = value - this.peerInitialWindow;
                this.peerInitialWindow = value;
                foreach (var pending in this.streams.Values)
                {
                    pending.SendCredit += delta;
                    await this.FlushAsync(pending.StreamId, pending).ConfigureAwait(false);
                }
            }
        }

        private async Task WindowUpdateAsync(int streamId, byte[] payload)
        {
            if (payload.Length != 4)
                throw new BuildKitException("BuildKit session sent a short HTTP/2 window update.");

            var increment = (int)BinaryPrimitives.ReadUInt32BigEndian(payload) & 0x7fffffff;
            if (increment <= 0)
                throw new BuildKitException("BuildKit session sent an empty HTTP/2 window update.");

            if (streamId == 0)
            {
                this.connectionSendCredit += increment;
                foreach (var pending in this.streams.Values)
                    await this.FlushAsync(pending.StreamId, pending).ConfigureAwait(false);

                return;
            }

            if (this.streams.TryGetValue(streamId, out var stream))
            {
                stream.SendCredit += increment;
                await this.FlushAsync(streamId, stream).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Starts a <c>ForwardAgent</c> relay. The agent id arrives as
        /// <c>buildkit.ssh.id</c> metadata, exactly as upstream reads it.
        /// </summary>
        private async Task ForwardAgentAsync(int streamId, HeaderStream stream)
        {
            var id = Header(stream, "buildkit.ssh.id");
            var mount = this.FindSshMount(id);
            if (mount is null)
            {
                await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
                await this.SendControlAsync(streamId, TrailerFrame(streamId, "5"), closing: true)
                    .ConfigureAwait(false);
                return;
            }

            var ssh = new SshStream();
            try
            {
                await ssh.ConnectAsync(mount).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                await ssh.DisposeAsync().ConfigureAwait(false);
                if (exception is OperationCanceledException)
                    throw;

                // Upstream returns this from the RPC, so fail the stream instead of
                // taking down the whole session.
                await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
                await this.SendControlAsync(streamId, TrailerFrame(streamId, "13"), closing: true)
                    .ConfigureAwait(false);
                this.NoteSshFailure(
                    $"SSH mount '{mount.Id}' was unusable: {exception.Message}");
                return;
            }

            stream.Ssh = ssh;
            await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
            if (stream.EndStream)
            {
                ssh.CloseWrite();
                await this.FinishSshAsync(streamId, stream).ConfigureAwait(false);
                return;
            }

            _ = Task.Run(() => this.PumpSshAsync(streamId, stream), this.cancellationToken);
        }

        /// <summary>Relays daemon bytes into the agent socket.</summary>
        private static async Task SshDataAsync(int streamId, HeaderStream stream, int flags, byte[] data)
        {
            var ssh = stream.Ssh!;
            foreach (var payload in ssh.Reader.Accept(data))
                await ssh.WriteAsync(payload).ConfigureAwait(false);

            if ((flags & EndStream) == 0)
                return;

            // Upstream closes only the agent write side here and lets the
            // agent-to-daemon direction drain before the trailers go out.
            ssh.CloseWrite();
        }

        /// <summary>Relays agent output to buildkitd until the agent closes.</summary>
        private async Task PumpSshAsync(int streamId, HeaderStream stream)
        {
            var ssh = stream.Ssh!;
            var buffer = new byte[BuildKitSshAgent.ChunkSize];
            try
            {
                while (true)
                {
                    var read = await ssh.ReadAsync(buffer).ConfigureAwait(false);
                    if (read <= 0)
                        break;

                    var message = new List<byte>();
                    Protobuf.AppendBytes(message, 1, buffer.AsSpan(0, read));
                    var payload = GrpcFrames.EncodeMessage(message.ToArray());

                    await this.EnqueueAndFlushAsync(
                        streamId,
                        stream,
                        new PendingFrame(payload, 0)).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (IsStop(exception, this.cancellationToken))
            {
            }
            catch (Exception exception)
            {
                ssh.Failure = exception;
            }

            await this.FinishSshAsync(streamId, stream).ConfigureAwait(false);
        }

        /// <summary>
        /// Ends the relay. The caller must be the pump itself, or a path where no
        /// pump is running, so this never waits on the pump it is finishing.
        /// </summary>
        private async Task FinishSshAsync(int streamId, HeaderStream stream)
        {
            var ssh = stream.Ssh;
            if (ssh is null)
                return;

            stream.Ssh = null;
            await ssh.DisposeAsync().ConfigureAwait(false);

            // Send the trailers last: the stream is unregistered once they drain.
            await this.SendControlAsync(streamId, TrailerFrame(streamId, "0"), closing: true)
                .ConfigureAwait(false);
        }

        private void NoteSshFailure(string message)
        {
            lock (this.sshFailures)
                this.sshFailures.Add(message);
        }

        private BuildKitSshMount? FindSshMount(string? id)
        {
            var wanted = string.IsNullOrEmpty(id) ? DefaultSshId : id;
            foreach (var mount in this.options.SshMounts)
            {
                if (string.Equals(mount.Id, wanted, StringComparison.Ordinal))
                    return mount;
            }

            return null;
        }

        private async Task BeginFileSyncAsync(int streamId, HeaderStream stream)
        {
            stream.Sync = new BuildKitFileSync(this.files);
            await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
            if (!stream.Sync.TryStart(Header(stream, "dir-name"), out var packets, out var status))
            {
                await this.SendControlAsync(streamId, TrailerFrame(streamId, status), closing: true)
                    .ConfigureAwait(false);
                return;
            }

            foreach (var packet in packets)
                await this.SendDataAsync(streamId, stream, packet).ConfigureAwait(false);
        }

        private async Task BeginFileSendAsync(int streamId, HeaderStream stream)
        {
            stream.Receive = new BuildKitFileReceive();
            stream.ExporterId = ExporterId(stream);
            await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
            if (!stream.EndStream)
                return;

            stream.Receive.Finish();
            this.CompleteExport(stream);
            await this.SendControlAsync(streamId, TrailerFrame(streamId, "0"), closing: true)
                .ConfigureAwait(false);
        }

        private void CompleteExport(HeaderStream stream)
        {
            this.options.ExportCapture?.Complete(
                stream.ExporterId,
                stream.Receive?.Content ?? []);
        }

        private static int ExporterId(HeaderStream stream)
        {
            var text = Header(stream, "buildkit-attachable-exporter-id");
            if (text is null
                || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id < 0)
                return 0;

            return id;
        }

        private async Task RespondAsync(int streamId, HeaderStream stream)
        {
            var path = stream.Headers!.FirstOrDefault(header => header.name == ":path").value;
            var health = string.Equals(path, "/grpc.health.v1.Health/Check", StringComparison.Ordinal);
            var check = string.Equals(path, GrpcFrames.SshCheckAgentPath, StringComparison.Ordinal);
            var message = (string?)null;
            if (health)
            {
                message = null;
                await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
                await this.SendDataAsync(streamId, stream, Serving.ToArray()).ConfigureAwait(false);
            }
            else if (check)
            {
                // Upstream returns a plain error for an unset key, which grpc-go
                // maps to Unknown. An absent body means the default id.
                var id = stream.Request.Count == 0
                    ? null
                    : Protobuf.ReadStringField(GrpcFrames.DecodeMessage(stream.Request.ToArray()), 1);
                var known = this.FindSshMount(id) is not null;
                message = known ? null : $"unset ssh forward key {id ?? DefaultSshId}";
                await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
                if (known)
                {
                    // A unary call needs its reply message. Without one, grpc-go
                    // reports an error and the daemon treats the agent as missing,
                    // which silently drops an optional SSH mount.
                    await this.SendDataAsync(streamId, stream, GrpcFrames.Empty.ToArray())
                        .ConfigureAwait(false);
                }
            }
            else
            {
                // grpc-go answers an unregistered method with Unimplemented and the
                // service name, so mirror that instead of a bare status.
                message = $"unknown service {path}";
                await this.SendAsync(HeaderFrame(streamId)).ConfigureAwait(false);
            }

            var status = health || (check && message is null) ? "0" : check ? "2" : "12";
            await this.SendControlAsync(streamId, TrailerFrame(streamId, status, message), closing: true)
                .ConfigureAwait(false);
        }

        private async Task<bool> TakeAsync(int count)
        {
            while (this.inbound.Count < count)
            {
                if (this.rawStream)
                {
                    var buffer = new byte[Math.Max(4096, count - this.inbound.Count)];
                    var read = await this.responseBody.ReadAsync(buffer, this.cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                        return false;
                    this.inbound.AddRange(buffer.AsSpan(0, read).ToArray());
                    continue;
                }

                var message = await GrpcFrames.ReadMessageAsync(this.responseBody, this.cancellationToken)
                    .ConfigureAwait(false);
                if (message is null)
                    return false;

                if (this.inbound.Count > (1 << 20))
                    throw new BuildKitException("BuildKit session buffered too much HTTP/2 data.");

                this.inbound.AddRange(Protobuf.ReadBytesField(message, 1));
            }

            return true;
        }

        private byte[] Consume(int count)
        {
            var bytes = this.inbound.GetRange(0, count).ToArray();
            this.inbound.RemoveRange(0, count);
            return bytes;
        }

        private async Task SendAsync(ReadOnlyMemory<byte> frame)
        {
            await this.writeGate.WaitAsync(this.cancellationToken).ConfigureAwait(false);
            try
            {
                var message = this.rawStream ? frame.ToArray() : GrpcFrames.EncodeBytes(frame.Span);
                await GrpcFrames.WriteAsync(this.requestBody, message, this.cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                this.writeGate.Release();
            }
        }

        /// <summary>
        /// Queues DATA and sends as much as the peer's advertised window allows.
        /// A sender cannot grant itself credit, so the remainder waits for a
        /// WINDOW_UPDATE frame from buildkitd.
        /// </summary>
        private Task SendDataAsync(int streamId, HeaderStream stream, ReadOnlyMemory<byte> payload)
        {
            // Queue the terminator too, so it cannot jump ahead of pending data.
            var frame = payload.IsEmpty
                ? new PendingFrame(Frame(0, EndStream, streamId, []), 0) { Control = true }
                : new PendingFrame(payload.ToArray(), 0);
            return this.EnqueueAndFlushAsync(streamId, stream, frame);
        }

        /// <summary>Queues a control frame that HTTP/2 does not flow control.</summary>
        private Task SendControlAsync(int streamId, byte[] frame, bool closing = false)
        {
            if (!this.streams.TryGetValue(streamId, out var stream))
                return Task.CompletedTask;

            stream.Closing = closing;
            return this.EnqueueAndFlushAsync(
                streamId,
                stream,
                new PendingFrame(frame, 0) { Control = true });
        }

        private async Task EnqueueAndFlushAsync(
            int streamId,
            HeaderStream stream,
            PendingFrame frame)
        {
            await this.outboundGate.WaitAsync(this.cancellationToken).ConfigureAwait(false);
            try
            {
                stream.Outbound.Enqueue(frame);
            }
            finally
            {
                this.outboundGate.Release();
            }

            await this.FlushAsync(streamId, stream).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends queued frames under HTTP/2 flow control. The outbound gate is held
        /// across the send so the loop and the SSH pump cannot interleave frames on
        /// a stream or race the credit counters.
        /// </summary>
        private async Task FlushAsync(int streamId, HeaderStream stream)
        {
            await this.outboundGate.WaitAsync(this.cancellationToken).ConfigureAwait(false);
            try
            {
                while (stream.Outbound.Count > 0)
                {
                    var head = stream.Outbound.Peek();
                    if (head.Control)
                    {
                        stream.Outbound.Dequeue();
                        await this.SendAsync(head.Data).ConfigureAwait(false);
                        continue;
                    }

                    if (head.Offset == head.Data.Length)
                    {
                        stream.Outbound.Dequeue();
                        continue;
                    }

                    var credit = Math.Min(stream.SendCredit, this.connectionSendCredit);
                    if (credit <= 0)
                        break;

                    var room = Math.Min(head.Data.Length - head.Offset, credit);
                    var last = room == head.Data.Length - head.Offset;
                    await this.SendAsync(Frame(0, 0, streamId, head.Data.AsSpan(head.Offset, room)))
                        .ConfigureAwait(false);
                    head.Offset += room;
                    if (last)
                        stream.Outbound.Dequeue();

                    stream.SendCredit -= room;
                    this.connectionSendCredit -= room;
                }

                // A closing stream stays registered until its queued bytes drain, so
                // a later WINDOW_UPDATE can still finish the response.
                if (stream.Closing)
                    this.streams.TryRemove(streamId, out _);
            }
            finally
            {
                this.outboundGate.Release();
            }
        }

        /// <summary>
        /// Grants buildkitd more room to send. This is the receive direction, so
        /// the client is the receiver here.
        /// </summary>
        private async Task ReceiveWindowAsync(int streamId, int length)
        {
            if (length <= 0)
                return;

            await this.SendAsync(Frame(8, 0, 0, Window(length))).ConfigureAwait(false);
            if (streamId != 0)
                await this.SendAsync(Frame(8, 0, streamId, Window(length))).ConfigureAwait(false);
        }

        private static bool IsStop(Exception exception, CancellationToken cancellationToken)
        {
            if (!cancellationToken.IsCancellationRequested)
                return false;

            return exception is OperationCanceledException or IOException or ObjectDisposedException;
        }

        private static string? Header(HeaderStream stream, string name)
        {
            foreach (var header in stream.Headers!)
            {
                if (string.Equals(header.name, name, StringComparison.OrdinalIgnoreCase))
                    return header.value;
            }

            return null;
        }

        private static byte[] DataPayload(int flags, byte[] payload)
        {
            if ((flags & Padded) == 0)
                return payload;

            if (payload.Length == 0)
                throw new BuildKitException("BuildKit session sent a padded HTTP/2 frame with no pad length.");

            var pad = payload[0];
            var length = payload.Length - 1 - pad;
            if (length < 0)
                throw new BuildKitException("BuildKit session sent an invalid HTTP/2 data frame.");

            return payload.AsSpan(1, length).ToArray();
        }

        private static int StreamId(byte[] header)
            => BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(5)) & 0x7fffffff;

        private static byte[] Window(int increment)
        {
            var payload = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(payload, (uint)increment);
            return payload;
        }

        private static byte[] Frame(int type, int flags, int streamId, ReadOnlySpan<byte> payload)
        {
            var frame = new byte[9 + payload.Length];
            frame[0] = (byte)((payload.Length >> 16) & 0xff);
            frame[1] = (byte)((payload.Length >> 8) & 0xff);
            frame[2] = (byte)(payload.Length & 0xff);
            frame[3] = (byte)type;
            frame[4] = (byte)flags;
            BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(5), streamId);
            payload.CopyTo(frame.AsSpan(9));
            return frame;
        }

        private static byte[] HeaderFragment(int flags, byte[] payload)
        {
            var offset = 0;
            var length = payload.Length;
            if ((flags & Padded) != 0)
            {
                if (payload.Length == 0)
                    throw new BuildKitException("BuildKit session sent a padded HTTP/2 frame with no pad length.");

                var pad = payload[0];
                offset = 1;
                length -= 1 + pad;
            }

            if ((flags & Priority) != 0)
            {
                offset += 5;
                length -= 5;
            }

            if (length < 0 || offset + length > payload.Length)
                throw new BuildKitException("BuildKit session sent an invalid HTTP/2 header frame.");

            return payload.AsSpan(offset, length).ToArray();
        }

        private static byte[] HeaderFrame(int streamId)
        {
            var block = new List<byte> { 0x88 };
            HpackWriter.IndexedName(block, 31, "application/grpc");
            return Frame(1, EndHeaders, streamId, CollectionsMarshalBytes(block));
        }

        private static byte[] TrailerFrame(int streamId, string status, string? message = null)
        {
            var block = new List<byte>();
            HpackWriter.NewName(block, "grpc-status", status);
            if (!string.IsNullOrEmpty(message))
                HpackWriter.NewName(block, "grpc-message", Uri.EscapeDataString(message));

            return Frame(1, EndHeaders | EndStream, streamId, CollectionsMarshalBytes(block));
        }

        private static byte[] CollectionsMarshalBytes(List<byte> block)
            => [.. block];

        private sealed class HeaderStream
        {
            internal List<byte> Block { get; } = [];

            internal int StreamId
            {
                get; set;
            }

            internal int SendCredit
            {
                get; set;
            }

            internal Queue<PendingFrame> Outbound { get; } = [];

            /// <summary>Gets buffers a unary request body until the response is sent.</summary>
            internal List<byte> Request { get; } = [];

            /// <summary>Gets or sets a value indicating whether set when trailers are queued, so the stream unregisters on drain.</summary>
            internal bool Closing
            {
                get; set;
            }

            internal IReadOnlyList<(string name, string value)>? Headers
            {
                get;
                set;
            }

            internal bool EndStream
            {
                get;
                set;
            }

            internal BuildKitFileSync? Sync
            {
                get;
                set;
            }

            internal BuildKitSecretSync? Secret
            {
                get;
                set;
            }

            internal BuildKitFileReceive? Receive
            {
                get;
                set;
            }

            internal SshStream? Ssh
            {
                get;
                set;
            }

            internal int ExporterId
            {
                get;
                set;
            }
        }

        private sealed class PendingFrame
        {
            internal PendingFrame(byte[] data, int offset)
            {
                this.Data = data;
                this.Offset = offset;
            }

            internal byte[] Data
            {
                get;
            }

            internal int Offset
            {
                get; set;
            }

            /// <summary>Gets a value indicating whether control frames carry their own bytes and skip flow control.</summary>
            internal bool Control
            {
                get; init;
            }
        }
    }
}
