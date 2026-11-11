namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Unit)]
    public sealed class DockerProgressReporterTests
    {
        [Fact]
        public async Task ReportAsync_preserves_stream_order_without_buffering()
        {
            var reported = new List<int>();

            await DockerProgressReporter.ReportAsync(Updates(), new RecordingProgress(reported), TestContext.Current.CancellationToken);

            Assert.Equal([1, 2, 3], reported);
        }

        private static async IAsyncEnumerable<int> Updates()
        {
            yield return 1;
            await Task.Yield();
            yield return 2;
            yield return 3;
        }

        private sealed class RecordingProgress : IProgress<int>
        {
            private readonly List<int> values;

            internal RecordingProgress(List<int> values)
            {
                this.values = values;
            }

            public void Report(int value)
                => this.values.Add(value);
        }
    }
}
