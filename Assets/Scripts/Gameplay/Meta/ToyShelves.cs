using System;
using System.Collections.Generic;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>The toys of one category, as places in the build order.</summary>
    public sealed class ToyShelf
    {
        private readonly List<int> toys = new List<int>();

        public ToyShelf(ToyCategory category)
        {
            Category = category;
        }

        public ToyCategory Category { get; }
        public IReadOnlyList<int> Toys => toys;

        /// <param name="builtToys">Toys are built in order, so this many from the first one stand.</param>
        public int CountBuilt(int builtToys)
        {
            int count = 0;
            foreach (int toy in toys)
            {
                if (toy < builtToys)
                    count++;
            }

            return count;
        }

        internal void Add(int toy)
        {
            toys.Add(toy);
        }
    }

    /// <summary>Which toy stands on which shelf of the toy shop. Knows no progress; callers bring it.</summary>
    public sealed class ToyShelves
    {
        private readonly List<ToyShelf> shelves = new List<ToyShelf>();
        private readonly List<ToyShelf> shelfOfToy = new List<ToyShelf>();

        /// <param name="categories">The category of every toy, in build order.</param>
        public ToyShelves(IReadOnlyList<ToyCategory> categories)
        {
            if (categories == null)
                throw new ArgumentNullException(nameof(categories));

            for (int toy = 0; toy < categories.Count; toy++)
            {
                ToyCategory category = categories[toy];
                ToyShelf shelf = shelves.Find(known => known.Category == category);
                if (shelf == null)
                {
                    shelf = new ToyShelf(category);
                    shelves.Add(shelf);
                }

                shelf.Add(toy);
                shelfOfToy.Add(shelf);
            }
        }

        /// <summary>In the order their first toys are built.</summary>
        public IReadOnlyList<ToyShelf> All => shelves;
        public int ToyCount => shelfOfToy.Count;

        /// <summary>The shelf the last built toy completed, or null if it left room.</summary>
        public ToyShelf FindJustFilled(int builtToys)
        {
            if (builtToys <= 0 || builtToys > ToyCount)
                return null;

            ToyShelf shelf = shelfOfToy[builtToys - 1];
            return shelf.CountBuilt(builtToys) == shelf.Toys.Count ? shelf : null;
        }

        /// <summary>The shelf the toy being built belongs to, or null once every toy stands.</summary>
        public ToyShelf FindCurrent(int builtToys)
        {
            return builtToys >= 0 && builtToys < ToyCount ? shelfOfToy[builtToys] : null;
        }
    }
}
