using System.Buffers.Binary;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Reads and writes the gRPC length prefixed framing a BuildKit session is made of.
    /// </summary>
    internal static class GrpcFrames
    {
        /// <summary>
        /// The `Control.Info` method path, which is the capability probe.
        /// </summary>
        internal const string InfoPath = "/moby.buildkit.v1.Control/Info";

        /// <summary>
        /// The `Control.Session` method path, which every session starts with.
        /// </summary>
        internal const string SessionPath = "/moby.buildkit.v1.Control/Session";

        /// <summary>
        /// The `Control.Solve` method path.
        /// </summary>
        internal const string SolvePath = "/moby.buildkit.v1.Control/Solve";

        /// <summary>
        /// The `Control.Status` method path, which is the status stream.
        /// </summary>
        internal const string StatusPath = "/moby.buildkit.v1.Control/Status";

        /// <summary>
        /// The `FileSync.DiffCopy` method path the client serves.
        /// </summary>
        internal const string FileSyncDiffCopyPath = "/moby.filesync.v1.FileSync/DiffCopy";

        /// <summary>
        /// The `FileSend.DiffCopy` method path the daemon serves.
        /// </summary>
        internal const string FileSendDiffCopyPath = "/moby.filesync.v1.FileSend/DiffCopy";

        /// <summary>
        /// The `Secrets.GetSecret` method path the client serves.
        /// </summary>
        internal const string SecretsGetPath = "/moby.buildkit.secrets.v1.Secrets/GetSecret";

        /// <summary>
        /// The `SSH.CheckAgent` method path the client serves.
        /// </summary>
        internal const string SshCheckAgentPath = "/moby.sshforward.v1.SSH/CheckAgent";

        /// <summary>
        /// The `SSH.ForwardAgent` method path the client serves.
        /// </summary>
        internal const string SshForwardAgentPath = "/moby.sshforward.v1.SSH/ForwardAgent";

        /// <summary>
        /// Gets a value indicating whether the frame carries no payload.
        /// </summary>
        internal static ReadOnlyMemory<byte> Empty { get; } = new byte[] { 0, 0, 0, 0, 0 };

        /// <summary>
        /// Wraps a protobuf message in its gRPC frame.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static byte[] EncodeMessage(ReadOnlySpan<byte> message)
        {
            var frame = new byte[5 + message.Length];
            BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(1), (uint)message.Length);
            message.CopyTo(frame.AsSpan(5));
            return frame;
        }

        /// <summary>
        /// Wraps a length prefixed `BytesMessage` payload in its gRPC frame.
        /// </summary>
        /// <param name="payload">One message payload, which is the part of a frame that is not
        ///     its header.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static byte[] EncodeBytes(ReadOnlySpan<byte> payload)
            => EncodeMessage(Protobuf.BytesField(1, payload));

        /// <summary>
        /// Unwraps one gRPC frame into the protobuf message it carries.
        /// </summary>
        /// <param name="body">The message body the Engine returned.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static byte[] DecodeMessage(ReadOnlySpan<byte> body)
        {
            if (body.Length < 5)
                throw new BuildKitException("BuildKit returned a truncated gRPC message.");

            if (body[0] != 0)
                throw new BuildKitException("BuildKit returned a compressed gRPC message.");

            var length = BinaryPrimitives.ReadInt32BigEndian(body[1..]);
            if (length < 0 || body.Length != 5 + length)
                throw new BuildKitException("BuildKit returned a gRPC message with an invalid length.");

            return body[5..].ToArray();
        }

        /// <summary>
        /// Reads one whole gRPC frame off the connection.
        /// </summary>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership
        ///     of it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static async Task<byte[]?> ReadMessageAsync(Stream stream, CancellationToken cancellationToken)
        {
            var header = new byte[5];
            if (!await ReadExactAsync(stream, header, allowEnd: true, cancellationToken).ConfigureAwait(false))
                return null;

            if (header[0] != 0)
                throw new BuildKitException("BuildKit returned a compressed gRPC message.");

            var length = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(1));
            if (length < 0 || length > 16 * 1024 * 1024)
                throw new BuildKitException("BuildKit returned a gRPC message with an invalid length.");

            var message = new byte[length];
            if (length > 0
                && !await ReadExactAsync(stream, message, allowEnd: false, cancellationToken).ConfigureAwait(false))
            {
                throw new BuildKitException("BuildKit closed a gRPC message early.");
            }

            return message;
        }

        /// <summary>Splits a buffer of complete gRPC messages into decoded bodies.</summary>
        /// <param name="buffer">Concatenated gRPC frames.</param>
        /// <returns>The decoded message bodies.</returns>
        internal static List<byte[]> ReadAll(ReadOnlySpan<byte> buffer)
        {
            var messages = new List<byte[]>();
            var offset = 0;
            while (buffer.Length - offset >= 5)
            {
                if (buffer[offset] != 0)
                    throw new BuildKitException("BuildKit returned a compressed gRPC message.");

                var length = BinaryPrimitives.ReadInt32BigEndian(buffer[(offset + 1)..]);
                if (length < 0 || buffer.Length - offset - 5 < length)
                    throw new BuildKitException("BuildKit returned a gRPC message with an invalid length.");

                messages.Add(buffer.Slice(offset + 5, length).ToArray());
                offset += 5 + length;
            }

            return messages;
        }

        /// <summary>
        /// Writes one whole gRPC frame, which is all the client does with HTTP/2 data frames.
        /// </summary>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership
        ///     of it.</param>
        /// <param name="frame">The framed bytes to write, header included.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static async Task WriteAsync(Stream stream, ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
        {
            await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// The gRPC status an HTTP response carries, or null when the response carries none.
        /// </summary>
        /// <param name="response">The daemon's response for the operation.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static string? Status(HttpResponseMessage response)
        {
            if (response.TrailingHeaders.TryGetValues("grpc-status", out var trailing))
                return trailing.FirstOrDefault();

            if (response.Headers.TryGetValues("grpc-status", out var headers))
                return headers.FirstOrDefault();

            return null;
        }

        /// <summary>
        /// The gRPC status message an HTTP response carries, or an empty string.
        /// </summary>
        /// <param name="response">The daemon's response for the operation.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static string StatusDetail(HttpResponseMessage response)
        {
            string? message = null;
            if (response.TrailingHeaders.TryGetValues("grpc-message", out var trailing))
                message = trailing.FirstOrDefault();
            else if (response.Headers.TryGetValues("grpc-message", out var headers))
                message = headers.FirstOrDefault();

            if (string.IsNullOrWhiteSpace(message))
                return string.Empty;

            return ": " + Uri.UnescapeDataString(message);
        }

        private static async Task<bool> ReadExactAsync(
            Stream stream,
            Memory<byte> buffer,
            bool allowEnd,
            CancellationToken cancellationToken)
        {
            var read = 0;
            while (read < buffer.Length)
            {
                var count = await stream.ReadAsync(buffer[read..], cancellationToken).ConfigureAwait(false);
                if (count == 0)
                {
                    if (read == 0 && allowEnd)
                        return false;

                    throw new BuildKitException("BuildKit closed a gRPC message early.");
                }

                read += count;
            }

            return true;
        }
    }
}
