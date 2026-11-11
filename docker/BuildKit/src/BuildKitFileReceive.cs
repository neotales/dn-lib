using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Receives a FileSend DiffCopy stream. BuildKit writes the docker, oci, or
    /// tar exporter as raw <c>BytesMessage</c> chunks, not fsutil packets.
    /// </summary>
    internal sealed class BuildKitFileReceive
    {
        private readonly List<byte> content = [];

        private readonly List<byte> pending = [];

        /// <summary>
        /// Gets a value indicating whether every declared byte has arrived. A partial file is never
        /// handed to the client.
        /// </summary>
        internal bool Completed
        {
            get;
            private set;
        }

        /// <summary>
        /// Gets the bytes received so far, in the order the frames arrived.
        /// </summary>
        internal byte[] Content
            => [.. this.content];

        /// <summary>
        /// Folds one `BytesMessage` payload into the file being received.
        /// </summary>
        /// <param name="payload">One message payload, which is the part of a frame that is not
        ///     its header.</param>
        internal void Accept(ReadOnlySpan<byte> payload)
        {
            this.pending.AddRange(payload);
            while (!this.Completed && TryTakeMessage(this.pending, out var message))
            {
                var chunk = Protobuf.ReadBytesField(message, 1);
                if (chunk.Length > 0)
                    this.content.AddRange(chunk);
            }
        }

        /// <summary>
        /// Marks the receive complete once the declared payload length has been read.
        /// </summary>
        internal void Finish()
            => this.Completed = true;

        private static bool TryTakeMessage(List<byte> buffer, out byte[] message)
        {
            message = [];
            if (buffer.Count < 5)
                return false;

            if (buffer[0] != 0)
                throw new BuildKitException("BuildKit file send sent a compressed gRPC message.");

            var length = BinaryPrimitives.ReadInt32BigEndian(
                CollectionsMarshal.AsSpan(buffer).Slice(1, 4));
            if (length < 0 || length > 4 * 1024 * 1024)
            {
                throw new BuildKitException(
                    "BuildKit file send sent a gRPC message with an invalid length.");
            }

            if (buffer.Count < 5 + length)
                return false;

            message = [.. buffer.GetRange(5, length)];
            buffer.RemoveRange(0, 5 + length);
            return true;
        }
    }
}
