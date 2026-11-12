namespace Neotales.Resilience.Core.Tests
{


    public sealed class ResiliencePipelineRegistryTests
    {
        [Fact]
        public void Replacing_named_pipeline_preserves_existing_reference()
        {
            var first = new ResiliencePipeline();
            var replacement = new ResiliencePipeline();
            var registry = new ResiliencePipelineRegistry();
            registry.Set("outbound", first);

            var inFlight = registry.GetRequired("outbound");
            registry.Set("outbound", replacement);

            Assert.Same(first, inFlight);
            Assert.Same(replacement, registry.GetRequired("outbound"));
        }

        [Fact]
        public void Missing_pipeline_throws()
        {
            Assert.Throws<KeyNotFoundException>(() => new ResiliencePipelineRegistry().GetRequired("missing"));
        }
    }
}
