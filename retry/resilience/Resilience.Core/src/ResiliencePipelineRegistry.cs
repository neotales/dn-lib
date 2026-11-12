using System.Collections.Concurrent;

namespace Neotales.Resilience
{

    /// <summary>
    /// Holds the named pipelines a host resolved, so a caller can ask for the policy by the
    /// name it is configured under rather than by constructing it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A pipeline is immutable, so replacing one in the registry does not disturb an
    /// operation that already resolved it. That is what makes a configuration reload safe:
    /// the in-flight work keeps the pipeline it started with and the next call gets the new
    /// one, with no lock on the hot path and no mutation of a shared object.
    /// </para>
    /// <para>
    /// Resolution is by exact name and ordinal comparison, so a name in configuration has
    /// to be spelled the way it is registered. A missing name is a
    /// <see cref="KeyNotFoundException"/> at the point of use rather than a silent
    /// fallback to a default, because a policy that silently is not the one configured is
    /// worse than a failure at startup.
    /// </para>
    /// </remarks>
    public sealed class ResiliencePipelineRegistry
    {
        private readonly ConcurrentDictionary<string, ResiliencePipeline> pipelines = new(StringComparer.Ordinal);

        /// <summary>
        /// Resolves the pipeline registered under a name.
        /// </summary>
        /// <param name="name">The name the pipeline was registered under.</param>
        /// <returns>The pipeline registered under <paramref name="name"/>.</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
        /// <exception cref="KeyNotFoundException">No pipeline is registered under that name.</exception>
        public ResiliencePipeline GetRequired(string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.pipelines.TryGetValue(name, out var pipeline)
                ? pipeline
                : throw new KeyNotFoundException($"No resilience pipeline named '{name}' is registered.");
        }

        /// <summary>
        /// Registers a pipeline under a name, replacing whatever was there.
        /// </summary>
        /// <param name="name">The name to register it under.</param>
        /// <param name="pipeline">The pipeline to register.</param>
        /// <remarks>
        /// Replacing is the operation a configuration reload performs, and it is safe
        /// because a pipeline holds no mutable state: a caller that resolved the previous
        /// instance keeps using it until it finishes.
        /// </remarks>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is <see langword="null"/>.</exception>
        public void Set(string name, ResiliencePipeline pipeline)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(pipeline);
            this.pipelines[name] = pipeline;
        }
    }
}
