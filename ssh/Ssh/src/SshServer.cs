using System.Security.Cryptography;

using Neotales.Crypto;

namespace Neotales.Ssh
{
    /// <summary>Provides the SSH server transport handshake and one-key publickey authentication.</summary>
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
            using var session = await ConnectAsync(stream, hostPrivateKey, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Completes the handshake and authenticates one Ed25519 public key.</summary>
        /// <param name="stream">A connected duplex stream, owned and closed by the caller.</param>
        /// <param name="hostPrivateKey">An Ed25519 private key in a format supported by the SSH key reader.</param>
        /// <param name="authorizedPublicKey">
        /// One <c>ssh-ed25519</c> public key line, or its bare base64 blob. Not a private key.
        /// </param>
        /// <param name="cancellationToken">Cancels all network operations; the caller supplies any deadline.</param>
        /// <returns>
        /// <see langword="true"/> after userauth success has been written for that key.
        /// <see langword="false"/> when the peer disconnects or stops without that success.
        /// </returns>
        /// <remarks>
        /// Call once, with no concurrent use of <paramref name="stream"/>. The none probe is answered
        /// with <c>publickey</c> only. An unsigned query for the pinned key is accepted, and the
        /// following signed request is checked against the session identifier. Any other key or method
        /// is refused and is not advertised. No session channel is opened. A client that disconnects
        /// after success, because no channel exists, has already been recorded by the returned
        /// <see langword="true"/>. A key-exchange failure throws; it does not return <see langword="false"/>.
        /// </remarks>
        /// <exception cref="ArgumentException">The authorized key text is empty.</exception>
        /// <exception cref="FormatException">The authorized key or a peer packet is invalid.</exception>
        /// <exception cref="NotSupportedException">The host key or peer algorithms are unsupported.</exception>
        /// <exception cref="CryptographicException">Key agreement or packet authentication fails.</exception>
        public static async Task<bool> AuthenticatePublicKeyAsync(
            Stream stream,
            string hostPrivateKey,
            string authorizedPublicKey,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(hostPrivateKey);
            var authorized = SshUserAuth.ParseEd25519PublicKey(authorizedPublicKey);
            using var session = await ConnectAsync(stream, hostPrivateKey, cancellationToken)
                .ConfigureAwait(false);
            return await SshUserAuth.CompleteAsync(
                session.Transport,
                authorized,
                session.SessionId,
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Authenticates one Ed25519 key and runs one shell callback on a session channel.</summary>
        /// <param name="stream">A connected duplex stream, owned and closed by the caller.</param>
        /// <param name="hostPrivateKey">An Ed25519 private key in a format supported by the SSH key reader.</param>
        /// <param name="authorizedPublicKey">
        /// One <c>ssh-ed25519</c> public key line, or its bare base64 blob. Not a private key.
        /// </param>
        /// <param name="shell">
        /// Called once after the shell request is accepted. Read and write bytes only; this does not
        /// start a process or allocate a login. Return to close the session.
        /// </param>
        /// <param name="cancellationToken">Cancels the handshake, the channel, and the callback.</param>
        /// <returns>
        /// <see langword="true"/> after exit-status 0 has been written for the shell.
        /// <see langword="false"/> when authentication fails or the peer closes before the shell starts.
        /// </returns>
        /// <remarks>
        /// Call once, with no concurrent use of <paramref name="stream"/>. A PTY request is decoded with
        /// <see cref="SshTerminalOptions"/>, and window-change updates that recorded size. Exec, subsystem,
        /// direct-tcpip, forwarded-tcpip, and agent requests are refused. Other requests use the deny
        /// policy, which is the default. A key-exchange failure throws; it does not return
        /// <see langword="false"/>.
        /// </remarks>
        /// <exception cref="ArgumentException">The authorized key text is empty.</exception>
        /// <exception cref="FormatException">The authorized key or a peer packet is invalid.</exception>
        /// <exception cref="NotSupportedException">The host key or peer algorithms are unsupported.</exception>
        /// <exception cref="CryptographicException">Key agreement or packet authentication fails.</exception>
        public static async Task<bool> ServeShellAsync(
            Stream stream,
            string hostPrivateKey,
            string authorizedPublicKey,
            Func<SshShellSession, CancellationToken, Task> shell,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(hostPrivateKey);
            ArgumentNullException.ThrowIfNull(shell);
            var authorized = SshUserAuth.ParseEd25519PublicKey(authorizedPublicKey);
            using var session = await ConnectAsync(stream, hostPrivateKey, cancellationToken)
                .ConfigureAwait(false);
            if (!await SshUserAuth.CompleteAsync(
                session.Transport,
                authorized,
                session.SessionId,
                cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            return await SshShellServer.RunAsync(session.Transport, shell, cancellationToken)
                .ConfigureAwait(false);
        }

        private static async Task<ConnectedSession> ConnectAsync(
            Stream stream,
            string hostPrivateKey,
            CancellationToken cancellationToken)
        {
            using var hostKey = SshPrivateKey.Parse(hostPrivateKey);
            if (hostKey.Algorithm != HostAlgorithm)
                throw new NotSupportedException("The SSH server requires an Ed25519 host key.");

            await stream.WriteAsync("SSH-2.0-Neotales\r\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);

            // The existing identification reader retains CRLF; exchange hashes exclude it.
            var clientIdentification = (await SshIdentification.ReadAsync(stream, cancellationToken)
                .ConfigureAwait(false))[..^2];
            SshPacketTransport? transport = new SshPacketTransport(stream);
            byte[]? sessionId = null;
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
                sessionId = SshKeyExchange.ComputeHash(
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
                    SshBinaryWriter.String(hostKey.Sign(sessionId)));
                await transport.WriteAsync(reply, cancellationToken).ConfigureAwait(false);
                sendKey = SshKeyExchange.DeriveKey(sharedSecret, sessionId, (byte)'D');
                receiveKey = SshKeyExchange.DeriveKey(sharedSecret, sessionId, (byte)'C');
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
                var connected = new ConnectedSession(transport, sessionId);
                transport = null;
                sessionId = null;
                return connected;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(privateKey);
                CryptographicOperations.ZeroMemory(sharedSecret);
                if (sendKey is not null)
                    CryptographicOperations.ZeroMemory(sendKey);
                if (receiveKey is not null)
                    CryptographicOperations.ZeroMemory(receiveKey);
                transport?.Dispose();
                if (sessionId is not null)
                    CryptographicOperations.ZeroMemory(sessionId);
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

        private sealed class ConnectedSession : IDisposable
        {
            private readonly byte[] sessionId;
            private SshPacketTransport? transport;

            public ConnectedSession(SshPacketTransport transport, byte[] sessionId)
            {
                this.transport = transport;
                this.sessionId = sessionId;
            }

            public SshPacketTransport Transport
            {
                get
                {
                    ObjectDisposedException.ThrowIf(this.transport is null, this);
                    return this.transport;
                }
            }

            public byte[] SessionId => this.sessionId;

            public void Dispose()
            {
                this.transport?.Dispose();
                this.transport = null;
                CryptographicOperations.ZeroMemory(this.sessionId);
            }
        }
    }
}
