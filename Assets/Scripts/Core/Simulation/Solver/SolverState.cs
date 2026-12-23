using System;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Compact, immutable copy of one resting board. Two states are equal
    /// exactly when the rules cannot tell them apart. Everything that follows
    /// from the set of exited pieces (exit count, ice, links, Box counters and
    /// joints) is left out, see <see cref="SolverBoard"/> for the layout.
    /// </summary>
    public sealed class SolverState : IEquatable<SolverState>
    {
        private const ulong HashOffset = 14695981039346656037UL;
        private const ulong HashPrime = 1099511628211UL;

        private readonly uint[] words;

        internal SolverState(uint[] words)
        {
            this.words = words ?? throw new ArgumentNullException(nameof(words));
            Hash = ComputeHash(words);
        }

        /// <summary>The same for equal states on every run and platform.</summary>
        public ulong Hash { get; }

        internal uint[] Words => words;

        public bool Equals(SolverState other)
        {
            if (ReferenceEquals(this, other))
                return true;
            if (other == null || Hash != other.Hash || words.Length != other.words.Length)
                return false;

            for (int index = 0; index < words.Length; index++)
            {
                if (words[index] != other.words[index])
                    return false;
            }

            return true;
        }

        public override bool Equals(object other)
        {
            return Equals(other as SolverState);
        }

        public override int GetHashCode()
        {
            return (int)(Hash ^ (Hash >> 32));
        }

        private static ulong ComputeHash(uint[] words)
        {
            unchecked
            {
                ulong hash = HashOffset;
                for (int index = 0; index < words.Length; index++)
                {
                    hash = (hash ^ words[index]) * HashPrime;
                    hash ^= hash >> 29;
                }

                return hash;
            }
        }
    }
}
