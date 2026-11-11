using System.Security.Cryptography;

using Neotales.Crypto;

namespace Neotales.Ssh
{

    /// <summary>
    /// Adapts the shared signature API to SSH Ed25519 key handling.
    /// </summary>
    internal static class Ed25519
    {
        /// <summary>Derives the 32 byte public key that belongs to a 32 byte seed.</summary>
        /// <param name="seed">The private seed, as the SSH key format stores it.</param>
        /// <returns>The public key, in a new array.</returns>
        public static byte[] PublicKeyFromSeed(ReadOnlySpan<byte> seed)
        {
            var publicKey = new byte[DigitalSignature.GetPublicKeySize(
                DigitalSignatureAlgorithm.Ed25519)];
            DigitalSignature.GeneratePublicKey(DigitalSignatureAlgorithm.Ed25519, seed, publicKey);
            return publicKey;
        }

        /// <summary>Signs a message, checking the public key against the seed first.</summary>
        /// <param name="message">The bytes to sign.</param>
        /// <param name="seed">The private seed.</param>
        /// <param name="publicKey">The public key the peer will verify against.</param>
        /// <returns>The 64 byte signature, in a new array.</returns>
        /// <exception cref="ArgumentException">The public key is not the one the seed derives.</exception>
        public static byte[] Sign(ReadOnlySpan<byte> message, ReadOnlySpan<byte> seed, ReadOnlySpan<byte> publicKey)
        {
            var derivedPublicKey = PublicKeyFromSeed(seed);

            try
            {
                if (!CryptographicOperations.FixedTimeEquals(derivedPublicKey, publicKey))
                {
                    throw new ArgumentException("The Ed25519 public key does not match the seed.", nameof(publicKey));
                }

                var signature = new byte[DigitalSignature.GetSignatureSize(
                    DigitalSignatureAlgorithm.Ed25519)];
                DigitalSignature.Sign(DigitalSignatureAlgorithm.Ed25519, message, seed, signature);
                return signature;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(derivedPublicKey);
            }
        }

        /// <summary>Verifies a signature over a message.</summary>
        /// <param name="signature">The 64 byte signature to check.</param>
        /// <param name="message">The bytes that were signed.</param>
        /// <param name="publicKey">The public key the signature is checked against.</param>
        /// <returns><see langword="true"/> when the signature is valid.</returns>
        public static bool Verify(ReadOnlySpan<byte> signature, ReadOnlySpan<byte> message, ReadOnlySpan<byte> publicKey)
        {
            return DigitalSignature.Verify(DigitalSignatureAlgorithm.Ed25519, message, publicKey, signature);
        }
    }
}
