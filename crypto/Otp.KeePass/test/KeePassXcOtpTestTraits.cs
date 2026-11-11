namespace Neotales.KeePass.Otp.Tests
{

    /// <summary>
    /// Query names used to classify the KeePassXC adapter tests with xunit
    /// traits.
    /// </summary>
    /// <remarks>
    /// The values are named constants rather than literals because the group's
    /// interoperability lane filters on <c>--filter-trait Kind=Interop</c>, and a
    /// filter that matches no test does not quietly pass: the runner exits 8 and
    /// prints a page about its own exit codes. A gate checks that the lane has
    /// at least one test carrying the trait before the group is activated.
    /// <para>
    /// These are declared here rather than shared with the database test project
    /// because a test project is never packed and cannot be referenced by another
    /// one without a reference that does not exist at run time.
    /// </para>
    /// </remarks>
    public static class KeePassXcOtpTestTraits
    {
        /// <summary>The trait name the group workflow filters on.</summary>
        public const string Kind = "Kind";

        /// <summary>
        /// A test that needs no reference tool, no network and no daemon, and runs
        /// everywhere.
        /// </summary>
        public const string Unit = "Unit";

        /// <summary>
        /// A test that drives the library through the reference tool, and therefore
        /// needs <c>keepassxc-cli</c> on PATH. Only the group's interoperability
        /// pipeline installs it; everywhere else these tests skip with that named
        /// reason.
        /// </summary>
        public const string Interop = "Interop";
    }
}
