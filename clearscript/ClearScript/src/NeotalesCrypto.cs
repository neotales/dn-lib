using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Neotales.ClearScript
{

    /// <summary>
    /// Exposes cryptographically secure primitives to JavaScript, including the small
    /// Web Crypto subset that the Neotales modules use for AES-GCM secrets.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every member is reachable from JavaScript through the host object binder, which
    /// exposes instance members only, so a member that touches no instance state is still
    /// written as one and CA1822 is suppressed rather than acted on.
    /// </para>
    /// <para>
    /// <c>SHA-1</c> is offered because Web Crypto offers it and a bundle may name it while
    /// comparing digests. It is a digest and not a signature or a key derivation, and CA5350
    /// is suppressed for that reason. Anything that needs a strong hash should ask for
    /// SHA-256 or better.
    /// </para>
    /// </remarks>
#pragma warning disable CA1822 // An instance member is the contract: the host object binder only exposes those.
    public sealed class NeotalesCrypto
    {
        private readonly ConcurrentDictionary<string, byte[]> keys = new(StringComparer.Ordinal);
        private long nextKeyId;

        /// <summary>Fills a request with random bytes.</summary>
        /// <param name="count">The number of random bytes to produce.</param>
        /// <returns>The base64 encoded random bytes.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
        public string GetRandomValues(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            var bytes = new byte[count];
            RandomNumberGenerator.Fill(bytes);
            return Convert.ToBase64String(bytes);
        }

        /// <summary>Creates a random UUID.</summary>
        /// <returns>The identifier in canonical form.</returns>
        public string RandomUuid() => Guid.NewGuid().ToString("D");

        /// <summary>Imports a raw symmetric key and returns its handle.</summary>
        /// <param name="format">The key format. Only <c>raw</c> is supported.</param>
        /// <param name="keyData">The base64 encoded key material.</param>
        /// <param name="algorithm">The algorithm name, for example <c>AES-GCM</c>.</param>
        /// <param name="usages">The permitted key usages. Recorded but not enforced.</param>
        /// <returns>The handle that names the imported key in later calls.</returns>
        public string ImportKey(string format, string keyData, string algorithm, object? usages)
        {
            if (!string.Equals(format, "raw", StringComparison.OrdinalIgnoreCase))
            {
                throw new NotSupportedException($"Key format '{format}' is not supported by this host.");
            }

            var handle = $"neotales-key-{Interlocked.Increment(ref this.nextKeyId)}";
            this.keys[handle] = Convert.FromBase64String(keyData);
            return handle;
        }

        /// <summary>Encrypts data with an imported AES-GCM key.</summary>
        /// <param name="algorithm">The algorithm name. Only <c>AES-GCM</c> is supported.</param>
        /// <param name="iv">The base64 encoded initialization vector.</param>
        /// <param name="additionalData">Optional base64 encoded additional authenticated data.</param>
        /// <param name="key">The key handle returned by <see cref="ImportKey"/>.</param>
        /// <param name="data">The base64 encoded plaintext.</param>
        /// <returns>The base64 encoded ciphertext with the authentication tag appended.</returns>
        public string Encrypt(
            string algorithm,
            string? iv,
            string? additionalData,
            string key,
            string data)
        {
            RequireAesGcm(algorithm);
            var keyBytes = this.KeyOf(key);
            var plaintext = Convert.FromBase64String(data);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[16];
            using var aes = new AesGcm(keyBytes, tag.Length);
            aes.Encrypt(
                Convert.FromBase64String(iv ?? throw new ArgumentNullException(nameof(iv))),
                plaintext,
                ciphertext,
                tag,
                Decode(additionalData));
            var result = new byte[ciphertext.Length + tag.Length];
            ciphertext.CopyTo(result, 0);
            tag.CopyTo(result, ciphertext.Length);
            return Convert.ToBase64String(result);
        }

        /// <summary>Decrypts data with an imported AES-GCM key.</summary>
        /// <param name="algorithm">The algorithm name. Only <c>AES-GCM</c> is supported.</param>
        /// <param name="iv">The base64 encoded initialization vector.</param>
        /// <param name="additionalData">Optional base64 encoded additional authenticated data.</param>
        /// <param name="key">The key handle returned by <see cref="ImportKey"/>.</param>
        /// <param name="data">The base64 encoded ciphertext with the authentication tag appended.</param>
        /// <returns>The base64 encoded plaintext.</returns>
        public string Decrypt(
            string algorithm,
            string? iv,
            string? additionalData,
            string key,
            string data)
        {
            RequireAesGcm(algorithm);
            var keyBytes = this.KeyOf(key);
            var payload = Convert.FromBase64String(data);
            if (payload.Length < 16)
                throw new CryptographicException("Ciphertext is missing the authentication tag.");
            var ciphertext = payload[..^16];
            var tag = payload[^16..];
            var plaintext = new byte[ciphertext.Length];
            using var aes = new AesGcm(keyBytes, tag.Length);
            aes.Decrypt(
                Convert.FromBase64String(iv ?? throw new ArgumentNullException(nameof(iv))),
                ciphertext,
                tag,
                plaintext,
                Decode(additionalData));
            return Convert.ToBase64String(plaintext);
        }

        /// <summary>Computes a message digest.</summary>
        /// <param name="algorithm">The digest algorithm name. <c>SHA-1</c>, <c>SHA-256</c>, <c>SHA-384</c> and <c>SHA-512</c> are supported.</param>
        /// <param name="data">The base64 encoded input.</param>
        /// <returns>The base64 encoded digest.</returns>
        public string Digest(string algorithm, string data)
        {
            var payload = Convert.FromBase64String(data);
            var name = algorithm.ToUpperInvariant();
#pragma warning disable CA5350 // Web Crypto offers SHA-1 and a bundle may name it. This is a digest, not a signature.
            byte[] digest = name switch
            {
                "SHA-1" => SHA1.HashData(payload),
                "SHA-256" => SHA256.HashData(payload),
                "SHA-384" => SHA384.HashData(payload),
                "SHA-512" => SHA512.HashData(payload),
                _ => throw new NotSupportedException($"Digest algorithm '{algorithm}' is not supported."),
            };
#pragma warning restore CA5350
            return Convert.ToBase64String(digest);
        }

        /// <summary>Rejects any algorithm this host does not implement.</summary>
        /// <param name="algorithm">The algorithm name to check.</param>
        /// <exception cref="NotSupportedException">The algorithm is not <c>AES-GCM</c>.</exception>
        private static void RequireAesGcm(string algorithm)
        {
            if (!string.Equals(algorithm, "AES-GCM", StringComparison.OrdinalIgnoreCase))
            {
                throw new NotSupportedException($"Algorithm '{algorithm}' is not supported by this host.");
            }
        }

        /// <summary>Decodes optional base64 input.</summary>
        /// <param name="base64">The base64 text, or <c>null</c>.</param>
        /// <returns>The decoded bytes, or <c>null</c> when the input was <c>null</c>.</returns>
        private static byte[]? Decode(string? base64) =>
            base64 is null ? null : Convert.FromBase64String(base64);

        /// <summary>Resolves a key handle to the key material.</summary>
        /// <param name="handle">The handle returned by <see cref="ImportKey"/>.</param>
        /// <returns>The key material.</returns>
        /// <exception cref="CryptographicException">The handle is not one this instance issued.</exception>
        private byte[] KeyOf(string handle) =>
            this.keys.TryGetValue(handle, out var key)
                ? key
                : throw new CryptographicException($"Unknown crypto key handle '{handle}'.");
    }
#pragma warning restore CA1822
}
