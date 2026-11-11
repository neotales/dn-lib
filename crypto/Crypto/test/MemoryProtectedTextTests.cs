using System.Text;

namespace Neotales.Crypto.Tests
{

    public class MemoryProtectedTextTests
    {
        [Fact]
        public void Byte_Constructor_Protects_And_Round_Trips_Without_Reinitializing()
        {
            var bytes = "protected text"u8.ToArray();
            using var text = new MemoryProtectedText(bytes, Encoding.UTF8, encrypt: true);

            Assert.Equal(bytes, text.ToByteSpan().ToArray());
            Assert.Equal(bytes, text.ToByteSpan().ToArray());
            Assert.True(text.Equals("protected text"));
        }

        [Fact]
        public void Finalizer_Dispose_Path_Marks_Value_Disposed()
        {
            var text = new FinalizerPathText("finalizer secret");

            text.DisposeFromFinalizer();

            Assert.Throws<ObjectDisposedException>(text.ToArray);
        }

        private sealed class FinalizerPathText : MemoryProtectedText
        {
            public FinalizerPathText(string value)
                : base(value)
            {
            }

            public void DisposeFromFinalizer()
            {
                base.Dispose(false);
            }
        }
    }

}
