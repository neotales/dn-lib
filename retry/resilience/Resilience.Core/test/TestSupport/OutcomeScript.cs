namespace Neotales.Resilience.Core.Tests.TestSupport
{


    public sealed class OutcomeScript<T>
    {
        public OutcomeScript(params Func<T>[] attempts)
        {
            this.attempts = new(attempts);
        }

        private readonly Queue<Func<T>> attempts;

        public int InvocationCount
        {
            get; private set;
        }

        public T Invoke()
        {
            this.InvocationCount++;
            return this.attempts.Dequeue().Invoke();
        }
    }
}
