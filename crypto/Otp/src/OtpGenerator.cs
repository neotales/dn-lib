using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace Neotales.KeePass.Otp
{

    /// <summary>
    /// HOTP: HMAC-based one-time passwords counted in events, as RFC 4226
    /// specifies.
    /// </summary>
    /// <remarks>
    /// The code is the low 31 bits of the HMAC, at the offset the last byte of
    /// the HMAC names, reduced modulo 10^6 or 10^8 and written with a fixed
    /// width. The key buffer and the HMAC are both cleared before the method
    /// returns, on the failure paths as well as the successful one.
    /// </remarks>
    public static class Hotp
    {
        /// <summary>
        /// Generates the code for a counter.
        /// </summary>
        /// <param name="parameters">The secret, counter, algorithm and digit count.</param>
        /// <returns>The code, as a fixed-width string of digits.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public static string Generate(HotpParameters parameters)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            return Generate(parameters.Secret, parameters.Counter, parameters.Algorithm, parameters.Digits);
        }

        /// <summary>
        /// Generates the code for a counter, from the parts.
        /// </summary>
        /// <param name="secret">The shared secret.</param>
        /// <param name="counter">The event counter, as a big-endian 64-bit message.</param>
        /// <param name="algorithm">The HMAC to compute with. The default is <see cref="OtpAlgorithm.Sha1"/>.</param>
        /// <param name="digits">How many digits the code has. The default is <see cref="OtpDigits.Six"/>.</param>
        /// <returns>The code, as a fixed-width string of digits.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="secret"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="algorithm"/> or <paramref name="digits"/> is not a
        /// defined value.
        /// </exception>
        public static string Generate(
            OtpSecret secret,
            ulong counter,
            OtpAlgorithm algorithm = OtpAlgorithm.Sha1,
            OtpDigits digits = OtpDigits.Six)
        {
            ArgumentNullException.ThrowIfNull(secret);
            OtpValidation.ValidateAlgorithm(algorithm);
            OtpValidation.ValidateDigits(digits);

            var key = secret.CopyToArray();
            try
            {
                Span<byte> message = stackalloc byte[sizeof(ulong)];
                BinaryPrimitives.WriteUInt64BigEndian(message, counter);
                var hash = ComputeHash(algorithm, key, message);
                try
                {
                    var offset = hash[^1] & 0x0f;
                    var binary = ((hash[offset] & 0x7f) << 24)
                        | (hash[offset + 1] << 16)
                        | (hash[offset + 2] << 8)
                        | hash[offset + 3];
                    var modulus = digits == OtpDigits.Six ? 1_000_000 : 100_000_000;
                    return (binary % modulus).ToString($"D{(int)digits}", CultureInfo.InvariantCulture);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(hash);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        /// <summary>
        /// Checks a code against its configured counter without looking ahead.
        /// </summary>
        /// <param name="code">The code to check.</param>
        /// <param name="parameters">The secret, counter, algorithm and digit count.</param>
        /// <returns><see langword="true"/> if the code matches one of the counters tried.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public static bool Verify(string code, HotpParameters parameters)
        {
            return Verify(code, parameters, 0);
        }

        /// <summary>
        /// Checks a code against a counter, optionally accepting the next few
        /// counters too.
        /// </summary>
        /// <param name="code">The code to check.</param>
        /// <param name="parameters">The secret, counter, algorithm and digit count.</param>
        /// <param name="lookAhead">How many following counters to accept.</param>
        /// <returns><see langword="true"/> if the code matches one of the counters tried.</returns>
        public static bool Verify(string code, HotpParameters parameters, int lookAhead)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            return Verify(code, parameters.Secret, parameters.Counter, lookAhead, parameters.Algorithm, parameters.Digits, out _);
        }

        /// <summary>
        /// Checks a code against a counter and reports which counter matched.
        /// </summary>
        /// <param name="code">The code to check.</param>
        /// <param name="secret">The shared secret.</param>
        /// <param name="counter">The event counter to start at.</param>
        /// <param name="lookAhead">How many counters after <paramref name="counter"/> to accept as well.</param>
        /// <param name="algorithm">The HMAC the code was computed with.</param>
        /// <param name="digits">How many digits the code has.</param>
        /// <param name="matchedCounter">
        /// The counter that matched, which is the one to record as used, or zero
        /// when nothing matched.
        /// </param>
        /// <returns><see langword="true"/> if the code matched one of the counters tried.</returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="code"/> or <paramref name="secret"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="lookAhead"/> is negative.</exception>
        public static bool Verify(
            string code,
            OtpSecret secret,
            ulong counter,
            int lookAhead,
            OtpAlgorithm algorithm,
            OtpDigits digits,
            out ulong matchedCounter)
        {
            ArgumentNullException.ThrowIfNull(code);
            ArgumentNullException.ThrowIfNull(secret);
            ArgumentOutOfRangeException.ThrowIfNegative(lookAhead);

            matchedCounter = 0;
            for (var offset = 0; offset <= lookAhead; offset++)
            {
                if (counter > ulong.MaxValue - (ulong)offset)
                {
                    break;
                }

                var candidateCounter = counter + (ulong)offset;
                if (CodesEqual(code, Generate(secret, candidateCounter, algorithm, digits)))
                {
                    matchedCounter = candidateCounter;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Compares two codes without an early exit, so the time taken does not
        /// reveal where the first difference is.
        /// </summary>
        /// <param name="left">The first code.</param>
        /// <param name="right">The second code.</param>
        /// <returns><see langword="true"/> if the codes are the same length and equal.</returns>
        /// <remarks>
        /// A length mismatch returns <see langword="false"/> immediately, so this
        /// is constant time only for codes of equal length. That is the right
        /// trade here: a code's length is six or eight digits and is not a secret,
        /// while the digits are compared in full.
        /// </remarks>
        internal static bool CodesEqual(string left, string right)
        {
            if (left.Length != right.Length)
            {
                return false;
            }

            var difference = 0;
            for (var index = 0; index < left.Length; index++)
            {
                difference |= left[index] ^ right[index];
            }

            return difference == 0;
        }

        private static byte[] ComputeHash(OtpAlgorithm algorithm, ReadOnlySpan<byte> key, ReadOnlySpan<byte> message)
        {
            return algorithm switch
            {
                OtpAlgorithm.Sha1 => HMACSHA1.HashData(key, message),
                OtpAlgorithm.Sha256 => HMACSHA256.HashData(key, message),
                OtpAlgorithm.Sha512 => HMACSHA512.HashData(key, message),
                _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
            };
        }
    }

    /// <summary>
    /// TOTP: HOTP whose counter is the number of elapsed time windows, as RFC
    /// 6238 specifies.
    /// </summary>
    /// <remarks>
    /// The window is <c>unixSeconds / period</c>, so the code is the same for
    /// every authenticator in that window and changes on the boundary. A
    /// verification that accepts the neighbouring windows is what makes a clock
    /// that is slightly fast or slightly slow usable at all; the window
    /// tolerances are the caller's, because how much drift a deployment tolerates
    /// is a decision about its users, not about this library.
    /// </remarks>
    public static class Totp
    {
        /// <summary>
        /// Generates the code for an instant.
        /// </summary>
        /// <param name="parameters">The secret, period, algorithm and digit count.</param>
        /// <param name="timestamp">The instant to generate for.</param>
        /// <returns>The code, as a fixed-width string of digits.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="timestamp"/> precedes the Unix epoch, which TOTP's
        /// counter is defined from.
        /// </exception>
        public static string Generate(TotpParameters parameters, DateTimeOffset timestamp)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            return Generate(parameters.Secret, timestamp, parameters.Period, parameters.Algorithm, parameters.Digits);
        }

        /// <summary>
        /// Generates the code for an instant, from the parts.
        /// </summary>
        /// <param name="secret">The shared secret.</param>
        /// <param name="timestamp">The instant to generate for.</param>
        /// <param name="period">The window length in seconds. The default is 30.</param>
        /// <param name="algorithm">The HMAC to compute with. The default is <see cref="OtpAlgorithm.Sha1"/>.</param>
        /// <param name="digits">How many digits the code has. The default is <see cref="OtpDigits.Six"/>.</param>
        /// <returns>The code, as a fixed-width string of digits.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="secret"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="period"/> is not positive, or
        /// <paramref name="timestamp"/> precedes the Unix epoch.
        /// </exception>
        public static string Generate(
            OtpSecret secret,
            DateTimeOffset timestamp,
            int period = 30,
            OtpAlgorithm algorithm = OtpAlgorithm.Sha1,
            OtpDigits digits = OtpDigits.Six)
        {
            return Hotp.Generate(secret, GetCounter(timestamp, period), algorithm, digits);
        }

        /// <summary>
        /// Checks a code against the time window containing the instant.
        /// </summary>
        /// <param name="code">The code to check.</param>
        /// <param name="parameters">The secret, period, algorithm and digit count.</param>
        /// <param name="timestamp">The instant to check against.</param>
        /// <returns><see langword="true"/> if the code matched one of the windows tried.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public static bool Verify(string code, TotpParameters parameters, DateTimeOffset timestamp)
        {
            return Verify(code, parameters, timestamp, 0, 0);
        }

        /// <summary>
        /// Checks a code against an instant and accepts a configurable past-window tolerance.
        /// </summary>
        /// <param name="code">The code to check.</param>
        /// <param name="parameters">The secret, period, algorithm and digit count.</param>
        /// <param name="timestamp">The instant to check against.</param>
        /// <param name="pastWindows">How many windows before the instant to accept.</param>
        /// <returns><see langword="true"/> if the code matched a window tried.</returns>
        public static bool Verify(string code, TotpParameters parameters, DateTimeOffset timestamp, int pastWindows)
        {
            return Verify(code, parameters, timestamp, pastWindows, 0);
        }

        /// <summary>
        /// Checks a code against an instant and its neighbouring windows.
        /// </summary>
        /// <param name="code">The code to check.</param>
        /// <param name="parameters">The secret, period, algorithm and digit count.</param>
        /// <param name="timestamp">The instant to check against.</param>
        /// <param name="pastWindows">How many windows before the instant to accept.</param>
        /// <param name="futureWindows">How many windows after the instant to accept.</param>
        /// <returns><see langword="true"/> if the code matched a window tried.</returns>
        public static bool Verify(
            string code,
            TotpParameters parameters,
            DateTimeOffset timestamp,
            int pastWindows,
            int futureWindows)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            return Verify(
                code,
                parameters.Secret,
                timestamp,
                pastWindows,
                futureWindows,
                parameters.Period,
                parameters.Algorithm,
                parameters.Digits,
                out _);
        }

        /// <summary>
        /// Checks a code against an instant and its neighbouring windows, and
        /// reports which window matched.
        /// </summary>
        /// <param name="code">The code to check.</param>
        /// <param name="secret">The shared secret.</param>
        /// <param name="timestamp">The instant to check against.</param>
        /// <param name="pastWindows">How many earlier windows to accept.</param>
        /// <param name="futureWindows">How many later windows to accept.</param>
        /// <param name="period">The window length in seconds.</param>
        /// <param name="algorithm">The HMAC the code was computed with.</param>
        /// <param name="digits">How many digits the code has.</param>
        /// <param name="matchedWindow">
        /// The window that matched, or -1 when nothing matched. The window
        /// number is the counter TOTP derives, which is what a server records to
        /// refuse a code twice.
        /// </param>
        /// <returns><see langword="true"/> if the code matched one of the windows tried.</returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="code"/> or <paramref name="secret"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// A window count is negative, <paramref name="period"/> is not positive,
        /// or <paramref name="timestamp"/> precedes the Unix epoch.
        /// </exception>
        public static bool Verify(
            string code,
            OtpSecret secret,
            DateTimeOffset timestamp,
            int pastWindows,
            int futureWindows,
            int period,
            OtpAlgorithm algorithm,
            OtpDigits digits,
            out long matchedWindow)
        {
            ArgumentNullException.ThrowIfNull(code);
            ArgumentNullException.ThrowIfNull(secret);
            ArgumentOutOfRangeException.ThrowIfNegative(pastWindows);
            ArgumentOutOfRangeException.ThrowIfNegative(futureWindows);

            var counter = GetCounter(timestamp, period);
            matchedWindow = -1;
            for (var offset = -pastWindows; offset <= futureWindows; offset++)
            {
                var candidate = checked((long)counter + offset);
                if (candidate < 0)
                {
                    continue;
                }

                if (Hotp.CodesEqual(code, Hotp.Generate(secret, (ulong)candidate, algorithm, digits)))
                {
                    matchedWindow = candidate;
                    return true;
                }
            }

            return false;
        }

        private static ulong GetCounter(DateTimeOffset timestamp, int period)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);

            var seconds = timestamp.ToUnixTimeSeconds();
            if (seconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timestamp), "TOTP timestamps must not precede the Unix epoch.");
            }

            return (ulong)(seconds / period);
        }
    }
}
