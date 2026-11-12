using System.Net.Sockets;
using System.Security.Cryptography;

namespace Neotales.Ssh
{
    /// <summary>
    /// Authenticates one pinned Ed25519 public key after the userauth service is accepted.
    /// </summary>
    /// <remarks>
    /// The only advertised method is <c>publickey</c>. Password, keyboard-interactive,
    /// hostbased, and GSSAPI requests are refused without being parsed or advertised.
    /// </remarks>
    internal static class SshUserAuth
    {
        private const int MaxRequests = 8;
        private const int MaxPackets = 32;

        /// <summary>Reads authentication requests until the pinned key succeeds or the peer stops.</summary>
        /// <param name="transport">The encrypted transport, positioned after service accept.</param>
        /// <param name="authorizedBlob">The one accepted <c>ssh-ed25519</c> public key blob.</param>
        /// <param name="sessionId">The first exchange hash, used as the signature session identifier.</param>
        /// <param name="cancellationToken">Cancels the reads and writes.</param>
        /// <returns><see langword="true"/> after userauth success has been written; otherwise <see langword="false"/>.</returns>
        public static async Task<bool> CompleteAsync(
            SshPacketTransport transport,
            byte[] authorizedBlob,
            byte[] sessionId,
            CancellationToken cancellationToken)
        {
            var requests = 0;
            for (var packets = 0; packets < MaxPackets && requests < MaxRequests; packets++)
            {
                byte[] payload;
                try
                {
                    payload = await transport.ReadAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    return false;
                }
                catch (SocketException)
                {
                    return false;
                }

                if (payload.Length == 0)
                    throw new FormatException("SSH authentication packet is empty.");

                // Ignore, unimplemented, debug, and client extension info carry no auth decision.
                if (payload[0] is 2 or 3 or 4 or 7)
                    continue;
                if (payload[0] == 1)
                    return false;
                if (payload[0] != 50)
                    throw new FormatException("Unexpected SSH authentication message.");

                requests++;
                var reply = Reply(payload, authorizedBlob, sessionId);
                await transport.WriteAsync(reply.packet, cancellationToken).ConfigureAwait(false);
                if (!reply.authenticated)
                    continue;

                await transport.FlushAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }

            return false;
        }

        /// <summary>Parses one OpenSSH Ed25519 public key line or bare blob.</summary>
        /// <param name="text">
        /// <c>ssh-ed25519</c>, the base64 blob, and an optional comment. Options prefixes are not accepted.
        /// </param>
        /// <returns>The SSH public key blob.</returns>
        /// <exception cref="ArgumentException">The text is empty.</exception>
        /// <exception cref="FormatException">The text is not one 32-byte Ed25519 public key.</exception>
        public static byte[] ParseEd25519PublicKey(string text)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(text);
            var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var encoded = parts.Length == 1 ? parts[0] : parts[1];
            if (parts.Length > 1 && parts[0] != "ssh-ed25519")
                throw new FormatException("SSH authorized key must be ssh-ed25519.");

            byte[] blob;
            try
            {
                blob = Convert.FromBase64String(encoded);
            }
            catch (FormatException exception)
            {
                throw new FormatException("SSH authorized key is not valid base64.", exception);
            }

            _ = RawKey(blob);
            return blob;
        }

        /// <summary>Decides the response to one userauth request.</summary>
        /// <param name="payload">The request, including its message number.</param>
        /// <param name="authorizedBlob">The one accepted public key blob.</param>
        /// <param name="sessionId">The session identifier covered by a publickey signature.</param>
        /// <returns>The response packet, and whether it records successful authentication.</returns>
        public static (bool authenticated, byte[] packet) Reply(
            byte[] payload,
            byte[] authorizedBlob,
            byte[] sessionId)
        {
            var reader = new SshBinaryReader(payload);
            if (reader.ReadByte() != 50)
                throw new FormatException("Unexpected SSH authentication message.");

            var user = reader.ReadString();
            var service = reader.ReadString();
            var method = reader.ReadString();
            if (method == "none")
            {
                if (!reader.Remaining.IsEmpty)
                    throw new FormatException("SSH none authentication has trailing data.");

                return (false, Failure());
            }

            if (method != "publickey")
                return (false, Failure());

            var signed = reader.ReadBoolean();
            var algorithm = reader.ReadString();
            var blob = reader.ReadStringBytes();
            var signature = signed ? reader.ReadStringBytes() : null;
            if (!reader.Remaining.IsEmpty)
                throw new FormatException("SSH publickey authentication has trailing data.");
            if (service != "ssh-connection" ||
                algorithm != "ssh-ed25519" ||
                !KeyEquals(blob, authorizedBlob))
            {
                return (false, Failure());
            }

            if (!signed)
                return (false, PkOk(algorithm, blob));

            return SignatureVerifies(signature, user, algorithm, blob, sessionId)
                ? (true, [52])
                : (false, Failure());
        }

        private static bool SignatureVerifies(
            byte[]? signature,
            string user,
            string algorithm,
            byte[] blob,
            byte[] sessionId)
        {
            if (signature is null)
                return false;

            var reader = new SshBinaryReader(signature);
            if (reader.ReadString() != "ssh-ed25519")
                return false;

            var rawSignature = reader.ReadStringBytes();
            if (rawSignature.Length != 64 || !reader.Remaining.IsEmpty)
                return false;

            var signedData = SshBinaryWriter.Concat(
                SshBinaryWriter.String(sessionId),
                [50],
                SshBinaryWriter.String(user),
                SshBinaryWriter.String("ssh-connection"),
                SshBinaryWriter.String("publickey"),
                [1],
                SshBinaryWriter.String(algorithm),
                SshBinaryWriter.String(blob));
            return Ed25519.Verify(rawSignature, signedData, RawKey(blob));
        }

        private static bool KeyEquals(byte[] offered, byte[] authorized)
        {
            return offered.Length == authorized.Length &&
                CryptographicOperations.FixedTimeEquals(offered, authorized);
        }

        private static byte[] RawKey(byte[] blob)
        {
            var reader = new SshBinaryReader(blob);
            if (reader.ReadString() != "ssh-ed25519")
                throw new FormatException("SSH authorized key algorithm is not ssh-ed25519.");

            var raw = reader.ReadStringBytes();
            if (raw.Length != 32 || !reader.Remaining.IsEmpty)
                throw new FormatException("SSH authorized key is not a 32-byte Ed25519 key.");

            return raw;
        }

        private static byte[] Failure()
        {
            return SshBinaryWriter.Concat([51], SshBinaryWriter.String("publickey"), [0]);
        }

        private static byte[] PkOk(string algorithm, byte[] blob)
        {
            return SshBinaryWriter.Concat(
                [60],
                SshBinaryWriter.String(algorithm),
                SshBinaryWriter.String(blob));
        }
    }
}
