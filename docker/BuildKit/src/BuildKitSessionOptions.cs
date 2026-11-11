namespace Neotales.Docker.BuildKit
{

    /// <summary>Files and providers attached to one BuildKit control session.</summary>
    public sealed record BuildKitSessionOptions
    {
        /// <summary>Gets the local files served through DiffCopy.</summary>
        public BuildKitLocalFiles? Files
        {
            get; init;
        }

        /// <summary>Gets secrets served through the BuildKit secrets session service.</summary>
        public IReadOnlyList<BuildKitSecret> Secrets { get; init; } = [];

        /// <summary>Gets SSH agents exposed to the Dockerfile frontend.</summary>
        public IReadOnlyList<BuildKitSshMount> SshMounts { get; init; } = [];

        /// <summary>
        /// Gets the capture for docker, oci, and tar exporter bytes. When set, the
        /// session advertises <c>FileSend.DiffCopy</c>.
        /// </summary>
        public BuildKitExportCapture? ExportCapture
        {
            get; init;
        }
    }
}
