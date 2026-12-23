using System.Collections.Generic;
using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Immutable, engine-free description of one authored level. Every
    /// simulated state of the level shares one instance and never copies it.
    /// Pieces are addressed by slot (index in <see cref="Pieces"/>): board
    /// pieces first, then Box content, then Elevator content.
    /// </summary>
    public sealed class HeadlessLevelData
    {
        public HeadlessLevelData(
            string name,
            int boardColumns,
            int boardRows,
            int subdivisions,
            IReadOnlyList<GridCoordinate> blockedCells,
            IReadOnlyList<HeadlessPieceData> pieces,
            IReadOnlyList<HeadlessJointData> joints,
            IReadOnlyList<HeadlessRevealAreaData> boxes,
            IReadOnlyList<HeadlessRevealAreaData> elevators,
            IReadOnlyList<HeadlessFrozenSectionData> frozenSections,
            int linkCount)
        {
            Name = name;
            BoardColumns = boardColumns;
            BoardRows = boardRows;
            Subdivisions = subdivisions;
            BlockedCells = blockedCells;
            Pieces = pieces;
            Joints = joints;
            Boxes = boxes;
            Elevators = elevators;
            FrozenSections = frozenSections;
            LinkCount = linkCount;
        }

        public string Name { get; }
        public int BoardColumns { get; }
        public int BoardRows { get; }
        public int Subdivisions { get; }
        public int FineColumns => BoardColumns * Subdivisions;
        public int FineRows => BoardRows * Subdivisions;

        /// <summary>Permanently blocked fine cells inside the board, without repeats.</summary>
        public IReadOnlyList<GridCoordinate> BlockedCells { get; }
        public IReadOnlyList<HeadlessPieceData> Pieces { get; }
        public IReadOnlyList<HeadlessJointData> Joints { get; }
        public IReadOnlyList<HeadlessRevealAreaData> Boxes { get; }
        public IReadOnlyList<HeadlessRevealAreaData> Elevators { get; }
        public IReadOnlyList<HeadlessFrozenSectionData> FrozenSections { get; }

        /// <summary>Number of distinct Key and Scissor link indices used by the pieces.</summary>
        public int LinkCount { get; }
    }

    public sealed class HeadlessPieceData
    {
        /// <summary><see cref="BoardPieceId"/> of content that waits in a reveal area.</summary>
        public const int Hidden = -1;
        public const int NoLink = -1;

        public HeadlessPieceData(
            string name,
            int boardPieceId,
            GridCoordinate anchor,
            GridCoordinate pivotOffset,
            IReadOnlyList<GridCoordinate> localCells,
            IReadOnlyList<GridCoordinate> authoredBlockCells,
            int iceCount,
            float bombSeconds,
            int keyLink,
            int lockKeyLink,
            int scissorLink,
            IReadOnlyList<int> ropeScissorLinks)
        {
            Name = name;
            BoardPieceId = boardPieceId;
            Anchor = anchor;
            PivotOffset = pivotOffset;
            LocalCells = localCells;
            AuthoredBlockCells = authoredBlockCells;
            IceCount = iceCount;
            BombSeconds = bombSeconds;
            KeyLink = keyLink;
            LockKeyLink = lockKeyLink;
            ScissorLink = scissorLink;
            RopeScissorLinks = ropeScissorLinks;
        }

        public string Name { get; }

        /// <summary>
        /// Piece id at level start, or <see cref="Hidden"/>. Hidden content
        /// takes the next free id when it enters the board, so a slot must
        /// never stand in for an id: ids break ties in the resolvers.
        /// </summary>
        public int BoardPieceId { get; }
        public GridCoordinate Anchor { get; }
        public GridCoordinate PivotOffset { get; }
        public IReadOnlyList<GridCoordinate> LocalCells { get; }

        /// <summary>Authored board coordinates of the solid cells (hooks excluded).</summary>
        public IReadOnlyList<GridCoordinate> AuthoredBlockCells { get; }

        /// <summary>Destroyed pieces needed to thaw; 0 when the piece has no ice.</summary>
        public int IceCount { get; }

        /// <summary>Bomb countdown for reporting; 0 when the piece is not a bomb.</summary>
        public float BombSeconds { get; }

        /// <summary>Link this Key releases, or <see cref="NoLink"/>.</summary>
        public int KeyLink { get; }

        /// <summary>Link this Lock waits for, or <see cref="NoLink"/>.</summary>
        public int LockKeyLink { get; }

        /// <summary>Link this Scissor cuts, or <see cref="NoLink"/>.</summary>
        public int ScissorLink { get; }

        /// <summary>Links that must all be cut before this Rope piece is free.</summary>
        public IReadOnlyList<int> RopeScissorLinks { get; }
    }

    /// <summary>Joint between two pieces that enter the board together.</summary>
    public readonly struct HeadlessJointData
    {
        public HeadlessJointData(int id, int slotA, int slotB, GridCoordinate blockA, GridCoordinate blockB)
        {
            Id = id;
            SlotA = slotA;
            SlotB = slotB;
            BlockA = blockA;
            BlockB = blockB;
        }

        /// <summary>Authored list index, as used by the runtime joint graph.</summary>
        public int Id { get; }
        public int SlotA { get; }
        public int SlotB { get; }
        public GridCoordinate BlockA { get; }
        public GridCoordinate BlockB { get; }
    }

    /// <summary>A Box or an Elevator: bounds in fine cells plus its hidden content.</summary>
    public sealed class HeadlessRevealAreaData
    {
        public HeadlessRevealAreaData(
            string name,
            int xMin,
            int yMin,
            int width,
            int height,
            int targetCount,
            IReadOnlyList<int> contentSlots,
            IReadOnlyList<int> contentJointGroups)
        {
            Name = name;
            XMin = xMin;
            YMin = yMin;
            Width = width;
            Height = height;
            TargetCount = targetCount;
            ContentSlots = contentSlots;
            ContentJointGroups = contentJointGroups;
        }

        public string Name { get; }
        public int XMin { get; }
        public int YMin { get; }
        public int Width { get; }
        public int Height { get; }

        /// <summary>Pieces to remove before a Box opens. Unused by Elevators.</summary>
        public int TargetCount { get; }
        public IReadOnlyList<int> ContentSlots { get; }

        /// <summary>
        /// Combined-block label of each content entry. Entries that share a
        /// label enter the board together or not at all.
        /// </summary>
        public IReadOnlyList<int> ContentJointGroups { get; }

        public bool Contains(GridCoordinate cell)
        {
            return cell.X >= XMin && cell.X < XMin + Width &&
                   cell.Y >= YMin && cell.Y < YMin + Height;
        }
    }

    /// <summary>Coarse board columns whose shredder starts frozen.</summary>
    public readonly struct HeadlessFrozenSectionData
    {
        public HeadlessFrozenSectionData(int startColumn, int endColumnExclusive, int requiredCount)
        {
            StartColumn = startColumn;
            EndColumnExclusive = endColumnExclusive;
            RequiredCount = requiredCount;
        }

        public int StartColumn { get; }
        public int EndColumnExclusive { get; }
        public int RequiredCount { get; }
    }
}
