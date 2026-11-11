namespace Neotales.Docker.Tests
{

    /// <summary>Query names used to classify Docker tests with xUnit traits.</summary>
    public static class DockerTestTraits
    {
        public const string Kind = "Kind";

        public const string Unit = "Unit";

        public const string Integration = "Integration";

        public const string E2E = "E2E";

        public const string LongRunning = "LongRunning";

        public const string Platform = "Platform";

        public const string Linux = "Linux";

        public const string Windows = "Windows";

        public const string MacOS = "macOS";

        public const string Requirement = "Requirement";

        public const string DockerDaemon = "DockerDaemon";

        public const string RemoteFixture = "RemoteFixture";
    }
}
