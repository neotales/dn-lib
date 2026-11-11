using System.Text;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Reads and writes the subset of protobuf the BuildKit messages are made of.
    /// </summary>
    internal static class Protobuf
    {
        /// <summary>
        /// A length delimited field carrying bytes, with its tag and length already written.
        /// </summary>
        /// <param name="field">The protobuf field number the value is written under.</param>
        /// <param name="data">The bytes to write or that were read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static byte[] BytesField(int field, ReadOnlySpan<byte> data)
        {
            var tag = (field << 3) | 2;
            var length = Varint(data.Length);
            var output = new byte[length.Length + data.Length + Varint(tag).Length];
            var offset = 0;
            offset += Copy(Varint(tag), output, offset);
            offset += Copy(length, output, offset);
            data.CopyTo(output.AsSpan(offset));
            return output;
        }

        /// <summary>
        /// Reads a string field, or null when the message does not carry it.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <param name="fieldNumber">The protobuf field number to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static string? ReadStringField(ReadOnlySpan<byte> message, int fieldNumber)
        {
            var reader = new Reader(message);
            while (reader.TryReadTag(out var field, out var wire))
            {
                if (field == fieldNumber && wire == 2)
                    return Encoding.UTF8.GetString(reader.ReadBytes());

                reader.Skip(wire);
            }

            return null;
        }

        /// <summary>
        /// Walks a message field by field, which is the only way to read an unknown shape safely.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <param name="type">The exporter, driver or log type name, in the Engine's own
        ///     spelling.</param>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="data">The bytes to write or that were read.</param>
        internal static void ReadPacket(
            ReadOnlySpan<byte> message,
            out int type,
            out uint id,
            out byte[] data)
        {
            type = 0;
            id = 0;
            data = [];
            var reader = new Reader(message);
            while (reader.TryReadTag(out var field, out var wire))
            {
                if (field == 1 && wire == 0)
                {
                    type = reader.ReadVarint();
                    continue;
                }

                if (field == 3 && wire == 0)
                {
                    id = (uint)reader.ReadVarint();
                    continue;
                }

                if (field == 4 && wire == 2)
                {
                    data = reader.ReadBytes().ToArray();
                    continue;
                }

                reader.Skip(wire);
            }
        }

        /// <summary>
        /// Appends a string field.
        /// </summary>
        /// <param name="output">The list the decoded values are appended to.</param>
        /// <param name="field">The protobuf field number the value is written under.</param>
        /// <param name="value">The value being written or read, already rendered as the wire
        ///     format wants it.</param>
        internal static void AppendString(List<byte> output, int field, string value)
            => AppendBytes(output, field, Encoding.UTF8.GetBytes(value));

        /// <summary>
        /// Appends a length delimited bytes field.
        /// </summary>
        /// <param name="output">The list the decoded values are appended to.</param>
        /// <param name="field">The protobuf field number the value is written under.</param>
        /// <param name="data">The bytes to write or that were read.</param>
        internal static void AppendBytes(List<byte> output, int field, ReadOnlySpan<byte> data)
        {
            AppendVarint(output, (ulong)((field << 3) | 2));
            AppendVarint(output, (ulong)data.Length);
            foreach (var item in data)
                output.Add(item);
        }

        /// <summary>
        /// Appends a varint field.
        /// </summary>
        /// <param name="output">The list the decoded values are appended to.</param>
        /// <param name="field">The protobuf field number the value is written under.</param>
        /// <param name="value">The value being written or read, already rendered as the wire
        ///     format wants it.</param>
        internal static void AppendVarintField(List<byte> output, int field, ulong value)
        {
            AppendVarint(output, (ulong)((field << 3) | 0));
            AppendVarint(output, value);
        }

        /// <summary>
        /// Reads a length delimited field, or null when the message does not carry it.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <param name="fieldNumber">The protobuf field number to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static byte[] ReadBytesField(ReadOnlySpan<byte> message, int fieldNumber)
        {
            var reader = new Reader(message);
            while (reader.TryReadTag(out var field, out var wire))
            {
                if (field == fieldNumber && wire == 2)
                    return reader.ReadBytes().ToArray();

                reader.Skip(wire);
            }

            return [];
        }

        /// <summary>
        /// Reads a varint field, or null when the message does not carry it.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <param name="fieldNumber">The protobuf field number to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static long? ReadVarintField(ReadOnlySpan<byte> message, int fieldNumber)
        {
            var reader = new Reader(message);
            while (reader.TryReadTag(out var field, out var wire))
            {
                if (field == fieldNumber && wire == 0)
                    return reader.ReadVarint64();

                reader.Skip(wire);
            }

            return null;
        }

        /// <summary>
        /// Reads every occurrence of a repeated message field.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <param name="fieldNumber">The protobuf field number to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static List<byte[]> ReadSubmessages(ReadOnlySpan<byte> message, int fieldNumber)
        {
            var found = new List<byte[]>();
            var reader = new Reader(message);
            while (reader.TryReadTag(out var field, out var wire))
            {
                if (field == fieldNumber && wire == 2)
                {
                    found.Add(reader.ReadBytes().ToArray());
                    continue;
                }

                reader.Skip(wire);
            }

            return found;
        }

        /// <summary>
        /// Reads a protobuf map field whose keys and values are both strings.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <param name="fieldNumber">The protobuf field number to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static Dictionary<string, string> ReadStringMap(
            ReadOnlySpan<byte> message,
            int fieldNumber)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in ReadSubmessages(message, fieldNumber))
            {
                var key = ReadStringField(entry, 1);
                var value = ReadStringField(entry, 2);
                if (!string.IsNullOrEmpty(key))
                    map[key] = value ?? string.Empty;
            }

            return map;
        }

        private static void AppendVarint(List<byte> output, ulong value)
        {
            while (value >= 0x80)
            {
                output.Add((byte)(value | 0x80));
                value >>= 7;
            }

            output.Add((byte)value);
        }

        private static byte[] Varint(int value)
        {
            if (value < 0)
                throw new BuildKitException("Protobuf value was negative.");

            var bytes = new List<byte>(5);
            var remaining = (uint)value;
            while (remaining >= 0x80)
            {
                bytes.Add((byte)(remaining | 0x80));
                remaining >>= 7;
            }

            bytes.Add((byte)remaining);
            return [.. bytes];
        }

        private static int Copy(ReadOnlySpan<byte> source, byte[] destination, int offset)
        {
            source.CopyTo(destination.AsSpan(offset));
            return source.Length;
        }

        private ref struct Reader
        {
            private readonly ReadOnlySpan<byte> data;

            private int offset;

            internal Reader(ReadOnlySpan<byte> data)
            {
                this.data = data;
                this.offset = 0;
            }

            internal bool TryReadTag(out int field, out int wire)
            {
                if (this.offset >= this.data.Length)
                {
                    field = 0;
                    wire = 0;
                    return false;
                }

                var tag = this.ReadVarint();
                field = tag >> 3;
                wire = tag & 7;
                return true;
            }

            internal ReadOnlySpan<byte> ReadBytes()
            {
                var length = this.ReadVarint();
                if (length < 0 || this.offset + length > this.data.Length)
                    throw new BuildKitException("BuildKit protobuf field was truncated.");

                var slice = this.data.Slice(this.offset, length);
                this.offset += length;
                return slice;
            }

            internal void Skip(int wire)
            {
                switch (wire)
                {
                    case 0:
                        this.ReadVarint();
                        return;
                    case 1:
                        this.SkipBytes(8);
                        return;
                    case 2:
                        this.SkipBytes(this.ReadVarint());
                        return;
                    case 5:
                        this.SkipBytes(4);
                        return;
                    default:
                        throw new BuildKitException(
                            $"BuildKit protobuf used unsupported wire type {wire}.");
                }
            }

            internal int ReadVarint()
            {
                var shift = 0;
                var value = 0;
                while (shift < 35)
                {
                    if (this.offset >= this.data.Length)
                        throw new BuildKitException("BuildKit protobuf varint was truncated.");

                    var next = this.data[this.offset++];
                    value |= (next & 0x7f) << shift;
                    if ((next & 0x80) == 0)
                        return value;

                    shift += 7;
                }

                throw new BuildKitException("BuildKit protobuf varint is too large.");
            }

            internal long ReadVarint64()
            {
                var shift = 0;
                long value = 0;
                while (shift < 63)
                {
                    if (this.offset >= this.data.Length)
                        throw new BuildKitException("BuildKit protobuf varint was truncated.");

                    var next = this.data[this.offset++];
                    value |= (long)(next & 0x7f) << shift;
                    if ((next & 0x80) == 0)
                        return value;

                    shift += 7;
                }

                throw new BuildKitException("BuildKit protobuf varint is too large.");
            }

            private void SkipBytes(int length)
            {
                if (length < 0 || this.offset + length > this.data.Length)
                    throw new BuildKitException("BuildKit protobuf field was truncated.");

                this.offset += length;
            }
        }
    }
}
