using System.Security.Cryptography;

using Neotales.Secrets;

namespace Neotales.KeePass.Otp
{

    /// <summary>
    /// The shared secret a one-time password is derived from, held as a
    /// <see cref="Secret{T}"/> so it is not sitting in the managed heap in the
    /// clear.
    /// </summary>
    /// <remarks>
    /// An OTP secret is a shared secret between a server and an authenticator,
    /// and it is the whole security of the scheme. The Base32 text an
    /// <c>otpauth://</c> URI carries is that secret encoded, not protected, so
    /// anything that can read the text can generate codes. This type exists to
    /// keep the bytes in one place and to clear them on disposal.
    /// <para>
    /// It is disposable, and disposing it clears the bytes. A secret that has
    /// become a <see cref="string"/> through <see cref="ToBase32"/> is a string
    /// again, and that is the caller's to manage.
    /// </para>
    /// </remarks>
    public sealed class OtpSecret : IDisposable
    {
        /// <summary>
        /// The largest secret this library accepts, in bytes.
        /// </summary>
        /// <remarks>
        /// RFC 4226 recommends a 160-bit key and RFC 6238's vectors use up to 512
        /// bits. No specification sets an upper bound, so this is the one-mebibyte
        /// ceiling the crypto review chose; it is checked before the value is copied
        /// into managed storage.
        /// </remarks>
        internal const int MaximumSecretBytes = 1024 * 1024;

        private Secret<byte>? value;

        /// <summary>
        /// Initializes a new instance of the <see cref="OtpSecret"/> class from
        /// raw bytes.
        /// </summary>
        /// <param name="value">
        /// The shared secret, which is copied. Any non-empty length is accepted:
        /// the length is the key length, and RFC 4226 recommends 160 bits while
        /// RFC 6238's own vectors also use 256 and 512 bits.
        /// </param>
        /// <exception cref="ArgumentException"><paramref name="value"/> is empty.</exception>
        public OtpSecret(ReadOnlySpan<byte> value)
        {
            if (value.IsEmpty)
            {
                throw new ArgumentException("An OTP secret is required.", nameof(value));
            }

            if (value.Length > MaximumSecretBytes)
            {
                throw new ArgumentException("The OTP secret is too large.", nameof(value));
            }

            this.value = new Secret<byte>(value);
        }

        /// <summary>
        /// Gets the length of the secret in bytes, which is also the HMAC key
        /// length.
        /// </summary>
        /// <exception cref="ObjectDisposedException">This secret has been disposed.</exception>
        public int Length => (this.value ?? throw new ObjectDisposedException(nameof(OtpSecret))).Length;

        /// <summary>
        /// Reads a secret from the Base32 text an <c>otpauth://</c> URI carries.
        /// </summary>
        /// <param name="value">
        /// The Base32 text, with or without padding, in either case. The padding,
        /// where present, must be exactly what the length requires, and the
        /// trailing bits of the final character must be zero; a secret that is not
        /// canonical is refused rather than silently truncated.
        /// </param>
        /// <returns>The secret, which the caller is responsible for disposing.</returns>
        /// <exception cref="ArgumentException"><paramref name="value"/> is null or empty.</exception>
        /// <exception cref="FormatException">
        /// The text is not Base32, its length is one Base32 cannot express, its
        /// padding is wrong, or its final character carries non-zero trailing
        /// bits.
        /// </exception>
        public static OtpSecret FromBase32(string value)
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            var bytes = OtpBase32.Decode(value);
            try
            {
                return new OtpSecret(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }

        /// <summary>
        /// Renders the secret as the Base32 text an <c>otpauth://</c> URI carries.
        /// </summary>
        /// <returns>The Base32 text, without padding.</returns>
        /// <exception cref="ObjectDisposedException">This secret has been disposed.</exception>
        public string ToBase32()
        {
            var bytes = this.CopyToArray();
            try
            {
                return OtpBase32.Encode(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }

        /// <summary>
        /// Clears the secret's bytes. Disposing twice is harmless.
        /// </summary>
        public void Dispose()
        {
            this.value?.Dispose();
            this.value = null;
        }

        /// <summary>
        /// Copies the secret into a new array, so a caller can hand it to an HMAC
        /// that takes a span and clear the array afterwards.
        /// </summary>
        /// <returns>A new array holding the secret, which the caller is responsible for clearing.</returns>
        /// <exception cref="ObjectDisposedException">This secret has been disposed.</exception>
        internal byte[] CopyToArray()
        {
            return (this.value ?? throw new ObjectDisposedException(nameof(OtpSecret))).ToUnshroudedArray();
        }
    }

    /// <summary>
    /// RFC 4648 Base32, the encoding the OTP secret is carried in.
    /// </summary>
    /// <remarks>
    /// Implemented here rather than taken from a package because the decoder has
    /// to be strict: an authenticator that accepts a non-canonical secret and
    /// silently drops its trailing bits produces codes that disagree with the
    /// server for a reason nobody can see.
    /// </remarks>
    internal static class OtpBase32
    {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        /// <summary>
        /// Decodes Base32 text, refusing anything that is not canonical.
        /// </summary>
        /// <param name="value">The text, in either case, with or without padding.</param>
        /// <returns>The decoded bytes, which the caller is responsible for clearing.</returns>
        /// <exception cref="ArgumentException"><paramref name="value"/> is null or empty.</exception>
        /// <exception cref="FormatException">
        /// The text contains a character outside the alphabet, its length is one
        /// Base32 cannot express, its padding is not exactly what the length
        /// requires, or the final character carries non-zero trailing bits.
        /// </exception>
        public static byte[] Decode(string value)
        {
            ArgumentException.ThrowIfNullOrEmpty(value);

            var paddingIndex = value.IndexOf('=');
            var characters = paddingIndex < 0 ? value.Length : paddingIndex;
            if (characters == 0 || !IsValidLength(characters))
            {
                throw new FormatException("The Base32 secret has an invalid length.");
            }

            if (paddingIndex >= 0 && (value.Length % 8 != 0 || paddingIndex != characters))
            {
                throw new FormatException("The Base32 secret has invalid padding.");
            }

            for (var index = characters; index < value.Length; index++)
            {
                if (value[index] != '=')
                {
                    throw new FormatException("The Base32 secret has invalid padding.");
                }
            }

            var expectedPadding = (8 - (characters % 8)) % 8;
            if (paddingIndex >= 0 && value.Length - characters != expectedPadding)
            {
                throw new FormatException("The Base32 secret has invalid padding.");
            }

            var decodedLength = (int)((long)characters * 5 / 8);
            if (decodedLength > OtpSecret.MaximumSecretBytes)
            {
                throw new ArgumentException("The OTP secret is too large.", nameof(value));
            }

            var bytes = new byte[decodedLength];
            try
            {
                var bits = 0;
                var buffer = 0;
                var output = 0;
                foreach (var character in value.AsSpan(0, characters))
                {
                    var digit = GetDigit(character);
                    buffer = (buffer << 5) | digit;
                    bits += 5;
                    while (bits >= 8)
                    {
                        bits -= 8;
                        bytes[output++] = (byte)(buffer >> bits);
                    }
                }

                if (bits != 0 && (buffer & ((1 << bits) - 1)) != 0)
                {
                    throw new FormatException("The Base32 secret has non-canonical trailing bits.");
                }

                return bytes;
            }
            catch
            {
                CryptographicOperations.ZeroMemory(bytes);
                throw;
            }
        }

        /// <summary>
        /// Encodes bytes as Base32, without padding.
        /// </summary>
        /// <param name="value">The bytes, of any non-empty length.</param>
        /// <returns>The Base32 text.</returns>
        /// <exception cref="ArgumentException"><paramref name="value"/> is empty.</exception>
        public static string Encode(ReadOnlySpan<byte> value)
        {
            if (value.IsEmpty)
            {
                throw new ArgumentException("An OTP secret is required.", nameof(value));
            }

            var result = new char[((value.Length * 8) + 4) / 5];
            var bits = 0;
            var buffer = 0;
            var output = 0;
            foreach (var octet in value)
            {
                buffer = (buffer << 8) | octet;
                bits += 8;
                while (bits >= 5)
                {
                    bits -= 5;
                    result[output++] = Alphabet[(buffer >> bits) & 31];
                }
            }

            if (bits > 0)
            {
                result[output] = Alphabet[(buffer << (5 - bits)) & 31];
            }

            return new string(result);
        }

        private static bool IsValidLength(int length)
        {
            return length % 8 is 0 or 2 or 4 or 5 or 7;
        }

        private static int GetDigit(char character)
        {
            if (character is >= 'A' and <= 'Z')
            {
                return character - 'A';
            }

            if (character is >= 'a' and <= 'z')
            {
                return character - 'a';
            }

            if (character is >= '2' and <= '7')
            {
                return character - '2' + 26;
            }

            throw new FormatException("The Base32 secret contains an invalid character.");
        }
    }
}
