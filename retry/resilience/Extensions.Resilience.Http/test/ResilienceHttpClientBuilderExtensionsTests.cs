using System.Diagnostics.Metrics;
using System.Net;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Neotales.Resilience;

namespace Neotales.Extensions.Resilience.Http.Tests
{


    public sealed class ResilienceHttpClientBuilderExtensionsTests
    {
        [Fact]
        public async Task Named_pipeline_retries_replayable_safe_requests()
        {
            var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
            var services = new ServiceCollection();
            services.AddResilience().AddPipeline("outbound", () => new ResiliencePipeline((_, _) => true));
            services.AddResilienceHttpClient("catalog", "outbound")
                .ConfigurePrimaryHttpMessageHandler(() => handler);
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");

            using var response = await client.GetAsync("https://example.test/products", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, handler.RequestCount);
        }

        [Fact]
        public async Task Request_bodies_are_not_replayed_implicitly()
        {
            var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable);
            var services = new ServiceCollection();
            services.AddResilience().AddPipeline("outbound", () => new ResiliencePipeline((_, _) => true));
            services.AddResilienceHttpClient("catalog", "outbound")
                .ConfigurePrimaryHttpMessageHandler(() => handler);
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");

            using var response = await client.PostAsync(
                "https://example.test/products",
                new StringContent("payload"),
                TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(1, handler.RequestCount);
        }

        [Fact]
        public async Task No_pipeline_disables_resilience()
        {
            var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable);
            var services = new ServiceCollection();
            services.AddResilienceHttpClient("catalog")
                .ConfigurePrimaryHttpMessageHandler(() => handler);
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");

            using var response = await client.GetAsync("https://example.test/products", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(1, handler.RequestCount);
        }

        [Fact]
        public async Task Http_telemetry_does_not_export_request_urls()
        {
            var tagValues = new List<object?>();
            using var listener = new MeterListener();
            listener.InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == "Neotales.Resilience" && instrument.Name == "resilience.pipeline.completions")
                    meterListener.EnableMeasurementEvents(instrument);
            };
            listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
            {
                foreach (var tag in tags)
                    tagValues.Add(tag.Value);
            });
            listener.Start();

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Pipelines:outbound:HandleAllExceptions"] = "true",
            }).Build();
            var services = new ServiceCollection();
            services.AddResilience(configuration);
            services.AddResilienceHttpClient("catalog", "outbound")
                .ConfigurePrimaryHttpMessageHandler(() => new ScriptedHandler(HttpStatusCode.OK));
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");

            using var response = await client.GetAsync("https://example.test/orders?token=secret", TestContext.Current.CancellationToken);

            Assert.NotEmpty(tagValues);
            Assert.DoesNotContain(tagValues, value => value?.ToString()?.Contains("token=secret") == true);
        }

        [Fact]
        public async Task Configuration_selects_the_named_pipeline()
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Pipelines:outbound:HandleAllExceptions"] = "true",
                ["Resilience:HttpClients:catalog:Pipeline"] = "outbound",
            }).Build();
            var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
            var services = new ServiceCollection();
            services.AddResilience(configuration);
            services.AddResilienceHttpClient("catalog", configuration)
                .ConfigurePrimaryHttpMessageHandler(() => handler);
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");

            using var response = await client.GetAsync("https://example.test/products", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, handler.RequestCount);
        }

        [Fact]
        public async Task Resilience_handler_remains_outermost_when_handlers_are_appended()
        {
            var primary = new ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
            var appended = new RecordingHandler();
            var services = new ServiceCollection();
            services.AddResilience().AddPipeline("outbound", () => new ResiliencePipeline((_, _) => true));
            services.AddResilienceHttpClient("catalog", "outbound")
                .AddHttpMessageHandler(() => appended)
                .ConfigurePrimaryHttpMessageHandler(() => primary);
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");

            using var response = await client.GetAsync("https://example.test/products", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, appended.RequestCount);
        }

        [Fact]
        public async Task Cancellation_is_propagated_to_the_inner_handler()
        {
            var handler = new BlockingHandler();
            var services = new ServiceCollection();
            services.AddResilience().AddPipeline("outbound", () => new ResiliencePipeline((_, _) => true));
            services.AddResilienceHttpClient("catalog", "outbound")
                .ConfigurePrimaryHttpMessageHandler(() => handler);
            using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");
            using var cancellation = new CancellationTokenSource();

            var request = client.GetAsync("https://example.test/products", cancellation.Token);
            await handler.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
            await cancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
            Assert.True(handler.CancellationToken.IsCancellationRequested);
        }

        private sealed class ScriptedHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode[] statuses;

            internal ScriptedHandler(params HttpStatusCode[] statuses)
            {
                this.statuses = statuses;
            }

            private int index;

            public int RequestCount
            {
                get; private set;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.RequestCount++;
                var status = this.statuses[Math.Min(this.index++, this.statuses.Length - 1)];
                return Task.FromResult(new HttpResponseMessage(status));
            }
        }

        private sealed class RecordingHandler : DelegatingHandler
        {
            public int RequestCount
            {
                get; private set;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.RequestCount++;
                return base.SendAsync(request, cancellationToken);
            }
        }

        private sealed class BlockingHandler : HttpMessageHandler
        {
            public TaskCompletionSource Started { get; } = new();

            public CancellationToken CancellationToken
            {
                get; private set;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.CancellationToken = cancellationToken;
                this.Started.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("The cancellation token was not observed.");
            }
        }
    }
}
