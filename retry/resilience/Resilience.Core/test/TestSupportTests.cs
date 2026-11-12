using Neotales.Resilience.Core.Tests.TestSupport;

namespace Neotales.Resilience.Core.Tests
{


    public sealed class TestSupportTests
    {
        [Fact]
        public async Task Manual_time_completes_due_delays_without_sleeping()
        {
            var time = new ManualTime();
            var delayed = time.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            time.Advance(TimeSpan.FromSeconds(4));
            Assert.False(delayed.IsCompleted);

            time.Advance(TimeSpan.FromSeconds(1));
            await delayed;
            Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(5), time.UtcNow);
        }

        [Fact]
        public void Deterministic_random_and_outcome_script_are_reproducible()
        {
            var random = new DeterministicRandom(0.25, 0.75);
            var script = new OutcomeScript<int>(() => 1, () => 2);

            Assert.Equal(0.25, random.NextDouble());
            Assert.Equal(0.75, random.NextDouble());
            Assert.Equal(1, script.Invoke());
            Assert.Equal(2, script.Invoke());
            Assert.Equal(2, script.InvocationCount);
        }
    }
}
