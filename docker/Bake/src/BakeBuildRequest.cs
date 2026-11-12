using Neotales.Docker.BuildKit;

namespace Neotales.Docker.Bake
{
    /// <summary>A secret source, resolved only when executing a build. With neither source set, the executor checks the supplied environment for Id, then the file named Id.</summary>
    /// <param name="Id">The Dockerfile secret ID.</param>
    /// <param name="File">An absolute file path, or null for an environment source.</param>
    /// <param name="Environment">The name in the caller-supplied environment map, or null for a file source.</param>
    public sealed record BakeSecretSource(string Id, string? File, string? Environment);

    /// <summary>A requested output destination. Archive outputs without a destination are refused, except docker, which loads into the Engine.</summary>
    /// <param name="Type">The original Bake output type.</param>
    /// <param name="Destination">The absolute output file or directory, or null for an Engine/registry output.</param>
    public sealed record BakeOutput(string Type, string? Destination);

    /// <summary>A Bake target compiled without reading files, environment variables, or contacting a daemon.</summary>
    public sealed class BakeBuildRequest
    {
        /// <summary>Initializes a new instance of the <see cref="BakeBuildRequest"/> class.</summary>
        /// <param name="name">Target name.</param>
        /// <param name="workingDirectory">The path resolution root.</param>
        /// <param name="contextPath">The absolute context path.</param>
        /// <param name="dockerfile">The absolute Dockerfile path.</param>
        /// <param name="secrets">Deferred secret sources.</param>
        /// <param name="sshMounts">SSH agent mounts.</param>
        /// <param name="solveOptions">Compiled frontend and exporter settings.</param>
        /// <param name="outputs">Exporter destinations.</param>
        internal BakeBuildRequest(string name, string workingDirectory, string contextPath, string dockerfile, IReadOnlyList<BakeSecretSource> secrets, IReadOnlyList<BuildKitSshMount> sshMounts, BuildKitSolveOptions solveOptions, IReadOnlyList<BakeOutput> outputs)
        {
            this.Name = name;
            this.WorkingDirectory = workingDirectory;
            this.ContextPath = contextPath;
            this.Dockerfile = dockerfile;
            this.Secrets = secrets;
            this.SshMounts = sshMounts;
            this.SolveOptions = solveOptions;
            this.Outputs = outputs;
        }

        /// <summary>Gets the target name.</summary>
        public string Name
        {
            get;
        }

        /// <summary>Gets the base directory for relative Bake paths and default read/write permissions.</summary>
        public string WorkingDirectory
        {
            get;
        }

        /// <summary>Gets the absolute local build context path.</summary>
        public string ContextPath
        {
            get;
        }

        /// <summary>Gets the absolute Dockerfile path.</summary>
        public string Dockerfile
        {
            get;
        }

        /// <summary>Gets deferred secret sources; no secret values are stored here.</summary>
        public IReadOnlyList<BakeSecretSource> Secrets
        {
            get;
        }

        /// <summary>Gets SSH agent mounts.</summary>
        public IReadOnlyList<BuildKitSshMount> SshMounts
        {
            get;
        }

        /// <summary>Gets the compiled BuildKit request, including cache, attestations, contexts, and exporters.</summary>
        public BuildKitSolveOptions SolveOptions
        {
            get;
        }

        /// <summary>Gets outputs in the same order as SolveOptions.ImageExports.</summary>
        public IReadOnlyList<BakeOutput> Outputs
        {
            get;
        }
    }

    /// <summary>Target selection and host input/output permissions for Bake execution.</summary>
    public sealed record BakeExecutionOptions
    {
        /// <summary>Gets target or group names. Empty selects the default group or target, not every target.</summary>
        public IReadOnlyList<string> Targets { get; init; } = [];

        /// <summary>Gets allowed input roots. Empty allows only the request's working directory. Symlinks are refused.</summary>
        public IReadOnlyList<string> ReadRoots { get; init; } = [];

        /// <summary>Gets allowed output roots. Empty allows only the request's working directory. Existing output files are replaced; symlinks are refused.</summary>
        public IReadOnlyList<string> WriteRoots { get; init; } = [];

        /// <summary>Gets explicit environment values available to env secret sources. The process environment is not read.</summary>
        public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Gets in-memory secrets overriding file/env sources with matching IDs.</summary>
        public IReadOnlyList<BuildKitSecret> Secrets { get; init; } = [];
    }
}
