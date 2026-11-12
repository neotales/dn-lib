namespace Neotales.KeePass.Otp
{

    /// <summary>
    /// Reads and writes KeePassXC's protected <c>otp</c> entry field.
    /// </summary>
    /// <remarks>
    /// KeePassXC stores an OTP enrolment as one protected string field named
    /// <c>otp</c> whose value is an <c>otpauth://</c> URI. That is the whole
    /// convention, and it is why this package is small: a caller that has an
    /// entry does not parse a field to get a secret.
    /// <para>
    /// Only TOTP is accepted, because that is all KeePassXC writes. A URI with
    /// HOTP parameters is refused rather than read, so a caller is never handed
    /// an enrolment an authenticator would show a code for that the server
    /// would not accept.
    /// </para>
    /// <para>
    /// The field must be protected. An unprotected <c>otp</c> field stores the
    /// shared secret in the document without the protection the client expects,
    /// and reading it silently would hand back a secret the database does not
    /// actually protect.
    /// </para>
    /// </remarks>
    public static class KeePassXcOtp
    {

        /// <summary>
        /// The entry field KeePassXC stores an OTP enrolment in.
        /// </summary>
        public const string FieldName = "otp";

        /// <summary>
        /// Gets whether the entry contains KeePassXC's OTP field.
        /// </summary>
        /// <param name="entry">The entry to look at.</param>
        /// <returns>
        /// <see langword="true"/> if an <c>otp</c> field is present, whether or
        /// not it holds something this package can read.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
        public static bool IsPresent(KeePassEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);
            return FindField(entry) is not null;
        }

        /// <summary>
        /// Reads a protected KeePassXC TOTP URI, or returns <see langword="null"/>
        /// when absent.
        /// </summary>
        /// <param name="entry">The entry to read from.</param>
        /// <returns>
        /// The enrolment, which the caller is responsible for disposing, or
        /// <see langword="null"/> when the entry has no <c>otp</c> field.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
        /// <exception cref="FormatException">
        /// The field is unprotected, malformed, or does not contain a TOTP URI.
        /// </exception>
        public static OtpUri? Read(KeePassEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);
            var field = FindField(entry);
            if (field is null)
            {
                return null;
            }

            if (!field.Value.IsProtected)
            {
                throw new FormatException("The KeePassXC OTP field must be protected.");
            }

            var otp = OtpUri.Parse(field.Value.RevealText());
            if (otp.Parameters is not TotpParameters)
            {
                otp.Dispose();
                throw new FormatException("The KeePassXC OTP field must contain a TOTP URI.");
            }

            return otp;
        }

        /// <summary>
        /// Stores a TOTP URI in KeePassXC's protected OTP field.
        /// </summary>
        /// <param name="entry">The entry to write to.</param>
        /// <param name="otp">
        /// The enrolment, which must carry TOTP parameters. Its secret is written
        /// into the field as a protected value.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="entry"/> or <paramref name="otp"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="ArgumentException">The URI does not contain TOTP parameters.</exception>
        public static void Write(KeePassEntry entry, OtpUri otp)
        {
            ArgumentNullException.ThrowIfNull(entry);
            ArgumentNullException.ThrowIfNull(otp);
            if (otp.Parameters is not TotpParameters)
            {
                throw new ArgumentException("KeePassXC stores only TOTP URIs in its OTP field.", nameof(otp));
            }

            entry.Set(FieldName, ProtectedValue.FromText(otp.ToUriString(), isProtected: true));
        }

        /// <summary>
        /// Removes only KeePassXC's modern OTP field.
        /// </summary>
        /// <param name="entry">The entry to remove from.</param>
        /// <returns><see langword="true"/> if a field was removed.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
        public static bool Remove(KeePassEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);
            return entry.Remove(FieldName);
        }

        private static KeePassEntryField? FindField(KeePassEntry entry)
        {
            return entry.Fields.FirstOrDefault(field =>
                string.Equals(field.Key, FieldName, StringComparison.Ordinal));
        }
    }
}
