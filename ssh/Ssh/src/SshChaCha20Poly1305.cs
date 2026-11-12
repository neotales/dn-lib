using System.Buffers.Binary;
using System.Security.Cryptography;

using Neotales.Crypto;

namespace Neotales.Ssh
{
    /// <summary>
    /// Implements PROTOCOL.chacha20poly1305: first key for body, second for header.
    /// This is deliberately not RFC 8439 AEAD.
    /// </summary>
    internal sealed class SshChaCha20Poly1305 : IDisposable
    {
        private readonly byte[] key;
        private bool disposed;

        /// <summary>Initializes a new instance of the <see cref="SshChaCha20Poly1305"/> class.</summary>
        /// <param name="key">The 64-byte SSH key, copied into owned storage.</param>
        public SshChaCha20Poly1305(byte[] key)
        {
            if (key.Length != 64)
                throw new ArgumentException("SSH ChaCha20 requires 64 key bytes.", nameof(key));
            this.key = key.ToArray();
        }

        /// <summary>Decrypts the unauthenticated header for bounded packet framing.</summary>
        /// <param name="sequence">The direction's packet sequence number.</param>
        /// <param name="header">The four encrypted length bytes.</param>
        /// <returns>The untrusted packet length.</returns>
        public uint DecryptLength(uint sequence, byte[] header)
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            if (header.Length != 4)
                throw new FormatException("SSH packet length requires four bytes.");
            var length = header.ToArray();
            this.Transform(sequence, length, true);
            return BinaryPrimitives.ReadUInt32BigEndian(length);
        }

        /// <summary>Encrypts a framed packet and appends its authentication tag.</summary>
        /// <param name="sequence">The unique packet number for this key.</param>
        /// <param name="packet">The plaintext length, padding length, payload and padding.</param>
        /// <returns>The encrypted packet and tag.</returns>
        public byte[] Encrypt(uint sequence, byte[] packet)
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            var output = new byte[packet.Length + 16];
            packet.CopyTo(output, 0);
            this.Transform(sequence, output.AsSpan(0, 4), true);
            this.Transform(sequence, output.AsSpan(4, packet.Length - 4), false);
            this.ComputeTag(sequence, output.AsSpan(0, packet.Length), output.AsSpan(packet.Length));
            return output;
        }

        /// <summary>Authenticates a complete packet before decrypting it.</summary>
        /// <param name="sequence">The expected packet number.</param>
        /// <param name="packet">The encrypted packet including tag.</param>
        /// <returns>The plaintext framed packet.</returns>
        public byte[] Decrypt(uint sequence, byte[] packet)
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            if (packet.Length < 21)
                throw new FormatException("Truncated SSH AEAD packet.");
            Span<byte> tag = stackalloc byte[16];
            this.ComputeTag(sequence, packet.AsSpan(0, packet.Length - 16), tag);
            if (!CryptographicOperations.FixedTimeEquals(tag, packet.AsSpan(packet.Length - 16)))
                throw new CryptographicException("SSH packet authentication failed.");
            var plaintext = packet[..^16];
            this.Transform(sequence, plaintext.AsSpan(0, 4), true);
            this.Transform(sequence, plaintext.AsSpan(4), false);
            return plaintext;
        }

        /// <summary>Clears the owned traffic key.</summary>
        public void Dispose()
        {
            CryptographicOperations.ZeroMemory(this.key);
            this.disposed = true;
        }

        private static byte[] Nonce(uint sequence)
        {
            // Original ChaCha's 64-bit counter || 64-bit nonce is identical to
            // RFC 8439's state when the high counter word is zero. SSH packets
            // are bounded well below the 32-bit block counter limit.
            var nonce = new byte[12];
            BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), sequence);
            return nonce;
        }

        private void Transform(uint sequence, Span<byte> data, bool header)
        {
            using var cipher = new ChaCha20StreamCipher(
                this.key.AsSpan(header ? 32 : 0, 32), Nonce(sequence), header ? 0U : 1U);
            cipher.Transform(data);
        }

        private void ComputeTag(uint sequence, ReadOnlySpan<byte> ciphertext, Span<byte> tag)
        {
            Span<byte> oneTimeKey = stackalloc byte[32];
            oneTimeKey.Clear();
            try
            {
                using var cipher = new ChaCha20StreamCipher(this.key.AsSpan(0, 32), Nonce(sequence));
                cipher.Transform(oneTimeKey);
                Poly1305.ComputeTag(oneTimeKey, ciphertext, tag);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(oneTimeKey);
            }
        }
    }
}
