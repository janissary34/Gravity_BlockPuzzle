using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Puts pieces and blockers on an empty board and changes them afterwards.
    /// It guarantees that nothing overlaps and that everything has a hold; the
    /// caller settles the board to see whether it really rests.
    /// </summary>
    internal sealed class LevelPieceComposer
    {
        private const int EmptyBlock = -1;
        private const int WallBlock = -2;
        private const int BoxBlock = -3;
        private const int MaxPlacementMisses = 25;
        private const int ShapesPerSpot = 14;
        private const int MaxGroupSize = 3;
        private const float ContactNoise = 1.6f;
        private const float HeldFloatChance = .25f;

        // Nearly every Box and Elevator of the campaign is at least this full.
        private const float MinAreaFill = .58f;
        private const float AreaGapChance = .12f;
        private const float IceOnSpecialChance = .12f;
        private const float MinPlacedShare = .7f;
        private const float MinSourceBlockerShare = .6f;

        private readonly LevelDesignCatalog catalog;
        private readonly LevelBlueprint source;
        private readonly System.Random random;
        private int[,] owners = new int[0, 0];

        public LevelPieceComposer(LevelDesignCatalog catalog, LevelBlueprint source, System.Random random)
        {
            this.catalog = catalog;
            this.source = source;
            this.random = random;
        }

        /// <summary>Fills the board with about this many pieces, hidden ones included.</summary>
        public bool TryFill(LevelBlueprint level, int pieceCount)
        {
            List<BlueprintPiece> hidden = new List<BlueprintPiece>();
            for (int index = 0; index < level.Areas.Count; index++)
            {
                if (!TryFillArea(level, index, hidden))
                    return false;
            }

            int boardCount = Math.Max(Math.Max(2, level.Areas.Count * 2), pieceCount - hidden.Count);
            for (int index = 0; index < level.Areas.Count; index++)
            {
                // An uncovered Elevator opens before the first move.
                if (!level.Areas[index].IsBox && !TryCover(level, level.Areas[index]))
                    return false;
            }

            for (int misses = 0; misses < MaxPlacementMisses && level.Pieces.Count < boardCount;)
            {
                if (!TryAddPiece(level))
                    misses++;
            }

            if (level.Pieces.Count < boardCount * MinPlacedShare)
                return false;

            level.Pieces.AddRange(hidden);
            if (!TryAddBlockers(level))
                return false;

            return true;
        }

        /// <summary>Colours the finished level so that touching pieces differ.</summary>
        public void Paint(LevelBlueprint level)
        {
            foreach (BlueprintPiece piece in level.Pieces)
                piece.PaletteId = string.Empty;
            foreach (BlueprintPiece piece in level.Pieces)
                piece.PaletteId = PickPalette(level, piece);
        }

        /// <summary>One random change to a finished level. False when it did not work out; the level is then unchanged.</summary>
        public bool TryChange(LevelBlueprint level, int minPieces, int maxPieces)
        {
            switch (random.Next(10))
            {
                case 0:
                case 1:
                case 2:
                    return TryMove(level, keepShape: true);
                case 3:
                case 4:
                    return TryMove(level, keepShape: false);
                case 5:
                case 6:
                    return level.Pieces.Count < maxPieces && TryAddPiece(level);
                case 7:
                    return level.Pieces.Count > minPieces && TryRemove(level);
                case 8:
                    return TrySwapKinds(level);
                default:
                    return TryChangeCounter(level);
            }
        }

        private bool TryFillArea(LevelBlueprint level, int areaIndex, List<BlueprintPiece> hidden)
        {
            BlueprintArea area = level.Areas[areaIndex];
            bool[,] filled = new bool[area.Size.x, area.Size.y];
            int filledCount = 0;
            for (int y = 0; y < area.Size.y; y++)
            for (int x = 0; x < area.Size.x; x++)
            {
                if (filled[x, y] || random.NextDouble() < AreaGapChance)
                    continue;

                for (int attempt = 0; attempt < ShapesPerSpot; attempt++)
                {
                    BlockShape shape = catalog.PickShape(PieceSpecialBlockType.Normal, random);
                    Vector2Int position = new Vector2Int(x, y) - shape.Blocks[0];
                    if (!shape.Blocks.All(block => IsFree(filled, position + block)))
                        continue;

                    foreach (Vector2Int block in shape.Blocks)
                        filled[position.x + block.x, position.y + block.y] = true;
                    filledCount += shape.Blocks.Count;
                    hidden.Add(new BlueprintPiece { Shape = shape, Position = area.Origin + position, Area = areaIndex });
                    break;
                }
            }

            return filledCount >= MinAreaFill * area.Size.x * area.Size.y;
        }

        private static bool IsFree(bool[,] filled, Vector2Int block)
        {
            return block.x >= 0 && block.y >= 0 && block.x < filled.GetLength(0) && block.y < filled.GetLength(1) &&
                   !filled[block.x, block.y];
        }

        private bool TryCover(LevelBlueprint level, BlueprintArea elevator)
        {
            for (int attempt = 0; attempt < MaxPlacementMisses; attempt++)
            {
                if (TryAddPiece(level, elevator))
                    return true;
            }

            return false;
        }

        private bool TryAddPiece(LevelBlueprint level, BlueprintArea cover = null)
        {
            BlueprintPiece piece = new BlueprintPiece { Shape = catalog.PickShape(PieceSpecialBlockType.Normal, random) };
            if (!TryPlace(level, piece, cover))
                return false;

            // Board pieces stay in front of hidden ones: that is their order in the asset.
            int firstHidden = level.Pieces.FindIndex(other => other.Area != LevelBlueprint.OnBoard);
            level.Pieces.Insert(firstHidden < 0 ? level.Pieces.Count : firstHidden, piece);
            return true;
        }

        /// <summary>Finds a place with a hold, preferring snug ones: pieces that touch are what makes a knot.</summary>
        private bool TryPlace(LevelBlueprint level, BlueprintPiece piece, BlueprintArea cover = null)
        {
            BuildOwners(level, piece);
            bool mayFloat = piece.IsHeld && random.NextDouble() < HeldFloatChance;
            float best = float.MinValue;
            Vector2Int bestPosition = default;
            for (int y = 0; y <= level.Rows - piece.Shape.Size.y; y++)
            for (int x = 0; x <= level.Columns - piece.Shape.Size.x; x++)
            {
                Vector2Int position = new Vector2Int(x, y);
                if (!TryRate(level, piece.Shape, position, mayFloat, cover, out float rating) || rating <= best)
                    continue;

                best = rating;
                bestPosition = position;
            }

            if (best <= float.MinValue)
                return false;

            piece.Position = bestPosition;
            return true;
        }

        private bool TryRate(
            LevelBlueprint level, BlockShape shape, Vector2Int position, bool mayFloat, BlueprintArea cover, out float rating)
        {
            rating = 0f;
            int contacts = 0;
            bool isSupported = mayFloat;
            bool covers = cover == null;
            foreach (Vector2Int local in shape.Blocks)
            {
                Vector2Int block = position + local;
                if (owners[block.x, block.y] != EmptyBlock)
                    return false;

                covers |= cover != null && cover.Contains(block);
                if (block.y > 0 && owners[block.x, block.y - 1] != EmptyBlock)
                    isSupported = true;
                contacts += CountContact(level, block.x, block.y - 1) + CountContact(level, block.x, block.y + 1) +
                            CountContact(level, block.x - 1, block.y) + CountContact(level, block.x + 1, block.y);
            }

            rating = (float)contacts / shape.Blocks.Count + (float)random.NextDouble() * ContactNoise;
            return isSupported && covers;
        }

        private int CountContact(LevelBlueprint level, int x, int y)
        {
            if (x < 0 || x >= level.Columns)
                return 1;
            return y >= 0 && y < level.Rows && owners[x, y] != EmptyBlock ? 1 : 0;
        }

        /// <summary>What stands on every block at the start, except the piece being placed.</summary>
        private void BuildOwners(LevelBlueprint level, BlueprintPiece except)
        {
            if (owners.GetLength(0) != level.Columns || owners.GetLength(1) != level.Rows)
                owners = new int[level.Columns, level.Rows];
            for (int y = 0; y < level.Rows; y++)
            for (int x = 0; x < level.Columns; x++)
            {
                Vector2Int block = new Vector2Int(x, y);
                bool isBox = level.Areas.Exists(area => area.IsBox && area.Contains(block));
                owners[x, y] = level.Walls[x, y] ? WallBlock : isBox ? BoxBlock : EmptyBlock;
            }

            for (int index = 0; index < level.Pieces.Count; index++)
            {
                BlueprintPiece piece = level.Pieces[index];
                if (piece == except || piece.Area != LevelBlueprint.OnBoard)
                    continue;

                foreach (Vector2Int block in piece.Shape.Blocks)
                    owners[piece.Position.x + block.x, piece.Position.y + block.y] = index;
            }
        }

        private bool TryAddBlockers(LevelBlueprint level)
        {
            LevelBlockers wanted = source.Blockers;
            return ((wanted & LevelBlockers.Bomb) == 0 || TryAddBombs(level)) &&
                   ((wanted & LevelBlockers.KeyLock) == 0 || TryAddKeys(level)) &&
                   ((wanted & LevelBlockers.Rope) == 0 || TryAddRopes(level)) &&
                   ((wanted & LevelBlockers.Combined) == 0 || TryAddJoints(level)) &&
                   ((wanted & LevelBlockers.Ice) == 0 || TryAddIce(level)) &&
                   ((wanted & LevelBlockers.Box) == 0 || TrySetTargets(level));
        }

        private bool TryAddBombs(LevelBlueprint level)
        {
            for (int left = PickAmount(level, LevelBlockers.Bomb, piece => piece.Type == PieceSpecialBlockType.Bomb); left > 0; left--)
            {
                if (TryTurnInto(level, PieceSpecialBlockType.Bomb) == null)
                    break;
            }

            return level.Pieces.Exists(piece => piece.Type == PieceSpecialBlockType.Bomb);
        }

        private bool TryAddKeys(LevelBlueprint level)
        {
            for (int left = PickAmount(level, LevelBlockers.KeyLock, piece => piece.Type == PieceSpecialBlockType.Lock); left > 0; left--)
            {
                BlueprintPiece key = TryTurnInto(level, PieceSpecialBlockType.Key);
                BlueprintPiece locked = key != null ? TryTurnInto(level, PieceSpecialBlockType.Lock) : null;
                if (locked != null)
                {
                    locked.WaitsFor.Add(key);
                    continue;
                }

                if (key != null)
                    key.Type = PieceSpecialBlockType.Normal;
                break;
            }

            return level.Pieces.Exists(piece => piece.Type == PieceSpecialBlockType.Lock);
        }

        private bool TryAddRopes(LevelBlueprint level)
        {
            List<int> ropeCounts = new List<int>();
            foreach (LevelBlueprint user in catalog.GetUsers(LevelBlockers.Rope, source))
            foreach (BlueprintPiece piece in user.Pieces)
            {
                if (piece.Type == PieceSpecialBlockType.Rope && piece.WaitsFor.Count > 0)
                    ropeCounts.Add(piece.WaitsFor.Count);
            }

            for (int left = PickAmount(level, LevelBlockers.Rope, piece => piece.Type == PieceSpecialBlockType.Rope); left > 0; left--)
            {
                BlueprintPiece rope = TryTurnInto(level, PieceSpecialBlockType.Rope);
                if (rope == null)
                    break;

                int scissors = ropeCounts.Count > 0 ? ropeCounts[random.Next(ropeCounts.Count)] : 1;
                for (int index = 0; index < scissors; index++)
                {
                    BlueprintPiece scissor = TryTurnInto(level, PieceSpecialBlockType.Scissor);
                    if (scissor != null)
                        rope.WaitsFor.Add(scissor);
                }

                if (rope.WaitsFor.Count == 0)
                    rope.Type = PieceSpecialBlockType.Normal;
            }

            return level.Pieces.Exists(piece => piece.Type == PieceSpecialBlockType.Rope);
        }

        /// <summary>Joins touching plain pieces of one container into combined blocks.</summary>
        private bool TryAddJoints(LevelBlueprint level)
        {
            List<LevelBlueprint> users = catalog.GetUsers(LevelBlockers.Combined, source);
            LevelBlueprint user = users[random.Next(users.Count)];
            int wanted = Math.Max(1, Mathf.RoundToInt((float)user.Joints.Count / user.Pieces.Count * level.Pieces.Count));
            List<BlueprintJoint> candidates = CollectTouchingPairs(level);
            while (level.Joints.Count < wanted && candidates.Count > 0)
            {
                int choice = random.Next(candidates.Count);
                BlueprintJoint joint = candidates[choice];
                candidates.RemoveAt(choice);
                List<BlueprintPiece> first = CollectGroup(level, joint.PieceA);
                List<BlueprintPiece> second = CollectGroup(level, joint.PieceB);
                if (!first.Contains(joint.PieceB) && first.Count + second.Count <= MaxGroupSize)
                    level.Joints.Add(joint);
            }

            return level.Joints.Count > 0;
        }

        private static List<BlueprintJoint> CollectTouchingPairs(LevelBlueprint level)
        {
            List<BlueprintJoint> pairs = new List<BlueprintJoint>();
            for (int a = 0; a < level.Pieces.Count; a++)
            for (int b = a + 1; b < level.Pieces.Count; b++)
            {
                BlueprintPiece first = level.Pieces[a];
                BlueprintPiece second = level.Pieces[b];
                if (first.Area != second.Area || !first.IsPlain || !second.IsPlain)
                    continue;

                BlueprintJoint joint = FindContact(first, second);
                if (joint != null)
                    pairs.Add(joint);
            }

            return pairs;
        }

        private static BlueprintJoint FindContact(BlueprintPiece first, BlueprintPiece second)
        {
            foreach (Vector2Int blockA in first.Shape.Blocks)
            foreach (Vector2Int blockB in second.Shape.Blocks)
            {
                Vector2Int step = first.Position + blockA - second.Position - blockB;
                if (Math.Abs(step.x) + Math.Abs(step.y) == 1)
                    return new BlueprintJoint { PieceA = first, PieceB = second, BlockA = blockA, BlockB = blockB };
            }

            return null;
        }

        private static List<BlueprintPiece> CollectGroup(LevelBlueprint level, BlueprintPiece piece)
        {
            List<BlueprintPiece> group = new List<BlueprintPiece> { piece };
            for (int member = 0; member < group.Count; member++)
            {
                foreach (BlueprintJoint joint in level.Joints)
                {
                    BlueprintPiece partner =
                        joint.PieceA == group[member] ? joint.PieceB : joint.PieceB == group[member] ? joint.PieceA : null;
                    if (partner != null && !group.Contains(partner))
                        group.Add(partner);
                }
            }

            return group;
        }

        /// <summary>Freezes pieces; the members of a combined block share one counter, as in the campaign.</summary>
        private bool TryAddIce(LevelBlueprint level)
        {
            List<float> shares = new List<float>();
            foreach (LevelBlueprint user in catalog.GetUsers(LevelBlockers.Ice, source))
            foreach (BlueprintPiece piece in user.Pieces)
            {
                if (piece.IceCount > 0)
                    shares.Add((float)piece.IceCount / user.Pieces.Count);
            }

            int wanted = PickAmount(level, LevelBlockers.Ice, piece => piece.IceCount > 0);
            int frozen = 0;
            for (int attempt = 0; attempt < level.Pieces.Count * 3 && frozen < wanted; attempt++)
            {
                BlueprintPiece piece = level.Pieces[random.Next(level.Pieces.Count)];
                if (piece.IceCount > 0 ||
                    piece.Type != PieceSpecialBlockType.Normal && random.NextDouble() >= IceOnSpecialChance)
                {
                    continue;
                }

                List<BlueprintPiece> group = CollectGroup(level, piece);
                int highest = Math.Max(1, level.Pieces.Count - group.Count - 1);
                int count = Mathf.Clamp(
                    Mathf.RoundToInt(shares[random.Next(shares.Count)] * level.Pieces.Count), 1, highest);
                foreach (BlueprintPiece member in group)
                    member.IceCount = count;
                frozen += group.Count;
            }

            return frozen > 0;
        }

        private bool TrySetTargets(LevelBlueprint level)
        {
            List<float> shares = new List<float>();
            foreach (LevelBlueprint user in catalog.GetUsers(LevelBlockers.Box, source))
            foreach (BlueprintArea area in user.Areas)
            {
                if (area.IsBox)
                    shares.Add((float)area.Target / user.Pieces.Count);
            }

            for (int index = 0; index < level.Areas.Count; index++)
            {
                if (!level.Areas[index].IsBox)
                    continue;

                int outside = level.Pieces.FindAll(piece => piece.Area != index).Count;
                level.Areas[index].Target = Mathf.Clamp(
                    Mathf.RoundToInt(shares[random.Next(shares.Count)] * level.Pieces.Count), 1, Math.Max(1, outside));
            }

            return true;
        }

        /// <summary>
        /// The share of such pieces in one campaign level, applied to this
        /// level's size, but not so few that the source's blocker fades away.
        /// </summary>
        private int PickAmount(LevelBlueprint level, LevelBlockers blocker, Predicate<BlueprintPiece> isOne)
        {
            List<LevelBlueprint> users = catalog.GetUsers(blocker, source);
            LevelBlueprint user = users[random.Next(users.Count)];
            float sourceShare = (float)source.Pieces.FindAll(isOne).Count / Math.Max(1, source.Pieces.Count);
            float share = (float)user.Pieces.FindAll(isOne).Count / Math.Max(1, user.Pieces.Count);
            share = Mathf.Max(share, sourceShare * MinSourceBlockerShare);
            return Mathf.Clamp(Mathf.RoundToInt(share * level.Pieces.Count), 1, Math.Max(1, level.Pieces.Count - 1));
        }

        /// <summary>Gives a plain piece a special kind. Only shapes the campaign uses for that kind qualify.</summary>
        private BlueprintPiece TryTurnInto(LevelBlueprint level, PieceSpecialBlockType type)
        {
            List<BlueprintPiece> candidates = level.Pieces.FindAll(
                piece => piece.IsPlain && !level.IsJoined(piece) && catalog.IsUsedFor(type, piece.Shape));
            if (candidates.Count == 0)
                return null;

            // Mostly the shape the campaign would have picked: bombs are nearly always single blocks.
            BlockShape typical = catalog.PickShape(type, random);
            List<BlueprintPiece> matching = candidates.FindAll(piece => piece.Shape.Equals(typical));
            List<BlueprintPiece> pool = matching.Count > 0 ? matching : candidates;
            BlueprintPiece chosen = pool[random.Next(pool.Count)];
            chosen.Type = type;
            return chosen;
        }

        /// <summary>
        /// Changes a piece that can never reach the shredder: joins others
        /// instead of it, removes it, or gives it another place or shape.
        /// </summary>
        public bool TryFree(LevelBlueprint level, BlueprintPiece trapped, int minPieces)
        {
            if (level.IsJoined(trapped))
                return TryJoinOthers(level, trapped);
            if (trapped.Area != LevelBlueprint.OnBoard)
                return TryRefit(level, trapped);
            if (trapped.IsPlain && level.Pieces.Count > minPieces && random.Next(3) == 0)
                return level.Pieces.Remove(trapped);
            return TryMove(level, trapped, random.Next(2) == 0);
        }

        /// <summary>
        /// Gives a hidden piece another shape inside its own area. An area that
        /// would hold less than those of the campaign is not an option.
        /// </summary>
        private bool TryRefit(LevelBlueprint level, BlueprintPiece hidden)
        {
            BlueprintArea area = level.Areas[hidden.Area];
            bool[,] filled = new bool[area.Size.x, area.Size.y];
            int filledCount = 0;
            foreach (BlueprintPiece other in level.Pieces)
            {
                if (other == hidden || other.Area != hidden.Area)
                    continue;

                foreach (Vector2Int block in other.Shape.Blocks)
                    filled[other.Position.x + block.x - area.Origin.x, other.Position.y + block.y - area.Origin.y] = true;
                filledCount += other.Shape.Blocks.Count;
            }

            BlockShape shape = catalog.PickShape(hidden.Type, random);
            if (shape.Equals(hidden.Shape) ||
                filledCount + shape.Blocks.Count < MinAreaFill * area.Size.x * area.Size.y)
            {
                return false;
            }

            List<Vector2Int> fits = new List<Vector2Int>();
            for (int y = 0; y < area.Size.y; y++)
            for (int x = 0; x < area.Size.x; x++)
            {
                Vector2Int position = new Vector2Int(x, y);
                if (shape.Blocks.All(block => IsFree(filled, position + block)))
                    fits.Add(position);
            }

            if (fits.Count == 0)
                return false;

            hidden.Shape = shape;
            hidden.Position = area.Origin + fits[random.Next(fits.Count)];
            return true;
        }

        /// <summary>Loosens one combined block and makes another one elsewhere, so their number stays.</summary>
        private bool TryJoinOthers(LevelBlueprint level, BlueprintPiece member)
        {
            List<BlueprintPiece> loosened = CollectGroup(level, member);
            level.Joints.RemoveAll(joint => loosened.Contains(joint.PieceA));
            List<BlueprintJoint> pairs = CollectTouchingPairs(level).FindAll(
                pair => !level.IsJoined(pair.PieceA) && !level.IsJoined(pair.PieceB) &&
                        !(loosened.Contains(pair.PieceA) && loosened.Contains(pair.PieceB)));
            if (pairs.Count > 0)
                level.Joints.Add(pairs[random.Next(pairs.Count)]);
            return level.Joints.Count > 0;
        }

        private bool TryMove(LevelBlueprint level, bool keepShape)
        {
            List<BlueprintPiece> movable = level.Pieces.FindAll(
                piece => piece.Area == LevelBlueprint.OnBoard && !level.IsJoined(piece));
            return movable.Count > 0 && TryMove(level, movable[random.Next(movable.Count)], keepShape);
        }

        private bool TryMove(LevelBlueprint level, BlueprintPiece moved, bool keepShape)
        {
            BlockShape oldShape = moved.Shape;
            if (!keepShape)
                moved.Shape = catalog.PickShape(moved.Type, random);
            if ((keepShape || !moved.Shape.Equals(oldShape)) && TryPlace(level, moved))
                return true;

            moved.Shape = oldShape;
            return false;
        }

        private bool TryRemove(LevelBlueprint level)
        {
            List<BlueprintPiece> removable = level.Pieces.FindAll(
                piece => piece.Area == LevelBlueprint.OnBoard && piece.IsPlain && !level.IsJoined(piece));
            return removable.Count > 0 && level.Pieces.Remove(removable[random.Next(removable.Count)]);
        }

        /// <summary>Lets two pieces of the same container trade what they are, where the shapes allow it.</summary>
        private bool TrySwapKinds(LevelBlueprint level)
        {
            BlueprintPiece first = level.Pieces[random.Next(level.Pieces.Count)];
            BlueprintPiece second = level.Pieces[random.Next(level.Pieces.Count)];
            if (first == second || first.Type == second.Type && first.IceCount == second.IceCount ||
                level.IsJoined(first) || level.IsJoined(second) ||
                !catalog.IsUsedFor(first.Type, second.Shape) || !catalog.IsUsedFor(second.Type, first.Shape))
            {
                return false;
            }

            (first.Shape, second.Shape) = (second.Shape, first.Shape);
            (first.Position, second.Position) = (second.Position, first.Position);
            (first.Area, second.Area) = (second.Area, first.Area);
            int firstIndex = level.Pieces.IndexOf(first);
            int secondIndex = level.Pieces.IndexOf(second);
            level.Pieces[firstIndex] = second;
            level.Pieces[secondIndex] = first;
            return true;
        }

        private bool TryChangeCounter(LevelBlueprint level)
        {
            List<BlueprintPiece> frozen = level.Pieces.FindAll(piece => piece.IceCount > 0);
            List<BlueprintArea> boxes = level.Areas.FindAll(area => area.IsBox);
            if (frozen.Count + boxes.Count == 0)
                return false;

            int choice = random.Next(frozen.Count + boxes.Count);
            int step = random.Next(2) * 2 - 1;
            if (choice >= frozen.Count)
            {
                BlueprintArea box = boxes[choice - frozen.Count];
                int target = Mathf.Clamp(box.Target + step, 1, level.Pieces.Count - 1);
                bool changed = target != box.Target;
                box.Target = target;
                return changed;
            }

            int count = Mathf.Clamp(frozen[choice].IceCount + step, 1, Math.Max(1, level.Pieces.Count - 1));
            if (count == frozen[choice].IceCount)
                return false;

            foreach (BlueprintPiece member in CollectGroup(level, frozen[choice]))
                member.IceCount = count;
            return true;
        }

        /// <summary>A colour none of the touching pieces has, if there is one left.</summary>
        private string PickPalette(LevelBlueprint level, BlueprintPiece piece)
        {
            List<string> free = new List<string>(catalog.Palettes);
            foreach (BlueprintPiece other in level.Pieces)
            {
                if (other != piece && other.Area == piece.Area && free.Count > 1 && FindContact(piece, other) != null)
                    free.Remove(other.PaletteId);
            }

            return free.Count > 0 ? free[random.Next(free.Count)] : string.Empty;
        }
    }
}
