namespace Neotales.Versioning.Tests
{

    public class SemanticVersionTests
    {
        [Theory]
        [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
        [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
        [InlineData("1.0.0-alpha.beta", "1.0.0-beta")]
        [InlineData("1.0.0-beta", "1.0.0-beta.2")]
        [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
        [InlineData("1.0.0-beta.11", "1.0.0-rc.1")]
        [InlineData("1.0.0-rc.1", "1.0.0")]
        public void CompareTo_Follows_SemVer_200_Precedence(string lower, string higher)
        {
            Assert.True(SemanticVersion.Parse(lower).CompareTo(SemanticVersion.Parse(higher)) < 0);
        }

        [Theory]
        [InlineData("1.0")]
        [InlineData("1.0.0.0")]
        [InlineData("01.0.0")]
        [InlineData("1.01.0")]
        [InlineData("1.0.01")]
        [InlineData("1.0.0-01")]
        [InlineData("1.0.0-")]
        [InlineData("1.0.0+")]
        [InlineData("1.0.0+build+again")]
        [InlineData("1.0.0-rc_1")]
        [InlineData(" 1.0.0")]
        public void TryParse_Rejects_Invalid_SemVer_200_Values(string value)
        {
            Assert.False(SemanticVersion.TryParse(value, out _));
        }

        [Fact]
        public void Build_Metadata_Does_Not_Affect_Precedence()
        {
            var first = SemanticVersion.Parse("1.2.3+first");
            var second = SemanticVersion.Parse("1.2.3+second");

            Assert.Equal(0, first.CompareTo(second));
            Assert.Equal(first, second);
            Assert.Equal("1.2.3+first", first.ToString());
        }

        [Theory]
        [InlineData("v1.2.3")]
        [InlineData("V1.2.3")]
        public void Parse_Accepts_Leading_V_Prefix(string value)
        {
            Assert.Equal(new SemanticVersion(1, 2, 3), SemanticVersion.Parse(value));
        }

        [Fact]
        public void Parse_Preserves_Valid_Identifiers()
        {
            var version = SemanticVersion.Parse("12.34.56-rc.1-qa+build.20260920");

            Assert.Equal(12, version.Major);
            Assert.Equal(34, version.Minor);
            Assert.Equal(56, version.Patch);
            Assert.Equal("rc.1-qa", version.Prerelease);
            Assert.Equal("build.20260920", version.Build);
        }

        [Theory]
        [InlineData(">=1.2.0 <2.0.0", "1.2.0", true)]
        [InlineData(">=1.2.0 <2.0.0", "2.0.0", false)]
        [InlineData("^1.2.3", "1.9.9", true)]
        [InlineData("^1.2.3", "2.0.0", false)]
        [InlineData("^0.2.3", "0.2.9", true)]
        [InlineData("^0.2.3", "0.3.0", false)]
        [InlineData("^0", "0.9.9", true)]
        [InlineData("^0", "1.0.0", false)]
        [InlineData("^0.0", "0.0.9", true)]
        [InlineData("^0.0", "0.1.0", false)]
        [InlineData("~1.2.3", "1.2.9", true)]
        [InlineData("~1.2.3", "1.3.0", false)]
        [InlineData("1.2.x", "1.2.9", true)]
        [InlineData("1.2.x", "1.3.0", false)]
        [InlineData("1.2 - 1.4.5", "1.4.5", true)]
        [InlineData("1.2 - 1.4.5", "1.4.6", false)]
        [InlineData("1.2.3 || 2.0.0", "2.0.0", true)]
        [InlineData("*", "99.99.99", true)]
        [InlineData(">= 1.2.0 < 2.0.0", "1.3.0", true)]
        [InlineData("!=1.2.3", "1.2.4", true)]
        [InlineData("!=1.2.3", "1.2.3", false)]
        public void Constraints_Match_Masterminds_Range_Forms(string constraint, string version, bool expected)
        {
            Assert.Equal(
                expected,
                VersionConstraint.Parse(constraint)
                .IsSatisfiedBy(SemanticVersion.Parse(version)));
        }

        [Theory]
        [InlineData(">=1.2.x", "1.1.9", false)]
        [InlineData(">=1.2.x", "1.2.0", true)]
        [InlineData(">1.2.x", "1.2.9", false)]
        [InlineData(">1.2.x", "1.3.0", true)]
        [InlineData("<1.2.x", "1.1.9", true)]
        [InlineData("<1.2.x", "1.2.0", false)]
        [InlineData("<=1.2.x", "1.2.9", true)]
        [InlineData("<=1.2.x", "1.3.0", false)]
        [InlineData("=1.2.x", "1.2.9", true)]
        [InlineData("=1.2.x", "1.3.0", false)]
        [InlineData("!=1.2.x", "1.2.9", false)]
        [InlineData("!=1.2.x", "1.3.0", true)]
        [InlineData(">1.2", "1.2.9", false)]
        [InlineData(">1.2", "1.3.0", true)]
        [InlineData("<1.2", "1.1.9", true)]
        [InlineData("<1.2", "1.2.0", false)]
        public void Wildcard_Comparators_Retain_Masterminds_Bounds(string constraint, string version, bool expected)
        {
            Assert.Equal(
                expected,
                VersionConstraint.Parse(constraint)
                .IsSatisfiedBy(SemanticVersion.Parse(version)));
        }

        [Theory]
        [InlineData("^*", "0.0.0", true)]
        [InlineData("^*", "99.0.0", true)]
        [InlineData("~*", "99.0.0", true)]
        [InlineData("1.x", "1.99.0", true)]
        [InlineData("1.x", "2.0.0", false)]
        [InlineData("!=*", "1.2.3", false)]
        [InlineData(">*", "1.2.3", false)]
        [InlineData("<=*", "1.2.3", true)]
        public void Bare_Wildcard_Operators_Do_Not_Narrow_Or_Widen_Ranges(string constraint, string version, bool expected)
        {
            Assert.Equal(
                expected,
                VersionConstraint.Parse(constraint)
                .IsSatisfiedBy(SemanticVersion.Parse(version)));
        }

        [Fact]
        public void Constraints_Exclude_Prereleases_Unless_Explicitly_Allowed()
        {
            var normal = VersionConstraint.Parse(">=1.2.0 <2.0.0");
            var explicitPrerelease = VersionConstraint.Parse(">=1.2.3-0 <2.0.0");
            var version = SemanticVersion.Parse("1.2.3-rc.1");

            Assert.False(normal.IsSatisfiedBy(version));
            Assert.True(explicitPrerelease.IsSatisfiedBy(version));
        }

        [Theory]
        [InlineData("||")]
        [InlineData(">=")]
        [InlineData("1.x.2")]
        [InlineData("1.2.3 -")]
        [InlineData("1.2.3 ||")]
        [InlineData("1.2.3 - 1.2.3 - 1.2.4")]
        [InlineData("1.2.3_1")]
        public void Constraints_Reject_Malformed_Values(string value)
        {
            Assert.False(VersionConstraint.TryParse(value, out _));
        }

        [Fact]
        public void Generated_Values_RoundTrip_And_Obey_Comparison_Laws()
        {
            var random = new Random(20260920);
            for (var index = 0; index < 512; index++)
            {
                var left = CreateVersion(random, index);
                var right = CreateVersion(random, index + 512);

                Assert.Equal(left, SemanticVersion.Parse(left.ToString()));
                Assert.Equal(Math.Sign(left.CompareTo(right)), -Math.Sign(right.CompareTo(left)));
            }
        }

        private static SemanticVersion CreateVersion(Random random, int index)
        {
            var prerelease = index % 3 == 0 ? "rc." + (index % 10) : null;
            var build = index % 5 == 0 ? "build." + index : null;
            return new SemanticVersion(random.Next(100), random.Next(100), random.Next(100), prerelease, build);
        }
    }
}
