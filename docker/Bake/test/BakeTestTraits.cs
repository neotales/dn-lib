namespace Neotales.Docker.Bake.Tests
{

    /// <summary>Query names used to classify Bake tests with xUnit traits.</summary>
    public static class BakeTestTraits
    {
        /// <summary>The trait name the group's test filter selects on.</summary>
        public const string Kind = "Kind";

        /// <summary>The value for a test that needs nothing but the parser.</summary>
        public const string Unit = "Unit";
    }
}
