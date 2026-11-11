#pragma warning disable SA1204

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Initializes the sync that serves one session's file set.
    /// </summary>
    internal sealed class BuildKitFileSync
    {
        private const int PacketRequest = 1;

        private const int PacketData = 2;

        private const int PacketFin = 3;

        private const int PacketError = 4;

        private const int FileMode = 420;

        private const int ChunkSize = 8192;

        private readonly BuildKitLocalFiles? files;

        private readonly List<(string path, byte[] content, bool directory)> entries = [];

        private readonly List<byte> pending = [];

        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitFileSync"/> class.
        /// <para>
        /// the sync that serves one session's file set.
        /// </para>
        /// </summary>
        /// <param name="files">The local files the session serves over DiffCopy.</param>
        internal BuildKitFileSync(BuildKitLocalFiles? files)
        {
            this.files = files;
        }

        /// <summary>
        /// Gets a value indicating whether every declared byte has arrived.
        /// </summary>
        internal bool Completed
        {
            get;
            private set;
        }

        /// <summary>
        /// Starts a DiffCopy for one directory and returns the packets to write, or the status the
        /// daemon refuses with.
        /// </summary>
        /// <param name="directory">The BuildKit session directory name, which is the dockerfile
        ///     or the context.</param>
        /// <param name="packets">The framed messages to write to the daemon.</param>
        /// <param name="status">The status string the daemon refuses a directory with.</param>
        /// <returns>The value the Engine returned.</returns>
        internal bool TryStart(string? directory, out List<byte[]> packets, out string status)
        {
            packets = [];
            if (this.files is null)
            {
                status = "12";
                return false;
            }

            if (string.IsNullOrEmpty(directory) || !this.files.TryGet(directory, out var found))
            {
                status = "5";
                return false;
            }

            status = "0";
            this.entries.AddRange(WithDirectories(found));
            foreach (var entry in this.entries)
                packets.Add(StatPacket(entry));

            packets.Add(GrpcFrames.EncodeMessage([]));
            return true;
        }

        /// <summary>
        /// Consumes one DiffCopy response message and returns the next packets to write.
        /// </summary>
        /// <param name="payload">One message payload, which is the part of a frame that is not
        ///     its header.</param>
        /// <returns>The value the Engine returned.</returns>
        internal List<byte[]> Accept(ReadOnlySpan<byte> payload)
        {
            this.pending.AddRange(payload);
            var replies = new List<byte[]>();
            while (!this.Completed && TryTakeMessage(this.pending, out var message))
                this.Handle(message, replies);

            return replies;
        }

        private void Handle(byte[] message, List<byte[]> replies)
        {
            Protobuf.ReadPacket(message, out var type, out var id, out var data);
            if (type == PacketError)
            {
                var text = Encoding.UTF8.GetString(data);
                throw new BuildKitException($"BuildKit file sync failed: {text}");
            }

            if (type == PacketRequest)
            {
                if (id >= (uint)this.entries.Count)
                    throw new BuildKitException($"BuildKit requested unknown file id {id}.");

                var entry = this.entries[(int)id];
                replies.AddRange(FilePackets(id, entry.directory ? [] : entry.content));
                return;
            }

            if (type != PacketFin)
                return;

            replies.Add(FinPacket());
            this.Completed = true;
        }

        private static List<(string path, byte[] content, bool directory)> WithDirectories(
            IReadOnlyList<(string path, byte[] content)> files)
        {
            var ordered = new SortedDictionary<string, (byte[] content, bool directory)>(
                StringComparer.Ordinal);
            foreach (var file in files)
            {
                var parts = file.path.Split('/');
                var current = string.Empty;
                for (var index = 0; index < parts.Length - 1; index++)
                {
                    current = current.Length == 0
                        ? parts[index]
                        : current + "/" + parts[index];
                    ordered.TryAdd(current, ([], true));
                }

                ordered[file.path] = (file.content, false);
            }

            var entries = new List<(string path, byte[] content, bool directory)>(ordered.Count);
            foreach (var pair in ordered)
                entries.Add((pair.Key, pair.Value.content, pair.Value.directory));

            return entries;
        }

        private static byte[] StatPacket((string path, byte[] content, bool directory) entry)
        {
            var stat = new List<byte>();
            Protobuf.AppendString(stat, 1, entry.path);
            var mode = entry.directory ? (1ul << 31) | 493ul : (ulong)FileMode;
            Protobuf.AppendVarintField(stat, 2, mode);
            if (!entry.directory)
                Protobuf.AppendVarintField(stat, 5, (ulong)entry.content.Length);
            var packet = new List<byte>();
            Protobuf.AppendBytes(packet, 2, [.. stat]);
            return GrpcFrames.EncodeMessage([.. packet]);
        }

        private static List<byte[]> FilePackets(uint id, byte[] content)
        {
            var packets = new List<byte[]>();
            var offset = 0;
            while (offset < content.Length)
            {
                var count = Math.Min(ChunkSize, content.Length - offset);
                packets.Add(DataPacket(id, content.AsSpan(offset, count)));
                offset += count;
            }

            packets.Add(DataPacket(id, []));
            return packets;
        }

        private static byte[] DataPacket(uint id, ReadOnlySpan<byte> data)
        {
            var body = new List<byte>();
            Protobuf.AppendVarintField(body, 1, PacketData);
            Protobuf.AppendVarintField(body, 3, id);
            if (!data.IsEmpty)
                Protobuf.AppendBytes(body, 4, data);

            return GrpcFrames.EncodeMessage([.. body]);
        }

        private static byte[] FinPacket()
        {
            var body = new List<byte>();
            Protobuf.AppendVarintField(body, 1, PacketFin);
            return GrpcFrames.EncodeMessage([.. body]);
        }

        private static bool TryTakeMessage(List<byte> buffer, out byte[] message)
        {
            message = [];
            if (buffer.Count < 5)
                return false;

            if (buffer[0] != 0)
                throw new BuildKitException("BuildKit file sync sent a compressed gRPC message.");

            var length = BinaryPrimitives.ReadInt32BigEndian(CollectionsMarshal.AsSpan(buffer).Slice(1, 4));
            if (length < 0 || length > 1024 * 1024)
                throw new BuildKitException("BuildKit file sync sent a gRPC message with an invalid length.");

            if (buffer.Count < 5 + length)
                return false;

            message = [.. buffer.GetRange(5, length)];
            buffer.RemoveRange(0, 5 + length);
            return true;
        }
    }
}
