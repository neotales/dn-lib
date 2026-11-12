namespace Neotales.Resilience.Core.Tests.TestSupport
{


    public sealed class EventCollector<T>
    {
        private readonly List<T> events = [];

        public IReadOnlyList<T> Events => this.events;

        public void Record(T value) => this.events.Add(value);
    }
}
