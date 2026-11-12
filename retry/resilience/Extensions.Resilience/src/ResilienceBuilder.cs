using Microsoft.Extensions.DependencyInjection;

using Neotales.Resilience;

namespace Neotales.Extensions.Resilience
{

    /// <summary>
    /// The builder <see cref="ResilienceServiceCollectionExtensions.AddResilience(IServiceCollection)"/>
    /// returns, for declaring named pipelines.
    /// </summary>
    /// <remarks>
    /// The builder exists so a pipeline is registered as a factory rather than as an
    /// instance. A factory runs when the registry is first resolved, so a pipeline may
    /// depend on a service the host has not built yet, and a configuration reload can
    /// replace the instance without the registration being re-run.
    /// </remarks>
    public sealed class ResilienceBuilder
    {
        private readonly IServiceCollection services;

        /// <summary>
        /// Initializes a new instance of the <see cref="ResilienceBuilder"/> class.
        /// </summary>
        /// <param name="services">The collection the pipeline registrations are added to.</param>
        /// <remarks>
        /// This is internal because a builder is obtained from
        /// <c>AddResilience</c> and not constructed: a caller who made one could add
        /// registrations to a collection the registry is not built from.
        /// </remarks>
        internal ResilienceBuilder(IServiceCollection services)
        {
            this.services = services;
        }

        /// <summary>
        /// Registers a named pipeline.
        /// </summary>
        /// <param name="name">
        /// The name to register it under. It has to match the name in configuration and the
        /// name a caller resolves, compared ordinally.
        /// </param>
        /// <param name="factory">Builds the pipeline.</param>
        /// <returns>This builder, so registrations chain.</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
        /// <remarks>
        /// Registering a name twice keeps both registrations and the last one wins,
        /// because the registry is filled in registration order. A name that is declared
        /// both here and in configuration starts as the declared one and is replaced by the
        /// configuration reload, which is the opposite: see
        /// <see cref="ResilienceServiceCollectionExtensions"/>.
        /// </remarks>
        public ResilienceBuilder AddPipeline(string name, Func<ResiliencePipeline> factory)
            => this.AddPipeline(name, _ => factory());

        /// <summary>
        /// Registers a named pipeline.
        /// </summary>
        /// <param name="name">
        /// The name to register it under. It has to match the name in configuration and the
        /// name a caller resolves, compared ordinally.
        /// </param>
        /// <param name="factory">
        /// Builds the pipeline from the host's service provider, for a pipeline whose
        /// observer or classifier needs a service.
        /// </param>
        /// <returns>This builder, so registrations chain.</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
        /// <remarks>
        /// The provider is the one being built, so resolving a service from inside the
        /// factory participates in the usual construction rules and is a way to get a
        /// dependency cycle, not to work around one.
        /// </remarks>
        public ResilienceBuilder AddPipeline(string name, Func<IServiceProvider, ResiliencePipeline> factory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(factory);
            this.services.AddSingleton(new PipelineRegistration(name, factory));
            return this;
        }

        /// <summary>
        /// One declared pipeline, as it is held between the call to
        /// <c>AddPipeline</c> and the registry being resolved.
        /// </summary>
        /// <param name="Name">The name the pipeline is registered under.</param>
        /// <param name="Factory">Builds the pipeline from the host's service provider.</param>
        /// <remarks>
        /// Internal because it is an implementation detail of the registration: it is
        /// registered in the service collection so the host carries it, and it is not part
        /// of what a caller can resolve.
        /// </remarks>
        internal sealed record PipelineRegistration(string Name, Func<IServiceProvider, ResiliencePipeline> Factory);
    }
}
