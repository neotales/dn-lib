namespace Neotales.Docker.BuildKit
{

    /// <summary>A finished BuildKit solve.</summary>
    public sealed class BuildKitSolveResult
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitSolveResult"/> class.
        /// <para>
        /// the handle on a solve that has been sent.
        /// </para>
        /// </summary>
        /// <param name="reference">The solve reference the statuses are correlated by.</param>
        /// <param name="exporterResponse">The exporter result the solve response
        ///     carries.</param>
        /// <param name="platforms">The platforms the solve asked for, which decide whether the
        ///     result can be an index.</param>
        internal BuildKitSolveResult(
            string reference,
            IReadOnlyDictionary<string, string>? exporterResponse = null,
            IReadOnlyList<BuildKitPlatform>? platforms = null)
        {
            this.Reference = reference;
            this.ExporterResponse = exporterResponse
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
            this.Platforms = platforms ?? [];
        }

        /// <summary>Gets the solve reference sent to buildkitd.</summary>
        public string Reference
        {
            get;
        }

        /// <summary>Gets the exporter response map returned by <c>Control.Solve</c>.</summary>
        public IReadOnlyDictionary<string, string> ExporterResponse
        {
            get;
        }

        /// <summary>
        /// Gets the platforms this solve covered. More than one means the exporter
        /// returned an index rather than a single image, so a caller can tell the
        /// architectures apart.
        /// </summary>
        public IReadOnlyList<BuildKitPlatform> Platforms
        {
            get;
        }
    }
}
