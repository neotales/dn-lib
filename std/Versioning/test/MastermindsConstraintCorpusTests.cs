namespace Neotales.Versioning.Tests
{

    public class MastermindsConstraintCorpusTests
    {
        [Theory]
        [InlineData("1.2.3", "1.2.3", true)]
        [InlineData("1.2.3", "1.2.4", false)]
        [InlineData("=1.2.3", "1.2.3", true)]
        [InlineData(">1.2.3", "1.2.4", true)]
        [InlineData(">1.2.3", "1.2.3", false)]
        [InlineData("<1.2.3", "1.2.2", true)]
        [InlineData("<1.2.3", "1.2.3", false)]
        [InlineData(">=1.2.3", "1.2.3", true)]
        [InlineData("<=1.2.3", "1.2.3", true)]
        [InlineData("1.2.3 - 1.4.0", "1.3.9", true)]
        [InlineData("1.2.3 - 1.4.0", "1.4.1", false)]
        [InlineData("~1.2.3", "1.2.9", true)]
        [InlineData("~1.2.3", "1.3.0", false)]
        [InlineData("^1.2.3", "1.9.0", true)]
        [InlineData("^1.2.3", "2.0.0", false)]
        [InlineData("^0.2.3", "0.2.9", true)]
        [InlineData("^0.2.3", "0.3.0", false)]
        [InlineData("^0.0.3", "0.0.3", true)]
        [InlineData("^0.0.3", "0.0.4", false)]
        [InlineData("1.x", "1.99.0", true)]
        [InlineData("1.x", "2.0.0", false)]
        [InlineData("1.2.x", "1.2.0", true)]
        [InlineData("1.2.x", "1.3.0", false)]
        [InlineData("*", "0.0.0", true)]
        [InlineData(">=1.2.3, <1.3.0", "1.2.9", true)]
        [InlineData(">=1.2.3, <1.3.0", "1.3.0", false)]
        [InlineData("1.2.3 || 2.0.0", "2.0.0", true)]
        [InlineData("1.2.3 || 2.0.0", "1.9.9", false)]
        [InlineData(">=1.0.0-0", "1.0.0-rc.1", true)]
        [InlineData(">=1.0.0", "1.0.0-rc.1", false)]
        public void Constraints_Match_Masterminds_Published_Forms(string constraint, string version, bool expected)
        {
            Assert.Equal(
                expected,
                VersionConstraint.Parse(constraint)
                    .IsSatisfiedBy(SemanticVersion.Parse(version)));
        }

        [Theory]
        [InlineData("1.2.3+build", "1.2.3")]
        [InlineData("1.2.3-rc.1+meta", "1.2.3-rc.1")]
        public void Build_Metadata_Is_Ignored_During_Constraint_Matching(string version, string constraint)
        {
            Assert.True(VersionConstraint.Parse(constraint)
                .IsSatisfiedBy(SemanticVersion.Parse(version)));
        }
    }
}
