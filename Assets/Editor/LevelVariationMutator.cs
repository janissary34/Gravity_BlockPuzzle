using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>What a variation may change. The board size never changes.</summary>
    [Serializable]
    public sealed class LevelVariationRules
    {
        [Tooltip("Move pieces and combined blocks; swap the places of two different kinds of pieces.")]
        public bool movePieces = true;
        [Tooltip("Give single pieces another standard shape. Combined blocks keep theirs.")]
        public bool reshapePieces = true;
        [Tooltip("Shift single wall blocks by one cell. Off by default: it breaks up tidy board outlines.")]
        public bool moveWalls;
        [Tooltip("Change ice counts and Box targets.")]
        public bool changeCounters = true;
        [Tooltip("How many plain pieces may be added to or taken from the board, compared with the source level.")]
        [Min(0)] public int maxPieceCountChange = 3;
        [Tooltip("Changes made to one copy at a time. Later rounds add up.")]
        [Min(1)] public int maxChanges = 2;
    }

    /// <summary>
    /// Makes changed copies of a level. A copy is always a playable opening
    /// board: nothing overlaps, everything rests, and nothing leaves or opens
    /// before the first move. Whether it can be won is the solver's question.
    /// </summary>
    public sealed class LevelVariationMutator
    {
        private const int AttemptsPerChange = 30;
        private const int MaxCounterStep = 2;

        private readonly LevelVariationRules rules;
        private readonly System.Random random;
        private readonly int sourcePieceCount;
        private readonly List<Func<GravityLevelDefinition, bool>> changes = new List<Func<GravityLevelDefinition, bool>>();
        private readonly HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();

        public LevelVariationMutator(GravityLevelDefinition source, LevelVariationRules rules, int seed)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            sourcePieceCount = source.pieces.Count;
            random = new System.Random(seed);

            // Listed more than once: tried more often.
            if (rules.movePieces)
                changes.AddRange(new Func<GravityLevelDefinition, bool>[] { TryMovePiece, TryMovePiece, TrySwapPieces });
            if (rules.reshapePieces)
                changes.AddRange(new Func<GravityLevelDefinition, bool>[] { TryReshapePiece, TryReshapePiece });
            if (rules.moveWalls)
                changes.Add(TryMoveWall);
            if (rules.changeCounters)
                changes.Add(TryChangeCounter);
            if (rules.maxPieceCountChange > 0)
                changes.AddRange(new Func<GravityLevelDefinition, bool>[] { TryAddPiece, TryRemovePiece });
        }

        /// <summary>A changed copy the caller must destroy, or null when no usable one came out of this attempt.</summary>
        public GravityLevelDefinition TryCreate(GravityLevelDefinition parent)
        {
            if (parent == null)
                throw new ArgumentNullException(nameof(parent));
            if (changes.Count == 0)
                return null;

            GravityLevelDefinition level = Object.Instantiate(parent);
            level.hideFlags = HideFlags.HideAndDontSave;
            level.LockUnlockedBoxes();
            int wanted = random.Next(1, Math.Max(1, rules.maxChanges) + 1);
            int applied = 0;
            for (int attempt = 0; attempt < wanted * AttemptsPerChange && applied < wanted; attempt++)
            {
                if (changes[random.Next(changes.Count)](level))
                    applied++;
            }

            if (applied > 0 && TryRestOpeningBoard(level))
                return level;

            Object.DestroyImmediate(level);
            return null;
        }

        /// <summary>
        /// Lets the opening board fall into place and writes the result back.
        /// False when the board would play itself: a piece leaves or a reveal
        /// area opens without a move.
        /// </summary>
        public static bool TryRestOpeningBoard(GravityLevelDefinition level)
        {
            HeadlessBoardSimulator simulator = new HeadlessBoardSimulator(HeadlessLevelDataBuilder.Build(level));
            LevelBoardSnapshot board = simulator.State.Snapshot;
            if (board.Issues.Count > 0)
                return false;

            int pieceCount = board.Pieces.Count;
            List<MapExitEvent> exits = new List<MapExitEvent>();
            simulator.Settle(new List<GridGravityMove>(), exits, out bool hitLimit);
            if (hitLimit || exits.Count > 0 || board.Pieces.Count != pieceCount)
                return false;

            foreach (PieceModel piece in board.Pieces)
            {
                HeadlessPieceData data = simulator.State.GetPieceData(piece.Id);
                if (data.BoardPieceId == HeadlessPieceData.Hidden)
                    continue;

                level.pieces[data.BoardPieceId].origin +=
                    new Vector2Int(piece.Anchor.X - data.Anchor.X, piece.Anchor.Y - data.Anchor.Y);
            }

            return true;
        }

        private bool TryMovePiece(GravityLevelDefinition level)
        {
            Container container = PickContainer(level);
            List<PieceDefinition> group = CollectGroup(level, container, Pick(container.Pieces));
            GetBounds(group, out Vector2Int minimum, out Vector2Int maximum);
            Vector2Int target = PickCorner(level, container, maximum - minimum);
            Vector2Int offset = target - minimum;
            if (offset == Vector2Int.zero)
                return false;

            Shift(group, offset);
            if (AreClear(level, container, group))
                return true;

            Shift(group, Vector2Int.zero - offset);
            return false;
        }

        /// <summary>Puts a Key, Lock, Bomb, frozen piece and so on where a different kind was.</summary>
        private bool TrySwapPieces(GravityLevelDefinition level)
        {
            Container container = PickContainer(level);
            PieceDefinition first = Pick(container.Pieces);
            PieceDefinition second = Pick(container.Pieces);
            if (first == second ||
                first.specialBlockType == second.specialBlockType && first.frozenMoveCount == second.frozenMoveCount ||
                IsJoined(level, first) || IsJoined(level, second))
            {
                return false;
            }

            (first.cells, second.cells) = (second.cells, first.cells);
            (first.origin, second.origin) = (second.origin, first.origin);
            (first.quarterTurns, second.quarterTurns) = (second.quarterTurns, first.quarterTurns);
            (first.name, second.name) = (second.name, first.name);
            return true;
        }

        private bool TryReshapePiece(GravityLevelDefinition level)
        {
            Container container = PickContainer(level);
            PieceDefinition piece = Pick(container.Pieces);
            if (IsJoined(level, piece))
                return false;

            CommonPieceTemplate template = CommonPieceTemplate.All[random.Next(CommonPieceTemplate.All.Length)];
            List<PieceDefinition> changed = new List<PieceDefinition> { piece };
            GetBounds(changed, out Vector2Int minimum, out _);
            HashSet<Vector2Int> before = new HashSet<Vector2Int>();
            AddCells(piece, before);

            List<PieceCellDefinition> oldCells = piece.cells;
            Vector2Int oldOrigin = piece.origin;
            int oldTurns = piece.quarterTurns;
            piece.cells = template.CreateCells(level.subdivisions);
            piece.quarterTurns = 0;
            piece.origin = minimum + new Vector2Int(random.Next(-1, 2), random.Next(-1, 2)) * level.subdivisions;

            HashSet<Vector2Int> after = new HashSet<Vector2Int>();
            AddCells(piece, after);
            if (!before.SetEquals(after) && AreClear(level, container, changed))
            {
                piece.name = $"{template.Name} {container.Pieces.IndexOf(piece) + 1}";
                return true;
            }

            piece.cells = oldCells;
            piece.origin = oldOrigin;
            piece.quarterTurns = oldTurns;
            return false;
        }

        /// <summary>Adds a plain piece in the colour of another one.</summary>
        private bool TryAddPiece(GravityLevelDefinition level)
        {
            if (level.pieces.Count == 0 || level.pieces.Count >= sourcePieceCount + rules.maxPieceCountChange)
                return false;

            CommonPieceTemplate template = CommonPieceTemplate.All[random.Next(CommonPieceTemplate.All.Length)];
            PieceDefinition model = Pick(level.pieces);
            PieceDefinition piece = new PieceDefinition
            {
                pieceId = $"variation-{random.Next():x8}{random.Next():x8}",
                name = $"{template.Name} {level.pieces.Count + 1}",
                color = model.color,
                paletteId = model.paletteId,
                cells = template.CreateCells(level.subdivisions)
            };
            template.GetBounds(out Vector2Int minimum, out Vector2Int maximum);
            Container board = CreateBoard(level);
            Vector2Int extent = (maximum - minimum + Vector2Int.one) * level.subdivisions - Vector2Int.one;
            piece.origin = PickCorner(level, board, extent) - minimum * level.subdivisions;
            level.pieces.Add(piece);
            if (AreClear(level, board, new List<PieceDefinition> { piece }))
                return true;

            level.pieces.RemoveAt(level.pieces.Count - 1);
            return false;
        }

        private bool TryRemovePiece(GravityLevelDefinition level)
        {
            if (level.pieces.Count <= Math.Max(1, sourcePieceCount - rules.maxPieceCountChange))
                return false;

            PieceDefinition piece = Pick(level.pieces);
            if (piece.specialBlockType != PieceSpecialBlockType.Normal || piece.frozenMoveCount > 0 ||
                !string.IsNullOrEmpty(piece.tutorialTargetId) || IsJoined(level, piece))
            {
                return false;
            }

            level.pieces.Remove(piece);
            return true;
        }

        private bool TryMoveWall(GravityLevelDefinition level)
        {
            if (level.obstacles == null || level.obstacles.Count == 0)
                return false;

            ObstacleDefinition wall = level.obstacles[random.Next(level.obstacles.Count)];
            if (!wall.usesGridCells || wall.sizeInGridCells != Vector2Int.one)
                return false;

            Vector2Int before = wall.gridCell;
            Vector2Int after = before + (random.Next(2) == 0
                ? new Vector2Int(random.Next(2) * 2 - 1, 0)
                : new Vector2Int(0, random.Next(2) * 2 - 1));
            if (after.x < 0 || after.x >= level.boardColumns || after.y < 0 || after.y >= level.boardRows)
                return false;

            occupied.Clear();
            AddWalls(level);
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
                AddCells(piece, occupied);
            AddAreas(level.boxes);
            AddAreas(level.elevators);
            for (int y = 0; y < level.subdivisions; y++)
            for (int x = 0; x < level.subdivisions; x++)
            {
                if (occupied.Contains(after * level.subdivisions + new Vector2Int(x, y)))
                    return false;
            }

            wall.gridCell = after;
            return true;
        }

        private bool TryChangeCounter(GravityLevelDefinition level)
        {
            List<PieceDefinition> frozen = new List<PieceDefinition>();
            int pieceCount = 0;
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                pieceCount++;
                if (piece.frozenMoveCount > 0)
                    frozen.Add(piece);
            }

            int choice = random.Next(Math.Max(1, frozen.Count + level.boxes.Count));
            int step = random.Next(1, MaxCounterStep + 1) * (random.Next(2) * 2 - 1);
            if (choice < frozen.Count)
            {
                int count = Mathf.Clamp(frozen[choice].frozenMoveCount + step, 1, Math.Max(1, pieceCount - 1));
                bool changed = count != frozen[choice].frozenMoveCount;
                frozen[choice].frozenMoveCount = count;
                return changed;
            }

            if (choice - frozen.Count >= level.boxes.Count)
                return false;

            BoxRevealDefinition box = level.boxes[choice - frozen.Count];
            int target = Mathf.Clamp(box.targetShredCount + step, 1, Math.Max(1, level.pieces.Count));
            bool isNew = target != box.targetShredCount;
            box.targetShredCount = target;
            return isNew;
        }

        /// <summary>The board or one reveal area; larger ones are picked more often.</summary>
        private Container PickContainer(GravityLevelDefinition level)
        {
            List<Container> containers = new List<Container>
            {
                CreateBoard(level)
            };
            foreach (BoxRevealDefinition box in level.boxes)
                containers.Add(new Container(box.hiddenPieces, box.bounds, false));
            foreach (ElevatorRevealDefinition elevator in level.elevators)
                containers.Add(new Container(elevator.hiddenPieces, elevator.bounds, false));

            int total = 0;
            foreach (Container container in containers)
                total += container.Pieces.Count;
            int choice = random.Next(Math.Max(1, total));
            foreach (Container container in containers)
            {
                if (choice < container.Pieces.Count)
                    return container;
                choice -= container.Pieces.Count;
            }

            throw new InvalidOperationException($"{level.name} has no pieces to vary.");
        }

        private static Container CreateBoard(GravityLevelDefinition level)
        {
            return new Container(level.pieces, new RevealAreaBounds(0, 0, level.FineColumns, level.FineRows), true);
        }

        private T Pick<T>(List<T> items)
        {
            return items[random.Next(items.Count)];
        }

        /// <summary>A lower-left corner, on whole blocks, for something of this size (last cell minus first).</summary>
        private Vector2Int PickCorner(GravityLevelDefinition level, Container container, Vector2Int extent)
        {
            int columns = (container.Area.size.x - extent.x - 1) / level.subdivisions + 1;
            int rows = (container.Area.size.y - extent.y - 1) / level.subdivisions + 1;
            return container.Area.origin +
                   new Vector2Int(random.Next(Math.Max(1, columns)), random.Next(Math.Max(1, rows))) * level.subdivisions;
        }

        private bool AreClear(GravityLevelDefinition level, Container container, List<PieceDefinition> changed)
        {
            occupied.Clear();
            AddWalls(level);
            if (container.IsBoard)
                AddAreas(level.boxes);
            foreach (PieceDefinition piece in container.Pieces)
            {
                if (!changed.Contains(piece))
                    AddCells(piece, occupied);
            }

            foreach (PieceDefinition piece in changed)
            {
                foreach (PieceCellDefinition cell in piece.cells)
                {
                    Vector2Int position = GetPosition(piece, cell);
                    if (position.x < container.Area.XMin || position.x >= container.Area.XMaxExclusive ||
                        position.y < container.Area.YMin || position.y >= container.Area.YMaxExclusive ||
                        !occupied.Add(position))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private void AddWalls(GravityLevelDefinition level)
        {
            LevelBoardSnapshotBuilder.VisitBlockedCells(level, (cell, source) => occupied.Add(new Vector2Int(cell.X, cell.Y)));
        }

        private void AddAreas<T>(List<T> areas) where T : RevealAreaDefinition
        {
            foreach (T area in areas)
            {
                for (int y = area.bounds.YMin; y < area.bounds.YMaxExclusive; y++)
                for (int x = area.bounds.XMin; x < area.bounds.XMaxExclusive; x++)
                    occupied.Add(new Vector2Int(x, y));
            }
        }

        private static List<PieceDefinition> CollectGroup(
            GravityLevelDefinition level, Container container, PieceDefinition piece)
        {
            List<PieceDefinition> group = new List<PieceDefinition> { piece };

            // Older levels have pieces without an id; those are never joined.
            if (string.IsNullOrEmpty(piece.pieceId))
                return group;

            for (int member = 0; member < group.Count; member++)
            {
                foreach (JointDefinition joint in level.joints)
                {
                    string other =
                        joint.endpointA.pieceId == group[member].pieceId ? joint.endpointB.pieceId :
                        joint.endpointB.pieceId == group[member].pieceId ? joint.endpointA.pieceId : null;
                    PieceDefinition partner = !string.IsNullOrEmpty(other)
                        ? container.Pieces.Find(candidate => candidate.pieceId == other)
                        : null;
                    if (partner != null && !group.Contains(partner))
                        group.Add(partner);
                }
            }

            return group;
        }

        private static bool IsJoined(GravityLevelDefinition level, PieceDefinition piece)
        {
            return !string.IsNullOrEmpty(piece.pieceId) && level.joints.Exists(
                joint => joint.endpointA.pieceId == piece.pieceId || joint.endpointB.pieceId == piece.pieceId);
        }

        private static void Shift(List<PieceDefinition> pieces, Vector2Int offset)
        {
            foreach (PieceDefinition piece in pieces)
                piece.origin += offset;
        }

        private static void GetBounds(List<PieceDefinition> pieces, out Vector2Int minimum, out Vector2Int maximum)
        {
            minimum = new Vector2Int(int.MaxValue, int.MaxValue);
            maximum = new Vector2Int(int.MinValue, int.MinValue);
            foreach (PieceDefinition piece in pieces)
            {
                foreach (PieceCellDefinition cell in piece.cells)
                {
                    minimum = Vector2Int.Min(minimum, GetPosition(piece, cell));
                    maximum = Vector2Int.Max(maximum, GetPosition(piece, cell));
                }
            }
        }

        private static void AddCells(PieceDefinition piece, HashSet<Vector2Int> cells)
        {
            foreach (PieceCellDefinition cell in piece.cells)
                cells.Add(GetPosition(piece, cell));
        }

        private static Vector2Int GetPosition(PieceDefinition piece, PieceCellDefinition cell)
        {
            return piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns);
        }

        private readonly struct Container
        {
            public Container(List<PieceDefinition> pieces, RevealAreaBounds area, bool isBoard)
            {
                Pieces = pieces;
                Area = area;
                IsBoard = isBoard;
            }

            public List<PieceDefinition> Pieces { get; }
            public RevealAreaBounds Area { get; }
            public bool IsBoard { get; }
        }
    }
}
