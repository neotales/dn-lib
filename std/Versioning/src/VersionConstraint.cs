namespace Neotales.Versioning
{

    /// <summary>
    /// A parsed version constraint: one or more comparator sets, of which a version
    /// has to satisfy at least one.
    /// </summary>
    /// <remarks>
    /// The accepted grammar is the one the Masterminds semantic version library uses,
    /// which is also what npm accepts: <c>||</c> separated alternatives, the
    /// operators <c>=</c>, <c>!=</c>, <c>&gt;</c>, <c>&gt;=</c>, <c>&lt;</c> and
    /// <c>&lt;=</c>, caret and tilde ranges, <c>x</c>, <c>X</c> and <c>*</c>
    /// wildcards at any position, hyphen ranges such as <c>1.2 - 2.3</c>, and comma
    /// or space separated conjunctions. Anything else fails to parse rather than
    /// being approximated.
    /// <para>
    /// A prerelease version only satisfies a set when that set also mentions a
    /// prerelease on the same three version numbers, so <c>&gt;=1.0.0</c> does not
    /// accept <c>2.0.0-rc.1</c>.
    /// </para>
    /// </remarks>
    public sealed class VersionConstraint
    {
        private readonly ComparatorSet[] sets;

        private VersionConstraint(ComparatorSet[] sets)
        {
            this.sets = sets;
        }

        /// <summary>Parses a version constraint.</summary>
        /// <param name="value">The constraint expression to parse.</param>
        /// <returns>The parsed constraint.</returns>
        /// <exception cref="FormatException">
        /// <paramref name="value"/> is not a valid constraint expression.
        /// </exception>
        public static VersionConstraint Parse(string value)
        {
            if (!TryParse(value, out var constraint))
            {
                throw new FormatException("The version constraint is invalid.");
            }

            return constraint;
        }

        /// <summary>Attempts to parse a version constraint.</summary>
        /// <param name="value">The constraint expression to parse, or <see langword="null"/>.</param>
        /// <param name="constraint">
        /// The parsed constraint when this method returns <see langword="true"/>;
        /// <see langword="null"/> otherwise.
        /// </param>
        /// <returns>
        /// <see langword="true"/> when every alternative in <paramref name="value"/>
        /// parses; otherwise <see langword="false"/>.
        /// </returns>
        public static bool TryParse(string? value, out VersionConstraint constraint)
        {
            constraint = null!;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var alternatives = value.Split("||", StringSplitOptions.None);
            var sets = new ComparatorSet[alternatives.Length];
            for (var index = 0; index < alternatives.Length; index++)
            {
                if (!TryParseSet(alternatives[index], out sets[index]))
                {
                    return false;
                }
            }

            constraint = new VersionConstraint(sets);
            return true;
        }

        /// <summary>Returns whether a version satisfies any comparator set.</summary>
        /// <param name="version">The version to test.</param>
        /// <returns>
        /// <see langword="true"/> when <paramref name="version"/> satisfies at least
        /// one of the alternatives; otherwise <see langword="false"/>.
        /// </returns>
        public bool IsSatisfiedBy(SemanticVersion version)
        {
            foreach (var set in this.sets)
            {
                if (set.IsSatisfiedBy(version))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryParseSet(string value, out ComparatorSet set)
        {
            set = default;
            value = value.Trim();
            if (value.Length == 0)
            {
                return false;
            }

            if (TryParseHyphenRange(value, out set))
            {
                return true;
            }

            var text = value.Replace(',', ' ');
            var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var comparators = new List<Comparator>(tokens.Length);
            for (var index = 0; index < tokens.Length; index++)
            {
                var token = tokens[index];
                if (IsOperator(token))
                {
                    if (++index >= tokens.Length)
                    {
                        return false;
                    }

                    token += tokens[index];
                }

                if (!TryParseComparator(token, out var parsed))
                {
                    return false;
                }

                comparators.AddRange(parsed);
            }

            if (comparators.Count == 0 && (tokens.Length != 1 || !IsWildcard(tokens[0])))
            {
                return false;
            }

            set = new ComparatorSet([.. comparators]);
            return true;
        }

        private static bool TryParseHyphenRange(string value, out ComparatorSet set)
        {
            set = default;
            var separator = value.IndexOf(" - ", StringComparison.Ordinal);
            if (separator < 0 || value.IndexOf(" - ", separator + 3, StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            var lowerText = value[..separator];
            var upperText = value[(separator + 3)..];
            if (!TryParsePartial(lowerText, out var lower, out _, out _) ||
                !TryParsePartial(upperText, out var upper, out var upperParts, out _))
            {
                return false;
            }

            var comparators = new List<Comparator> { new(Comparison.GreaterOrEqual, lower) };
            if (upperParts == 1)
            {
                comparators.Add(new Comparator(Comparison.Less, IncrementMajor(upper)));
            }
            else if (upperParts == 2)
            {
                comparators.Add(new Comparator(Comparison.Less, IncrementMinor(upper)));
            }
            else
            {
                comparators.Add(new Comparator(Comparison.LessOrEqual, upper));
            }

            set = new ComparatorSet([.. comparators]);
            return true;
        }

        private static bool TryParseComparator(string token, out Comparator[] comparators)
        {
            comparators = [];
            var operation = Comparison.Equal;
            if (token.StartsWith("!=", StringComparison.Ordinal))
            {
                operation = Comparison.NotEqual;
                token = token[2..];
            }
            else if (token.StartsWith(">=", StringComparison.Ordinal))
            {
                operation = Comparison.GreaterOrEqual;
                token = token[2..];
            }
            else if (token.StartsWith("<=", StringComparison.Ordinal))
            {
                operation = Comparison.LessOrEqual;
                token = token[2..];
            }
            else if (token.StartsWith('>'))
            {
                operation = Comparison.Greater;
                token = token[1..];
            }
            else if (token.StartsWith('<'))
            {
                operation = Comparison.Less;
                token = token[1..];
            }
            else if (token.StartsWith('='))
            {
                token = token[1..];
            }

            if (token.StartsWith('^'))
            {
                return TryParseCaret(token[1..], out comparators);
            }

            if (token.StartsWith('~'))
            {
                return TryParseTilde(token[1..], out comparators);
            }

            if (!TryParsePartial(token, out var version, out var parts, out var wildcardPart))
            {
                return false;
            }

            comparators = [new Comparator(operation, version, wildcardPart)];
            return true;
        }

        private static bool TryParseCaret(string value, out Comparator[] comparators)
        {
            comparators = [];
            if (!TryParsePartial(value, out var version, out var parts, out var wildcardPart))
            {
                return false;
            }

            if (wildcardPart == 0)
            {
                comparators = [new(Comparison.GreaterOrEqual, version)];
                return true;
            }

            var maximum = version.Major > 0
                ? IncrementMajor(version)
                : parts == 1
                    ? IncrementMajor(version)
                : version.Minor > 0
                    ? IncrementMinor(version)
                    : parts == 2
                        ? IncrementMinor(version)
                    : IncrementPatch(version);
            comparators = [new(Comparison.GreaterOrEqual, version), new(Comparison.Less, maximum)];
            return true;
        }

        private static bool TryParseTilde(string value, out Comparator[] comparators)
        {
            comparators = [];
            if (!TryParsePartial(value, out var version, out var parts, out var wildcardPart))
            {
                return false;
            }

            if (wildcardPart == 0)
            {
                comparators = [new(Comparison.GreaterOrEqual, version)];
                return true;
            }

            var maximum = parts == 1 ? IncrementMajor(version) : IncrementMinor(version);
            comparators = [new(Comparison.GreaterOrEqual, version), new(Comparison.Less, maximum)];
            return true;
        }

        private static bool TryParsePartial(string value, out SemanticVersion version, out int parts, out int wildcardPart)
        {
            version = default;
            parts = 0;
            wildcardPart = -1;
            value = value.Trim();
            if (value.StartsWith('v') || value.StartsWith('V'))
            {
                value = value[1..];
            }

            var suffix = value.IndexOfAny(['-', '+']);
            var core = suffix < 0 ? value : value[..suffix];
            var identifiers = core.Split('.');
            if (identifiers.Length is < 1 or > 3)
            {
                return false;
            }

            var wildcard = Array.FindIndex(identifiers, IsWildcard);
            if (wildcard >= 0)
            {
                if (identifiers.Skip(wildcard).Any(identifier => !IsWildcard(identifier)))
                {
                    return false;
                }

                identifiers = identifiers[..wildcard];
                wildcardPart = wildcard;
            }

            parts = identifiers.Length;
            if (wildcardPart < 0 && parts < 3)
            {
                wildcardPart = parts;
            }

            if ((parts == 0 && wildcardPart != 0) ||
                !TryNumber(identifiers, 0, out var major) ||
                !TryNumber(identifiers, 1, out var minor) || !TryNumber(identifiers, 2, out var patch))
            {
                return false;
            }

            var prerelease = suffix >= 0 && value[suffix] == '-'
                ? value[(suffix + 1)..].Split('+')[0]
                : null;
            var build = suffix >= 0 && value[suffix] == '+' ? value[(suffix + 1)..] : null;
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

        private static bool IsWildcard(string value) =>
            value is "*" or "x" or "X";

        private static bool IsOperator(string value) =>
            value is ">" or ">=" or "<" or "<=" or "=" or "!=";

        private static bool TryNumber(string[] values, int index, out int value)
        {
            value = 0;
            return index >= values.Length ||
                (int.TryParse(
                    values[index],
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value) && value >= 0);
        }

        private static SemanticVersion IncrementMajor(SemanticVersion version) =>
            new(checked(version.Major + 1), 0, 0);

        private static SemanticVersion IncrementMinor(SemanticVersion version) =>
            new(version.Major, checked(version.Minor + 1), 0);

        private static SemanticVersion IncrementPatch(SemanticVersion version) =>
            new(version.Major, version.Minor, checked(version.Patch + 1));

        private enum Comparison
        {
            Equal,
            NotEqual,
            Greater,
            GreaterOrEqual,
            Less,
            LessOrEqual,
        }

        private readonly record struct Comparator(Comparison Operation, SemanticVersion Version, int WildcardPart = -1)
        {
            public bool IsSatisfiedBy(SemanticVersion version)
            {
                if (this.WildcardPart >= 0)
                {
                    return this.IsWildcardSatisfiedBy(version);
                }

                var comparison = version.CompareTo(this.Version);
                return this.Operation switch
                {
                    Comparison.Equal => comparison == 0,
                    Comparison.NotEqual => comparison != 0,
                    Comparison.Greater => comparison > 0,
                    Comparison.GreaterOrEqual => comparison >= 0,
                    Comparison.Less => comparison < 0,
                    Comparison.LessOrEqual => comparison <= 0,
                    _ => false,
                };
            }

            private static int ComparePrerelease(string left, string right)
            {
                var leftVersion = new SemanticVersion(0, 0, 0, left.Length == 0 ? null : left);
                var rightVersion = new SemanticVersion(0, 0, 0, right.Length == 0 ? null : right);
                return leftVersion.CompareTo(rightVersion);
            }

            private bool IsWildcardSatisfiedBy(SemanticVersion version)
            {
                if (this.WildcardPart == 0)
                {
                    return this.Operation switch
                    {
                        Comparison.Equal or Comparison.GreaterOrEqual or Comparison.LessOrEqual => true,
                        _ => false,
                    };
                }

                var comparison = version.CompareTo(this.Version);
                return this.Operation switch
                {
                    Comparison.Equal => this.IsTildeRange(version),
                    Comparison.NotEqual => this.IsNotEqualWildcard(version),
                    Comparison.Greater => this.IsGreaterWildcard(version),
                    Comparison.GreaterOrEqual => comparison >= 0,
                    Comparison.Less => comparison < 0,
                    Comparison.LessOrEqual => this.IsLessOrEqualWildcard(version),
                    _ => false,
                };
            }

            private bool IsTildeRange(SemanticVersion version)
            {
                if (version.CompareTo(this.Version) < 0)
                {
                    return false;
                }

                if (this.Version.Major == 0 && this.Version.Minor == 0 &&
                    this.Version.Patch == 0 && this.WildcardPart == 0)
                {
                    return true;
                }

                return version.Major == this.Version.Major &&
                    (this.WildcardPart == 1 || version.Minor == this.Version.Minor);
            }

            private bool IsNotEqualWildcard(SemanticVersion version)
            {
                if (this.WildcardPart == 1)
                {
                    return version.Major != this.Version.Major;
                }

                if (version.Major != this.Version.Major ||
                    version.Minor != this.Version.Minor)
                {
                    return true;
                }

                if (version.Prerelease.Length > 0 || this.Version.Prerelease.Length > 0)
                {
                    return ComparePrerelease(version.Prerelease, this.Version.Prerelease) != 0;
                }

                return false;
            }

            private bool IsGreaterWildcard(SemanticVersion version)
            {
                if (version.Major != this.Version.Major)
                {
                    return version.Major > this.Version.Major;
                }

                if (this.WildcardPart == 1)
                {
                    return false;
                }

                if (this.WildcardPart == 2 && version.Minor == this.Version.Minor)
                {
                    return false;
                }

                return this.WildcardPart == 0
                    ? version.CompareTo(this.Version) > 0
                    : version.Minor > this.Version.Minor;
            }

            private bool IsLessOrEqualWildcard(SemanticVersion version)
            {
                return version.Major <= this.Version.Major &&
                    (version.Major != this.Version.Major ||
                     this.WildcardPart == 1 || version.Minor <= this.Version.Minor);
            }
        }

        private readonly record struct ComparatorSet(Comparator[] Comparators)
        {
            public bool IsSatisfiedBy(SemanticVersion version)
            {
                if (version.Prerelease.Length > 0 &&
                    !this.Comparators.Any(comparator =>
                        comparator.Version.Prerelease.Length > 0 &&
                        comparator.Version.Major == version.Major &&
                        comparator.Version.Minor == version.Minor &&
                        comparator.Version.Patch == version.Patch))
                {
                    return false;
                }

                return this.Comparators.All(comparator => comparator.IsSatisfiedBy(version));
            }
        }
    }
}
