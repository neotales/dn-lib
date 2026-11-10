using System.Globalization;

namespace Neotales.Versioning
{

    /// <summary>
    /// An immutable Semantic Versioning 2.0.0 value: three non negative numbers,
    /// an optional prerelease and an optional build metadata field.
    /// </summary>
    /// <remarks>
    /// Build metadata is kept but ignored when two versions are compared, which is
    /// what the specification requires. A prerelease sorts below the release with
    /// the same three numbers, so <c>1.0.0-rc.1</c> is less than <c>1.0.0</c>.
    /// </remarks>
    public readonly struct SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SemanticVersion"/> struct.
        /// </summary>
        /// <param name="major">The major version. Must not be negative.</param>
        /// <param name="minor">The minor version. Must not be negative.</param>
        /// <param name="patch">The patch version. Must not be negative.</param>
        /// <param name="prerelease">
        /// The dot separated prerelease identifiers, or <see langword="null"/> for none.
        /// A numeric identifier must not have a leading zero.
        /// </param>
        /// <param name="build">
        /// The dot separated build metadata identifiers, or <see langword="null"/> for
        /// none. A numeric identifier here may have a leading zero, because build
        /// metadata takes no part in precedence.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="major"/>, <paramref name="minor"/> or <paramref name="patch"/>
        /// is negative.
        /// </exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="prerelease"/> or <paramref name="build"/> is not a valid
        /// identifier: an empty segment, a character other than ASCII letter, digit or
        /// hyphen, or a numeric prerelease identifier with a leading zero.
        /// </exception>
        public SemanticVersion(int major, int minor, int patch, string? prerelease = null, string? build = null)
        {
            if (major < 0 || minor < 0 || patch < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(major));
            }

            ValidateIdentifiers(prerelease, nameof(prerelease), numericNoLeadingZero: true);
            ValidateIdentifiers(build, nameof(build), numericNoLeadingZero: false);
            this.Major = major;
            this.Minor = minor;
            this.Patch = patch;
            this.Prerelease = prerelease ?? string.Empty;
            this.Build = build ?? string.Empty;
        }

        /// <summary>Gets the major version.</summary>
        public int Major
        {
            get;
        }

        /// <summary>Gets the minor version.</summary>
        public int Minor
        {
            get;
        }

        /// <summary>Gets the patch version.</summary>
        public int Patch
        {
            get;
        }

        /// <summary>Gets prerelease identifiers, or an empty string.</summary>
        public string Prerelease
        {
            get;
        }

        /// <summary>Gets build metadata, or an empty string.</summary>
        public string Build
        {
            get;
        }

        /// <summary>Parses a strict Semantic Versioning 2.0.0 string.</summary>
        /// <param name="value">
        /// The text to parse. A single leading <c>v</c> or <c>V</c> is accepted and
        /// ignored; surrounding whitespace is not.
        /// </param>
        /// <returns>The parsed version.</returns>
        /// <exception cref="FormatException"><paramref name="value"/> is not a valid semantic version.</exception>
        public static SemanticVersion Parse(string value)
        {
            if (!TryParse(value, out var version))
            {
                throw new FormatException("The semantic version is invalid.");
            }

            return version;
        }

        /// <summary>Attempts to parse a strict Semantic Versioning 2.0.0 string.</summary>
        /// <param name="value">
        /// The text to parse, or <see langword="null"/>. A single leading <c>v</c> or
        /// <c>V</c> is accepted and ignored; surrounding whitespace is not.
        /// </param>
        /// <param name="version">
        /// The parsed version when this method returns <see langword="true"/>; the
        /// default value otherwise.
        /// </param>
        /// <returns>
        /// <see langword="true"/> when the whole of <paramref name="value"/> is a valid
        /// semantic version; otherwise <see langword="false"/>.
        /// </returns>
        public static bool TryParse(string? value, out SemanticVersion version)
        {
            version = default;
            if (string.IsNullOrEmpty(value) || value != value.Trim())
            {
                return false;
            }

            if (value.Length > 1 && (value[0] is 'v' or 'V'))
            {
                value = value[1..];
            }

            var buildIndex = value.IndexOf('+');
            var coreAndPrerelease = buildIndex < 0 ? value : value[..buildIndex];
            var build = buildIndex < 0 ? null : value[(buildIndex + 1)..];
            if (buildIndex >= 0 && (build!.Length == 0 || build.Contains('+')))
            {
                return false;
            }

            var prereleaseIndex = coreAndPrerelease.IndexOf('-');
            var core = prereleaseIndex < 0 ? coreAndPrerelease : coreAndPrerelease[..prereleaseIndex];
            var prerelease = prereleaseIndex < 0 ? null : coreAndPrerelease[(prereleaseIndex + 1)..];
            if (prereleaseIndex >= 0 && prerelease!.Length == 0)
            {
                return false;
            }

            var fields = core.Split('.');
            if (fields.Length != 3 || !TryParseNumber(fields[0], out var major) ||
                !TryParseNumber(fields[1], out var minor) || !TryParseNumber(fields[2], out var patch))
            {
                return false;
            }

            try
            {
                version = new SemanticVersion(major, minor, patch, prerelease, build);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <inheritdoc />
        public int CompareTo(SemanticVersion other)
        {
            var comparison = this.Major.CompareTo(other.Major);
            comparison = comparison != 0 ? comparison : this.Minor.CompareTo(other.Minor);
            comparison = comparison != 0 ? comparison : this.Patch.CompareTo(other.Patch);
            if (comparison != 0 || this.Prerelease == other.Prerelease)
            {
                return comparison;
            }

            if (this.Prerelease.Length == 0)
            {
                return 1;
            }

            if (other.Prerelease.Length == 0)
            {
                return -1;
            }

            return ComparePrerelease(this.Prerelease, other.Prerelease);
        }

        /// <inheritdoc />
        public bool Equals(SemanticVersion other) => this.CompareTo(other) == 0;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is SemanticVersion other && this.Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(this.Major, this.Minor, this.Patch, this.Prerelease);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            var value = string.Create(CultureInfo.InvariantCulture, $"{this.Major}.{this.Minor}.{this.Patch}");
            if (this.Prerelease.Length > 0)
                value += "-" + this.Prerelease;
            if (this.Build.Length > 0)
                value += "+" + this.Build;
            return value;
        }

        private static bool TryParseNumber(string value, out int result)
        {
            result = 0;
            return value.Length > 0 && (value.Length == 1 || value[0] != '0') &&
                int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);
        }

        private static void ValidateIdentifiers(string? value, string parameterName, bool numericNoLeadingZero)
        {
            if (value is null || value.Length == 0)
                return;
            foreach (var identifier in value.Split('.'))
            {
                if (identifier.Length == 0 ||
                    identifier.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ||
                    (numericNoLeadingZero && identifier.Length > 1 && identifier[0] == '0' &&
                     identifier.All(char.IsAsciiDigit)))
                {
                    throw new ArgumentException("The semantic version identifier is invalid.", parameterName);
                }
            }
        }

        private static int ComparePrerelease(string left, string right)
        {
            var leftParts = left.Split('.');
            var rightParts = right.Split('.');
            for (var index = 0; index < Math.Min(leftParts.Length, rightParts.Length); index++)
            {
                var leftNumeric = int.TryParse(leftParts[index], NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
                var rightNumeric = int.TryParse(
                    rightParts[index],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var rightNumber);
                var comparison = leftNumeric && rightNumeric
                    ? leftNumber.CompareTo(rightNumber)
                    : leftNumeric
                        ? -1
                        : rightNumeric
                            ? 1
                            : string.CompareOrdinal(leftParts[index], rightParts[index]);
                if (comparison != 0)
                    return comparison;
            }

            return leftParts.Length.CompareTo(rightParts.Length);
        }
    }
}
