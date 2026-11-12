using System.Security.Cryptography;

namespace Neotales.Ssh
{
    /// <summary>Encodes the Curve25519 exchange transcript and initial traffic keys.</summary>
    internal static class SshKeyExchange
    {
        /// <summary>Hashes the RFC 8731 transcript, using SSH strings and a positive mpint.</summary>
        /// <param name="clientIdentification">Client banner excluding CRLF.</param>
        /// <param name="serverIdentification">Server banner excluding CRLF.</param>
        /// <param name="clientInit">Entire client KEXINIT payload, including message number.</param>
        /// <param name="serverInit">Entire server KEXINIT payload, including message number.</param>
        /// <param name="hostKey">Server host key blob.</param>
        /// <param name="clientPublicKey">Client X25519 public octets.</param>
        /// <param name="serverPublicKey">Server X25519 public octets.</param>
        /// <param name="sharedSecret">Shared secret octets interpreted as a big-endian magnitude.</param>
        /// <returns>The SHA-256 exchange hash.</returns>
        internal static byte[] ComputeHash(
            string clientIdentification,
            string serverIdentification,
            byte[] clientInit,
            byte[] serverInit,
            byte[] hostKey,
            byte[] clientPublicKey,
            byte[] serverPublicKey,
            byte[] sharedSecret)
        {
            var input = SshBinaryWriter.Concat(
                SshBinaryWriter.String(clientIdentification),
                SshBinaryWriter.String(serverIdentification),
                SshBinaryWriter.String(clientInit),
                SshBinaryWriter.String(serverInit),
                SshBinaryWriter.String(hostKey),
                SshBinaryWriter.String(clientPublicKey),
                SshBinaryWriter.String(serverPublicKey),
                SshBinaryWriter.Mpint(sharedSecret));
            try
            {
                return SHA256.HashData(input);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(input);
            }
        }

        /// <summary>Expands an initial RFC 4253 traffic key to 64 bytes.</summary>
        /// <param name="secret">Shared secret magnitude.</param>
        /// <param name="hash">The initial exchange hash and session identifier.</param>
        /// <param name="discriminator">C for inbound, D for outbound server traffic.</param>
        /// <returns>The key, which the caller must clear.</returns>
        internal static byte[] DeriveKey(byte[] secret, byte[] hash, byte discriminator)
        {
            var encodedSecret = SshBinaryWriter.Mpint(secret);
            var firstInput = SshBinaryWriter.Concat(encodedSecret, hash, [discriminator], hash);
            byte[]? first = null;
            byte[]? secondInput = null;
            byte[]? second = null;
            try
            {
                first = SHA256.HashData(firstInput);
                secondInput = SshBinaryWriter.Concat(encodedSecret, hash, first);
                second = SHA256.HashData(secondInput);
                return SshBinaryWriter.Concat(first, second);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(encodedSecret);
                CryptographicOperations.ZeroMemory(firstInput);
                if (first is not null)
                    CryptographicOperations.ZeroMemory(first);
                if (secondInput is not null)
                    CryptographicOperations.ZeroMemory(secondInput);
                if (second is not null)
                    CryptographicOperations.ZeroMemory(second);
            }
        }
    }
}
