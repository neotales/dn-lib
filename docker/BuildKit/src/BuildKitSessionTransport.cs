using System.Buffers.Binary;
using System.Globalization;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Carries one <c>Control.Session</c> gRPC call over a hand-written HTTP/2
    /// connection.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The session request advertises every method the client can serve, and
    /// buildkitd compares each advertised value with the method URL it wants, one
    /// value at a time. <see cref="System.Net.Http.HttpClient"/> cannot express
    /// that: it folds repeated values of a custom header into a single
    /// comma-joined field, so a session with more than one method advertises
    /// nothing that buildkitd recognizes. This transport writes one header field
    /// per method and carries the gRPC stream itself.
    /// </para>
    /// <para>
    /// The inner connection that buildkitd hijacks for the session is framed by
    /// <see cref="BuildKitSessionLoop"/>; this type only moves the outer HTTP/2
    /// bytes and the flow control around them.
    /// </para>
    /// </remarks>
    internal sealed class BuildKitSessionTransport : IAsyncDisposable
    {
        private const int Ack = 0x1;

        private const int AdvertisedWindow = 1 << 20;

        private const int DefaultWindow = 65535;

        private const int EndHeaders = 0x4;

        private const int EndStream = 0x1;

        private const int MaxData = 16 * 1024;

        private const int MaxFrame = 16 * 1024 * 1024;

        private const int SettingInitialWindowSize = 4;

        private const int StreamOne = 1;

        private const int StreamZero = 0;

        private static ReadOnlySpan<byte> Preface => "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"u8;

        private readonly Stream connection;

        private readonly SessionPipe request = new();

        private readonly SessionPipe response = new();

        private readonly TaskCompletionSource<int> responseStatus =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly SemaphoreSlim writeGate = new(1, 1);

        private readonly SemaphoreSlim sendCredit = new(0);

        private readonly CancellationTokenSource lifetime;

        private readonly HpackDecoder hpack = new();

        private readonly List<byte> headerBlock = [];

        private Task? reader;

        private Task? writer;

        private int connectionSendCredit = DefaultWindow;

        private int peerInitialWindow = DefaultWindow;

        private int streamSendCredit = DefaultWindow;

        private BuildKitSessionTransport(
            Stream connection,
            string authority,
            string path,
            string sessionId,
            string sharedKey,
            IReadOnlyList<string> methods,
            CancellationToken cancellationToken)
        {
            this.connection = connection;
            this.Authority = authority;
            this.Path = path;
            this.SessionId = sessionId;
            this.SharedKey = sharedKey;
            this.Methods = methods;
            this.lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            this.response.OnDrained(this.ReturnCredit);
        }

        /// <summary>Gets the HTTP/2 authority sent with the request.</summary>
        internal string Authority
        {
            get;
        }

        /// <summary>Gets the gRPC path of the session call.</summary>
        internal string Path
        {
            get;
        }

        /// <summary>Gets the session id advertised to buildkitd.</summary>
        internal string SessionId
        {
            get;
        }

        /// <summary>Gets the session shared key advertised to buildkitd.</summary>
        internal string SharedKey
        {
            get;
        }

        /// <summary>Gets the method URLs advertised to buildkitd, one field each.</summary>
        internal IReadOnlyList<string> Methods
        {
            get;
        }

        /// <summary>Gets the stream the session loop writes its frames to.</summary>
        internal Stream RequestBody => this.request;

        /// <summary>Gets the stream the session loop reads its frames from.</summary>
        internal Stream ResponseBody => this.response;

        /// <summary>Gets completes with the HTTP status buildkitd answered the call with.</summary>
        internal Task<int> ResponseStatus => this.responseStatus.Task;

        /// <summary>Closes the connection and ends both directions.</summary>
        /// <returns>A task that completes when the transport has shut down.</returns>
        public async ValueTask DisposeAsync()
        {
            await this.lifetime.CancelAsync().ConfigureAwait(false);
            this.response.Complete(null);
            this.request.Complete(null);
            this.connection.Dispose();
            if (this.reader is not null)
                await this.reader.ConfigureAwait(false);

            if (this.writer is not null)
                await this.writer.ConfigureAwait(false);

            this.writeGate.Dispose();
            this.sendCredit.Dispose();
            this.lifetime.Dispose();
        }

        /// <inheritdoc />
        public override string ToString()
            => $"BuildKit session {this.SessionId} at {this.Authority}";

        /// <summary>Opens the connection and starts the session call.</summary>
        /// <param name="dialer">Opens the TCP or Unix connection.</param>
        /// <param name="authority">The HTTP/2 authority, normally host and port.</param>
        /// <param name="path">The gRPC path of the session call.</param>
        /// <param name="sessionId">The session id to advertise.</param>
        /// <param name="sharedKey">The session shared key to advertise.</param>
        /// <param name="methods">The method URLs this session serves.</param>
        /// <param name="cancellationToken">Cancels the open and the session.</param>
        /// <returns>The open transport.</returns>
        internal static async Task<BuildKitSessionTransport> ConnectAsync(
            Func<CancellationToken, ValueTask<Stream>> dialer,
            string authority,
            string path,
            string sessionId,
            string sharedKey,
            IReadOnlyList<string> methods,
            CancellationToken cancellationToken)
        {
            Stream connection;
            try
            {
                connection = await dialer(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new BuildKitException($"BuildKit at '{authority}' did not open a session.", exception);
            }

            var transport = new BuildKitSessionTransport(
                connection,
                authority,
                path,
                sessionId,
                sharedKey,
                methods,
                cancellationToken);
            try
            {
                await transport.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await transport.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            return transport;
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

        private static int StreamId(ReadOnlySpan<byte> header)
            => (header[5] & 0x7f) << 24 | header[6] << 16 | header[7] << 8 | header[8];

        private static int Setting(ReadOnlySpan<byte> payload, int offset)
            => (payload[offset] & 0x7f) << 8 | payload[offset + 1];

        private static int Status(IReadOnlyList<(string name, string value)> headers)
        {
            foreach (var header in headers)
            {
                if (header.name == ":status"
                    && int.TryParse(header.value, NumberStyles.None, CultureInfo.InvariantCulture, out var status))
                {
                    return status;
                }
            }

            throw new BuildKitException("BuildKit session answered without an HTTP status.");
        }

        private static string Error(ReadOnlySpan<byte> payload)
        {
            if (payload.Length < 4)
                return "0";

            return BinaryPrimitives.ReadUInt32BigEndian(payload).ToString(CultureInfo.InvariantCulture);
        }

        private static int Saturate(int value)
            => value > int.MaxValue / 2 ? int.MaxValue / 2 : value;

        private static byte[] SettingsFrame()
        {
            var payload = new byte[6];
            BinaryPrimitives.WriteUInt16BigEndian(payload, SettingInitialWindowSize);
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(2), AdvertisedWindow);
            return Frame(4, 0, StreamZero, payload);
        }

        private async Task StartAsync(CancellationToken cancellationToken)
        {
            await this.connection.WriteAsync(Preface.ToArray(), cancellationToken).ConfigureAwait(false);
            await this.SendAsync(BuildKitSessionTransport.SettingsFrame(), cancellationToken).ConfigureAwait(false);
            await this.SendAsync(this.RequestFrame(), cancellationToken).ConfigureAwait(false);
            this.reader = this.ReadAsync(this.lifetime.Token);
            this.writer = this.WriteLoopAsync(this.lifetime.Token);
        }

        private byte[] RequestFrame()
        {
            var block = new List<byte>();
            HpackWriter.NewName(block, ":method", "POST");
            HpackWriter.NewName(block, ":scheme", "http");
            HpackWriter.NewName(block, ":authority", this.Authority);
            HpackWriter.NewName(block, ":path", this.Path);
            HpackWriter.NewName(block, "content-type", "application/grpc");
            HpackWriter.NewName(block, "te", "trailers");
            HpackWriter.NewName(block, "user-agent", "neotales-buildkit");
            HpackWriter.NewName(block, "x-docker-expose-session-uuid", this.SessionId);
            HpackWriter.NewName(block, "x-docker-expose-session-sharedkey", this.SharedKey);
            foreach (var method in this.Methods)
                HpackWriter.NewName(block, "x-docker-expose-session-grpc-method", method);

            return Frame(1, EndHeaders, StreamOne, [.. block]);
        }

        private async Task ReadAsync(CancellationToken cancellationToken)
        {
            try
            {
                // The magic connection preface is a client artifact. A server opens
                // with its SETTINGS frame.
                while (true)
                {
                    var header = new byte[9];
                    if (!await this.ReadExactAsync(header, cancellationToken).ConfigureAwait(false))
                    {
                        this.Complete();
                        return;
                    }

                    var length = (header[0] << 16) | (header[1] << 8) | header[2];
                    if (length > MaxFrame)
                        throw new BuildKitException("BuildKit session sent an HTTP/2 frame that is too large.");

                    var payload = new byte[length];
                    if (length > 0 && !await this.ReadExactAsync(payload, cancellationToken).ConfigureAwait(false))
                        throw new BuildKitException("BuildKit closed the session inside an HTTP/2 frame.");

                    if (await this.HandleFrameAsync(
                        header[3],
                        header[4],
                        StreamId(header),
                        payload,
                        cancellationToken).ConfigureAwait(false))
                    {
                        return;
                    }
                }
            }
            catch (Exception exception)
            {
                this.Fail(exception);
            }
        }

        private async Task<bool> HandleFrameAsync(
            int type,
            int flags,
            int streamId,
            byte[] payload,
            CancellationToken cancellationToken)
        {
            switch (type)
            {
                case 0:
                    this.response.Push(payload);
                    if ((flags & EndStream) != 0)
                    {
                        this.Complete();
                        return true;
                    }

                    return false;
                case 1:
                    this.headerBlock.AddRange(payload);
                    if ((flags & EndHeaders) == 0)
                        return false;

                    var headers = this.hpack.Decode(this.headerBlock.ToArray());
                    this.headerBlock.Clear();
                    if (!this.responseStatus.Task.IsCompleted)
                        this.responseStatus.TrySetResult(Status(headers));

                    if ((flags & EndStream) == 0)
                        return false;

                    this.Complete();
                    return true;
                case 3:
                    this.Fail(new BuildKitException($"BuildKit session reset the stream with error {Error(payload)}."));
                    return true;
                case 4:
                    if ((flags & Ack) == 0)
                    {
                        this.ApplySettings(payload);
                        await this.SendAsync(Frame(4, Ack, StreamZero, []), cancellationToken)
                            .ConfigureAwait(false);
                    }

                    return false;
                case 6:
                    if ((flags & Ack) == 0)
                    {
                        var ping = Frame(6, Ack, StreamZero, payload);
                        await this.SendAsync(ping, cancellationToken).ConfigureAwait(false);
                    }

                    return false;
                case 7:
                    this.Fail(new BuildKitException("BuildKit session sent GOAWAY and ended the call."));
                    return true;
                case 8:
                    this.ApplyWindowUpdate(streamId, payload);
                    return false;
                default:
                    _ = streamId;
                    return false;
            }
        }

        private async Task WriteLoopAsync(CancellationToken cancellationToken)
        {
            try
            {
                var buffer = new byte[MaxData];
                while (true)
                {
                    var read = await this.request.TakeAsync(buffer, cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        await this.SendAsync(Frame(0, EndStream, StreamOne, []), cancellationToken)
                            .ConfigureAwait(false);
                        return;
                    }

                    var payload = buffer.AsSpan(0, read).ToArray();
                    var offset = 0;
                    while (offset < payload.Length)
                    {
                        var size = Math.Min(MaxData, payload.Length - offset);
                        await this.WaitForCreditAsync(size, cancellationToken).ConfigureAwait(false);
                        await this.SendAsync(
                            Frame(0, 0, StreamOne, payload.AsSpan(offset, size)),
                            cancellationToken).ConfigureAwait(false);
                        offset += size;
                    }
                }
            }
            catch (Exception exception)
            {
                this.Fail(exception);
            }
        }

        private async Task WaitForCreditAsync(int needed, CancellationToken cancellationToken)
        {
            while (this.streamSendCredit < needed || this.connectionSendCredit < needed)
                await this.sendCredit.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
        {
            await this.writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await this.connection.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
                await this.connection.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.writeGate.Release();
            }
        }

        private void ApplySettings(ReadOnlySpan<byte> payload)
        {
            for (var offset = 0; offset + 6 <= payload.Length; offset += 6)
            {
                if (Setting(payload, offset) != SettingInitialWindowSize)
                    continue;

                var window = (int)Math.Min(
                    BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(offset + 2, 4)),
                    int.MaxValue);
                this.streamSendCredit = Saturate(this.streamSendCredit + window - this.peerInitialWindow);
                this.peerInitialWindow = window;
            }

            this.sendCredit.Release();
        }

        private void ApplyWindowUpdate(int streamId, ReadOnlySpan<byte> payload)
        {
            if (payload.Length < 4)
                return;

            var increment = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(payload), int.MaxValue);
            if (increment == 0)
                return;

            if (streamId == StreamZero)
                this.connectionSendCredit = Saturate(this.connectionSendCredit + increment);
            else
                this.streamSendCredit = Saturate(this.streamSendCredit + increment);

            this.sendCredit.Release();
        }

        /// <summary>
        /// Returns connection and stream credit once the session loop has consumed
        /// a buffer, so a stalled loop stops the daemon instead of filling memory.
        /// </summary>
        /// <param name="count">The number of bytes the loop consumed.</param>
        private void ReturnCredit(int count)
        {
            if (this.lifetime.IsCancellationRequested)
                return;

            var payload = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(payload, (uint)count);
            _ = this.SendWindowUpdatesAsync(payload);
        }

        private async Task SendWindowUpdatesAsync(byte[] payload)
        {
            try
            {
                await this.writeGate.WaitAsync(this.lifetime.Token).ConfigureAwait(false);
                try
                {
                    await this.connection.WriteAsync(Frame(8, 0, StreamOne, payload), this.lifetime.Token)
                        .ConfigureAwait(false);
                    await this.connection.WriteAsync(Frame(8, 0, StreamZero, payload), this.lifetime.Token)
                        .ConfigureAwait(false);
                    await this.connection.FlushAsync(this.lifetime.Token).ConfigureAwait(false);
                }
                finally
                {
                    this.writeGate.Release();
                }
            }
            catch (Exception exception)
            {
                this.Fail(exception);
            }
        }

        private void Complete()
        {
            // A call that ends before its response headers would otherwise leave
            // the open waiting forever.
            this.responseStatus.TrySetException(
                new BuildKitException("BuildKit ended the session call without answering."));
            this.response.Complete(null);
            this.request.Complete(null);
        }

        private void Fail(Exception exception)
        {
            var failure = exception is OperationCanceledException && this.lifetime.IsCancellationRequested
                ? new BuildKitException("The BuildKit session was closed.")
                : exception;
            this.responseStatus.TrySetException(failure);
            this.response.Complete(failure);
            this.request.Complete(failure);
            this.connection.Dispose();
        }

        private async Task<bool> ReadExactAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            var read = 0;
            while (read < buffer.Length)
            {
                var count = await this.connection.ReadAsync(buffer[read..], cancellationToken)
                    .ConfigureAwait(false);
                if (count == 0)
                    return false;

                read += count;
            }

            return true;
        }
    }
}
