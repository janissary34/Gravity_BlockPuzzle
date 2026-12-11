using System.Collections.Generic;
using GravityPuzzle.Infrastructure.Pooling;
using UnityEngine;

namespace GravityPuzzle
{
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class ShredderCatchZone : MonoBehaviour, IPoolable
    {
        private static readonly List<ShredderCatchZone> activeZones = new List<ShredderCatchZone>();

        private BoxCollider2D trigger;
        public static IReadOnlyList<ShredderCatchZone> ActiveZones => activeZones;
        public float ShredY { get; private set; }
        public float WheelRadius { get; private set; }
        public float LeftX => leftX;
        public float RightX => rightX;
        private float leftX;
        private float rightX;
        // Catch decisions use real occupied cell geometry rather than the
        // enclosing CompositeCollider2D AABB. This keeps notched shapes from
        // claiming empty space in a mouth lane.
        private readonly List<Bounds> activeCellBoundsBuffer = new List<Bounds>(32);

        private void Awake()
        {
            trigger = GetComponent<BoxCollider2D>();
        }

        public void Configure(Vector2 position, Vector2 size, float shredY, float approachDistance, float wheelRadius = 0.4f)
        {
            transform.position = position;
            trigger.size = size;
            trigger.isTrigger = true;
            trigger.enabled = true;
            ShredY = shredY;
            WheelRadius = Mathf.Max(0.1f, wheelRadius);
            leftX = position.x - size.x * .5f;
            rightX = position.x + size.x * .5f;
        }

        /// <summary>
        /// Freefall remains fully dynamic until real material reaches the
        /// authored cutter seam.
        /// </summary>
        public bool ContainsFreefallCutterFootprint(
            PuzzlePiece piece,
            float gearClippingRatio)
        {
            if (piece == null || !piece.IsInOpenFreefall)
                return false;

            float cutterSeamY = ShredY - WheelRadius * Mathf.Clamp(gearClippingRatio, 0.1f, 0.9f);
            return TryGetCellVerticalExtents(piece, out float lowestCellY, out _) &&
                   lowestCellY <= cutterSeamY;
        }

        private bool TryGetCellVerticalExtents(
            PuzzlePiece piece,
            out float lowestCellY,
            out float highestCellY)
        {
            lowestCellY = float.PositiveInfinity;
            highestCellY = float.NegativeInfinity;
            if (piece == null)
                return false;

            piece.GetActiveCellBounds(activeCellBoundsBuffer);
            for (int index = 0; index < activeCellBoundsBuffer.Count; index++)
            {
                Bounds bounds = activeCellBoundsBuffer[index];
                lowestCellY = Mathf.Min(lowestCellY, bounds.min.y);
                highestCellY = Mathf.Max(highestCellY, bounds.max.y);
            }

            return lowestCellY != float.PositiveInfinity;
        }

        public void OnSpawn()
        {
            ShredY = 0f;
            WheelRadius = 0f;
            leftX = 0f;
            rightX = 0f;
        }

        public void OnDespawn()
        {
            trigger.enabled = false;
            ShredY = 0f;
            WheelRadius = 0f;
            leftX = 0f;
            rightX = 0f;
        }

        private void OnEnable()
        {
            if (!activeZones.Contains(this))
                activeZones.Add(this);
        }

        private void OnDisable()
        {
            activeZones.Remove(this);
        }
    }
}
