#pragma warning disable SA1204

using System.Buffers.Binary;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Neotales.Docker.BuildKit.Tests
{

    internal sealed class FakeBuildKit : IAsyncDisposable
    {
        private readonly WebApplication host;

        private FakeBuildKit(WebApplication host, BuildKitEndpoint endpoint, bool answerHealth)
        {
            this.host = host;
            this.Endpoint = endpoint;
            this.AnswerHealth = answerHealth;
        }

        async ValueTask IAsyncDisposable.DisposeAsync()
        {
            this.PrefaceGate.TrySetResult();
            this.HoldProbe?.TrySetResult();
            await this.host.StopAsync();
            await this.host.DisposeAsync();
        }

        internal BuildKitEndpoint Endpoint
        {
            get;
        }

        internal bool AnswerHealth
        {
            get;
        }

        internal TaskCompletionSource? HoldProbe
        {
            get;
            set;
        }

        internal List<string> OpenedSessions { get; } = [];

        /// <summary>
        /// Records each advertised session method exactly as it arrived on the
        /// wire. BuildKit lowercases and matches these one by one, so a joined
        /// header would hide every method.
        /// </summary>
        internal List<string> AdvertisedMethods { get; } = [];

        internal List<string> ClosedSessions { get; } = [];

        internal TaskCompletionSource HealthSeen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool AnswerFileSync
        {
            get;
            set;
        }

        internal string FileSyncDirectory { get; set; } = "dockerfile";

        /// <summary>When set, the session answers CheckAgent and ForwardAgent.</summary>
        internal string? SshId
        {
            get; set;
        }

        /// <summary>Payload size the fake daemon sends through the SSH relay.</summary>
        internal int SshPayloadBytes { get; set; } = 5;

        /// <summary>Bytes echoed back through the SSH relay so far.</summary>
        internal int EchoedCount
        {
            get; set;
        }

        internal TaskCompletionSource<int> Forwarded
        {
            get;
        } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal byte[]? SyncedDockerfile
        {
            get;
            private set;
        }

        internal TaskCompletionSource FileSyncSeen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int windowUpdates;

        internal int WindowUpdates
            => Volatile.Read(ref this.windowUpdates);

        internal int WindowReplenished
        {
            get; private set;
        }

        private int grantedCredit;

        internal int GrantedCredit
            => Volatile.Read(ref this.grantedCredit);

        internal Exception? Failure
        {
            get; private set;
        }

        internal byte[]? LastSolve
        {
            get;
            private set;
        }

        internal static async Task<FakeBuildKit> StartAsync(bool answerHealth, CancellationToken cancellationToken)
        {
            FakeBuildKit? fake = null;
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2);
            });
            var host = builder.Build();
            host.Run(context => fake!.HandleAsync(context));
            await host.StartAsync(cancellationToken);
            var addresses = host.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses;
            var address = addresses.Single(value => value.StartsWith("http://", StringComparison.Ordinal));
            var port = new Uri(address).Port;
            fake = new FakeBuildKit(
                host,
                BuildKitEndpoint.Parse($"tcp://127.0.0.1:{port}"),
                answerHealth);
            return fake;
        }

        internal TaskCompletionSource PrefaceGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool DelayPreface
        {
            get;
            set;
        }

        private async Task HandleAsync(HttpContext context)
        {
            if (context.Request.Path == GrpcFrames.InfoPath)
            {
                await this.WriteInfoAsync(context);
                return;
            }

            if (context.Request.Path == GrpcFrames.SolvePath)
            {
                await this.WriteSolveAsync(context);
                return;
            }

            if (context.Request.Path == GrpcFrames.StatusPath)
            {
                await WriteStatusAsync(context);
                return;
            }

            if (context.Request.Path == GrpcFrames.SessionPath)
            {
                await this.WriteSessionAsync(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }

        private async Task WriteInfoAsync(HttpContext context)
        {
            if (this.HoldProbe is not null)
                await this.HoldProbe.Task.WaitAsync(context.RequestAborted);

            context.Response.ContentType = "application/grpc";
            context.Response.DeclareTrailer("grpc-status");
            var payload = InfoPayload("github.com/moby/buildkit", "v0.23.2", "abc");
            await context.Response.Body.WriteAsync(GrpcFrames.EncodeMessage(payload), context.RequestAborted);
            context.Response.AppendTrailer("grpc-status", "0");
        }

        private static async Task WriteStatusAsync(HttpContext context)
        {
            context.Response.ContentType = "application/grpc";
            context.Response.DeclareTrailer("grpc-status");
            var vertex = new List<byte>();
            Protobuf.AppendString(vertex, 1, "sha256:vertex");
            Protobuf.AppendString(vertex, 3, "[internal] load build definition");
            var message = new List<byte>();
            Protobuf.AppendBytes(message, 1, [.. vertex]);
            await context.Response.Body.WriteAsync(
                GrpcFrames.EncodeMessage(message.ToArray()),
                context.RequestAborted);
            context.Response.AppendTrailer("grpc-status", "0");
        }

        private async Task WriteSessionAsync(HttpContext context)
        {
            var id = context.Request.Headers["x-docker-expose-session-uuid"].ToString();
            lock (this.AdvertisedMethods)
            {
                foreach (var value in context.Request.Headers["x-docker-expose-session-grpc-method"])
                    this.AdvertisedMethods.Add(value ?? string.Empty);
            }

            this.OpenedSessions.Add(id);
            context.Response.ContentType = "application/grpc";
            await context.Response.StartAsync(context.RequestAborted);
            try
            {
                if (this.DelayPreface)
                    await this.PrefaceGate.Task.WaitAsync(context.RequestAborted);

                await SessionPeer.RunAsync(
                    context.Request.Body,
                    context.Response.Body,
                    this.AnswerHealth,
                    this.AnswerFileSync,
                    this.FileSyncDirectory,
                    this.SshId,
                    this.SshPayloadBytes,
                    count => this.EchoedCount = count,
                    () => this.HealthSeen.TrySetResult(),
                    bytes =>
                    {
                        this.SyncedDockerfile = bytes;
                        this.FileSyncSeen.TrySetResult();
                    },
                    count => this.Forwarded.TrySetResult(count),
                    increment =>
                    {
                        Interlocked.Add(ref this.windowUpdates, 1);
                        this.WindowReplenished += increment;
                    },
                    increment => Interlocked.Add(ref this.grantedCredit, increment),
                    context.RequestAborted);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                this.Failure = exception;
            }
            finally
            {
                this.ClosedSessions.Add(id);
            }
        }

        private async Task WriteSolveAsync(HttpContext context)
        {
            using var memory = new MemoryStream();
            await context.Request.Body.CopyToAsync(memory, context.RequestAborted);
            this.LastSolve = memory.ToArray();
            context.Response.ContentType = "application/grpc";
            context.Response.DeclareTrailer("grpc-status");
            await context.Response.Body.WriteAsync(GrpcFrames.Empty, context.RequestAborted);
            context.Response.AppendTrailer("grpc-status", "0");
        }

        private static byte[] InfoPayload(string package, string version, string revision)
        {
            var nested = Concat(Text(1, package), Text(2, version), Text(3, revision));
            return Bytes(1, nested);
        }

        private static byte[] Text(int field, string value)
            => Bytes(field, Encoding.UTF8.GetBytes(value));

        private static byte[] Bytes(int field, byte[] data)
        {
            var output = new List<byte> { (byte)((field << 3) | 2) };
            output.Add((byte)data.Length);
            output.AddRange(data);
            return [.. output];
        }

        private static byte[] Concat(params byte[][] parts)
        {
            var output = new List<byte>();
            foreach (var part in parts)
                output.AddRange(part);

            return [.. output];
        }
    }

    internal static class SessionPeer
    {
        private const int DefaultWindow = 65535;

        /// <summary>
        /// Allocates stream ids the way a server must: even, strictly increasing.
        /// Stream 1 belongs to the session request itself and is never a sub-call.
        /// </summary>
        private sealed class StreamAllocator
        {
            private int next = 2;

            internal int Take()
            {
                var id = this.next;
                this.next += 2;
                return id;
            }
        }

        private static readonly byte[] requestPacket = [0, 0, 0, 0, 4, 0x08, 0x01, 0x18, 0x00];

        private static readonly byte[] finPacket = [0, 0, 0, 0, 2, 0x08, 0x03];

        private static ReadOnlySpan<byte> Preface => "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"u8;

        internal static async Task RunAsync(
            Stream request,
            Stream response,
            bool health,
            bool fileSync,
            string fileSyncDirectory,
            string? sshId,
            int sshPayloadBytes,
            Action<int> echoCount,
            Action healthSeen,
            Action<byte[]> fileSeen,
            Action<int> forwarded,
            Action<int> windowUpdateSeen,
            Action<int> creditGranted,
            CancellationToken cancellationToken)
        {
            var settings = Frame(4, 0, 0, []);
            var opening = new byte[Preface.Length + settings.Length];
            Preface.CopyTo(opening);
            settings.CopyTo(opening.AsSpan(Preface.Length));
            await GrpcFrames.WriteAsync(response, GrpcFrames.EncodeBytes(opening), cancellationToken);

            var streams = new StreamAllocator();
            var inbound = new List<byte>();
            var sawAck = false;
            while (!sawAck)
            {
                if (!await ReadPayloadAsync(request, inbound, cancellationToken))
                    throw new InvalidOperationException("Session ended before HTTP/2 settings were acknowledged.");

                sawAck = Consume(inbound, frame =>
                {
                    if (frame.Type == 8)
                    {
                        windowUpdateSeen(1);
                    }

                    return frame.Type == 4 && (frame.Flags & 0x1) != 0;
                });
            }

            if (health)
            {
                await GrpcFrames.WriteAsync(
                    response,
                    GrpcFrames.EncodeBytes(HealthRequest(streams.Take())),
                    cancellationToken);
                var sawStatus = false;
                while (!sawStatus)
                {
                    if (!await ReadPayloadAsync(request, inbound, cancellationToken))
                        throw new InvalidOperationException("Session ended before the health response.");

                    sawStatus = Consume(inbound, static frame => ContainsStatus(frame.Payload));
                }

                healthSeen();
            }

            if (fileSync)
            {
                await DiffCopyAsync(
                    request,
                    response,
                    inbound,
                    streams,
                    fileSyncDirectory,
                    fileSeen,
                    increment => windowUpdateSeen(increment),
                    creditGranted,
                    cancellationToken);
            }

            if (sshId is not null)
            {
                await SshAsync(
                    request,
                    response,
                    inbound,
                    streams,
                    sshId,
                    sshPayloadBytes,
                    forwarded,
                    creditGranted,
                    echoCount,
                    cancellationToken);
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        private static async Task DiffCopyAsync(
            Stream request,
            Stream response,
            List<byte> inbound,
            StreamAllocator streams,
            string directory,
            Action<byte[]> fileSeen,
            Action<int> windowUpdateSeen,
            Action<int> creditGranted,
            CancellationToken cancellationToken)
        {
            var streamId = streams.Take();
            await GrpcFrames.WriteAsync(
                response,
                GrpcFrames.EncodeBytes(DiffCopyHeaders(directory, streamId)),
                cancellationToken);
            var messages = new List<byte>();
            var data = new List<byte>();
            var requested = false;
            var finished = false;
            var responded = false;
            var streamBudget = DefaultWindow;
            var connectionBudget = DefaultWindow;
            while (!responded)
            {
                if (!await ReadPayloadAsync(request, inbound, cancellationToken))
                    throw new InvalidOperationException("Session ended during file sync.");

                while (TryPopFrame(inbound, out var frame))
                {
                    if (frame.Type == 8)
                    {
                        // The client may only grant credit for what we send, so an
                        // update without a matching budget is a client bug.
                        var increment = Increment(frame);
                        windowUpdateSeen(increment);
                        continue;
                    }

                    if (frame.Type == 1 && (frame.Flags & 0x1) != 0)
                    {
                        // Response trailers end the client-as-server sub-call.
                        responded = true;
                        continue;
                    }

                    if (frame.Type != 0 || (frame.Flags & 0x1) != 0)
                        continue;

                    if (frame.StreamId != 0 && frame.Payload.Length > streamBudget)
                    {
                        throw new InvalidOperationException(
                            "Session exceeded its HTTP/2 stream window.");
                    }

                    if (frame.Payload.Length > connectionBudget)
                    {
                        throw new InvalidOperationException(
                            "Session exceeded its HTTP/2 connection window.");
                    }

                    streamBudget -= frame.Payload.Length;
                    connectionBudget -= frame.Payload.Length;
                    if (streamBudget == 0)
                    {
                        await SendWindowAsync(
                            response,
                            frame.StreamId,
                            DefaultWindow,
                            creditGranted,
                            cancellationToken);
                        streamBudget = DefaultWindow;
                    }

                    if (connectionBudget == 0)
                    {
                        await SendWindowAsync(
                            response,
                            0,
                            DefaultWindow,
                            creditGranted,
                            cancellationToken);
                        connectionBudget = DefaultWindow;
                    }

                    messages.AddRange(frame.Payload);
                    while (TryPopGrpc(messages, out var message))
                    {
                        if (message.Length == 0)
                        {
                            if (!requested)
                            {
                                requested = true;
                                await SendPacketAsync(
                                    response,
                                    streamId,
                                    requestPacket,
                                    cancellationToken);
                            }

                            continue;
                        }

                        Protobuf.ReadPacket(message, out var type, out _, out var payload);
                        if (type == 2 && payload.Length == 0)
                        {
                            await SendPacketAsync(response, streamId, finPacket, cancellationToken);
                        }
                        else if (type == 2)
                        {
                            data.AddRange(payload);
                        }
                        else if (type == 3)
                        {
                            finished = true;
                        }
                    }
                }
            }

            if (!finished)
            {
                throw new InvalidOperationException(
                    "Client closed file sync before the finish packet.");
            }

            fileSeen([.. data]);
        }

        private static int Increment(Http2Frame frame)
        {
            if (frame.Payload.Length != 4)
                throw new InvalidOperationException("Session sent a short HTTP/2 window update.");

            var increment = BinaryPrimitives.ReadUInt32BigEndian(frame.Payload);
            if ((increment & 0x7fffffff) == 0)
                throw new InvalidOperationException("Session sent an empty HTTP/2 window update.");

            return (int)(increment & 0x7fffffff);
        }

        private static async Task SendPacketAsync(
            Stream response,
            int streamId,
            byte[] packet,
            CancellationToken cancellationToken)
        {
            var frame = Frame(0, 0, streamId, packet);
            await GrpcFrames.WriteAsync(response, GrpcFrames.EncodeBytes(frame), cancellationToken);
        }

        private static async Task SshAsync(
            Stream request,
            Stream response,
            List<byte> inbound,
            StreamAllocator streams,
            string id,
            int payloadBytes,
            Action<int> forwardedSeen,
            Action<int> creditGranted,
            Action<int> echoCount,
            CancellationToken cancellationToken)
        {
            // HTTP/2 stream ids increase and are never reused, so ForwardAgent
            // cannot share CheckAgent's stream.
            var checkStream = streams.Take();
            var forwardStream = streams.Take();
            await SendHeadersAsync(
                response,
                checkStream,
                SshHeaders(GrpcFrames.SshCheckAgentPath, null),
                cancellationToken);
            await SendGrpcAsync(
                response,
                checkStream,
                Text(1, id),
                endStream: true,
                cancellationToken);
            var checkStatus = (await ReadReplyAsync(
                request,
                checkStream,
                inbound,
                requireMessage: true,
                cancellationToken).ConfigureAwait(false)).status;
            if (checkStatus != "0")
                throw new InvalidOperationException($"CheckAgent returned grpc-status {checkStatus}.");

            // ForwardAgent is a bidirectional byte relay. Read the response status
            // first: a real daemon stops when the client refuses the agent.
            await SendHeadersAsync(
                response,
                forwardStream,
                SshHeaders(GrpcFrames.SshForwardAgentPath, id),
                cancellationToken);
            var refused = await ReadRefusalAsync(request, forwardStream, inbound, cancellationToken);
            if (refused is not null)
            {
                forwardedSeen(-1);
                return;
            }

            await SendGrpcAsync(
                response,
                forwardStream,
                Payload(payloadBytes),
                endStream: false,
                cancellationToken);

            var echoed = new List<byte>();
            var messages = new List<byte>();
            var window = DefaultWindow;
            var connection = DefaultWindow;
            var halfClosed = false;
            while (true)
            {
                if (!await ReadPayloadAsync(request, inbound, cancellationToken))
                    throw new InvalidOperationException("Session ended during the SSH relay.");

                while (TryPopFrame(inbound, out var frame))
                {
                    if (frame.Type == 1 && (frame.Flags & 0x1) != 0)
                    {
                        // Only trailers end the stream, so the status is known here.
                        var status = Status(frame.Payload);
                        if (!halfClosed)
                        {
                            forwardedSeen(-1);
                            return;
                        }

                        if (status != "0")
                            throw new InvalidOperationException($"ForwardAgent ended with {status}.");

                        forwardedSeen(echoed.Count);
                        return;
                    }

                    if (frame.Type != 0 || halfClosed)
                        continue;

                    if (frame.Payload.Length > window)
                    {
                        throw new InvalidOperationException(
                            "Session exceeded its HTTP/2 SSH stream window.");
                    }

                    if (frame.Payload.Length > connection)
                    {
                        throw new InvalidOperationException(
                            "Session exceeded its HTTP/2 connection window.");
                    }

                    window -= frame.Payload.Length;
                    connection -= frame.Payload.Length;

                    // Replenish below half a window. Waiting for an exact zero
                    // strands credit because frames rarely divide the window.
                    if (window < DefaultWindow / 2)
                    {
                        await SendWindowAsync(
                            response,
                            forwardStream,
                            DefaultWindow - window,
                            creditGranted,
                            cancellationToken);
                        window = DefaultWindow;
                    }

                    if (connection < DefaultWindow / 2)
                    {
                        await SendWindowAsync(
                            response,
                            0,
                            DefaultWindow - connection,
                            creditGranted,
                            cancellationToken);
                        connection = DefaultWindow;
                    }

                    messages.AddRange(frame.Payload);
                    while (TryPopGrpc(messages, out var message))
                        echoed.AddRange(ReadData(message));

                    echoCount(echoed.Count);
                }

                // Once the whole payload came back, half-close as buildkitd does
                // when the step finishes, then wait for the trailers.
                if (!halfClosed && echoed.Count >= payloadBytes)
                {
                    halfClosed = true;
                    await SendGrpcAsync(
                        response,
                        forwardStream,
                        [],
                        endStream: true,
                        cancellationToken);
                }
            }
        }

        /// <summary>
        /// Waits for the client's response to ForwardAgent. Returns null when the
        /// client accepted the relay, or the gRPC status when it refused.
        /// </summary>
        private static async Task<string?> ReadRefusalAsync(
            Stream request,
            int streamId,
            List<byte> inbound,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                if (!await ReadPayloadAsync(request, inbound, cancellationToken))
                    throw new InvalidOperationException("Session ended before the SSH response.");

                while (TryPopFrame(inbound, out var frame))
                {
                    if (frame.Type != 1 || frame.StreamId != streamId)
                        continue;

                    if ((frame.Flags & 0x1) != 0)
                        return Status(frame.Payload);

                    return null;
                }
            }
        }

        private static byte[] ReadData(byte[] message)
            => Protobuf.ReadBytesField(message, 1);

        private static async Task SendHeadersAsync(
            Stream response,
            int streamId,
            byte[] block,
            CancellationToken cancellationToken)
        {
            await GrpcFrames.WriteAsync(
                response,
                GrpcFrames.EncodeBytes(Frame(1, 0x4, streamId, block)),
                cancellationToken);
        }

        private static async Task SendGrpcAsync(
            Stream response,
            int streamId,
            byte[] message,
            bool endStream,
            CancellationToken cancellationToken)
        {
            var frame = Frame(0, endStream ? 0x1 : 0x0, streamId, GrpcFrames.EncodeMessage(message));
            await GrpcFrames.WriteAsync(
                response,
                GrpcFrames.EncodeBytes(frame),
                cancellationToken);
        }

        private static string Status(byte[] payload)
        {
            // TrailerFrame writes the name as a literal, so the value follows the
            // ASCII name and a 7-bit-prefixed length.
            var marker = Encoding.ASCII.GetBytes("grpc-status");
            var index = -1;
            for (var start = 0; start + marker.Length <= payload.Length; start++)
            {
                var match = true;
                for (var offset = 0; offset < marker.Length; offset++)
                {
                    if (payload[start + offset] != marker[offset])
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                {
                    index = start;
                    break;
                }
            }

            if (index < 0)
                return string.Empty;

            var offset2 = index + marker.Length;
            if (offset2 >= payload.Length)
                return string.Empty;

            var length = payload[offset2];
            offset2++;
            if (offset2 + length > payload.Length)
                return string.Empty;

            return Encoding.ASCII.GetString(payload, offset2, length);
        }

        private static byte[] SshHeaders(string path, string? id)
        {
            var block = new List<byte> { 0x83, 0x86 };
            WriteName(block, 4, path);
            WriteName(block, 1, "localhost");
            WriteName(block, 31, "application/grpc");
            if (id is not null)
                WriteLiteral(block, "buildkit.ssh.id", id);

            return [.. block];
        }

        private static byte[] Payload(int size)
        {
            var bytes = new byte[size];
            for (var index = 0; index < size; index++)
                bytes[index] = (byte)('a' + (index % 26));

            var output = new List<byte> { 0x0a };
            var length = bytes.Length;
            while (length >= 128)
            {
                output.Add((byte)(length | 0x80));
                length >>= 7;
            }

            output.Add((byte)length);
            output.AddRange(bytes);
            return [.. output];
        }

        private static byte[] Text(int field, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            var output = new List<byte> { (byte)((field << 3) | 2) };
            output.Add((byte)bytes.Length);
            output.AddRange(bytes);
            return [.. output];
        }

        private static async Task SendWindowAsync(
            Stream response,
            int streamId,
            int increment,
            Action<int> creditGranted,
            CancellationToken cancellationToken)
        {
            creditGranted(increment);
            var payload = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(payload, (uint)increment);
            var frame = Frame(8, 0, streamId, payload);
            await GrpcFrames.WriteAsync(response, GrpcFrames.EncodeBytes(frame), cancellationToken);
        }

        /// <summary>
        /// Reads a unary reply. A real gRPC client fails when the trailers arrive
        /// without a reply message, so a caller can require one.
        /// </summary>
        /// <param name="request">The session request stream.</param>
        /// <param name="streamId">The stream to read.</param>
        /// <param name="inbound">The buffered session bytes.</param>
        /// <param name="requireMessage">Whether a reply message must arrive.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The grpc-status and whether a message was seen.</returns>
        private static async Task<(string status, bool hasMessage)> ReadReplyAsync(
            Stream request,
            int streamId,
            List<byte> inbound,
            bool requireMessage,
            CancellationToken cancellationToken)
        {
            var hasMessage = false;
            var status = string.Empty;
            while (true)
            {
                if (!await ReadPayloadAsync(request, inbound, cancellationToken))
                    throw new InvalidOperationException("Session ended before a gRPC status.");

                while (TryPopFrame(inbound, out var frame))
                {
                    if (frame.StreamId != streamId || frame.Type != 0)
                        continue;

                    if ((frame.Flags & 0x1) == 0)
                    {
                        hasMessage = true;
                        continue;
                    }

                    status = Status(frame.Payload);
                }

                if (status.Length == 0)
                    continue;

                if (requireMessage && !hasMessage)
                    throw new InvalidOperationException("A gRPC reply arrived without a message.");

                return (status, hasMessage);
            }
        }

        private static async Task<bool> ReadPayloadAsync(Stream request, List<byte> inbound, CancellationToken cancellationToken)
        {
            var message = await GrpcFrames.ReadMessageAsync(request, cancellationToken);
            if (message is null)
                return false;

            inbound.AddRange(Protobuf.ReadBytesField(message, 1));
            return true;
        }

        private static bool Consume(List<byte> inbound, Func<Http2Frame, bool> match)
        {
            var found = false;
            while (inbound.Count >= 9)
            {
                var length = (inbound[0] << 16) | (inbound[1] << 8) | inbound[2];
                if (inbound.Count < 9 + length)
                    return found;

                var frame = Parse(inbound, length);
                inbound.RemoveRange(0, 9 + length);
                if (match(frame))
                    found = true;
            }

            return found;
        }

        private static bool ContainsStatus(byte[] payload)
            => Encoding.ASCII.GetString(payload).Contains("grpc-status", StringComparison.Ordinal);

        private static bool TryPopFrame(List<byte> inbound, out Http2Frame frame)
        {
            frame = default;
            if (inbound.Count < 9)
                return false;

            var length = (inbound[0] << 16) | (inbound[1] << 8) | inbound[2];
            if (inbound.Count < 9 + length)
                return false;

            frame = Parse(inbound, length);
            inbound.RemoveRange(0, 9 + length);
            return true;
        }

        private static Http2Frame Parse(List<byte> inbound, int length)
        {
            var streamId = BinaryPrimitives.ReadInt32BigEndian(
                CollectionsMarshal.AsSpan(inbound).Slice(5, 4));
            return new Http2Frame(
                inbound[3],
                inbound[4],
                inbound.GetRange(9, length).ToArray(),
                streamId & 0x7fffffff);
        }

        private static bool TryPopGrpc(List<byte> inbound, out byte[] message)
        {
            message = [];
            if (inbound.Count < 5)
                return false;

            var length = (inbound[1] << 24) | (inbound[2] << 16) | (inbound[3] << 8) | inbound[4];
            if (length < 0 || inbound.Count < 5 + length)
                return false;

            message = inbound.GetRange(5, length).ToArray();
            inbound.RemoveRange(0, 5 + length);
            return true;
        }

        private static byte[] DiffCopyHeaders(string directory, int streamId)
        {
            var block = new List<byte> { 0x83, 0x86 };
            WriteName(block, 4, GrpcFrames.FileSyncDiffCopyPath);
            WriteName(block, 1, "localhost");
            WriteName(block, 31, "application/grpc");
            WriteLiteral(block, "dir-name", directory);
            return Frame(1, 0x4, streamId, block.ToArray());
        }

        private static void WriteLiteral(List<byte> block, string name, string value)
        {
            block.Add(0);
            var nameBytes = Encoding.ASCII.GetBytes(name);
            block.Add((byte)nameBytes.Length);
            block.AddRange(nameBytes);
            var valueBytes = Encoding.ASCII.GetBytes(value);
            block.Add((byte)valueBytes.Length);
            block.AddRange(valueBytes);
        }

        private static byte[] HealthRequest(int streamId)
        {
            var block = new List<byte> { 0x83, 0x86 };
            WriteName(block, 4, "/grpc.health.v1.Health/Check");
            WriteName(block, 1, "localhost");
            WriteName(block, 31, "application/grpc");
            var headers = Frame(1, 0x4, streamId, block.ToArray());
            var data = Frame(0, 0x1, streamId, [0, 0, 0, 0, 0]);
            var request = new byte[headers.Length + data.Length];
            headers.CopyTo(request);
            data.CopyTo(request.AsSpan(headers.Length));
            return request;
        }

        private static void WriteName(List<byte> block, int nameIndex, string value)
        {
            var max = 15;
            if (nameIndex < max)
            {
                block.Add((byte)nameIndex);
            }
            else
            {
                block.Add((byte)max);
                block.Add((byte)(nameIndex - max));
            }

            var bytes = Encoding.ASCII.GetBytes(value);
            block.Add((byte)bytes.Length);
            block.AddRange(bytes);
        }

        private static byte[] Frame(int type, int flags, int streamId, byte[] payload)
        {
            var frame = new byte[9 + payload.Length];
            frame[0] = (byte)((payload.Length >> 16) & 0xff);
            frame[1] = (byte)((payload.Length >> 8) & 0xff);
            frame[2] = (byte)(payload.Length & 0xff);
            frame[3] = (byte)type;
            frame[4] = (byte)flags;
            frame[8] = (byte)streamId;
            payload.CopyTo(frame.AsSpan(9));
            return frame;
        }

        private readonly record struct Http2Frame(int Type, int Flags, byte[] Payload, int StreamId);
    }
}
