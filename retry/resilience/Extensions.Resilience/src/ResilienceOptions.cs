namespace Neotales.Extensions.Resilience
{

    /// <summary>
    /// The pipelines a host declared, and the settings each one binds.
    /// </summary>
    /// <remarks>
    /// The section is <c>Resilience</c> and each key under <c>Pipelines</c> is a pipeline
    /// name, so a name declared in code and a name read from configuration are the same
    /// string. A pipeline that exists in one and not the other is a mismatch that shows up
    /// as a <see cref="KeyNotFoundException"/> at the point of use, which is why the
    /// documentation in the readme says to declare both or neither.
    /// </remarks>
    public sealed class ResilienceOptions
    {
        /// <summary>
        /// Gets the pipelines declared in configuration, keyed by name with an ordinal
        /// comparison.
        /// </summary>
        /// <remarks>
        /// An empty section binds an empty dictionary rather than
        /// <see langword="null"/>, so a caller never has to check.
        /// </remarks>
        public Dictionary<string, PipelineOptions> Pipelines { get; init; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// The settings for one configured pipeline.
    /// </summary>
    public sealed class PipelineOptions
    {
        /// <summary>
        /// Gets a value indicating whether every exception the operation throws is a handled failure.
        /// </summary>
        /// <remarks>
        /// The default is <see langword="true"/>, which is what a library wants: an
        /// unexpected exception is a failed call. Set it to <see langword="false"/> for a
        /// pipeline whose exceptions should reach the caller unretried, which is the right
        /// setting for a pipeline in front of a call that only fails on a caller bug.
        /// </remarks>
        public bool HandleAllExceptions { get; init; } = true;
    }
}
