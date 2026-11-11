namespace Neotales.Docker.BuildKit.Tests
{

    /// <summary>Query names used to classify BuildKit tests with xUnit traits.</summary>
    public static class BuildKitTestTraits
    {
        public const string Kind = "Kind";

        public const string Unit = "Unit";

        public const string E2E = "E2E";

        public const string LongRunning = "LongRunning";

        public const string Platform = "Platform";

        public const string Linux = "Linux";

        public const string Requirement = "Requirement";

        public const string DockerDaemon = "DockerDaemon";
    }
}
