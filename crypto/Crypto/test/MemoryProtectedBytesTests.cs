namespace Neotales.Crypto.Tests
{

    public class MemoryProtectedBytesTests
    {
        [Fact]
        public void Protected_Bytes_Round_Trip_After_Separate_Pooled_Nonce_Rentals()
        {
            using var first = new MemoryProtectedBytes("first secret"u8);
            using var second = new MemoryProtectedBytes("second secret"u8);

            Assert.Equal("first secret"u8.ToArray(), first.ToArray());
            Assert.Equal("second secret"u8.ToArray(), second.ToArray());
            Assert.Equal("first secret"u8.ToArray(), first.ToArray());
        }

        [Fact]
        public void Finalizer_Dispose_Path_Marks_Value_Disposed()
        {
            var value = new FinalizerPathBytes("finalizer secret"u8);

            value.DisposeFromFinalizer();

            Assert.Throws<ObjectDisposedException>(value.ToArray);
        }

        private sealed class FinalizerPathBytes : MemoryProtectedBytes
        {
            public FinalizerPathBytes(ReadOnlySpan<byte> bytes)
                : base(bytes)
            {
            }

            public void DisposeFromFinalizer()
            {
                base.Dispose(false);
            }
        }
    }

}
