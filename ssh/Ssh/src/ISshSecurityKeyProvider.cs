namespace Neotales.Ssh
{

    /// <summary>An authenticator signature over one application and challenge.</summary>
    public sealed class SshSecurityKeyAssertion
    {
        private readonly byte[] signature;

        /// <summary>Initializes a new instance of the <see cref="SshSecurityKeyAssertion"/> class.</summary>
        /// <param name="flags">The flags byte reported by the authenticator.</param>
        /// <param name="counter">The authenticator signature counter.</param>
        /// <param name="signature">
        /// The inner signature. Ed25519 signatures are 64 bytes. ECDSA signatures
        /// are the SSH <c>mpint</c> pair <c>r</c> and <c>s</c>.
        /// </param>
        /// <param name="userPresenceChecked">
        /// <see langword="true"/> when the authenticator checked user presence.
        /// </param>
        public SshSecurityKeyAssertion(
            byte flags,
            uint counter,
            byte[] signature,
            bool userPresenceChecked)
        {
            ArgumentNullException.ThrowIfNull(signature);
            if (signature.Length == 0)
            {
                throw new ArgumentException(
                    "Security-key signature is empty.",
                    nameof(signature));
            }

            this.Flags = flags;
            this.Counter = counter;
            this.signature = [.. signature];
            this.UserPresenceChecked = userPresenceChecked;
        }

        /// <summary>Gets the flags byte reported by the authenticator.</summary>
        public byte Flags
        {
            get;
        }

        /// <summary>Gets the authenticator signature counter.</summary>
        public uint Counter
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether the authenticator checked user presence.
        /// </summary>
        public bool UserPresenceChecked
        {
            get;
        }

        /// <summary>Gets a copy of the inner authenticator signature.</summary>
        public byte[] Signature
        {
            get
            {
                return [.. this.signature];
            }
        }

        /// <summary>
        /// Gets the inner authenticator signature without copying it, for the code
        /// that writes the signature into a packet. A caller outside the assembly
        /// gets <see cref="Signature"/>, which is a copy.
        /// </summary>
        internal byte[] SignatureBytes
        {
            get
            {
                return this.signature;
            }
        }
    }

    /// <summary>Produces OpenSSH security-key signatures from an authenticator.</summary>
    public interface ISshSecurityKeyProvider
    {
        /// <summary>
        /// Gets a value indicating whether this authenticator may omit user presence
        /// when a certificate has the <c>no-touch-required</c> permission.
        /// </summary>
        bool SupportsNoTouchRequired
        {
            get;
        }

        /// <summary>Signs a challenge for the security-key application.</summary>
        /// <param name="application">The application string from the public key.</param>
        /// <param name="challenge">The SSH data to sign.</param>
        /// <param name="noTouchRequired">
        /// <see langword="true"/> only when the certificate grants
        /// <c>no-touch-required</c> and <see cref="SupportsNoTouchRequired"/> is
        /// <see langword="true"/>.
        /// </param>
        /// <returns>The authenticator's flags, counter, and inner signature.</returns>
        SshSecurityKeyAssertion Sign(
            string application,
            ReadOnlySpan<byte> challenge,
            bool noTouchRequired);
    }
}
