using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Neotales.Resilience;

namespace Neotales.Extensions.Resilience.Tests
{


    public sealed class ResilienceServiceCollectionExtensionsTests
    {
        [Fact]
        public void Add_resilience_registers_named_pipeline()
        {
            var services = new ServiceCollection();
            services.AddResilience().AddPipeline("outbound", () => new ResiliencePipeline());
            using var provider = services.BuildServiceProvider();

            Assert.NotNull(provider.GetRequiredService<ResiliencePipelineRegistry>().GetRequired("outbound"));
        }

        [Fact]
        public void Add_resilience_binds_named_pipelines_from_configuration()
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Pipelines:outbound:HandleAllExceptions"] = "false",
            }).Build();
            var services = new ServiceCollection();
            services.AddResilience(configuration);
            using var provider = services.BuildServiceProvider();
            var pipeline = provider.GetRequiredService<ResiliencePipelineRegistry>().GetRequired("outbound");

            var outcome = pipeline.Execute<int>(_ => throw new TimeoutException());

            Assert.False(outcome.IsHandled);
        }

        [Fact]
        public void Configuration_reload_replaces_named_pipeline()
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Pipelines:outbound:HandleAllExceptions"] = "false",
            }).Build();
            var services = new ServiceCollection();
            services.AddResilience(configuration);
            using var provider = services.BuildServiceProvider();
            var registry = provider.GetRequiredService<ResiliencePipelineRegistry>();
            var before = registry.GetRequired("outbound");

            configuration["Resilience:Pipelines:outbound:HandleAllExceptions"] = "true";
            configuration.Reload();

            var after = registry.GetRequired("outbound");
            Assert.NotSame(before, after);
            Assert.True(after.Execute<int>(_ => throw new TimeoutException()).IsHandled);
        }

        [Fact]
        public void Configured_pipeline_emits_bounded_completion_metric()
        {
            var measurements = new List<KeyValuePair<string, object?>[]>();
            using var listener = new MeterListener();
            listener.InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == "Neotales.Resilience" && instrument.Name == "resilience.pipeline.completions")
                    meterListener.EnableMeasurementEvents(instrument);
            };
            listener.SetMeasurementEventCallback<long>((_, _, tags, _) => measurements.Add(tags.ToArray()));
            listener.Start();

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Pipelines:outbound:HandleAllExceptions"] = "true",
            }).Build();
            var services = new ServiceCollection();
            services.AddResilience(configuration);
            using var provider = services.BuildServiceProvider();
            var pipeline = provider.GetRequiredService<ResiliencePipelineRegistry>().GetRequired("outbound");

            pipeline.Execute<int>(_ => throw new TimeoutException());

            var tags = Assert.Single(measurements);
            Assert.Contains(tags, tag => tag.Key == "resilience.pipeline" && (string?)tag.Value == "outbound");
            Assert.Contains(tags, tag => tag.Key == "resilience.operation" && (string?)tag.Value == "other");
            Assert.Contains(tags, tag => tag.Key == "resilience.policy" && (string?)tag.Value == "pipeline");
            Assert.Contains(tags, tag => tag.Key == "resilience.reason" && (string?)tag.Value == "Failure");
        }

        [Fact]
        public void Invalid_configuration_reload_retains_working_pipeline()
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Pipelines:outbound:HandleAllExceptions"] = "true",
            }).Build();
            var services = new ServiceCollection();
            services.AddResilience(configuration);
            using var provider = services.BuildServiceProvider();
            var registry = provider.GetRequiredService<ResiliencePipelineRegistry>();
            var before = registry.GetRequired("outbound");

            configuration["Resilience:Pipelines:outbound:HandleAllExceptions"] = "not-a-boolean";
            configuration.Reload();

            Assert.Same(before, registry.GetRequired("outbound"));
            Assert.True(before.Execute<int>(_ => throw new TimeoutException()).IsHandled);
        }

        [Fact]
        public void Telemetry_does_not_log_operation_keys()
        {
            var logger = new CollectingLogger();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Pipelines:outbound:HandleAllExceptions"] = "true",
            }).Build();
            var services = new ServiceCollection();
            services.AddSingleton<ILoggerFactory>(new CollectingLoggerFactory(logger));
            services.AddResilience(configuration);
            using var provider = services.BuildServiceProvider();
            var pipeline = provider.GetRequiredService<ResiliencePipelineRegistry>().GetRequired("outbound");

            pipeline.Execute<int>(
                _ => throw new TimeoutException(),
                new ResilienceContext(operationKey: "https://example.test/orders?token=secret"));

            Assert.DoesNotContain("token=secret", logger.Messages);
            Assert.Contains("outbound", logger.Messages);
        }

        [Fact]
        public void Telemetry_limits_pipeline_metric_cardinality()
        {
            var pipelineNames = new HashSet<string>();
            using var listener = new MeterListener();
            listener.InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == "Neotales.Resilience" && instrument.Name == "resilience.pipeline.completions")
                    meterListener.EnableMeasurementEvents(instrument);
            };
            listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
            {
                foreach (var tag in tags)
                {
                    if (tag.Key == "resilience.pipeline")
                        pipelineNames.Add((string)tag.Value!);
                }
            });
            listener.Start();
            var telemetry = new ResilienceTelemetry();

            for (var index = 0; index <= 100; index++)
                telemetry.Observe($"pipeline-{index}", new ResilienceEvent(null, OutcomeType.Success, false));

            Assert.Equal(101, pipelineNames.Count);
            Assert.Contains("other", pipelineNames);
        }

        private sealed class CollectingLogger : ILogger
        {
            public string Messages { get; private set; } = string.Empty;

            public IDisposable BeginScope<TState>(TState state)
                where TState : notnull
                => EmptyDisposable.Instance;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                this.Messages += formatter(state, exception);
            }
        }

        private sealed class CollectingLoggerFactory : ILoggerFactory
        {
            private readonly ILogger logger;

            internal CollectingLoggerFactory(ILogger logger)
            {
                this.logger = logger;
            }

            public void AddProvider(ILoggerProvider provider)
            {
            }

            public ILogger CreateLogger(string categoryName) => this.logger;

            public void Dispose()
            {
            }
        }

        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
