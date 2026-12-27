using System;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Pieces
{
    /// <summary>
    /// Keeps a Synchronous composite Manual until disposed, so a group of cell
    /// collider writes does not rebuild it once per write. A batch opened
    /// inside another one leaves the composite to the outer batch.
    /// </summary>
    public readonly struct CompositeGeometryBatch : IDisposable
    {
        private readonly CompositeCollider2D composite;

        public CompositeGeometryBatch(CompositeCollider2D composite)
        {
            this.composite = composite != null &&
                composite.generationType == CompositeCollider2D.GenerationType.Synchronous
                ? composite
                : null;
            if (this.composite != null)
                this.composite.generationType = CompositeCollider2D.GenerationType.Manual;
        }

        public void Dispose()
        {
            if (composite != null)
                composite.generationType = CompositeCollider2D.GenerationType.Synchronous;
        }
    }
}
