#pragma warning disable SA1518

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Buffers a gRPC byte stream and yields the payloads of each complete
    /// <c>BytesMessage</c>. A message may be split across frames, so partial
    /// input is retained until the rest arrives.
    /// </summary>
    internal sealed class GrpcChunkReader
    {
        private const int MaxMessage = 16 * 1024 * 1024;

        private readonly List<byte> pending = [];

        /// <summary>Feeds raw bytes and returns the payloads that completed.</summary>
        /// <param name="payload">Bytes from a DATA frame.</param>
        /// <returns>One entry per complete <c>BytesMessage.data</c>.</returns>
        internal List<byte[]> Accept(ReadOnlySpan<byte> payload)
        {
            this.pending.AddRange(payload);
            var chunks = new List<byte[]>();
            while (TryTakeMessage(this.pending, out var message))
            {
                var chunk = Protobuf.ReadBytesField(message, 1);
                if (chunk.Length > 0)
                    chunks.Add(chunk);
            }

            return chunks;
        }

        private static bool TryTakeMessage(List<byte> buffer, out byte[] message)
        {
            message = [];
            if (buffer.Count < 5)
                return false;

            if (buffer[0] != 0)
                throw new BuildKitException("BuildKit returned a compressed gRPC message.");

            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(buffer).Slice(1, 4));
            if (length < 0 || length > MaxMessage)
                throw new BuildKitException("BuildKit returned a gRPC message with an invalid length.");

            if (buffer.Count < 5 + length)
                return false;

            message = [.. buffer.GetRange(5, length)];
            buffer.RemoveRange(0, 5 + length);
            return true;
        }
    }
}
