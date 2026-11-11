using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Neotales.Ssh
{

    /// <summary>
    /// Writes the SSH wire encoding: big-endian fixed width integers,
    /// length-prefixed byte strings, multiprecision integers and the two channel
    /// data packet layouts.
    /// </summary>
    /// <remarks>
    /// The <c>Rent</c> members return a <see cref="RentedBuffer"/> from the shared
    /// array pool rather than an array, because a channel data packet is written once
    /// per read or write on a connection and the allocation is the whole cost of a
    /// forwarding path. The caller disposes the buffer, which returns it and clears
    /// it, so a packet body does not outlive the buffer in a pooled array.
    /// </remarks>
    internal static class SshBinaryWriter
    {
        /// <summary>Encodes a string as a length-prefixed UTF-8 byte string.</summary>
        /// <param name="value">The text to encode.</param>
        /// <returns>The encoded string.</returns>
        public static byte[] String(string value)
        {
            return String(Encoding.UTF8.GetBytes(value));
        }

        /// <summary>Encodes bytes as a length-prefixed byte string.</summary>
        /// <param name="value">The bytes to encode.</param>
        /// <returns>The encoded string.</returns>
        /// <exception cref="OverflowException">The value is longer than 4 GiB.</exception>
        public static byte[] String(byte[] value)
        {
            return Concat(UInt32(checked((uint)value.Length)), value);
        }

        /// <summary>Builds an SSH_MSG_CHANNEL_DATA packet body.</summary>
        /// <param name="recipientChannel">The channel the data is for.</param>
        /// <param name="data">The payload.</param>
        /// <returns>The packet body.</returns>
        /// <exception cref="OverflowException">The payload is longer than 4 GiB.</exception>
        public static byte[] ChannelData(uint recipientChannel, ReadOnlySpan<byte> data)
        {
            var output = new byte[8 + data.Length];
            WriteChannelData(output, recipientChannel, data);
            return output;
        }

        /// <summary>Builds an SSH_MSG_CHANNEL_DATA packet body in a pooled buffer.</summary>
        /// <param name="recipientChannel">The channel the data is for.</param>
        /// <param name="data">The payload.</param>
        /// <returns>The packet body, which the caller disposes.</returns>
        /// <exception cref="OverflowException">The payload is longer than 4 GiB.</exception>
        public static RentedBuffer RentChannelData(uint recipientChannel, ReadOnlySpan<byte> data)
        {
            var length = 8 + data.Length;
            var buffer = ArrayPool<byte>.Shared.Rent(length);
            WriteChannelData(buffer.AsSpan(0, length), recipientChannel, data);
            return new RentedBuffer(buffer, length);
        }

        /// <summary>Builds an SSH_MSG_CHANNEL_EXTENDED_DATA packet body in a pooled buffer.</summary>
        /// <param name="recipientChannel">The channel the data is for.</param>
        /// <param name="dataType">The data type code, 1 for stderr.</param>
        /// <param name="data">The payload.</param>
        /// <returns>The packet body, which the caller disposes.</returns>
        /// <exception cref="OverflowException">The payload is longer than 4 GiB.</exception>
        public static RentedBuffer RentExtendedChannelData(uint recipientChannel, uint dataType, ReadOnlySpan<byte> data)
        {
            var length = 12 + data.Length;
            var buffer = ArrayPool<byte>.Shared.Rent(length);
            var destination = buffer.AsSpan(0, length);
            BinaryPrimitives.WriteUInt32BigEndian(destination[..4], recipientChannel);
            BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(4, 4), dataType);
            BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(8, 4), checked((uint)data.Length));
            data.CopyTo(destination[12..]);
            return new RentedBuffer(buffer, length);
        }

        /// <summary>Encodes bytes as a multiprecision integer in its unsigned form.</summary>
        /// <param name="value">The magnitude, most significant byte first.</param>
        /// <returns>The encoded integer.</returns>
        public static byte[] Mpint(byte[] value)
        {
            var normalized = NormalizeUnsigned(value);
            if (normalized.Length == 0)
                normalized = [0];

            if ((normalized[0] & 0x80) != 0)
                normalized = Concat([0], normalized);

            return String(normalized);
        }

        /// <summary>Encodes a 32 bit unsigned integer in network byte order.</summary>
        /// <param name="value">The value to encode.</param>
        /// <returns>The four encoded bytes.</returns>
        public static byte[] UInt32(uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            return bytes;
        }

        /// <summary>Concatenates byte arrays into one new array.</summary>
        /// <param name="arrays">The arrays to join, in order.</param>
        /// <returns>The joined bytes.</returns>
        public static byte[] Concat(params byte[][] arrays)
        {
            var length = arrays.Sum(static a => a.Length);
            var output = new byte[length];
            var offset = 0;
            foreach (var array in arrays)
            {
                Buffer.BlockCopy(array, 0, output, offset, array.Length);
                offset += array.Length;
            }

            return output;
        }

        /// <summary>Encodes a value as a multiprecision integer in its unsigned form.</summary>
        /// <param name="value">The value to encode.</param>
        /// <returns>The encoded integer.</returns>
        public static byte[] Mpint(BigInteger value)
        {
            return Mpint(value.ToByteArray(isUnsigned: true, isBigEndian: true));
        }

        /// <summary>Writes an SSH_MSG_CHANNEL_DATA packet body into a caller-supplied span.</summary>
        /// <param name="destination">The span to write, at least eight bytes longer than the payload.</param>
        /// <param name="recipientChannel">The channel the data is for.</param>
        /// <param name="data">The payload.</param>
        private static void WriteChannelData(Span<byte> destination, uint recipientChannel, ReadOnlySpan<byte> data)
        {
            BinaryPrimitives.WriteUInt32BigEndian(destination[..4], recipientChannel);
            BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(4, 4), checked((uint)data.Length));
            data.CopyTo(destination[8..]);
        }

        /// <summary>Strips leading zero bytes, keeping one byte for a zero magnitude.</summary>
        /// <param name="value">The magnitude to normalise.</param>
        /// <returns>The magnitude without leading zeros.</returns>
        private static byte[] NormalizeUnsigned(byte[] value)
        {
            var offset = 0;
            while (offset < value.Length - 1 && value[offset] == 0)
                offset++;

            return offset == 0 ? value : value[offset..];
        }
    }

    /// <summary>
    /// A byte array rented from <see cref="ArrayPool{T}.Shared"/>, together with the
    /// length that is meaningful in it.
    /// </summary>
    /// <remarks>
    /// A rented array is longer than what was asked for, so the length is carried
    /// here rather than recomputed. Disposing returns the array to the pool and
    /// clears it, and every read after disposal throws rather than returning the
    /// contents of an array another connection is now writing into.
    /// </remarks>
    internal sealed class RentedBuffer : IDisposable
    {
        /// <summary>The rented array, or <see langword="null"/> once disposed.</summary>
        private byte[]? buffer;

        /// <summary>Initializes a new instance of the <see cref="RentedBuffer"/> class.</summary>
        /// <param name="buffer">The array the pool returned, which may be longer than requested.</param>
        /// <param name="length">How many bytes of it are meaningful.</param>
        public RentedBuffer(byte[] buffer, int length)
        {
            this.buffer = buffer;
            this.Length = length;
        }

        /// <summary>Gets how many bytes of the rented array are meaningful.</summary>
        public int Length
        {
            get;
        }

        /// <summary>Gets the meaningful bytes of the rented array.</summary>
        /// <exception cref="ObjectDisposedException">The buffer has been disposed.</exception>
        public ReadOnlyMemory<byte> Memory
        {
            get
            {
                ObjectDisposedException.ThrowIf(this.buffer is null, this);
                return this.buffer.AsMemory(0, this.Length);
            }
        }

        /// <summary>Returns the array to the pool and clears it.</summary>
        public void Dispose()
        {
            var rented = Interlocked.Exchange(ref this.buffer, null);
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented, clearArray: true);
        }
    }
}
