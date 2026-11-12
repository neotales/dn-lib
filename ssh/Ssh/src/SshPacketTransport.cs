using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Neotales.Ssh
{
    /// <summary>Frames bounded SSH packets without owning the underlying stream.</summary>
    /// <param name="stream">The connected duplex stream.</param>
    internal sealed class SshPacketTransport(Stream stream) : IDisposable
    {
        private const int MaxPacketLength = 256 * 1024;
        private SshChaCha20Poly1305? sendCipher;
        private SshChaCha20Poly1305? receiveCipher;

        /// <summary>Gets the next outbound packet number.</summary>
        public uint SendSequence
        {
            get; private set;
        }

        /// <summary>Gets the next inbound packet number.</summary>
        public uint ReceiveSequence
        {
            get; private set;
        }

        /// <summary>Installs the outbound key immediately after sending NEWKEYS.</summary>
        /// <param name="key">The 64-byte key to copy.</param>
        /// <param name="strict">Whether strict KEX resets the direction's sequence.</param>
        public void ActivateSend(byte[] key, bool strict)
        {
            this.sendCipher?.Dispose();
            this.sendCipher = new SshChaCha20Poly1305(key);
            if (strict)
                this.SendSequence = 0;
        }

        /// <summary>Installs the inbound key immediately after receiving NEWKEYS.</summary>
        /// <param name="key">The 64-byte key to copy.</param>
        /// <param name="strict">Whether strict KEX resets the direction's sequence.</param>
        public void ActivateReceive(byte[] key, bool strict)
        {
            this.receiveCipher?.Dispose();
            this.receiveCipher = new SshChaCha20Poly1305(key);
            if (strict)
                this.ReceiveSequence = 0;
        }

        /// <summary>Writes a single packet, advancing the outbound sequence.</summary>
        /// <param name="payload">The message number and its fields.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>A task completing when the write finishes.</returns>
        public async Task WriteAsync(byte[] payload, CancellationToken cancellationToken)
        {
            if (payload.Length is 0 or > MaxPacketLength - 16)
                throw new ArgumentException("SSH payload exceeds packet bounds.", nameof(payload));
            var prefixLength = this.sendCipher is null ? 5 : 1;
            var padding = 8 - ((prefixLength + payload.Length) % 8);
            if (padding < 4)
                padding += 8;
            var packet = new byte[5 + payload.Length + padding];
            BinaryPrimitives.WriteUInt32BigEndian(packet, (uint)(packet.Length - 4));
            packet[4] = (byte)padding;
            payload.CopyTo(packet, 5);
            RandomNumberGenerator.Fill(packet.AsSpan(5 + payload.Length));
            var wire = this.sendCipher?.Encrypt(this.SendSequence, packet) ?? packet;
            await stream.WriteAsync(wire, cancellationToken).ConfigureAwait(false);
            this.SendSequence = checked(this.SendSequence + 1);
        }

        /// <summary>Reads and authenticates a packet, advancing the inbound sequence.</summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The message payload without framing.</returns>
        public async Task<byte[]> ReadAsync(CancellationToken cancellationToken)
        {
            var header = new byte[4];
            await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            var length = this.receiveCipher?.DecryptLength(this.ReceiveSequence, header)
                ?? BinaryPrimitives.ReadUInt32BigEndian(header);
            var alignmentPrefix = this.receiveCipher is null ? 4U : 0U;
            if (length is < 6 or > MaxPacketLength || (length + alignmentPrefix) % 8 != 0)
                throw new FormatException("SSH packet length is invalid.");
            var wire = new byte[4 + (int)length + (this.receiveCipher is null ? 0 : 16)];
            header.CopyTo(wire, 0);
            await stream.ReadExactlyAsync(wire.AsMemory(4), cancellationToken).ConfigureAwait(false);
            var packet = this.receiveCipher?.Decrypt(this.ReceiveSequence, wire) ?? wire;
            var padding = packet[4];
            if (padding < 4 || padding >= length - 1)
                throw new FormatException("SSH padding length is invalid.");
            this.ReceiveSequence = checked(this.ReceiveSequence + 1);
            return packet.AsSpan(5, (int)length - padding - 1).ToArray();
        }

        /// <summary>Flushes the underlying stream after a packet that must be observed.</summary>
        /// <param name="cancellationToken">Cancels the flush.</param>
        /// <returns>A task that completes when the flush finishes.</returns>
        public Task FlushAsync(CancellationToken cancellationToken)
        {
            return stream.FlushAsync(cancellationToken);
        }

        /// <summary>Clears traffic keys without closing the caller's stream.</summary>
        public void Dispose()
        {
            this.sendCipher?.Dispose();
            this.receiveCipher?.Dispose();
        }
    }
}
