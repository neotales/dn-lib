namespace Neotales.KeePass.Otp
{

    /// <summary>
    /// The HMAC a one-time password is computed with.
    /// </summary>
    public enum OtpAlgorithm
    {
        /// <summary>HMAC-SHA-1. The default, and what RFC 4226 specifies.</summary>
        Sha1,

        /// <summary>HMAC-SHA-256, which RFC 6238 allows in place of SHA-1.</summary>
        Sha256,

        /// <summary>HMAC-SHA-512, which RFC 6238 also allows.</summary>
        Sha512,
    }

    /// <summary>
    /// How many digits a one-time password has.
    /// </summary>
    /// <remarks>
    /// Six is what every authenticator application defaults to and what RFC 4226
    /// specifies. Eight is what some services ask for.
    /// </remarks>
    public enum OtpDigits
    {
        /// <summary>A six-digit code, the default.</summary>
        Six = 6,

        /// <summary>An eight-digit code.</summary>
        Eight = 8,
    }

    /// <summary>
    /// The three things every one-time password needs: a secret, an algorithm and
    /// a digit count.
    /// </summary>
    /// <remarks>
    /// Abstract because the counter is what distinguishes the two schemes. HOTP
    /// counts events; TOTP counts time windows. Both are otherwise the same
    /// computation, and <see cref="Hotp"/> is the one that does it.
    /// <para>
    /// The instance owns the secret, so disposing the parameters disposes the
    /// secret. That is deliberate: a parameters object without its secret cannot
    /// generate anything, and one that outlived its secret would be a trap.
    /// </para>
    /// </remarks>
    public abstract class OtpParameters : IDisposable
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OtpParameters"/> class.
        /// </summary>
        /// <param name="secret">The shared secret, which this instance takes ownership of.</param>
        /// <param name="algorithm">The HMAC to compute with.</param>
        /// <param name="digits">How many digits the code has.</param>
        /// <exception cref="ArgumentNullException"><paramref name="secret"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="algorithm"/> or <paramref name="digits"/> is not a
        /// defined value.
        /// </exception>
        protected OtpParameters(OtpSecret secret, OtpAlgorithm algorithm, OtpDigits digits)
        {
            ArgumentNullException.ThrowIfNull(secret);
            OtpValidation.ValidateAlgorithm(algorithm);
            OtpValidation.ValidateDigits(digits);
            this.Secret = secret;
            this.Algorithm = algorithm;
            this.Digits = digits;
        }

        /// <summary>
        /// Gets the shared secret, which this instance owns and disposes.
        /// </summary>
        public OtpSecret Secret
        {
            get;
        }

        /// <summary>
        /// Gets the HMAC the code is computed with.
        /// </summary>
        public OtpAlgorithm Algorithm
        {
            get;
        }

        /// <summary>
        /// Gets how many digits the code has.
        /// </summary>
        public OtpDigits Digits
        {
            get;
        }

        /// <summary>
        /// Disposes the secret.
        /// </summary>
        public void Dispose()
        {
            this.Secret.Dispose();
        }
    }

    /// <summary>
    /// HOTP: an HMAC-based one-time password counted in events, as RFC 4226
    /// specifies.
    /// </summary>
    public sealed class HotpParameters : OtpParameters
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HotpParameters"/> class.
        /// </summary>
        /// <param name="secret">The shared secret, which this instance takes ownership of.</param>
        /// <param name="counter">
        /// The event counter. It is a 64-bit value because the specification
        /// defines it as one, even though 32 bits is as far as any deployment
        /// goes.
        /// </param>
        /// <param name="algorithm">The HMAC to compute with. The default is <see cref="OtpAlgorithm.Sha1"/>.</param>
        /// <param name="digits">How many digits the code has. The default is <see cref="OtpDigits.Six"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="secret"/> is <see langword="null"/>.</exception>
        public HotpParameters(
            OtpSecret secret,
            ulong counter,
            OtpAlgorithm algorithm = OtpAlgorithm.Sha1,
            OtpDigits digits = OtpDigits.Six)
            : base(secret, algorithm, digits)
        {
            this.Counter = counter;
        }

        /// <summary>
        /// Gets the event counter.
        /// </summary>
        public ulong Counter
        {
            get;
        }
    }

    /// <summary>
    /// TOTP: an HOTP whose counter is the number of elapsed time windows, as RFC
    /// 6238 specifies.
    /// </summary>
    public sealed class TotpParameters : OtpParameters
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TotpParameters"/> class.
        /// </summary>
        /// <param name="secret">The shared secret, which this instance takes ownership of.</param>
        /// <param name="period">
        /// The window length in seconds. The default is 30, which is what the
        /// specification recommends and what every authenticator application uses.
        /// </param>
        /// <param name="algorithm">The HMAC to compute with. The default is <see cref="OtpAlgorithm.Sha1"/>.</param>
        /// <param name="digits">How many digits the code has. The default is <see cref="OtpDigits.Six"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="secret"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="period"/> is not positive.</exception>
        public TotpParameters(
            OtpSecret secret,
            int period = 30,
            OtpAlgorithm algorithm = OtpAlgorithm.Sha1,
            OtpDigits digits = OtpDigits.Six)
            : base(secret, algorithm, digits)
        {
            if (period <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(period), "The TOTP period must be positive.");
            }

            this.Period = period;
        }

        /// <summary>
        /// Gets the window length in seconds.
        /// </summary>
        public int Period
        {
            get;
        }
    }

    /// <summary>
    /// The refusals both parameter types share, in one place so the two cannot
    /// drift apart.
    /// </summary>
    internal static class OtpValidation
    {
        /// <summary>
        /// Refuses an algorithm this library does not implement.
        /// </summary>
        /// <param name="algorithm">The algorithm to check.</param>
        /// <exception cref="ArgumentOutOfRangeException">It is not a defined value.</exception>
        public static void ValidateAlgorithm(OtpAlgorithm algorithm)
        {
            if (algorithm is not OtpAlgorithm.Sha1 and not OtpAlgorithm.Sha256 and not OtpAlgorithm.Sha512)
            {
                throw new ArgumentOutOfRangeException(nameof(algorithm));
            }
        }

        /// <summary>
        /// Refuses a digit count this library does not implement.
        /// </summary>
        /// <param name="digits">The digit count to check.</param>
        /// <exception cref="ArgumentOutOfRangeException">It is not a defined value.</exception>
        public static void ValidateDigits(OtpDigits digits)
        {
            if (digits is not OtpDigits.Six and not OtpDigits.Eight)
            {
                throw new ArgumentOutOfRangeException(nameof(digits));
            }
        }
    }
}
