using System.Text;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Writes HPACK literal header fields. Nothing is added to the dynamic table,
    /// so the writer keeps no state and the peer's decoder needs no matching table.
    /// </summary>
    internal static class HpackWriter
    {
        /// <summary>Writes a literal field whose name is not in the static table.</summary>
        /// <param name="block">The header block under construction.</param>
        /// <param name="name">The lowercase field name.</param>
        /// <param name="value">The field value.</param>
        internal static void NewName(List<byte> block, string name, string value)
        {
            Integer(block, 0, 4, 0);
            String(block, name);
            String(block, value);
        }

        /// <summary>Writes a literal field whose name comes from the static table.</summary>
        /// <param name="block">The header block under construction.</param>
        /// <param name="nameIndex">The one-based static table index of the name.</param>
        /// <param name="value">The field value.</param>
        internal static void IndexedName(List<byte> block, int nameIndex, string value)
        {
            Integer(block, nameIndex, 4, 0);
            String(block, value);
        }

        /// <summary>Writes a length-prefixed string without Huffman coding.</summary>
        /// <param name="block">The header block under construction.</param>
        /// <param name="value">The ASCII string.</param>
        internal static void String(List<byte> block, string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            Integer(block, bytes.Length, 7, 0);
            block.AddRange(bytes);
        }

        /// <summary>Writes an HPACK integer with an <c>n</c>-bit prefix.</summary>
        /// <param name="block">The header block under construction.</param>
        /// <param name="value">The integer to write.</param>
        /// <param name="prefixBits">The number of prefix bits in the lead byte.</param>
        /// <param name="lead">The lead byte without the prefix.</param>
        internal static void Integer(List<byte> block, int value, int prefixBits, byte lead)
        {
            var max = (1 << prefixBits) - 1;
            if (value < max)
            {
                block.Add((byte)(lead | value));
                return;
            }

            block.Add((byte)(lead | max));
            value -= max;
            while (value >= 128)
            {
                block.Add((byte)((value & 0x7f) | 0x80));
                value >>= 7;
            }

            block.Add((byte)value);
        }
    }
}
