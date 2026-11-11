namespace Neotales.Ssh.Tests
{

    public static class SshBinaryWriterTests
    {
        [Fact]
        public static void RentChannelData_MatchesOwnedBuffer()
        {
            var data = "hello"u8.ToArray();
            var owned = SshBinaryWriter.ChannelData(7, data);
            using var rented = SshBinaryWriter.RentChannelData(7, data);

            Assert.Equal(owned.Length, rented.Length);
            Assert.Equal(owned, rented.Memory.ToArray());
        }

        [Fact]
        public static void RentExtendedChannelData_PrefixesStderrType()
        {
            var data = "err"u8.ToArray();
            using var rented = SshBinaryWriter.RentExtendedChannelData(4, 1, data);
            var bytes = rented.Memory.ToArray();

            Assert.Equal(12 + data.Length, bytes.Length);
            Assert.Equal(4u, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes));
            Assert.Equal(1u, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(4)));
            Assert.Equal((uint)data.Length, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(8)));
            Assert.Equal(data, bytes[12..]);
        }

        [Fact]
        public static void RentedBuffer_RejectsUseAfterDispose()
        {
            var rented = SshBinaryWriter.RentChannelData(1, [1, 2, 3]);
            rented.Dispose();

            Assert.Throws<ObjectDisposedException>(() => _ = rented.Memory.Span);
        }
    }
}
