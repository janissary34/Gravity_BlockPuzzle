using System.Collections.Generic;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Boards waiting to be tried, lowest priority value first. Equal values
    /// come out in the order they went in, so a search always repeats exactly.
    /// </summary>
    internal sealed class SolverFrontier
    {
        private readonly List<Item> heap = new List<Item>();
        private long pushCount;

        public int Count => heap.Count;

        public void Push(int entry, int priority)
        {
            heap.Add(new Item(entry, priority, pushCount++));
            int child = heap.Count - 1;
            while (child > 0)
            {
                int parent = (child - 1) / 2;
                if (!heap[child].IsBefore(heap[parent]))
                    break;

                (heap[child], heap[parent]) = (heap[parent], heap[child]);
                child = parent;
            }
        }

        public int Pop()
        {
            int entry = heap[0].Entry;
            heap[0] = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);
            int parent = 0;
            while (true)
            {
                int first = parent;
                for (int child = parent * 2 + 1; child <= parent * 2 + 2 && child < heap.Count; child++)
                {
                    if (heap[child].IsBefore(heap[first]))
                        first = child;
                }

                if (first == parent)
                    return entry;

                (heap[first], heap[parent]) = (heap[parent], heap[first]);
                parent = first;
            }
        }

        private readonly struct Item
        {
            private readonly int priority;
            private readonly long order;

            public Item(int entry, int priority, long order)
            {
                Entry = entry;
                this.priority = priority;
                this.order = order;
            }

            public int Entry { get; }

            public bool IsBefore(Item other)
            {
                return priority != other.priority ? priority < other.priority : order < other.order;
            }
        }
    }
}
