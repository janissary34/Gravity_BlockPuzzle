using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Lays out the empty board of a new level: size, walls, shredder openings,
    /// Boxes and Elevators. Walls are stacked from bands of a few rows, each
    /// out of another campaign level.
    /// </summary>
    internal sealed class LevelBoardComposer
    {
        private const int WallAttempts = 60;
        private const int AreaAttempts = 60;
        private const int MinBandRows = 2;
        private const int MaxBandRows = 4;
        private const int MaxWidthDifference = 3;
        private const int MinShredderColumns = 2;
        private const float SymmetryChance = .5f;
        private const float MaxFilledPocketShare = .12f;
        private const float MaxWallShare = .38f;
        private const float MaxWallsUnderArea = .4f;
        private static readonly Vector2Int[] Directions = { Vector2Int.zero - Up, Up, Left, Vector2Int.zero - Left };

        private readonly LevelDesignCatalog catalog;
        private readonly LevelBlueprint source;
        private readonly System.Random random;

        public LevelBoardComposer(LevelDesignCatalog catalog, LevelBlueprint source, System.Random random)
        {
            this.catalog = catalog;
            this.source = source;
            this.random = random;
        }

        private static Vector2Int Up => new Vector2Int(0, 1);
        private static Vector2Int Left => new Vector2Int(-1, 0);

        /// <summary>A board without pieces, or null when nothing usable came out.</summary>
        public LevelBlueprint TryCompose(LevelBlueprint sizeDonor)
        {
            for (int attempt = 0; attempt < WallAttempts; attempt++)
            {
                LevelBlueprint level = new LevelBlueprint(source.Name, sizeDonor.Columns, sizeDonor.Rows)
                {
                    Difficulty = source.Difficulty
                };
                StackBands(level);
                if (random.NextDouble() < SymmetryChance)
                    MakeSymmetric(level);
                if (TryAddAreas(level) && TryOpenEveryPocket(level))
                    return CutSolidTop(level);
            }

            return null;
        }

        /// <summary>The source's own board without its pieces.</summary>
        public LevelBlueprint CopySource()
        {
            LevelBlueprint level = source.Clone();
            level.Pieces.Clear();
            level.Joints.Clear();
            return level;
        }

        /// <summary>Leaves out top rows of nothing but walls; they would only make the board smaller on screen.</summary>
        private static LevelBlueprint CutSolidTop(LevelBlueprint level)
        {
            int rows = level.Rows;
            while (rows > 1 && IsSolid(level, rows - 1))
                rows--;
            if (rows == level.Rows)
                return level;

            LevelBlueprint cut = new LevelBlueprint(level.Name, level.Columns, rows) { Difficulty = level.Difficulty };
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < level.Columns; x++)
                cut.Walls[x, y] = level.Walls[x, y];
            cut.Areas.AddRange(level.Areas);
            return cut;
        }

        private static bool IsSolid(LevelBlueprint level, int row)
        {
            for (int x = 0; x < level.Columns; x++)
            {
                if (!level.Walls[x, row])
                    return false;
            }

            return true;
        }

        private void StackBands(LevelBlueprint level)
        {
            List<LevelBlueprint> donors = new List<LevelBlueprint>();
            foreach (LevelBlueprint donor in catalog.Levels)
            {
                if (donor.Name != source.Name && Math.Abs(donor.Columns - level.Columns) <= MaxWidthDifference)
                    donors.Add(donor);
            }

            if (donors.Count == 0)
                return;

            for (int row = 0; row < level.Rows;)
            {
                int height = Math.Min(level.Rows - row, random.Next(MinBandRows, MaxBandRows + 1));
                LevelBlueprint donor = donors[random.Next(donors.Count)];
                int donorRow = PickDonorRow(donor, row, height, level.Rows);
                bool isMirrored = random.Next(2) == 0;
                int crop = random.Next(Math.Abs(donor.Columns - level.Columns) + 1);
                for (int y = 0; y < height; y++)
                for (int x = 0; x < level.Columns; x++)
                {
                    int column = Mathf.Clamp(donor.Columns >= level.Columns ? x + crop : x - crop, 0, donor.Columns - 1);
                    int line = Mathf.Clamp(donorRow + y, 0, donor.Rows - 1);
                    level.Walls[x, row + y] = donor.Walls[isMirrored ? donor.Columns - 1 - column : column, line];
                }

                row += height;
            }
        }

        /// <summary>Bottoms become bottoms and tops tops: shredder openings and board outlines stay believable.</summary>
        private int PickDonorRow(LevelBlueprint donor, int row, int height, int rows)
        {
            if (row == 0)
                return 0;
            if (row + height >= rows)
                return donor.Rows - height;
            return random.Next(1, Math.Max(2, donor.Rows - height));
        }

        private void MakeSymmetric(LevelBlueprint level)
        {
            bool keepLeft = random.Next(2) == 0;
            for (int y = 0; y < level.Rows; y++)
            for (int x = 0; x < level.Columns / 2; x++)
            {
                int mirror = level.Columns - 1 - x;
                if (keepLeft)
                    level.Walls[mirror, y] = level.Walls[x, y];
                else
                    level.Walls[x, y] = level.Walls[mirror, y];
            }
        }

        private bool TryAddAreas(LevelBlueprint level)
        {
            return ((source.Blockers & LevelBlockers.Box) == 0 || TryAddAreas(level, LevelBlockers.Box)) &&
                   ((source.Blockers & LevelBlockers.Elevator) == 0 || TryAddAreas(level, LevelBlockers.Elevator));
        }

        /// <summary>As many areas as one campaign level has, each with the size of an area from any level.</summary>
        private bool TryAddAreas(LevelBlueprint level, LevelBlockers kind)
        {
            bool isBox = kind == LevelBlockers.Box;
            List<LevelBlueprint> users = catalog.GetUsers(kind, source);
            List<Vector2Int> sizes = new List<Vector2Int>();
            foreach (LevelBlueprint user in users)
            foreach (BlueprintArea area in user.Areas)
            {
                if (area.IsBox == isBox && area.Size.x < level.Columns && area.Size.y < level.Rows - 2)
                    sizes.Add(area.Size);
            }

            int sourceCount = source.Areas.FindAll(area => area.IsBox == isBox).Count;
            int userCount = users[random.Next(users.Count)].Areas.FindAll(area => area.IsBox == isBox).Count;
            int wanted = Mathf.Clamp(userCount, 1, sourceCount + 1);
            int added = 0;
            for (int attempt = 0; attempt < AreaAttempts && added < wanted && sizes.Count > 0; attempt++)
            {
                Vector2Int size = sizes[random.Next(sizes.Count)];
                BlueprintArea area = new BlueprintArea
                {
                    IsBox = isBox,
                    Size = size,
                    Origin = new Vector2Int(random.Next(level.Columns - size.x + 1), random.Next(1, level.Rows - size.y + 1))
                };
                if (!CanAdd(level, area))
                    continue;

                level.Areas.Add(area);
                for (int y = 0; y < size.y; y++)
                for (int x = 0; x < size.x; x++)
                    level.Walls[area.Origin.x + x, area.Origin.y + y] = false;
                added++;
            }

            return added > 0;
        }

        private static bool CanAdd(LevelBlueprint level, BlueprintArea area)
        {
            int covered = 0;
            for (int y = 0; y < area.Size.y; y++)
            for (int x = 0; x < area.Size.x; x++)
            {
                Vector2Int block = area.Origin + new Vector2Int(x, y);
                if (level.Areas.Exists(other => other.Contains(block)))
                    return false;
                covered += level.Walls[block.x, block.y] ? 1 : 0;
            }

            return covered <= area.Size.x * area.Size.y * MaxWallsUnderArea;
        }

        /// <summary>
        /// Fills small pockets that no way leads out of. False when the board
        /// falls apart, is mostly wall or has too narrow a shredder.
        /// </summary>
        private static bool TryOpenEveryPocket(LevelBlueprint level)
        {
            bool[,] reached = new bool[level.Columns, level.Rows];
            Queue<Vector2Int> waiting = new Queue<Vector2Int>();
            int openColumns = 0;
            for (int x = 0; x < level.Columns; x++)
            {
                if (level.Walls[x, 0])
                    continue;

                openColumns++;
                reached[x, 0] = true;
                waiting.Enqueue(new Vector2Int(x, 0));
            }

            while (waiting.Count > 0)
            {
                Vector2Int block = waiting.Dequeue();
                foreach (Vector2Int direction in Directions)
                {
                    Vector2Int next = block + direction;
                    if (!level.IsInside(next) || level.Walls[next.x, next.y] || reached[next.x, next.y])
                        continue;

                    reached[next.x, next.y] = true;
                    waiting.Enqueue(next);
                }
            }

            int filled = 0;
            for (int y = 0; y < level.Rows; y++)
            for (int x = 0; x < level.Columns; x++)
            {
                if (level.Walls[x, y] || reached[x, y])
                    continue;
                if (level.Areas.Exists(area => area.Contains(new Vector2Int(x, y))))
                    return false;

                level.Walls[x, y] = true;
                filled++;
            }

            int blocks = level.Columns * level.Rows;
            return openColumns >= MinShredderColumns &&
                   filled <= blocks * MaxFilledPocketShare &&
                   level.WallCount <= blocks * MaxWallShare;
        }
    }
}
