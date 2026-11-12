namespace Neotales.Resilience.Core.Tests.TestSupport
{


    public sealed class DeterministicRandom
    {
        public DeterministicRandom(params double[] values)
        {
            this.values = new(values);
        }

        private readonly Queue<double> values;

        public double NextDouble() => this.values.Count == 0 ? 0 : this.values.Dequeue();
    }
}
