using System.Security.Cryptography;

using Neotales.Crypto;

namespace Neotales.Ssh
{
    /// <summary>Provides the initial SSH server transport handshake.</summary>
    public static class SshServer
    {
        private const string Identification = "SSH-2.0-Neotales";
        private const string Cipher = "chacha20-poly1305@openssh.com";
        private const string HostAlgorithm = "ssh-ed25519";
        private const string Kex = "curve25519-sha256";
        private const string KexAlias = "curve25519-sha256@libssh.org";

        /// <summary>Exchanges versions and keys and accepts the ssh-userauth service.</summary>
        /// <param name="stream">A connected duplex stream, owned and closed by the caller.</param>
        /// <param name="hostPrivateKey">An Ed25519 private key in a format supported by the SSH key reader.</param>
        /// <param name="cancellationToken">Cancels all network operations; the caller supplies any deadline.</param>
        /// <returns>A task that completes after the encrypted service accept has been written.</returns>
        /// <remarks>
        /// Call once per connection, with no concurrent stream operations. This initial transport
        /// entry point does not authenticate users, process channels or support rekeying. It leaves
        /// the stream open but releases transport keys on return; the caller must close the connection.
        /// Cancellation or failure may leave a partial handshake on the wire.
        /// </remarks>
        /// <exception cref="NotSupportedException">The host key or peer algorithms are unsupported.</exception>
        /// <exception cref="FormatException">The peer violates the handshake or packet encoding.</exception>
        /// <exception cref="CryptographicException">Key agreement or packet authentication fails.</exception>
        public static async Task HandshakeAsync(
            Stream stream,
            string hostPrivateKey,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(hostPrivateKey);
            using var hostKey = SshPrivateKey.Parse(hostPrivateKey);
            if (hostKey.Algorithm != HostAlgorithm)
                throw new NotSupportedException("The SSH server requires an Ed25519 host key.");

            await stream.WriteAsync("SSH-2.0-Neotales\r\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);

            // The existing identification reader retains CRLF; exchange hashes exclude it.
            var clientIdentification = (await SshIdentification.ReadAsync(stream, cancellationToken)
                .ConfigureAwait(false))[..^2];
            using var transport = new SshPacketTransport(stream);
            var serverInit = CreateInit();
            await transport.WriteAsync(serverInit, cancellationToken).ConfigureAwait(false);
            var clientInit = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);
            var negotiation = Negotiate(clientInit);
            if (negotiation.DiscardGuess)
                _ = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);

            var init = new SshBinaryReader(await transport.ReadAsync(cancellationToken).ConfigureAwait(false));
            RequireMessage(init, 30);
            var clientPublic = init.ReadStringBytes();
            RequireEnd(init);
            if (clientPublic.Length != 32)
                throw new FormatException("SSH Curve25519 public key requires 32 bytes.");
            var privateKey = new byte[32];
            var sharedSecret = new byte[32];
            byte[]? sendKey = null;
            byte[]? receiveKey = null;
            try
            {
                KeyAgreement.GeneratePrivateKey(KeyAgreementAlgorithm.X25519, privateKey);
                var serverPublic = new byte[32];
                KeyAgreement.DerivePublicKey(KeyAgreementAlgorithm.X25519, privateKey, serverPublic);
                if (!KeyAgreement.TryDeriveSharedSecret(KeyAgreementAlgorithm.X25519, privateKey, clientPublic, sharedSecret))
                    throw new CryptographicException("SSH Curve25519 shared secret is zero.");

                // RFC 8731 treats the X25519 output octets as an unsigned big-endian
                // integer for SSH mpint encoding, despite X25519's internal endianness.
                var hash = SshKeyExchange.ComputeHash(
                    clientIdentification,
                    Identification,
                    clientInit,
                    serverInit,
                    hostKey.PublicKeyBlob,
                    clientPublic,
                    serverPublic,
                    sharedSecret);
                var reply = SshBinaryWriter.Concat(
                    [31],
                    SshBinaryWriter.String(hostKey.PublicKeyBlob),
                    SshBinaryWriter.String(serverPublic),
                    SshBinaryWriter.String(hostKey.Sign(hash)));
                await transport.WriteAsync(reply, cancellationToken).ConfigureAwait(false);
                sendKey = SshKeyExchange.DeriveKey(sharedSecret, hash, (byte)'D');
                receiveKey = SshKeyExchange.DeriveKey(sharedSecret, hash, (byte)'C');
                await transport.WriteAsync([21], cancellationToken).ConfigureAwait(false);
                transport.ActivateSend(sendKey, negotiation.Strict);
                var newKeys = new SshBinaryReader(await transport.ReadAsync(cancellationToken).ConfigureAwait(false));
                RequireMessage(newKeys, 21);
                RequireEnd(newKeys);
                transport.ActivateReceive(receiveKey, negotiation.Strict);
                if (negotiation.Extensions)
                {
                    await transport.WriteAsync(
                        SshBinaryWriter.Concat([7], SshBinaryWriter.UInt32(1), SshBinaryWriter.String("server-sig-algs"), SshBinaryWriter.String(HostAlgorithm)),
                        cancellationToken).ConfigureAwait(false);
                }

                var request = new SshBinaryReader(await transport.ReadAsync(cancellationToken).ConfigureAwait(false));
                RequireMessage(request, 5);
                if (request.ReadString() != "ssh-userauth")
                    throw new NotSupportedException("The SSH server only accepts ssh-userauth.");
                RequireEnd(request);
                await transport.WriteAsync(
                    SshBinaryWriter.Concat([6], SshBinaryWriter.String("ssh-userauth")),
                    cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(privateKey);
                CryptographicOperations.ZeroMemory(sharedSecret);
                if (sendKey is not null)
                    CryptographicOperations.ZeroMemory(sendKey);
                if (receiveKey is not null)
                    CryptographicOperations.ZeroMemory(receiveKey);
            }
        }

        private static byte[] CreateInit()
        {
            return SshBinaryWriter.Concat(
                [20],
                RandomNumberGenerator.GetBytes(16),
                SshBinaryWriter.String(Kex + "," + KexAlias + ",kex-strict-s-v00@openssh.com"),
                SshBinaryWriter.String(HostAlgorithm),
                SshBinaryWriter.String(Cipher),
                SshBinaryWriter.String(Cipher),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String(string.Empty),
                SshBinaryWriter.String(string.Empty),
                [0],
                SshBinaryWriter.UInt32(0));
        }

        private static Negotiation Negotiate(byte[] payload)
        {
            var reader = new SshBinaryReader(payload);
            RequireMessage(reader, 20);
            for (var index = 0; index < 16; index++)
                _ = reader.ReadByte();
            var kex = reader.ReadString().Split(',');
            var host = reader.ReadString().Split(',');
            var selectedKex = kex.FirstOrDefault(name => name is Kex or KexAlias)
                ?? throw new NotSupportedException("No shared SSH key exchange algorithm.");
            RequireAlgorithm(host, HostAlgorithm);
            RequireAlgorithm(reader.ReadString().Split(','), Cipher);
            RequireAlgorithm(reader.ReadString().Split(','), Cipher);

            // The MAC name lists do not select a separate MAC for this implicit AEAD.
            _ = reader.ReadString();
            _ = reader.ReadString();
            RequireAlgorithm(reader.ReadString().Split(','), "none");
            RequireAlgorithm(reader.ReadString().Split(','), "none");
            _ = reader.ReadString();
            _ = reader.ReadString();
            var follows = reader.ReadBoolean();
            if (reader.ReadUInt32() != 0)
                throw new FormatException("SSH KEXINIT reserved field is nonzero.");
            RequireEnd(reader);
            return new Negotiation(
                kex.Contains("kex-strict-c-v00@openssh.com"),
                kex.Contains("ext-info-c"),
                follows && (kex[0] != selectedKex || host[0] != HostAlgorithm));
        }

        private static void RequireAlgorithm(string[] offered, string required)
        {
            if (!offered.Contains(required))
                throw new NotSupportedException("No shared SSH algorithm: " + required);
        }

        private static void RequireMessage(SshBinaryReader reader, byte expected)
        {
            if (reader.ReadByte() != expected)
                throw new FormatException("Unexpected SSH handshake message.");
        }

        private static void RequireEnd(SshBinaryReader reader)
        {
            if (!reader.Remaining.IsEmpty)
                throw new FormatException("Trailing data in SSH handshake message.");
        }

        private sealed record Negotiation(bool Strict, bool Extensions, bool DiscardGuess);
    }
}
