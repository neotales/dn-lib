using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Neotales.KeePass.Otp
{

    /// <summary>
    /// The <c>otpauth://</c> URI that carries an OTP enrolment, as the Key Uri
    /// Format defines it.
    /// </summary>
    /// <remarks>
    /// The URI is how a secret travels from a server to an authenticator, so this
    /// type is the parse side of a security boundary. It is strict on purpose: an
    /// unknown query parameter is refused rather than ignored, an issuer in the
    /// label that disagrees with the issuer in the query is refused, a label with
    /// two colons is refused, and a repeated parameter is refused. A permissive
    /// reader here accepts an enrolment a strict authenticator would reject, and
    /// the user is left with a code that never works and no way to see why.
    /// <para>
    /// The instance owns its parameters, and disposing it disposes the secret.
    /// </para>
    /// </remarks>
    public sealed class OtpUri : IDisposable
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OtpUri"/> class.
        /// </summary>
        /// <param name="accountName">
        /// The account the code authenticates. It may not contain a colon, slash,
        /// question mark or hash, because it is written into the URI's label.
        /// </param>
        /// <param name="issuer">
        /// The service issuing the secret, or <see langword="null"/> for none. The
        /// same restrictions as <paramref name="accountName"/> apply.
        /// </param>
        /// <param name="parameters">The secret and the scheme's parameters, which this instance takes ownership of.</param>
        /// <exception cref="ArgumentException">
        /// <paramref name="accountName"/> or <paramref name="issuer"/> is null,
        /// empty, or contains a character the label cannot carry.
        /// </exception>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public OtpUri(string accountName, string? issuer, OtpParameters parameters)
        {
            ArgumentException.ThrowIfNullOrEmpty(accountName);
            ArgumentNullException.ThrowIfNull(parameters);
            ValidateLabelPart(accountName, nameof(accountName));
            if (issuer is not null)
            {
                ArgumentException.ThrowIfNullOrEmpty(issuer);
                ValidateLabelPart(issuer, nameof(issuer));
            }

            this.AccountName = accountName;
            this.Issuer = issuer;
            this.Parameters = parameters;
        }

        /// <summary>
        /// Gets the account the code authenticates.
        /// </summary>
        public string AccountName
        {
            get;
        }

        /// <summary>
        /// Gets the service issuing the secret, or <see langword="null"/> for
        /// none.
        /// </summary>
        public string? Issuer
        {
            get;
        }

        /// <summary>
        /// Gets the secret and the scheme's parameters, which this instance owns
        /// and disposes.
        /// </summary>
        public OtpParameters Parameters
        {
            get;
        }

        /// <summary>
        /// Reads an <c>otpauth://</c> URI.
        /// </summary>
        /// <param name="value">The URI text.</param>
        /// <returns>
        /// The URI, which the caller is responsible for disposing.
        /// </returns>
        /// <exception cref="ArgumentException"><paramref name="value"/> is null or empty.</exception>
        /// <exception cref="FormatException">
        /// The value is not an absolute <c>otpauth</c> URI, names a type other
        /// than <c>hotp</c> or <c>totp</c>, has a userinfo, a port or a fragment,
        /// has a label with no account or with more than one colon, has an
        /// issuer that disagrees between the label and the query, has no secret,
        /// has a repeated or unknown parameter, has a counter that is not an
        /// unsigned integer, has a period that is not positive, names an
        /// algorithm or a digit count this library does not implement, or has
        /// invalid percent encoding.
        /// </exception>
        public static OtpUri Parse(string value)
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
                || !uri.Scheme.Equals("otpauth", StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrEmpty(uri.UserInfo)
                || uri.Port != -1
                || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new FormatException("The value is not a valid otpauth URI.");
            }

            var type = uri.Host.ToLowerInvariant();
            if (type is not "hotp" and not "totp")
            {
                throw new FormatException("The otpauth URI type must be hotp or totp.");
            }

            var path = uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped);
            if (string.IsNullOrEmpty(path) || path.Contains('/'))
            {
                throw new FormatException("The otpauth URI must contain exactly one label.");
            }

            var label = DecodeComponent(path);
            var separator = label.IndexOf(':');
            if (separator != label.LastIndexOf(':'))
            {
                throw new FormatException("The otpauth label has more than one issuer separator.");
            }

            var labelIssuer = separator < 0 ? null : label[..separator];
            var accountName = separator < 0 ? label : label[(separator + 1)..];
            if (string.IsNullOrEmpty(accountName) || (labelIssuer is not null && string.IsNullOrEmpty(labelIssuer)))
            {
                throw new FormatException("The otpauth label is invalid.");
            }

            var query = ParseQuery(uri.Query);
            if (!query.Remove("secret", out var secretValue))
            {
                throw new FormatException("The otpauth URI must contain a secret.");
            }

            var issuer = query.Remove("issuer", out var queryIssuer) ? queryIssuer : null;
            if (issuer is not null && string.IsNullOrEmpty(issuer))
            {
                throw new FormatException("The otpauth issuer is invalid.");
            }

            if (labelIssuer is not null && issuer is not null && !labelIssuer.Equals(issuer, StringComparison.Ordinal))
            {
                throw new FormatException("The issuer in the label and query must match.");
            }

            issuer ??= labelIssuer;
            var algorithm = ParseAlgorithm(query.Remove("algorithm", out var algorithmValue) ? algorithmValue : "SHA1");
            var digits = ParseDigits(query.Remove("digits", out var digitsValue) ? digitsValue : "6");
            var secret = OtpSecret.FromBase32(secretValue);
            try
            {
                OtpParameters parameters = type switch
                {
                    "hotp" => new HotpParameters(secret, ParseCounter(query), algorithm, digits),
                    "totp" => new TotpParameters(secret, ParsePeriod(query), algorithm, digits),
                    _ => throw new InvalidOperationException("Unknown OTP URI type."),
                };

                if (query.Count != 0)
                {
                    parameters.Dispose();
                    throw new FormatException($"The otpauth parameter '{query.Keys.First()}' is not valid for {type}.");
                }

                return new OtpUri(accountName, issuer, parameters);
            }
            catch
            {
                secret.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Reads an <c>otpauth://</c> URI without throwing.
        /// </summary>
        /// <param name="value">The URI text, or <see langword="null"/>.</param>
        /// <param name="uri">
        /// The URI that was read, or <see langword="null"/> when the text was
        /// null, empty or malformed. A caller that gets <see langword="false"/>
        /// does not own anything.
        /// </param>
        /// <returns><see langword="true"/> if the text was a valid URI.</returns>
        public static bool TryParse(string? value, [NotNullWhen(true)] out OtpUri? uri)
        {
            try
            {
                uri = value is null ? null : Parse(value);
                return uri is not null;
            }
            catch (ArgumentException)
            {
                uri = null;
                return false;
            }
            catch (FormatException)
            {
                uri = null;
                return false;
            }
        }

        /// <summary>
        /// Returns a fixed mask, never the URI and never the secret.
        /// </summary>
        /// <returns>A fixed run of asterisks.</returns>
        /// <remarks>
        /// A URI formatted into a log line, an exception message or a debugger's watch
        /// window must not export the shared secret. Use <see cref="ToUriString()"/>
        /// when the URI itself is genuinely needed.
        /// </remarks>
        public override string ToString()
        {
            return "********************";
        }

        /// <summary>
        /// Renders the URI, including the secret in the clear.
        /// </summary>
        /// <returns>
        /// The <c>otpauth://</c> text. It carries the shared secret verbatim, so
        /// it is a secret to store and transmit like any other, and it is not a
        /// URL to put in a browser.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// The parameters are neither HOTP nor TOTP, which cannot happen through
        /// the constructors this package offers.
        /// </exception>
        public string ToUriString()
        {
            var label = this.Issuer is null
                ? this.AccountName
                : string.Concat(this.Issuer, ":", this.AccountName);
            var query = new List<string>
            {
                $"secret={Uri.EscapeDataString(this.Parameters.Secret.ToBase32())}",
            };
            if (this.Issuer is not null)
            {
                query.Add($"issuer={Uri.EscapeDataString(this.Issuer)}");
            }

            query.Add($"algorithm={FormatAlgorithm(this.Parameters.Algorithm)}");
            query.Add($"digits={(int)this.Parameters.Digits}");
            switch (this.Parameters)
            {
                case HotpParameters hotp:
                    query.Add($"counter={hotp.Counter.ToString(CultureInfo.InvariantCulture)}");
                    break;
                case TotpParameters totp:
                    query.Add($"period={totp.Period.ToString(CultureInfo.InvariantCulture)}");
                    break;
                default:
                    throw new InvalidOperationException("Unknown OTP parameters.");
            }

            var type = this.Parameters is HotpParameters ? "hotp" : "totp";
            return $"otpauth://{type}/{Uri.EscapeDataString(label)}?{string.Join("&", query)}";
        }

        /// <summary>
        /// Disposes the parameters, and through them the secret.
        /// </summary>
        public void Dispose()
        {
            this.Parameters.Dispose();
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            if (string.IsNullOrEmpty(query) || query[0] != '?')
            {
                throw new FormatException("The otpauth URI must contain query parameters.");
            }

            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in query[1..].Split('&'))
            {
                var separator = pair.IndexOf('=');
                if (separator <= 0)
                {
                    throw new FormatException("The otpauth query is invalid.");
                }

                var name = DecodeComponent(pair[..separator]);
                var value = DecodeComponent(pair[(separator + 1)..]);
                if (!result.TryAdd(name, value))
                {
                    throw new FormatException($"The otpauth parameter '{name}' was repeated.");
                }
            }

            return result;
        }

        private static string DecodeComponent(string value)
        {
            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] == '%' && (index + 2 >= value.Length || !Uri.IsHexDigit(value[index + 1]) || !Uri.IsHexDigit(value[index + 2])))
                {
                    throw new FormatException("The otpauth URI contains invalid percent encoding.");
                }
            }

            return Uri.UnescapeDataString(value);
        }

        private static OtpAlgorithm ParseAlgorithm(string value)
        {
            return value switch
            {
                "SHA1" => OtpAlgorithm.Sha1,
                "SHA256" => OtpAlgorithm.Sha256,
                "SHA512" => OtpAlgorithm.Sha512,
                _ => throw new FormatException("The otpauth algorithm is invalid."),
            };
        }

        private static OtpDigits ParseDigits(string value)
        {
            return value switch
            {
                "6" => OtpDigits.Six,
                "8" => OtpDigits.Eight,
                _ => throw new FormatException("The otpauth digits value is invalid."),
            };
        }

        private static ulong ParseCounter(Dictionary<string, string> query)
        {
            if (!query.Remove("counter", out var value)
                || !ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var counter))
            {
                throw new FormatException("HOTP URIs require an unsigned counter.");
            }

            return counter;
        }

        private static int ParsePeriod(Dictionary<string, string> query)
        {
            if (!query.Remove("period", out var value))
            {
                return 30;
            }

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var period) || period <= 0)
            {
                throw new FormatException("The TOTP period must be a positive integer.");
            }

            return period;
        }

        private static string FormatAlgorithm(OtpAlgorithm algorithm)
        {
            return algorithm switch
            {
                OtpAlgorithm.Sha1 => "SHA1",
                OtpAlgorithm.Sha256 => "SHA256",
                OtpAlgorithm.Sha512 => "SHA512",
                _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
            };
        }

        private static void ValidateLabelPart(string value, string parameterName)
        {
            if (value.IndexOfAny([':', '/', '?', '#']) >= 0)
            {
                throw new ArgumentException("OTP labels cannot contain URI separators.", parameterName);
            }
        }
    }
}
