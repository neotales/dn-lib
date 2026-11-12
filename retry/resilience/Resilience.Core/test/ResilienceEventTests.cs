namespace Neotales.Resilience.Core.Tests
{


    public sealed class ResilienceEventTests
    {
        [Fact]
        public void Pipeline_publishes_completion_event()
        {
            ResilienceEvent? recorded = null;
            var pipeline = new ResiliencePipeline(observer: value => recorded = value);

            pipeline.Execute(_ => 42, new ResilienceContext(operationKey: "outbound"));

            Assert.Equal("outbound", recorded?.OperationKey);
            Assert.Equal(OutcomeType.Success, recorded?.OutcomeType);
        }

        [Fact]
        public void Observer_failure_does_not_change_outcome()
        {
            var pipeline = new ResiliencePipeline(observer: _ => throw new InvalidOperationException());

            var outcome = pipeline.Execute(_ => 42);

            Assert.True(outcome.IsSuccess);
        }
    }
}
