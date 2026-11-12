using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

using Neotales.Resilience;

namespace Neotales.Extensions.Resilience
{

    /// <summary>
    /// Registers the resilience pipeline registry on a service collection.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>AddResilience</c> registers one singleton, the
    /// <see cref="ResiliencePipelineRegistry"/>, and returns a builder for declaring
    /// pipelines by name. A pipeline is registered as a factory, so the registry is filled
    /// when it is first resolved rather than when it is declared, and a pipeline may depend
    /// on a service the host has not built yet.
    /// </para>
    /// <para>
    /// The overload that takes an <see cref="IConfiguration"/> also binds a
    /// <c>Resilience</c> section and watches it for changes. A reload builds new pipeline
    /// instances and publishes them into the registry, which is safe because a pipeline is
    /// immutable: an execution that already resolved one keeps it until it finishes, and the
    /// next call gets the new one. A reload that would produce an invalid configuration
    /// leaves the working pipelines in place rather than taking them out.
    /// </para>
    /// </remarks>
    public static class ResilienceServiceCollectionExtensions
    {
        /// <summary>
        /// Registers the resilience pipeline registry.
        /// </summary>
        /// <param name="services">The collection to register into.</param>
        /// <returns>A builder for declaring named pipelines.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
        /// <remarks>
        /// Both the registry and the telemetry are registered with <c>TryAdd</c>, so a host
        /// that registered its own telemetry keeps it.
        /// </remarks>
        public static ResilienceBuilder AddResilience(this IServiceCollection services)
        {
            ArgumentNullException.ThrowIfNull(services);
            services.TryAddSingleton(static provider =>
            {
                var registry = new ResiliencePipelineRegistry();
                foreach (var registration in provider.GetServices<ResilienceBuilder.PipelineRegistration>())
                    registry.Set(registration.Name, registration.Factory(provider));

                foreach (var registration in provider.GetServices<ConfigurationRegistration>())
                {
                    var telemetry = provider.GetRequiredService<ResilienceTelemetry>();
                    ApplyConfiguration(registry, registration.Configuration, telemetry);
                    ChangeToken.OnChange(
                        registration.Configuration.GetReloadToken,
                        () => TryApplyConfiguration(registry, registration.Configuration, telemetry));
                }

                return registry;
            });
            services.TryAddSingleton(static provider => new ResilienceTelemetry(
                provider.GetService<ILoggerFactory>()?.CreateLogger("Neotales.Resilience")));
            return new ResilienceBuilder(services);
        }

        /// <summary>
        /// Registers the resilience pipeline registry and binds it to a configuration
        /// section.
        /// </summary>
        /// <param name="services">The collection to register into.</param>
        /// <param name="configuration">The configuration holding a <c>Resilience</c> section.</param>
        /// <returns>A builder for declaring named pipelines.</returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="services"/> or <paramref name="configuration"/> is
        /// <see langword="null"/>.
        /// </exception>
        /// <remarks>
        /// A pipeline declared in configuration and a pipeline declared through the returned
        /// builder may share a name. The declared one is what the registry resolves first and
        /// the configured one replaces it, because the configuration is the thing the
        /// operator edits and the last word belongs there.
        /// </remarks>
        public static ResilienceBuilder AddResilience(this IServiceCollection services, IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            var builder = services.AddResilience();
            services.AddSingleton(new ConfigurationRegistration(configuration));
            AddConfiguredPipelines(builder, configuration);
            return builder;
        }

        private static void AddConfiguredPipelines(ResilienceBuilder builder, IConfiguration configuration)
        {
            var options = GetOptions(configuration);
            foreach (var (name, pipeline) in options.Pipelines)
                builder.AddPipeline(
                    name,
                    provider => new ResiliencePipeline(
                        (_, _) => pipeline.HandleAllExceptions,
                        resilienceEvent => provider.GetRequiredService<ResilienceTelemetry>().Observe(name, resilienceEvent)));
        }

        private static void ApplyConfiguration(
            ResiliencePipelineRegistry registry,
            IConfiguration configuration,
            ResilienceTelemetry telemetry)
        {
            var replacements = GetOptions(configuration).Pipelines
                .Select(pair => (pair.Key, pipeline: new ResiliencePipeline(
                    (_, _) => pair.Value.HandleAllExceptions,
                    resilienceEvent => telemetry.Observe(pair.Key, resilienceEvent))))
                .ToArray();

            foreach (var (name, pipeline) in replacements)
                registry.Set(name, pipeline);
        }

        private static void TryApplyConfiguration(
            ResiliencePipelineRegistry registry,
            IConfiguration configuration,
            ResilienceTelemetry telemetry)
        {
            try
            {
                ApplyConfiguration(registry, configuration, telemetry);
            }
            catch (InvalidOperationException)
            {
                // Keep the last known-good immutable pipeline configuration.
            }
        }

        private static ResilienceOptions GetOptions(IConfiguration configuration)
        {
            // The generated binder cannot populate init-only properties. Bind the
            // scalar values explicitly, preserving the immutable public options API.
            var options = new ResilienceOptions();
            foreach (var pipeline in configuration.GetSection("Resilience:Pipelines").GetChildren())
            {
                options.Pipelines.Add(pipeline.Key, new PipelineOptions
                {
                    HandleAllExceptions = pipeline.GetValue("HandleAllExceptions", true),
                });
            }

            if (options.Pipelines.Keys.Any(string.IsNullOrWhiteSpace))
                throw new InvalidOperationException("Resilience pipeline names cannot be empty.");

            return options;
        }

        /// <summary>
        /// The configuration a set of pipelines is bound to, held between the call to
        /// <c>AddResilience</c> and the registry being resolved.
        /// </summary>
        /// <param name="Configuration">The configuration holding the <c>Resilience</c> section.</param>
        /// <remarks>
        /// Internal because it is an implementation detail of the registration: it is
        /// registered in the service collection so the host carries it, and it is not part
        /// of what a caller can resolve.
        /// </remarks>
        private sealed record ConfigurationRegistration(IConfiguration Configuration);
    }
}
