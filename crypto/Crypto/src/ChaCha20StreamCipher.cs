using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Neotales.Crypto
{

    /// <summary>
    /// Provides a stateful RFC 8439 ChaCha20 stream transform.
    /// </summary>
    public sealed class ChaCha20StreamCipher : IDisposable
    {
        private readonly uint[] state = new uint[16];
        private readonly byte[] block = new byte[64];
        private int blockOffset = 64;
        private bool disposed;
        private bool exhausted;

        /// <summary>
        /// Initializes a new instance of the <see cref="ChaCha20StreamCipher"/> class.
        /// </summary>
        /// <param name="key">The 32-byte ChaCha20 key.</param>
        /// <param name="nonce">The 12-byte nonce.</param>
        /// <param name="initialCounter">The initial block counter.</param>
        public ChaCha20StreamCipher(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, uint initialCounter = 0)
        {
            if (key.Length != 32 || nonce.Length != 12)
            {
                throw new ArgumentException("ChaCha20 requires a 32-byte key and 12-byte nonce.");
            }

            this.Initialize(key, nonce, initialCounter);
        }

        /// <summary>
        /// Applies the ChaCha20 keystream to <paramref name="data"/>.
        /// </summary>
        /// <param name="data">The data to transform in place.</param>
        public void Transform(Span<byte> data)
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            foreach (ref var value in data)
            {
                if (this.blockOffset == this.block.Length)
                {
                    if (this.exhausted)
                    {
                        throw new CryptographicException(
                            "ChaCha20 cannot reuse a nonce after the block counter is exhausted.");
                    }

                    this.GenerateBlock();
                }

                value ^= this.block[this.blockOffset++];
            }
        }

        /// <summary>
        /// Zeroes the keystream block and the state, and marks the instance disposed.
        /// </summary>
        /// <remarks>
        /// The keystream and the counter state are the only secrets the instance holds,
        /// and both are cleared. Disposing twice is safe, and
        /// <see cref="Transform"/> throws afterwards.
        /// </remarks>
        public void Dispose()
        {
            if (this.disposed)
            {
                return;
            }

            CryptographicOperations.ZeroMemory(this.block);
            Array.Clear(this.state);
            this.disposed = true;
        }

        private static void QuarterRound(ref uint a, ref uint b, ref uint c, ref uint d)
        {
            a += b;
            d = BitOperations.RotateLeft(d ^ a, 16);
            c += d;
            b = BitOperations.RotateLeft(b ^ c, 12);
            a += b;
            d = BitOperations.RotateLeft(d ^ a, 8);
            c += d;
            b = BitOperations.RotateLeft(b ^ c, 7);
        }

        private void Initialize(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, uint initialCounter)
        {
            this.state[0] = 0x61707865;
            this.state[1] = 0x3320646E;
            this.state[2] = 0x79622D32;
            this.state[3] = 0x6B206574;
            for (var index = 0; index < 8; index++)
            {
                this.state[index + 4] = BinaryPrimitives.ReadUInt32LittleEndian(
                    key.Slice(index * 4, 4));
            }

            this.state[12] = initialCounter;
            for (var index = 0; index < 3; index++)
            {
                this.state[index + 13] = BinaryPrimitives.ReadUInt32LittleEndian(
                    nonce.Slice(index * 4, 4));
            }
        }

        private void GenerateBlock()
        {
            Span<uint> working = stackalloc uint[16];
            this.state.CopyTo(working);
            for (var round = 0; round < 10; round++)
            {
                QuarterRound(ref working[0], ref working[4], ref working[8], ref working[12]);
                QuarterRound(ref working[1], ref working[5], ref working[9], ref working[13]);
                QuarterRound(ref working[2], ref working[6], ref working[10], ref working[14]);
                QuarterRound(ref working[3], ref working[7], ref working[11], ref working[15]);
                QuarterRound(ref working[0], ref working[5], ref working[10], ref working[15]);
                QuarterRound(ref working[1], ref working[6], ref working[11], ref working[12]);
                QuarterRound(ref working[2], ref working[7], ref working[8], ref working[13]);
                QuarterRound(ref working[3], ref working[4], ref working[9], ref working[14]);
            }

            for (var index = 0; index < 16; index++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(this.block.AsSpan(index * 4, 4), working[index] + this.state[index]);
            }

            this.exhausted = this.state[12] == uint.MaxValue;
            this.state[12]++;
            this.blockOffset = 0;
        }
    }
}
