using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Neotales.Ssh
{

    /// <summary>
    /// Reads the SSH wire encoding: big-endian fixed width integers, a length-prefixed
    /// byte string, a byte, a boolean, and the two multiprecision integer forms.
    /// </summary>
    /// <remarks>
    /// Every read bounds-checks against the buffer it was given before it reads, and
    /// throws <see cref="FormatException"/> rather than returning a value from past
    /// the end, because the buffer is usually a packet from a peer and a peer
    /// chooses its length.
    /// </remarks>
    internal sealed class SshBinaryReader
    {
        /// <summary>The buffer being read, and the position within it.</summary>
        private readonly byte[] buffer;

        private int offset;

        /// <summary>Initializes a new instance of the <see cref="SshBinaryReader"/> class.</summary>
        /// <param name="buffer">The bytes to read. The reader does not copy them.</param>
        public SshBinaryReader(byte[] buffer)
        {
            this.buffer = buffer;
        }

        /// <summary>Gets the bytes from the current position to the end of the buffer.</summary>
        public ReadOnlySpan<byte> Remaining => this.buffer.AsSpan(this.offset);

        /// <summary>Gets the offset of the next read, in bytes from the start of the buffer.</summary>
        public int Position => this.offset;

        /// <summary>Reads a 32 bit unsigned integer in network byte order.</summary>
        /// <returns>The value read.</returns>
        /// <exception cref="FormatException">Fewer than four bytes remain.</exception>
        public uint ReadUInt32()
        {
            if (this.offset + 4 > this.buffer.Length)
                throw new FormatException("Unexpected end of SSH binary data.");

            var value = BinaryPrimitives.ReadUInt32BigEndian(this.buffer.AsSpan(this.offset, 4));
            this.offset += 4;
            return value;
        }

        /// <summary>Reads a 64 bit unsigned integer in network byte order.</summary>
        /// <returns>The value read.</returns>
        /// <exception cref="FormatException">Fewer than eight bytes remain.</exception>
        public ulong ReadUInt64()
        {
            if (this.offset + 8 > this.buffer.Length)
                throw new FormatException("Unexpected end of SSH binary data.");

            var value = BinaryPrimitives.ReadUInt64BigEndian(this.buffer.AsSpan(this.offset, 8));
            this.offset += 8;
            return value;
        }

        /// <summary>Reads one byte.</summary>
        /// <returns>The value read.</returns>
        /// <exception cref="FormatException">No bytes remain.</exception>
        public byte ReadByte()
        {
            if (this.offset >= this.buffer.Length)
                throw new FormatException("Unexpected end of SSH binary data.");

            return this.buffer[this.offset++];
        }

        /// <summary>Reads a length-prefixed byte string and decodes it as UTF-8.</summary>
        /// <returns>The decoded string.</returns>
        /// <exception cref="FormatException">The length prefix runs past the end of the buffer.</exception>
        public string ReadString()
        {
            return Encoding.UTF8.GetString(this.ReadStringBytes());
        }

        /// <summary>Reads one byte as a boolean, where any non-zero value is true.</summary>
        /// <returns>The value read.</returns>
        /// <exception cref="FormatException">No bytes remain.</exception>
        public bool ReadBoolean()
        {
            if (this.offset >= this.buffer.Length)
                throw new FormatException("Unexpected end of SSH binary data.");

            return this.buffer[this.offset++] != 0;
        }

        /// <summary>Reads a length-prefixed byte string as raw bytes.</summary>
        /// <returns>The bytes read, in a new array.</returns>
        /// <exception cref="FormatException">The length prefix runs past the end of the buffer.</exception>
        public byte[] ReadStringBytes()
        {
            var length = this.ReadUInt32();
            if (length > this.buffer.Length - this.offset)
                throw new FormatException("Unexpected end of SSH binary data.");

            var value = this.buffer.AsSpan(this.offset, (int)length).ToArray();
            this.offset += (int)length;
            return value;
        }

        /// <summary>Reads every byte from the current position to the end of the buffer.</summary>
        /// <returns>The bytes read, in a new array.</returns>
        public byte[] ReadRemainingBytes()
        {
            var value = this.Remaining.ToArray();
            this.offset = this.buffer.Length;
            return value;
        }

        /// <summary>Reads a multiprecision integer as unsigned big-endian bytes.</summary>
        /// <returns>The magnitude, with the leading sign byte removed when present.</returns>
        /// <exception cref="FormatException">The length prefix runs past the end of the buffer.</exception>
        public byte[] ReadMpintBytes()
        {
            var value = this.ReadStringBytes();
            if (value.Length > 1 && value[0] == 0)
                value = value[1..];

            return value;
        }

        /// <summary>Reads a multiprecision integer as an unsigned value.</summary>
        /// <returns>The value read.</returns>
        /// <exception cref="FormatException">The length prefix runs past the end of the buffer.</exception>
        public BigInteger ReadMpint()
        {
            return new BigInteger(this.ReadMpintBytes(), isUnsigned: true, isBigEndian: true);
        }
    }
}
