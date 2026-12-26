using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>The kinds of blockers a level uses. A variation has exactly those of its source.</summary>
    [Flags]
    public enum LevelBlockers
    {
        None = 0,
        Combined = 1,
        Ice = 2,
        Bomb = 4,
        KeyLock = 8,
        Rope = 16,
        Box = 32,
        Elevator = 64
    }

    /// <summary>One piece in whole blocks. The lower-left corner of its bounding box is <see cref="Position"/>.</summary>
    public sealed class BlueprintPiece
    {
        public BlockShape Shape;
        public Vector2Int Position;

        /// <summary>Index in <see cref="LevelBlueprint.Areas"/>, or <see cref="LevelBlueprint.OnBoard"/>.</summary>
        public int Area = LevelBlueprint.OnBoard;
        public PieceSpecialBlockType Type;
        public int IceCount;
        public float BombSeconds;
        public string PaletteId = string.Empty;

        /// <summary>A Lock names its Key, a Rope its Scissors; empty otherwise.</summary>
        public List<BlueprintPiece> WaitsFor = new List<BlueprintPiece>();

        /// <summary>Held where it is until something else happens, so it needs nothing under it.</summary>
        public bool IsHeld => IceCount > 0 || Type == PieceSpecialBlockType.Lock || Type == PieceSpecialBlockType.Rope;
        public bool IsPlain => IceCount == 0 && Type == PieceSpecialBlockType.Normal;
    }

    /// <summary>A Box or an Elevator, in whole blocks.</summary>
    public sealed class BlueprintArea
    {
        public bool IsBox;
        public Vector2Int Origin;
        public Vector2Int Size;

        /// <summary>Pieces that must leave before a Box opens.</summary>
        public int Target;

        public bool Contains(Vector2Int block)
        {
            return block.x >= Origin.x && block.x < Origin.x + Size.x &&
                   block.y >= Origin.y && block.y < Origin.y + Size.y;
        }
    }

    /// <summary>Two touching blocks that make a combined block out of their pieces.</summary>
    public sealed class BlueprintJoint
    {
        public BlueprintPiece PieceA;
        public BlueprintPiece PieceB;

        /// <summary>Relative to the piece's position.</summary>
        public Vector2Int BlockA;
        public Vector2Int BlockB;

        public bool Has(BlueprintPiece piece)
        {
            return PieceA == piece || PieceB == piece;
        }
    }

    /// <summary>
    /// A level in whole blocks, without assets or looks: what the variation
    /// tools compare, compose and hand to the solver on any thread. Every
    /// campaign level lies on whole blocks, so nothing is lost.
    /// </summary>
    public sealed class LevelBlueprint
    {
        public const int OnBoard = -1;
        public const int Subdivisions = GravityGridMetrics.FineCellsPerGridCell;

        public LevelBlueprint(string name, int columns, int rows)
        {
            Name = name;
            Columns = columns;
            Rows = rows;
            Walls = new bool[columns, rows];
        }

        public string Name { get; }
        public int Columns { get; }
        public int Rows { get; }
        public bool[,] Walls { get; }

        /// <summary>Board pieces first, then the content of each area in order.</summary>
        public List<BlueprintPiece> Pieces { get; } = new List<BlueprintPiece>();
        public List<BlueprintArea> Areas { get; } = new List<BlueprintArea>();
        public List<BlueprintJoint> Joints { get; } = new List<BlueprintJoint>();
        public LevelDifficulty Difficulty { get; set; }

        public LevelBlockers Blockers
        {
            get
            {
                LevelBlockers blockers = Joints.Count > 0 ? LevelBlockers.Combined : LevelBlockers.None;
                foreach (BlueprintPiece piece in Pieces)
                {
                    if (piece.IceCount > 0)
                        blockers |= LevelBlockers.Ice;
                    if (piece.Type == PieceSpecialBlockType.Bomb)
                        blockers |= LevelBlockers.Bomb;
                    if (piece.Type == PieceSpecialBlockType.Lock)
                        blockers |= LevelBlockers.KeyLock;
                    if (piece.Type == PieceSpecialBlockType.Rope)
                        blockers |= LevelBlockers.Rope;
                }

                foreach (BlueprintArea area in Areas)
                    blockers |= area.IsBox ? LevelBlockers.Box : LevelBlockers.Elevator;
                return blockers;
            }
        }

        public int WallCount
        {
            get
            {
                int count = 0;
                foreach (bool wall in Walls)
                    count += wall ? 1 : 0;
                return count;
            }
        }

        /// <summary>For people: "2 joints, 3 ice, 1 Box".</summary>
        public string DescribeBlockers()
        {
            List<string> parts = new List<string>();
            Add("joints", Joints.Count);
            Add("ice", Pieces.FindAll(piece => piece.IceCount > 0).Count);
            Add("bomb", Pieces.FindAll(piece => piece.Type == PieceSpecialBlockType.Bomb).Count);
            Add("lock", Pieces.FindAll(piece => piece.Type == PieceSpecialBlockType.Lock).Count);
            Add("rope", Pieces.FindAll(piece => piece.Type == PieceSpecialBlockType.Rope).Count);
            Add("Box", Areas.FindAll(area => area.IsBox).Count);
            Add("Elevator", Areas.FindAll(area => !area.IsBox).Count);
            return parts.Count > 0 ? string.Join(", ", parts) : "none";

            void Add(string name, int count)
            {
                if (count > 0)
                    parts.Add($"{count} {name}");
            }
        }

        public bool IsInside(Vector2Int block)
        {
            return block.x >= 0 && block.x < Columns && block.y >= 0 && block.y < Rows;
        }

        public bool IsJoined(BlueprintPiece piece)
        {
            return Joints.Exists(joint => joint.Has(piece));
        }

        /// <summary>An independent copy: changing one leaves the other alone.</summary>
        public LevelBlueprint Clone()
        {
            LevelBlueprint copy = new LevelBlueprint(Name, Columns, Rows) { Difficulty = Difficulty };
            Array.Copy(Walls, copy.Walls, Walls.Length);
            foreach (BlueprintArea area in Areas)
                copy.Areas.Add(new BlueprintArea { IsBox = area.IsBox, Origin = area.Origin, Size = area.Size, Target = area.Target });
            foreach (BlueprintPiece piece in Pieces)
            {
                copy.Pieces.Add(new BlueprintPiece
                {
                    Shape = piece.Shape,
                    Position = piece.Position,
                    Area = piece.Area,
                    Type = piece.Type,
                    IceCount = piece.IceCount,
                    BombSeconds = piece.BombSeconds,
                    PaletteId = piece.PaletteId
                });
            }

            for (int index = 0; index < Pieces.Count; index++)
            {
                foreach (BlueprintPiece opener in Pieces[index].WaitsFor)
                    copy.Pieces[index].WaitsFor.Add(copy.Pieces[Pieces.IndexOf(opener)]);
            }

            foreach (BlueprintJoint joint in Joints)
            {
                copy.Joints.Add(new BlueprintJoint
                {
                    PieceA = copy.Pieces[Pieces.IndexOf(joint.PieceA)],
                    PieceB = copy.Pieces[Pieces.IndexOf(joint.PieceB)],
                    BlockA = joint.BlockA,
                    BlockB = joint.BlockB
                });
            }

            return copy;
        }

        public static LevelBlueprint FromDefinition(GravityLevelDefinition level)
        {
            if (level == null)
                throw new ArgumentNullException(nameof(level));

            LevelBlueprint blueprint = new LevelBlueprint(level.name, level.boardColumns, level.boardRows)
            {
                Difficulty = level.difficulty
            };
            int subdivisions = Mathf.Max(1, level.subdivisions);
            LevelBoardSnapshotBuilder.VisitBlockedCells(level, (cell, source) =>
            {
                Vector2Int block = new Vector2Int(FloorDivide(cell.X, subdivisions), FloorDivide(cell.Y, subdivisions));
                if (blueprint.IsInside(block))
                    blueprint.Walls[block.x, block.y] = true;
            });

            Dictionary<string, BlueprintPiece> byId = new Dictionary<string, BlueprintPiece>();
            List<PieceDefinition> definitions = new List<PieceDefinition>();
            AddPieces(blueprint, level.pieces, OnBoard, subdivisions, byId, definitions);
            AddAreas(blueprint, level.boxes, subdivisions, byId, definitions);
            AddAreas(blueprint, level.elevators, subdivisions, byId, definitions);
            for (int index = 0; index < definitions.Count; index++)
            {
                if (blueprint.Pieces[index].Type == PieceSpecialBlockType.Lock)
                    AddLink(blueprint.Pieces[index], byId, definitions[index].lockKeyPieceId);
                if (blueprint.Pieces[index].Type != PieceSpecialBlockType.Rope || definitions[index].ropeScissorPieceIds == null)
                    continue;

                foreach (string scissor in definitions[index].ropeScissorPieceIds)
                    AddLink(blueprint.Pieces[index], byId, scissor);
            }

            foreach (JointDefinition joint in level.joints)
            {
                if (byId.TryGetValue(joint.endpointA.pieceId ?? string.Empty, out BlueprintPiece first) &&
                    byId.TryGetValue(joint.endpointB.pieceId ?? string.Empty, out BlueprintPiece second))
                {
                    blueprint.Joints.Add(new BlueprintJoint { PieceA = first, PieceB = second });
                }
            }

            return blueprint;
        }

        /// <summary>
        /// The same data <see cref="HeadlessLevelDataBuilder"/> makes from the
        /// finished asset, but on any thread. The search checks the two against
        /// each other by replaying every solution on the asset's own data.
        /// </summary>
        public HeadlessLevelData ToHeadlessData()
        {
            List<GridCoordinate> blocked = new List<GridCoordinate>();
            for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                if (Walls[x, y])
                    AddFineCells(blocked, new Vector2Int(x, y));
            }

            List<BlueprintPiece> keys = new List<BlueprintPiece>();
            foreach (BlueprintPiece piece in Pieces)
            {
                if (piece.Type == PieceSpecialBlockType.Key || piece.Type == PieceSpecialBlockType.Scissor)
                    keys.Add(piece);
            }

            List<HeadlessPieceData> pieces = new List<HeadlessPieceData>();
            for (int index = 0; index < Pieces.Count; index++)
                pieces.Add(CreatePiece(Pieces[index], index, keys));

            List<HeadlessJointData> joints = new List<HeadlessJointData>();
            for (int index = 0; index < Joints.Count; index++)
            {
                BlueprintJoint joint = Joints[index];
                joints.Add(new HeadlessJointData(
                    index,
                    Pieces.IndexOf(joint.PieceA),
                    Pieces.IndexOf(joint.PieceB),
                    ToFine(joint.BlockA),
                    ToFine(joint.BlockB)));
            }

            List<HeadlessRevealAreaData> boxes = new List<HeadlessRevealAreaData>();
            List<HeadlessRevealAreaData> elevators = new List<HeadlessRevealAreaData>();
            for (int index = 0; index < Areas.Count; index++)
                (Areas[index].IsBox ? boxes : elevators).Add(CreateArea(index, joints));

            return new HeadlessLevelData(
                Name, Columns, Rows, Subdivisions, blocked, pieces, joints, boxes, elevators,
                new List<HeadlessFrozenSectionData>(), keys.Count);
        }

        private static HeadlessPieceData CreatePiece(BlueprintPiece piece, int index, List<BlueprintPiece> keys)
        {
            List<GridCoordinate> cells = new List<GridCoordinate>();
            List<GridCoordinate> absolute = new List<GridCoordinate>();
            foreach (Vector2Int block in piece.Shape.Blocks)
            {
                AddFineCells(cells, block);
                AddFineCells(absolute, piece.Position + block);
            }

            int[] links = new int[piece.WaitsFor.Count];
            for (int link = 0; link < links.Length; link++)
                links[link] = keys.IndexOf(piece.WaitsFor[link]);
            return new HeadlessPieceData(
                piece.Shape.Name,
                piece.Area == OnBoard ? index : HeadlessPieceData.Hidden,
                ToFine(piece.Position),
                default,
                cells,
                absolute,
                piece.IceCount,
                piece.Type == PieceSpecialBlockType.Bomb ? Math.Max(1f, piece.BombSeconds) : 0f,
                keys.IndexOf(piece),
                links);
        }

        private HeadlessRevealAreaData CreateArea(int areaIndex, List<HeadlessJointData> joints)
        {
            BlueprintArea area = Areas[areaIndex];
            List<int> slots = new List<int>();
            for (int index = 0; index < Pieces.Count; index++)
            {
                if (Pieces[index].Area == areaIndex)
                    slots.Add(index);
            }

            int[] groups = new int[slots.Count];
            for (int index = 0; index < groups.Length; index++)
                groups[index] = index;
            foreach (HeadlessJointData joint in joints)
            {
                int entryA = slots.IndexOf(joint.SlotA);
                int entryB = slots.IndexOf(joint.SlotB);
                if (entryA < 0 || entryB < 0)
                    continue;

                int low = Math.Min(groups[entryA], groups[entryB]);
                int high = Math.Max(groups[entryA], groups[entryB]);
                for (int index = 0; index < groups.Length; index++)
                    groups[index] = groups[index] == high ? low : groups[index];
            }

            return new HeadlessRevealAreaData(
                area.IsBox ? "Box" : "Elevator",
                area.Origin.x * Subdivisions,
                area.Origin.y * Subdivisions,
                area.Size.x * Subdivisions,
                area.Size.y * Subdivisions,
                area.IsBox ? area.Target : 0,
                slots,
                groups);
        }

        private static void AddPieces(
            LevelBlueprint blueprint,
            List<PieceDefinition> source,
            int area,
            int subdivisions,
            Dictionary<string, BlueprintPiece> byId,
            List<PieceDefinition> definitions)
        {
            foreach (PieceDefinition definition in source)
            {
                if (!LevelBoardSnapshotBuilder.HasBlockCells(definition))
                    continue;

                HashSet<Vector2Int> blocks = new HashSet<Vector2Int>();
                foreach (PieceCellDefinition cell in definition.cells)
                {
                    Vector2Int fine = definition.origin + QuarterTurnUtility.Rotate(cell.localCell, definition.quarterTurns);
                    blocks.Add(new Vector2Int(FloorDivide(fine.x, subdivisions), FloorDivide(fine.y, subdivisions)));
                }

                BlueprintPiece piece = new BlueprintPiece
                {
                    Shape = BlockShape.FromBlocks(blocks, out Vector2Int position),
                    Position = position,
                    Area = area,
                    Type = definition.specialBlockType == PieceSpecialBlockType.Ice
                        ? PieceSpecialBlockType.Normal
                        : definition.specialBlockType,
                    IceCount = Mathf.Max(0, definition.frozenMoveCount),
                    BombSeconds = definition.bombTimerSeconds,
                    PaletteId = definition.paletteId ?? string.Empty
                };
                blueprint.Pieces.Add(piece);
                definitions.Add(definition);
                if (!string.IsNullOrEmpty(definition.pieceId))
                    byId[definition.pieceId] = piece;
            }
        }

        private static void AddAreas<T>(
            LevelBlueprint blueprint,
            List<T> areas,
            int subdivisions,
            Dictionary<string, BlueprintPiece> byId,
            List<PieceDefinition> definitions) where T : RevealAreaDefinition
        {
            foreach (T area in areas)
            {
                BoxRevealDefinition box = area as BoxRevealDefinition;
                blueprint.Areas.Add(new BlueprintArea
                {
                    IsBox = box != null,
                    Origin = new Vector2Int(FloorDivide(area.bounds.XMin, subdivisions), FloorDivide(area.bounds.YMin, subdivisions)),
                    Size = new Vector2Int(area.bounds.size.x / subdivisions, area.bounds.size.y / subdivisions),
                    Target = box != null ? box.targetShredCount : 0
                });
                AddPieces(blueprint, area.hiddenPieces, blueprint.Areas.Count - 1, subdivisions, byId, definitions);
            }
        }

        private static void AddLink(BlueprintPiece piece, Dictionary<string, BlueprintPiece> byId, string id)
        {
            if (!string.IsNullOrEmpty(id) && byId.TryGetValue(id, out BlueprintPiece opener))
                piece.WaitsFor.Add(opener);
        }

        private static void AddFineCells(List<GridCoordinate> cells, Vector2Int block)
        {
            for (int y = 0; y < Subdivisions; y++)
            for (int x = 0; x < Subdivisions; x++)
                cells.Add(new GridCoordinate(block.x * Subdivisions + x, block.y * Subdivisions + y));
        }

        private static GridCoordinate ToFine(Vector2Int block)
        {
            return new GridCoordinate(block.x * Subdivisions, block.y * Subdivisions);
        }

        private static int FloorDivide(int value, int divisor)
        {
            return value >= 0 ? value / divisor : -((divisor - 1 - value) / divisor);
        }
    }
}
