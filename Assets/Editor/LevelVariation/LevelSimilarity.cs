using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// How much two levels look and play alike, 0 to 1. Each part is "shared /
    /// used by either". Levels that share their walls on purpose are compared
    /// without them; the other parts then make up the whole score.
    /// </summary>
    public readonly struct LevelSimilarityScore
    {
        private const float WallWeight = .35f;
        private const float FootprintWeight = .2f;
        private const float PlacementWeight = .3f;
        private const float PieceSetWeight = .15f;

        public LevelSimilarityScore(float walls, float footprint, float placements, float pieceSet, bool ignoreWalls)
        {
            Walls = walls;
            Footprint = footprint;
            Placements = placements;
            PieceSet = pieceSet;
            float pieces = FootprintWeight * footprint + PlacementWeight * placements + PieceSetWeight * pieceSet;
            Total = ignoreWalls ? pieces / (1f - WallWeight) : WallWeight * walls + pieces;
        }

        /// <summary>Wall blocks in the same place, shredder openings included.</summary>
        public float Walls { get; }

        /// <summary>Blocks covered by any piece in the same place.</summary>
        public float Footprint { get; }

        /// <summary>The same shape in the same place.</summary>
        public float Placements { get; }

        /// <summary>The same list of shapes and special kinds, wherever they are.</summary>
        public float PieceSet { get; }
        public float Total { get; }
    }

    /// <summary>
    /// A level prepared for comparison. Mirrored copies and copies shifted on
    /// the board count as the same level: the best fit of all is the score.
    /// Colours, names, counters and times never matter.
    /// </summary>
    public sealed class LevelFingerprint
    {
        private const int MaxShift = 1;

        private readonly int columns;
        private readonly int rows;
        private readonly View view;
        private readonly View mirrored;
        private readonly Dictionary<string, int> pieceSet = new Dictionary<string, int>();
        private int pieceCount;

        public LevelFingerprint(LevelBlueprint level)
        {
            Name = level.Name;
            columns = level.Columns;
            rows = level.Rows;
            view = new View(level, false);
            mirrored = new View(level, true);
            foreach (BlueprintPiece piece in level.Pieces)
            {
                // A shape and its mirror image are the same item of the list.
                string shape = piece.Shape.ToString();
                string flipped = piece.Shape.Mirror().ToString();
                string key = (string.CompareOrdinal(shape, flipped) < 0 ? shape : flipped) + piece.Type + (piece.IceCount > 0);
                pieceSet.TryGetValue(key, out int count);
                pieceSet[key] = count + 1;
                pieceCount++;
            }
        }

        public string Name { get; }

        public LevelSimilarityScore Compare(LevelFingerprint other, bool ignoreWalls = false)
        {
            int shared = 0;
            foreach (KeyValuePair<string, int> entry in pieceSet)
            {
                if (other.pieceSet.TryGetValue(entry.Key, out int count))
                    shared += Math.Min(count, entry.Value);
            }

            float set = Share(shared, pieceCount + other.pieceCount - shared);
            LevelSimilarityScore best = default;
            foreach (View candidate in new[] { other.view, other.mirrored })
            {
                for (int y = Math.Min(0, rows - other.rows) - MaxShift; y <= Math.Max(0, rows - other.rows) + MaxShift; y++)
                for (int x = Math.Min(0, columns - other.columns) - MaxShift; x <= Math.Max(0, columns - other.columns) + MaxShift; x++)
                {
                    LevelSimilarityScore score = view.Compare(candidate, x, y, set, ignoreWalls);
                    if (score.Total > best.Total)
                        best = score;
                }
            }

            return best;
        }

        /// <summary>Two empty sets are equal.</summary>
        private static float Share(int shared, int total)
        {
            return total > 0 ? (float)shared / total : 1f;
        }

        /// <summary>One row of bits per board row, plus every piece by shape and place.</summary>
        private sealed class View
        {
            private readonly ulong[] walls;
            private readonly ulong[] footprint;
            private readonly Dictionary<Vector2Int, BlockShape> placements = new Dictionary<Vector2Int, BlockShape>();
            private int wallCount;
            private int footprintCount;

            public View(LevelBlueprint level, bool isMirrored)
            {
                walls = new ulong[level.Rows];
                footprint = new ulong[level.Rows];
                for (int y = 0; y < level.Rows; y++)
                for (int x = 0; x < level.Columns; x++)
                {
                    if (level.Walls[x, y])
                        walls[y] |= 1UL << (isMirrored ? level.Columns - 1 - x : x);
                }

                foreach (BlueprintPiece piece in level.Pieces)
                {
                    // Elevator content waits behind board pieces, on the same blocks.
                    if (piece.Area != LevelBlueprint.OnBoard && !level.Areas[piece.Area].IsBox)
                        continue;

                    BlockShape shape = isMirrored ? piece.Shape.Mirror() : piece.Shape;
                    Vector2Int position = isMirrored
                        ? new Vector2Int(level.Columns - piece.Position.x - piece.Shape.Size.x, piece.Position.y)
                        : piece.Position;
                    Vector2Int corner = position + shape.Blocks[0];
                    placements[corner] = shape;
                    foreach (Vector2Int block in shape.Blocks)
                    {
                        Vector2Int cell = position + block;
                        if (level.IsInside(cell))
                            footprint[cell.y] |= 1UL << cell.x;
                    }
                }

                for (int y = 0; y < level.Rows; y++)
                {
                    wallCount += CountBits(walls[y]);
                    footprintCount += CountBits(footprint[y]);
                }
            }

            public LevelSimilarityScore Compare(View other, int shiftX, int shiftY, float set, bool ignoreWalls)
            {
                int sharedWalls = 0;
                int sharedFootprint = 0;
                for (int y = Math.Max(0, shiftY); y < Math.Min(walls.Length, other.walls.Length + shiftY); y++)
                {
                    sharedWalls += CountBits(walls[y] & Shift(other.walls[y - shiftY], shiftX));
                    sharedFootprint += CountBits(footprint[y] & Shift(other.footprint[y - shiftY], shiftX));
                }

                int sharedPlacements = 0;
                foreach (KeyValuePair<Vector2Int, BlockShape> entry in other.placements)
                {
                    if (placements.TryGetValue(entry.Key + new Vector2Int(shiftX, shiftY), out BlockShape shape) &&
                        shape.Equals(entry.Value))
                    {
                        sharedPlacements++;
                    }
                }

                return new LevelSimilarityScore(
                    Share(sharedWalls, wallCount + other.wallCount - sharedWalls),
                    Share(sharedFootprint, footprintCount + other.footprintCount - sharedFootprint),
                    Share(sharedPlacements, placements.Count + other.placements.Count - sharedPlacements),
                    set,
                    ignoreWalls);
            }

            private static ulong Shift(ulong row, int columns)
            {
                return columns >= 0 ? row << columns : row >> -columns;
            }

            private static int CountBits(ulong value)
            {
                int count = 0;
                for (; value != 0; value &= value - 1)
                    count++;
                return count;
            }
        }
    }
}
