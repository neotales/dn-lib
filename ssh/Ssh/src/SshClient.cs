using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

using Neotales.Crypto;

namespace Neotales.Ssh
{
    /// <summary>Connects one SSH client transport and authenticates with one Ed25519 key.</summary>
    public static class SshClient
    {
        private const string Identification = "SSH-2.0-Neotales";
        private const string Cipher = "chacha20-poly1305@openssh.com";
        private const string HostAlgorithm = "ssh-ed25519";
        private const string Kex = "curve25519-sha256";
        private const string KexAlias = "curve25519-sha256@libssh.org";

        /// <summary>Exchanges keys, checks the pinned host key, and authenticates.</summary>
        /// <param name="stream">A connected duplex stream, owned and closed by the caller.</param>
        /// <param name="pinnedHostKey">
        /// The server Ed25519 public key, as an <c>ssh-ed25519</c> line or its bare base64 blob.
        /// This is not a <c>known_hosts</c> file.
        /// </param>
        /// <param name="userName">The user name covered by the authentication signature.</param>
        /// <param name="privateKey">An Ed25519 private key in a format this library can already sign with.</param>
        /// <param name="cancellationToken">Cancels the handshake and authentication.</param>
        /// <returns><see langword="true"/> after userauth success; <see langword="false"/> if the server rejects the user key.</returns>
        /// <remarks>
        /// Call once, with no concurrent use of <paramref name="stream"/>. A missing pin throws before any
        /// byte is written. A presented host key that does not match the pin throws after the key
        /// exchange reply and before any userauth packet, including the service request. No channel is
        /// opened. A key-exchange failure throws; it is not a <see langword="false"/> result.
        /// </remarks>
        /// <exception cref="ArgumentException">The pin, user name, or private key is empty.</exception>
        /// <exception cref="FormatException">The pin or a peer packet is invalid.</exception>
        /// <exception cref="CryptographicException">The host key does not match the pin, or its signature is invalid.</exception>
        /// <exception cref="NotSupportedException">The peer has no shared algorithm, or the user key is not Ed25519.</exception>
        public static Task<bool> AuthenticateAsync(
            Stream stream,
            string pinnedHostKey,
            string userName,
            string privateKey,
            CancellationToken cancellationToken = default)
        {
            return ConnectAsync(stream, pinnedHostKey, userName, privateKey, null, cancellationToken);
        }

        /// <summary>Authenticates and exchanges bytes on one windowed session channel.</summary>
        /// <param name="stream">A connected duplex stream, owned and closed by the caller.</param>
        /// <param name="pinnedHostKey">The server Ed25519 public key. This is not a <c>known_hosts</c> file.</param>
        /// <param name="userName">The user name covered by the authentication signature.</param>
        /// <param name="privateKey">An Ed25519 private key in a format this library can already sign with.</param>
        /// <param name="session">
        /// Called once after the shell request is accepted. Read and write go through the RFC 4254 window.
        /// This does not start a process and does not open a forwarded TCP channel.
        /// </param>
        /// <param name="cancellationToken">Cancels the handshake, the channel, and the callback.</param>
        /// <returns><see langword="true"/> after the callback returns; <see langword="false"/> if userauth is rejected.</returns>
        /// <remarks>
        /// Call once, with no concurrent use of <paramref name="stream"/>. Both directions share one channel
        /// window: a sender blocks when the peer window is exhausted, and a window adjust is sent only
        /// after the receiver consumes bytes. A missing or mismatched host pin fails before userauth.
        /// </remarks>
        /// <exception cref="ArgumentException">The pin, user name, or private key is empty.</exception>
        /// <exception cref="FormatException">The pin or a peer packet is invalid.</exception>
        /// <exception cref="CryptographicException">The host key does not match the pin, or its signature is invalid.</exception>
        /// <exception cref="NotSupportedException">The peer has no shared algorithm, or the user key is not Ed25519.</exception>
        public static Task<bool> ExchangeSessionAsync(
            Stream stream,
            string pinnedHostKey,
            string userName,
            string privateKey,
            Func<SshShellSession, CancellationToken, Task> session,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(session);
            return ConnectAsync(stream, pinnedHostKey, userName, privateKey, session, cancellationToken);
        }

        /// <summary>Authenticates and registers one remote TCP forward.</summary>
        /// <param name="stream">A connected duplex stream, owned by the returned forward until it is disposed.</param>
        /// <param name="pinnedHostKey">The server Ed25519 public key. This is not a <c>known_hosts</c> file.</param>
        /// <param name="userName">The user name covered by the authentication signature.</param>
        /// <param name="privateKey">An Ed25519 private key in a format this library can already sign with.</param>
        /// <param name="bindAddress">The address the server should bind, such as <c>127.0.0.1</c>.</param>
        /// <param name="bindPort">The remote port to bind, or 0 to let the server choose.</param>
        /// <param name="localEndPoint">The local TCP endpoint each forwarded connection is copied to.</param>
        /// <param name="cancellationToken">Cancels authentication and the bind.</param>
        /// <returns>The live forward. Disposing it sends <c>cancel-tcpip-forward</c>.</returns>
        /// <remarks>
        /// This is RFC 4254 section 7.1 only. Each accepted channel is <c>forwarded-tcpip</c>.
        /// It does not open <c>direct-tcpip</c> and it does not start a process. A refused bind throws
        /// and includes the server message when the server sent one.
        /// </remarks>
        /// <exception cref="ArgumentException">An argument is empty or the port is out of range.</exception>
        /// <exception cref="InvalidOperationException">The server refused the bind.</exception>
        /// <exception cref="CryptographicException">The host key does not match the pin.</exception>
        public static async Task<SshRemoteForward> ForwardRemoteAsync(
            Stream stream,
            string pinnedHostKey,
            string userName,
            string privateKey,
            string bindAddress,
            int bindPort,
            IPEndPoint localEndPoint,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(bindAddress);
            ArgumentNullException.ThrowIfNull(localEndPoint);
            if (bindPort is < 0 or > 65535)
                throw new ArgumentOutOfRangeException(nameof(bindPort));

            var transport = await OpenAuthenticatedAsync(
                stream,
                pinnedHostKey,
                userName,
                privateKey,
                cancellationToken).ConfigureAwait(false);
            if (transport is null)
                throw new InvalidOperationException("SSH userauth was rejected.");

            try
            {
                return await SshRemoteForward.BindAsync(
                    transport,
                    bindAddress,
                    (uint)bindPort,
                    localEndPoint,
                    cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                transport.Dispose();
                throw;
            }
        }

        private static async Task<bool> ConnectAsync(
            Stream stream,
            string pinnedHostKey,
            string userName,
            string privateKey,
            Func<SshShellSession, CancellationToken, Task>? session,
            CancellationToken cancellationToken)
        {
            var transport = await OpenAuthenticatedAsync(
                stream,
                pinnedHostKey,
                userName,
                privateKey,
                cancellationToken).ConfigureAwait(false);
            if (transport is null)
                return false;

            try
            {
                if (session is null)
                    return true;

                var channel = await SshChannelMux.OpenAsync(transport, 1 << 20, cancellationToken)
                    .ConfigureAwait(false);
                try
                {
                    await transport.WriteAsync(
                        SshBinaryWriter.Concat(
                            [98],
                            SshBinaryWriter.UInt32(channel.PeerChannel),
                            SshBinaryWriter.String("shell"),
                            [1]),
                        cancellationToken).ConfigureAwait(false);
                    _ = await ReadExpectedAsync(transport, 99, cancellationToken).ConfigureAwait(false);
                    channel.Start(cancellationToken);
                    await session(new SshShellSession(channel), cancellationToken).ConfigureAwait(false);
                    return true;
                }
                finally
                {
                    channel.Dispose();
                }
            }
            finally
            {
                transport.Dispose();
            }
        }

        private static async Task<SshPacketTransport?> OpenAuthenticatedAsync(
            Stream stream,
            string pinnedHostKey,
            string userName,
            string privateKey,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentException.ThrowIfNullOrWhiteSpace(pinnedHostKey);
            ArgumentException.ThrowIfNullOrWhiteSpace(userName);
            ArgumentException.ThrowIfNullOrWhiteSpace(privateKey);
            var pinned = SshUserAuth.ParseEd25519PublicKey(pinnedHostKey);
            using var identity = SshPrivateKey.Parse(privateKey);
            if (identity.Algorithm != HostAlgorithm)
                throw new NotSupportedException("The SSH client authenticates with an Ed25519 key.");

            await stream.WriteAsync("SSH-2.0-Neotales\r\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
            var serverIdentification = (await SshIdentification.ReadAsync(stream, cancellationToken)
                .ConfigureAwait(false))[..^2];
            SshPacketTransport? transport = new SshPacketTransport(stream);
            var clientInit = CreateInit();
            await transport.WriteAsync(clientInit, cancellationToken).ConfigureAwait(false);
            var serverInit = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);
            var strict = Negotiate(serverInit);
            if (strict.DiscardGuess)
                _ = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);

            var privateScalar = new byte[32];
            var sharedSecret = new byte[32];
            byte[]? sendKey = null;
            byte[]? receiveKey = null;
            try
            {
                KeyAgreement.GeneratePrivateKey(KeyAgreementAlgorithm.X25519, privateScalar);
                var clientPublic = new byte[32];
                KeyAgreement.DerivePublicKey(KeyAgreementAlgorithm.X25519, privateScalar, clientPublic);
                await transport.WriteAsync(
                    SshBinaryWriter.Concat([30], SshBinaryWriter.String(clientPublic)),
                    cancellationToken).ConfigureAwait(false);
                var reply = new SshBinaryReader(await transport.ReadAsync(cancellationToken).ConfigureAwait(false));
                if (reply.ReadByte() != 31)
                    throw new FormatException("Unexpected SSH key exchange reply.");

                var hostKey = reply.ReadStringBytes();
                var serverPublic = reply.ReadStringBytes();
                var signature = reply.ReadStringBytes();
                if (!reply.Remaining.IsEmpty)
                    throw new FormatException("SSH key exchange reply has trailing data.");
                if (serverPublic.Length != 32)
                    throw new FormatException("SSH Curve25519 public key requires 32 bytes.");

                // Fail closed before NEWKEYS, the service request, or any userauth packet.
                RequirePinnedHostKey(hostKey, pinned);
                if (!KeyAgreement.TryDeriveSharedSecret(
                    KeyAgreementAlgorithm.X25519,
                    privateScalar,
                    serverPublic,
                    sharedSecret))
                {
                    throw new CryptographicException("SSH Curve25519 shared secret is zero.");
                }

                var hash = SshKeyExchange.ComputeHash(
                    Identification,
                    serverIdentification,
                    clientInit,
                    serverInit,
                    hostKey,
                    clientPublic,
                    serverPublic,
                    sharedSecret);
                if (!SignatureVerifies(signature, hash, hostKey))
                    throw new CryptographicException("SSH host key signature is invalid.");

                var newKeys = new SshBinaryReader(await ReadExpectedAsync(transport, 21, cancellationToken)
                    .ConfigureAwait(false));
                if (newKeys.ReadByte() != 21 || !newKeys.Remaining.IsEmpty)
                    throw new FormatException("Unexpected SSH NEWKEYS.");

                receiveKey = SshKeyExchange.DeriveKey(sharedSecret, hash, (byte)'D');
                sendKey = SshKeyExchange.DeriveKey(sharedSecret, hash, (byte)'C');
                transport.ActivateReceive(receiveKey, strict.ResetSequences);
                await transport.WriteAsync([21], cancellationToken).ConfigureAwait(false);
                transport.ActivateSend(sendKey, strict.ResetSequences);
                await transport.WriteAsync(
                    SshBinaryWriter.Concat([5], SshBinaryWriter.String("ssh-userauth")),
                    cancellationToken).ConfigureAwait(false);
                var accepted = new SshBinaryReader(await ReadExpectedAsync(transport, 6, cancellationToken)
                    .ConfigureAwait(false));
                if (accepted.ReadByte() != 6 || accepted.ReadString() != "ssh-userauth" || !accepted.Remaining.IsEmpty)
                    throw new FormatException("SSH service accept is invalid.");

                var authenticated = await AuthenticateKeyAsync(
                    transport,
                    identity,
                    userName,
                    hash,
                    cancellationToken).ConfigureAwait(false);
                if (!authenticated)
                {
                    transport.Dispose();
                    transport = null;
                    return null;
                }

                var open = transport;
                transport = null;
                return open;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(privateScalar);
                CryptographicOperations.ZeroMemory(sharedSecret);
                if (sendKey is not null)
                    CryptographicOperations.ZeroMemory(sendKey);
                if (receiveKey is not null)
                    CryptographicOperations.ZeroMemory(receiveKey);
                transport?.Dispose();
            }
        }

        private static async Task<bool> AuthenticateKeyAsync(
            SshPacketTransport transport,
            SshPrivateKey identity,
            string userName,
            byte[] sessionId,
            CancellationToken cancellationToken)
        {
            var blob = identity.PublicKeyBlob;
            await transport.WriteAsync(PublicKeyRequest(userName, blob, signature: null), cancellationToken)
                .ConfigureAwait(false);
            if (!await AcceptedQueryAsync(transport, cancellationToken).ConfigureAwait(false))
                return false;

            var signed = SshBinaryWriter.Concat(
                SshBinaryWriter.String(sessionId),
                [50],
                SshBinaryWriter.String(userName),
                SshBinaryWriter.String("ssh-connection"),
                SshBinaryWriter.String("publickey"),
                [1],
                SshBinaryWriter.String(HostAlgorithm),
                SshBinaryWriter.String(blob));
            var signature = identity.Sign(signed);
            try
            {
                await transport.WriteAsync(PublicKeyRequest(userName, blob, signature), cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(signed);
            }

            return await ReadAuthResultAsync(transport, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<bool> AcceptedQueryAsync(
            SshPacketTransport transport,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                var payload = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (payload.Length == 0 || payload[0] == 1)
                    throw new IOException("SSH peer closed during userauth.");
                if (payload[0] is 2 or 3 or 4 or 7 or 53)
                    continue;
                if (payload[0] == 51)
                    return false;
                if (payload[0] != 60)
                    throw new FormatException("Unexpected SSH publickey query reply.");

                return true;
            }
        }

        private static async Task<bool> ReadAuthResultAsync(
            SshPacketTransport transport,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                var payload = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (payload.Length == 0 || payload[0] == 1)
                    throw new IOException("SSH peer closed during userauth.");
                if (payload[0] is 2 or 3 or 4 or 7 or 53)
                    continue;
                if (payload[0] == 51)
                    return false;
                if (payload[0] == 52)
                    return true;

                throw new FormatException("Unexpected SSH userauth result.");
            }
        }

        private static byte[] PublicKeyRequest(string userName, byte[] blob, byte[]? signature)
        {
            var request = SshBinaryWriter.Concat(
                [50],
                SshBinaryWriter.String(userName),
                SshBinaryWriter.String("ssh-connection"),
                SshBinaryWriter.String("publickey"),
                [signature is null ? (byte)0 : (byte)1],
                SshBinaryWriter.String(HostAlgorithm),
                SshBinaryWriter.String(blob));
            return signature is null
                ? request
                : SshBinaryWriter.Concat(request, SshBinaryWriter.String(signature));
        }

        private static void RequirePinnedHostKey(byte[] presented, byte[] pinned)
        {
            if (presented.Length != pinned.Length ||
                !CryptographicOperations.FixedTimeEquals(presented, pinned))
            {
                throw new CryptographicException("SSH host key does not match the pin.");
            }
        }

        private static bool SignatureVerifies(byte[] signature, byte[] hash, byte[] hostKey)
        {
            var signatureReader = new SshBinaryReader(signature);
            if (signatureReader.ReadString() != HostAlgorithm)
                return false;

            var rawSignature = signatureReader.ReadStringBytes();
            if (rawSignature.Length != 64 || !signatureReader.Remaining.IsEmpty)
                return false;

            var hostReader = new SshBinaryReader(hostKey);
            if (hostReader.ReadString() != HostAlgorithm)
                return false;

            var rawKey = hostReader.ReadStringBytes();
            return rawKey.Length == 32 &&
                hostReader.Remaining.IsEmpty &&
                Ed25519.Verify(rawSignature, hash, rawKey);
        }

        private static byte[] CreateInit()
        {
            // The MAC names are negotiation only. The selected cipher is AEAD, so no
            // separate MAC is computed. hmac-sha1 is not offered.
            return SshBinaryWriter.Concat(
                [20],
                RandomNumberGenerator.GetBytes(16),
                SshBinaryWriter.String(Kex + "," + KexAlias + ",ext-info-c,kex-strict-c-v00@openssh.com"),
                SshBinaryWriter.String(HostAlgorithm),
                SshBinaryWriter.String(Cipher),
                SshBinaryWriter.String(Cipher),
                SshBinaryWriter.String("hmac-sha2-256-etm@openssh.com,hmac-sha2-256"),
                SshBinaryWriter.String("hmac-sha2-256-etm@openssh.com,hmac-sha2-256"),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String("none"),
                SshBinaryWriter.String(string.Empty),
                SshBinaryWriter.String(string.Empty),
                [0],
                SshBinaryWriter.UInt32(0));
        }

        private static StrictKex Negotiate(byte[] payload)
        {
            var reader = new SshBinaryReader(payload);
            if (reader.ReadByte() != 20)
                throw new FormatException("Unexpected SSH KEXINIT.");

            for (var index = 0; index < 16; index++)
                _ = reader.ReadByte();

            var kex = reader.ReadString().Split(',');
            var host = reader.ReadString().Split(',');
            if (!kex.Contains(Kex) && !kex.Contains(KexAlias))
                throw new NotSupportedException("No shared SSH key exchange algorithm.");
            if (!host.Contains(HostAlgorithm))
                throw new NotSupportedException("No shared SSH host key algorithm.");
            if (!reader.ReadString().Split(',').Contains(Cipher) ||
                !reader.ReadString().Split(',').Contains(Cipher))
            {
                throw new NotSupportedException("No shared SSH cipher.");
            }

            _ = reader.ReadString();
            _ = reader.ReadString();
            if (!reader.ReadString().Split(',').Contains("none") ||
                !reader.ReadString().Split(',').Contains("none"))
            {
                throw new NotSupportedException("No shared SSH compression algorithm.");
            }

            _ = reader.ReadString();
            _ = reader.ReadString();
            var follows = reader.ReadBoolean();
            if (reader.ReadUInt32() != 0 || !reader.Remaining.IsEmpty)
                throw new FormatException("SSH KEXINIT is invalid.");

            var selected = kex.Contains(Kex) ? Kex : KexAlias;
            return new StrictKex(
                kex.Contains("kex-strict-s-v00@openssh.com"),
                follows && (kex[0] != selected || host[0] != HostAlgorithm));
        }

        private static async Task<byte[]> ReadExpectedAsync(
            SshPacketTransport transport,
            byte expected,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                var payload = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (payload.Length == 0)
                    throw new FormatException("SSH packet is empty.");
                if (payload[0] is 2 or 3 or 4 or 7)
                    continue;
                if (payload[0] == 1)
                    throw new IOException("SSH peer disconnected.");
                if (payload[0] != expected)
                    throw new FormatException("Unexpected SSH message.");

                return payload;
            }
        }

        private sealed record StrictKex(bool ResetSequences, bool DiscardGuess);
    }
}
