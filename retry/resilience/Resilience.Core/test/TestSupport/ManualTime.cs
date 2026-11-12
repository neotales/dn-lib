namespace Neotales.Resilience.Core.Tests.TestSupport
{


    public sealed class ManualTime
    {
        private readonly List<(DateTimeOffset dueAt, TaskCompletionSource completion)> delays = [];

        public ManualTime(DateTimeOffset? now = null)
        {
            this.UtcNow = now ?? DateTimeOffset.UnixEpoch;
        }

        public DateTimeOffset UtcNow
        {
            get; private set;
        }

        public Task Delay(TimeSpan delay, CancellationToken cancellationToken = default)
        {
            if (delay <= TimeSpan.Zero)
                return Task.CompletedTask;

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (cancellationToken.CanBeCanceled)
                cancellationToken.Register(static state => ((TaskCompletionSource)state!).TrySetCanceled(), completion);

            this.delays.Add((this.UtcNow + delay, completion));
            return completion.Task;
        }

        public void Advance(TimeSpan elapsed)
        {
            this.UtcNow += elapsed;

            foreach (var delay in this.delays.Where(delay => delay.dueAt <= this.UtcNow).ToArray())
            {
                this.delays.Remove(delay);
                delay.completion.TrySetResult();
            }
        }
    }
}
