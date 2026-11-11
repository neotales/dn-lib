using System.Text;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// The HPACK Huffman code, split across two files because the table is long
    /// and every entry in it is a constant.
    /// </summary>
    internal static partial class HpackHuffman
    {
        private static readonly Lazy<Dictionary<ulong, int>> symbols = new(BuildSymbols);

        /// <summary>
        /// Decodes a Huffman coded string into its bytes.
        /// </summary>
        /// <param name="data">The bytes to write or that were read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static byte[] Decode(ReadOnlySpan<byte> data)
        {
            var output = new List<byte>(data.Length);
            ulong accumulator = 0;
            var count = 0;
            foreach (var value in data)
            {
                accumulator = (accumulator << 8) | value;
                count += 8;
                while (count >= 5 && TryMatch(accumulator, count, out var symbol, out var used))
                {
                    if (symbol == 256)
                        throw new BuildKitException("HPACK Huffman encoding contained EOS.");

                    output.Add((byte)symbol);
                    count -= used;
                    accumulator = count == 0 ? 0 : accumulator & ((1UL << count) - 1);
                }
            }

            if (count >= 8)
                throw new BuildKitException("HPACK Huffman encoding was incomplete.");

            if (count > 0)
            {
                var mask = (1UL << count) - 1;
                if ((accumulator & mask) != mask)
                    throw new BuildKitException("HPACK Huffman padding was invalid.");
            }

            return [.. output];
        }

        private static Dictionary<ulong, int> BuildSymbols()
        {
            var codes = Codes;
            var map = new Dictionary<ulong, int>(codes.Length);
            for (var symbol = 0; symbol < codes.Length; symbol++)
            {
                var (code, length) = codes[symbol];
                map[((ulong)length << 32) | code] = symbol;
            }

            return map;
        }

        private static bool TryMatch(ulong bits, int count, out int symbol, out int used)
        {
            var length = Math.Min(count, 30);
            while (length >= 5)
            {
                var code = bits >> (count - length);
                if (symbols.Value.TryGetValue(((ulong)length << 32) | code, out symbol))
                {
                    used = length;
                    return true;
                }

                length--;
            }

            symbol = 0;
            used = 0;
            return false;
        }
    }

    /// <summary>
    /// Decodes one HPACK header block into the header list a request carries.
    /// </summary>
    internal sealed class HpackDecoder
    {
        private const int MaxTableSize = 65536;

        private readonly List<(string name, string value)> dynamic = [];

        private int dynamicSize;

        private int maxDynamicSize = 4096;

        /// <summary>
        /// Decodes a whole header block, following the indexed, literal and dynamic references in
        /// it.
        /// </summary>
        /// <param name="block">The header block to decode, which is one request's or response's
        ///     HPACK payload.</param>
        /// <returns>The value the Engine returned.</returns>
        internal IReadOnlyList<(string name, string value)> Decode(ReadOnlySpan<byte> block)
        {
            if (block.Length > MaxTableSize)
                throw new BuildKitException("HPACK header block is too large.");

            var headers = new List<(string name, string value)>();
            var offset = 0;
            var seenHeader = false;
            while (offset < block.Length)
            {
                var lead = block[offset];
                if ((lead & 0x80) != 0)
                {
                    var index = ReadInt(block, ref offset, 7);
                    headers.Add(this.Lookup(index));
                    seenHeader = true;
                    continue;
                }

                if ((lead & 0xe0) == 0x20)
                {
                    if (seenHeader)
                    {
                        throw new BuildKitException(
                            "HPACK dynamic table size update was not at the start of the header block.");
                    }

                    this.SetMax(ReadInt(block, ref offset, 5));
                    continue;
                }

                var incremental = (lead & 0xc0) == 0x40;
                var prefix = incremental ? 6 : 4;
                var nameIndex = ReadInt(block, ref offset, prefix);
                var name = nameIndex == 0 ? ReadString(block, ref offset) : this.Lookup(nameIndex).name;
                var value = ReadString(block, ref offset);
                headers.Add((name, value));
                if (incremental)
                    this.Add(name, value);

                seenHeader = true;
            }

            return headers;
        }

        private static int ReadInt(ReadOnlySpan<byte> data, ref int offset, int prefixBits)
        {
            if (offset >= data.Length)
                throw new BuildKitException("HPACK integer was truncated.");

            var max = (1 << prefixBits) - 1;
            var value = data[offset] & max;
            offset++;
            if (value < max)
                return value;

            var shift = 0;
            while (shift <= 28)
            {
                if (offset >= data.Length)
                    throw new BuildKitException("HPACK integer was truncated.");

                var next = data[offset++];
                value += (next & 0x7f) << shift;
                if ((next & 0x80) == 0)
                    return value;

                shift += 7;
            }

            throw new BuildKitException("HPACK integer is too large.");
        }

        private static string ReadString(ReadOnlySpan<byte> data, ref int offset)
        {
            if (offset >= data.Length)
                throw new BuildKitException("HPACK string was truncated.");

            var huffman = (data[offset] & 0x80) != 0;
            var length = ReadInt(data, ref offset, 7);
            if (length < 0 || offset + length > data.Length)
                throw new BuildKitException("HPACK string was truncated.");

            var raw = data.Slice(offset, length);
            offset += length;
            var bytes = huffman ? HpackHuffman.Decode(raw) : raw.ToArray();
            return Encoding.Latin1.GetString(bytes);
        }

        private (string name, string value) Lookup(int index)
        {
            if (index <= 0)
                throw new BuildKitException("HPACK index was zero.");

            var staticTable = HpackStaticTable.Entries;
            if (index <= staticTable.Length)
                return staticTable[index - 1];

            var dynamicIndex = index - staticTable.Length - 1;
            if ((uint)dynamicIndex >= (uint)this.dynamic.Count)
                throw new BuildKitException($"HPACK index {index} is outside the header table.");

            return this.dynamic[dynamicIndex];
        }

        private void Add(string name, string value)
        {
            var size = name.Length + value.Length + 32;
            if (size > this.maxDynamicSize)
            {
                this.dynamic.Clear();
                this.dynamicSize = 0;
                return;
            }

            this.Evict(size);
            this.dynamic.Insert(0, (name, value));
            this.dynamicSize += size;
        }

        private void SetMax(int size)
        {
            if (size is < 0 or > MaxTableSize)
                throw new BuildKitException("HPACK dynamic table size is too large.");

            this.maxDynamicSize = size;
            this.Evict(0);
        }

        private void Evict(int incoming)
        {
            while (this.dynamic.Count > 0 && this.dynamicSize + incoming > this.maxDynamicSize)
            {
                var last = this.dynamic[^1];
                this.dynamicSize -= last.name.Length + last.value.Length + 32;
                this.dynamic.RemoveAt(this.dynamic.Count - 1);
            }
        }
    }
}
