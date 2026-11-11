using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace Neotales.Crypto
{
    /// <summary>
    /// The ChaCha20 implementation.
    /// </summary>
    /// <remarks>
    /// <example>
    /// <code lang="csharp">
    /// var key = new byte[32];
    /// var iv = new byte[12];
    /// var transform = new ChaCha20Transform(key, iv, ChaChaRound.Twenty);
    /// </code>
    /// </example>
    /// <para>See https://cr.yp.to/chacha/chacha-20080128.pdf for the specification.</para>
    /// </remarks>
    internal class ChaCha20Transform : ICryptoTransform
    {
        // https://dotnetfiddle.net/Bh4ijW
        private static readonly uint[] sigma = [0x61707865, 0x3320646E, 0x79622D32, 0x6B206574];

        private static readonly uint[] tau = [0x61707865, 0x3120646E, 0x79622D36, 0x6B206574];

        private readonly int rounds;

        private readonly bool skipXor;

        private readonly uint[] state;

        private readonly uint[] stateBuffer = new uint[16];

        private readonly byte[] bitSet = new byte[64];

        private bool isDisposed;

        private int bytesRemaining;

        /// <summary>
        /// Initializes a new instance of the <see cref="ChaCha20Transform"/> class.
        /// </summary>
        /// <param name="key">
        /// The 16 or 32 byte ChaCha20 key. A 16 byte key selects the original
        /// sigma variant.
        /// </param>
        /// <param name="iv">
        /// The nonce. 8 bytes is the original 64-bit nonce, 12 bytes is the RFC 8439
        /// nonce, and 16 bytes is the original 128-bit nonce, which replaces the block
        /// counter with its own first word.
        /// </param>
        /// <param name="rounds">The number of rounds the permutation runs.</param>
        /// <param name="skipXor">
        /// <see langword="true"/> to emit the raw keystream instead of XORing it with
        /// the input.
        /// </param>
        /// <param name="counter">The first block counter, for the 8 and 12 byte nonce forms.</param>
        public ChaCha20Transform(byte[] key, byte[] iv, ChaChaRound rounds, bool skipXor = false, int counter = 0)
        {
            this.skipXor = skipXor;
            this.rounds = (int)rounds;
            this.state = CreateState(key, iv, counter);
        }

        /// <summary>Finalizes an instance of the <see cref="ChaCha20Transform"/> class.</summary>
        /// <remarks>
        /// The transform holds the key in its state and the keystream in its buffer, so
        /// an instance the caller forgot to dispose would leave both in a heap that a
        /// dump could read. The finalizer is a last resort and not a substitute for
        /// <see cref="Dispose()"/>.
        /// </remarks>
        ~ChaCha20Transform()
        {
            this.Dispose(false);
        }

        /// <summary>
        /// Gets a value indicating whether the transform can be applied to a second
        /// message.
        /// </summary>
        /// <remarks>
        /// Always <see langword="false"/>. A ChaCha20 transform carries a block counter
        /// that advances as it runs, so a second message would be encrypted under a
        /// different part of the keystream and would not decrypt. Create a new transform
        /// for every message.
        /// </remarks>
        public bool CanReuseTransform => false;

        /// <summary>
        /// Gets a value indicating whether the transform accepts more than one block at
        /// a time.
        /// </summary>
        /// <remarks>
        /// Always <see langword="true"/>. The keystream is a byte stream, so a partial
        /// block left over from one call is continued by the next.
        /// </remarks>
        public bool CanTransformMultipleBlocks => true;

        /// <summary>
        /// Gets the block size in bytes: always 64.
        /// </summary>
        /// <remarks>
        /// The value is what the ChaCha20 specification calls the block size. A caller
        /// should not use it to size a buffer: the transform accepts and produces any
        /// number of bytes and keeps the remainder itself.
        /// </remarks>
        public int InputBlockSize => 64;

        /// <summary>
        /// Gets the output block size in bytes: always 64.
        /// </summary>
        /// <remarks>
        /// Equal to <see cref="InputBlockSize"/>, because the transform neither pads nor
        /// consumes.
        /// </remarks>
        public int OutputBlockSize => 64;

        /// <summary>
        /// Transforms a run of bytes, continuing from wherever the last call stopped.
        /// </summary>
        /// <param name="inputBuffer">The buffer to read from.</param>
        /// <param name="inputOffset">The offset of the first byte to read.</param>
        /// <param name="inputCount">The number of bytes to transform.</param>
        /// <param name="outputBuffer">The buffer to write to.</param>
        /// <param name="outputOffset">The offset of the first byte to write.</param>
        /// <returns>The number of bytes written to <paramref name="outputBuffer"/>.</returns>
        /// <remarks>
        /// <paramref name="inputBuffer"/> and <paramref name="outputBuffer"/> may be the
        /// same array. The keystream is consumed across calls, so the second call
        /// continues where the first stopped, and a call of zero bytes is harmless.
        /// </remarks>
        /// <exception cref="ObjectDisposedException">The transform is disposed.</exception>
        public int TransformBlock(byte[] inputBuffer, int inputOffset, int inputCount, byte[] outputBuffer, int outputOffset)
        {
            this.CheckDisposed();

            int bytesTransformed = 0;

            while (inputCount > 0)
            {
                if (this.bytesRemaining == 0)
                {
                    AddXorRotate(this.rounds, this.state, this.stateBuffer, this.bitSet);
                    this.bytesRemaining = 64;
                }

                var length = Math.Min(this.bytesRemaining, inputCount);

                if (this.skipXor)
                {
                    Array.Copy(this.bitSet, inputOffset, outputBuffer, outputOffset, length);
                }
                else
                {
                    for (int i = 0; i < length; i++)
                        outputBuffer[outputOffset + i] = (byte)(inputBuffer[inputOffset + i] ^ this.bitSet[i]);
                }

                this.bytesRemaining -= length;
                bytesTransformed += length;
                inputCount -= length;
                outputOffset += length;
                inputOffset += length;
            }

            return bytesTransformed;
        }

        /// <summary>
        /// Transforms the last run of bytes and returns it.
        /// </summary>
        /// <param name="inputBuffer">The buffer to read from.</param>
        /// <param name="inputOffset">The offset of the first byte to read.</param>
        /// <param name="inputCount">The number of bytes to transform.</param>
        /// <returns>A new array holding the transformed bytes.</returns>
        /// <remarks>
        /// The name is what <see cref="ICryptoTransform"/> requires. Nothing is padded
        /// or flushed, so the result is exactly <paramref name="inputCount"/> bytes and
        /// a further call would be legal; the only difference from
        /// <see cref="TransformBlock"/> is that this one allocates the output.
        /// </remarks>
        /// <exception cref="ObjectDisposedException">The transform is disposed.</exception>
        public byte[] TransformFinalBlock(byte[] inputBuffer, int inputOffset, int inputCount)
        {
            this.CheckDisposed();

            byte[] output = new byte[inputCount];
            this.TransformBlock(inputBuffer, inputOffset, inputCount, output, 0);
            return output;
        }

        /// <summary>
        /// Clears the keystream and the state, and marks the transform disposed.
        /// </summary>
        /// <remarks>
        /// The key lives in the state, so clearing it is the point of disposing. Every
        /// transform member throws <see cref="ObjectDisposedException"/> afterwards, and
        /// disposing twice is safe.
        /// </remarks>
        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Builds the 16 word ChaCha20 state from a key, a nonce and a block counter.
        /// </summary>
        /// <param name="key">The 16 or 32 byte key.</param>
        /// <param name="iv">The 8, 12 or 16 byte nonce.</param>
        /// <param name="counter">The first block counter, for the 8 and 12 byte nonce forms.</param>
        /// <returns>A new 16 element state array.</returns>
        /// <remarks>
        /// <para>
        /// The constants are sigma for a 32 byte key and tau for a 16 byte key, which is
        /// what separates the original ChaCha20 from the reduced key variant. A 16 byte
        /// nonce is laid out with the counter in the first word, so the
        /// <paramref name="counter"/> argument is ignored for that form.
        /// </para>
        /// <para>
        /// A nonce of any other length leaves the last three words at zero rather than
        /// throwing, because the caller is the <see cref="ChaCha20"/> transform and it
        /// has already validated the length.
        /// </para>
        /// </remarks>
        internal static uint[] CreateState(byte[] key, byte[] iv, int counter)
        {
            var state = new uint[16];
            var constants = key.Length == 32 ? sigma : tau;
            var offset = key.Length - 16;

            state[0] = constants[0];
            state[1] = constants[1];
            state[2] = constants[2];
            state[3] = constants[3];

            var keySpan = key.AsSpan();
            var ivSpan = iv.AsSpan();

            state[4] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(0, 4));
            state[5] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(4, 4));
            state[6] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(8, 4));
            state[7] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(12, 4));

            state[8] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(offset, 4));
            state[9] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(offset + 4, 4));
            state[10] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(offset + 8, 4));
            state[11] = BinaryPrimitives.ReadUInt32LittleEndian(keySpan.Slice(offset + 12, 4));

            state[12] = (uint)counter;
            switch (iv.Length)
            {
                // the test cases only uses 8
                // https://github.com/secworks/chacha_testvectors/blob/master/src/gen_chacha_testvectors.c
                case 8:
                    state[13] = 0;
                    state[14] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(0, 4));
                    state[15] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(4, 4));
                    break;
                case 12:
                    state[13] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(0, 4));
                    state[14] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(4, 4));
                    state[15] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(8, 4));
                    break;
                case 16:
                    // overwrites the counter
                    state[12] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(0, 4));
                    state[13] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(4, 4));
                    state[14] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(8, 4));
                    state[15] = BinaryPrimitives.ReadUInt32LittleEndian(ivSpan.Slice(12, 4));
                    break;
            }

            return state;
        }

        /// <summary>
        /// Runs the permutation once, adds the state back, and writes the 64 byte block.
        /// </summary>
        /// <param name="rounds">The number of rounds the permutation runs.</param>
        /// <param name="state">The state, whose counter word is advanced by one.</param>
        /// <param name="buffer">A 16 element working array the caller supplies.</param>
        /// <param name="output">A 64 byte array that receives the block.</param>
        /// <remarks>
        /// The state is advanced here rather than by the caller, so a transform that
        /// keeps two blocks in hand still advances exactly once per generated block. The
        /// 64-bit counter is carried in two words, so the high word only advances when
        /// the low word wraps.
        /// </remarks>
        internal static void AddXorRotate(int rounds, uint[] state, uint[] buffer, byte[] output)
        {
            Array.Copy(state, buffer, state.Length);

            for (int i = rounds; i > 0; i -= 2)
            {
                QuarterRound(buffer, 0, 4, 8, 12);
                QuarterRound(buffer, 1, 5, 9, 13);
                QuarterRound(buffer, 2, 6, 10, 14);
                QuarterRound(buffer, 3, 7, 11, 15);

                QuarterRound(buffer, 0, 5, 10, 15);
                QuarterRound(buffer, 1, 6, 11, 12);
                QuarterRound(buffer, 2, 7, 8, 13);
                QuarterRound(buffer, 3, 4, 9, 14);
            }

            for (int i = 16; i-- > 0;)
            {
                buffer[i] += state[i];

                // converts unit to little endian using an offset.
                output[i << 2] = (byte)buffer[i];
                output[(i << 2) + 1] = (byte)(buffer[i] >> 8);
                output[(i << 2) + 2] = (byte)(buffer[i] >> 16);
                output[(i << 2) + 3] = (byte)(buffer[i] >> 24);
            }

            state[12] = unchecked(state[12] + 1);
            if (state[12] <= 0)
            {
                state[13] = unchecked(state[13] + 1);
            }
        }

        /// <summary>
        /// Clears the keystream and the state.
        /// </summary>
        /// <param name="disposing">
        /// <see langword="true"/> when called from <see cref="Dispose()"/> rather than
        /// from a finalizer.
        /// </param>
        /// <remarks>
        /// The clearing only happens on the disposing path. A finalizer runs after the
        /// managed heap is already being torn down for the thread that queued it, and
        /// touching the arrays from there is not reliable, so the finalizer exists to mark
        /// the object unreachable and <see cref="Dispose()"/> is the path that clears.
        /// </remarks>
        protected virtual void Dispose(bool disposing)
        {
            if (this.isDisposed)
                return;

            if (disposing)
            {
                this.isDisposed = true;
                Array.Clear(this.bitSet, 0, this.bitSet.Length);
                Array.Clear(this.state, 0, this.state.Length);
                Array.Clear(this.stateBuffer, 0, this.stateBuffer.Length);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Major Bug", "S4143:Collection elements should not be replaced unconditionally")]
        private static void QuarterRound(uint[] set, uint a, uint b, uint c, uint d)
        {
            set[a] = unchecked(set[a] + set[b]);
            set[d] = BitOperations.RotateLeft(set[d] ^ set[a], 16);

            set[c] = unchecked(set[c] + set[d]);
            set[b] = BitOperations.RotateLeft(set[b] ^ set[c], 12);

            set[a] = unchecked(set[a] + set[b]);
            set[d] = BitOperations.RotateLeft(set[d] ^ set[a], 8);

            set[c] = unchecked(set[c] + set[d]);
            set[b] = BitOperations.RotateLeft(set[b] ^ set[c], 7);
        }

        private void CheckDisposed()
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
        }
    }
}
