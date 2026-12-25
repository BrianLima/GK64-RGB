using System.Collections.Generic;

namespace Gk64Rgb
{
    /// Average of a changing value over the last stretch of time, each value weighted by how long it lasted.
    public sealed class RollingAverage
    {
        struct Part { public double Value, Seconds; }
        readonly Queue<Part> parts = new Queue<Part>();
        double sum, length;

        /// How much time it covers so far.
        public double Seconds { get { return length; } }
        public double Value { get { return length > 0 ? sum / length : 0; } }

        public void Add(double value, double seconds, double over)
        {
            if (seconds <= 0) return;
            parts.Enqueue(new Part { Value = value, Seconds = seconds });
            sum += value * seconds; length += seconds;
            while (parts.Count > 1 && length - parts.Peek().Seconds >= over)
            {
                Part old = parts.Dequeue();
                sum -= old.Value * old.Seconds; length -= old.Seconds;
            }
        }

        public void Clear() { parts.Clear(); sum = length = 0; }
    }
}
