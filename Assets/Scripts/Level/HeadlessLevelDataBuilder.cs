using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle
{
    /// <summary>
    /// Converts an authored level into the engine-free data the solver runs on.
    /// Main thread only: it reads a ScriptableObject. It never changes the
    /// asset, so a batch scan leaves the project clean.
    /// </summary>
    public static class HeadlessLevelDataBuilder
    {
        private static readonly int[] NoLinks = new int[0];

        public static HeadlessLevelData Build(GravityLevelDefinition level)
        {
            if (level == null)
                throw new ArgumentNullException(nameof(level));

            return new Conversion(level).Run();
        }

        /// <summary>Working buffers of one conversion.</summary>
        private sealed class Conversion
        {
            private readonly GravityLevelDefinition level;
            private readonly List<HeadlessPieceData> pieces = new List<HeadlessPieceData>();
            private readonly List<HeadlessJointData> joints = new List<HeadlessJointData>();
            private readonly HashSet<int> resolvedJoints = new HashSet<int>();
            // Keys and Scissors are consumed independently, so their piece ids
            // get separate links even if an authored id is reused.
            private readonly Dictionary<string, int> keyLinkByPieceId =
                new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly Dictionary<string, int> scissorLinkByPieceId =
                new Dictionary<string, int>(StringComparer.Ordinal);
            private int linkCount;

            // Pieces of the container being converted (board, one Box or one
            // Elevator). Joints only ever connect pieces of one container.
            private readonly Dictionary<string, int> slotByPieceId =
                new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly Dictionary<string, PieceDefinition> definitionByPieceId =
                new Dictionary<string, PieceDefinition>(StringComparer.Ordinal);

            public Conversion(GravityLevelDefinition level)
            {
                this.level = level;
            }

            public HeadlessLevelData Run()
            {
                List<PieceDefinition> boardPieces = level.pieces != null
                    ? new List<PieceDefinition>(level.pieces)
                    : new List<PieceDefinition>();
                List<List<PieceDefinition>> boxContents = CollectBoxContents(boardPieces);

                for (int index = 0; index < boardPieces.Count; index++)
                    AddPiece(boardPieces[index], index);
                AddContainerJoints();

                List<HeadlessRevealAreaData> boxes = new List<HeadlessRevealAreaData>();
                for (int index = 0; index < boxContents.Count; index++)
                {
                    BoxRevealDefinition box = level.boxes[index];
                    if (HasValidBounds(box))
                        boxes.Add(CreateArea(box, boxContents[index], box.targetShredCount));
                }

                List<HeadlessRevealAreaData> elevators = new List<HeadlessRevealAreaData>();
                for (int index = 0; level.elevators != null && index < level.elevators.Count; index++)
                {
                    ElevatorRevealDefinition elevator = level.elevators[index];
                    if (HasValidBounds(elevator))
                        elevators.Add(CreateArea(elevator, elevator.hiddenPieces, 0));
                }

                return new HeadlessLevelData(
                    level.name,
                    level.boardColumns,
                    level.boardRows,
                    level.subdivisions,
                    CollectBlockedCells(),
                    pieces,
                    joints,
                    boxes,
                    elevators,
                    CollectFrozenSections(),
                    linkCount);
            }

            /// <summary>
            /// Mirrors <see cref="GravityLevelDefinition.LockUnlockedBoxes"/> on
            /// copies: an unlocked Box takes the board pieces inside its bounds.
            /// </summary>
            private List<List<PieceDefinition>> CollectBoxContents(List<PieceDefinition> boardPieces)
            {
                List<List<PieceDefinition>> contents = new List<List<PieceDefinition>>();
                for (int boxIndex = 0; level.boxes != null && boxIndex < level.boxes.Count; boxIndex++)
                {
                    BoxRevealDefinition box = level.boxes[boxIndex];
                    List<PieceDefinition> content = box != null && box.hiddenPieces != null
                        ? new List<PieceDefinition>(box.hiddenPieces)
                        : new List<PieceDefinition>();
                    contents.Add(content);
                    if (!HasValidBounds(box) || box.editorLocked)
                        continue;

                    int insertIndex = content.Count;
                    for (int index = boardPieces.Count - 1; index >= 0; index--)
                    {
                        if (!GravityLevelDefinition.IsPieceFullyInsideRevealArea(boardPieces[index], box.bounds))
                            continue;

                        content.Insert(insertIndex, boardPieces[index]);
                        boardPieces.RemoveAt(index);
                    }
                }

                return contents;
            }

            private HeadlessRevealAreaData CreateArea(
                RevealAreaDefinition area,
                List<PieceDefinition> content,
                int targetCount)
            {
                slotByPieceId.Clear();
                definitionByPieceId.Clear();
                List<int> slots = new List<int>();
                for (int index = 0; content != null && index < content.Count; index++)
                {
                    if (AddPiece(content[index], HeadlessPieceData.Hidden))
                        slots.Add(pieces.Count - 1);
                }

                int firstJoint = joints.Count;
                AddContainerJoints();
                RevealAreaBounds bounds = area.bounds;
                return new HeadlessRevealAreaData(
                    area.name,
                    bounds.XMin,
                    bounds.YMin,
                    bounds.XMaxExclusive - bounds.XMin,
                    bounds.YMaxExclusive - bounds.YMin,
                    targetCount,
                    slots,
                    LabelJointGroups(slots, firstJoint));
            }

            /// <summary>Labels each slot with the lowest content index of its joint component.</summary>
            private int[] LabelJointGroups(List<int> slots, int firstJoint)
            {
                int[] groups = new int[slots.Count];
                for (int index = 0; index < groups.Length; index++)
                    groups[index] = index;

                for (int jointIndex = firstJoint; jointIndex < joints.Count; jointIndex++)
                {
                    int groupA = groups[slots.IndexOf(joints[jointIndex].SlotA)];
                    int groupB = groups[slots.IndexOf(joints[jointIndex].SlotB)];
                    for (int index = 0; index < groups.Length; index++)
                    {
                        if (groups[index] == Math.Max(groupA, groupB))
                            groups[index] = Math.Min(groupA, groupB);
                    }
                }

                return groups;
            }

            private bool AddPiece(PieceDefinition definition, int boardPieceId)
            {
                if (!LevelBoardSnapshotBuilder.HasBlockCells(definition))
                    return false;

                // The snapshot builder owns authored footprint geometry.
                PieceModel footprint = LevelBoardSnapshotBuilder.CreatePieceModel(0, definition);
                List<GridCoordinate> blockCells = new List<GridCoordinate>(footprint.LocalCells.Count);
                for (int index = 0; index < definition.cells.Count; index++)
                {
                    if (definition.cells[index].type == PieceCellType.Block)
                        blockCells.Add(footprint.GetWorldCell(index));
                }

                if (!string.IsNullOrEmpty(definition.pieceId))
                {
                    slotByPieceId[definition.pieceId] = pieces.Count;
                    definitionByPieceId[definition.pieceId] = definition;
                }

                pieces.Add(new HeadlessPieceData(
                    definition.name,
                    boardPieceId,
                    footprint.Anchor,
                    footprint.PivotOffset,
                    footprint.LocalCells,
                    blockCells,
                    // PuzzlePiece.UsesIceCountdown: a count freezes every block type.
                    Math.Max(0, definition.frozenMoveCount),
                    definition.specialBlockType == PieceSpecialBlockType.Bomb ? definition.bombTimerSeconds : 0f,
                    ResolveReleasedLink(definition),
                    ResolveAwaitedLinks(definition)));
                return true;
            }

            private int ResolveReleasedLink(PieceDefinition definition)
            {
                switch (definition.specialBlockType)
                {
                    case PieceSpecialBlockType.Key:
                        return ResolveLink(keyLinkByPieceId, definition.pieceId);
                    case PieceSpecialBlockType.Scissor:
                        return ResolveLink(scissorLinkByPieceId, definition.pieceId);
                    default:
                        return HeadlessPieceData.NoLink;
                }
            }

            private IReadOnlyList<int> ResolveAwaitedLinks(PieceDefinition definition)
            {
                if (definition.specialBlockType == PieceSpecialBlockType.Lock)
                {
                    int link = ResolveLink(keyLinkByPieceId, definition.lockKeyPieceId);
                    return link != HeadlessPieceData.NoLink ? new[] { link } : NoLinks;
                }

                if (definition.specialBlockType != PieceSpecialBlockType.Rope ||
                    definition.ropeScissorPieceIds == null)
                {
                    return NoLinks;
                }

                List<int> links = new List<int>();
                for (int index = 0; index < definition.ropeScissorPieceIds.Count; index++)
                {
                    int link = ResolveLink(scissorLinkByPieceId, definition.ropeScissorPieceIds[index]);
                    if (link != HeadlessPieceData.NoLink && !links.Contains(link) &&
                        links.Count < PieceDefinition.MaxRopeScissorCount)
                    {
                        links.Add(link);
                    }
                }

                return links;
            }

            private int ResolveLink(Dictionary<string, int> linkByPieceId, string pieceId)
            {
                if (string.IsNullOrEmpty(pieceId))
                    return HeadlessPieceData.NoLink;

                if (!linkByPieceId.TryGetValue(pieceId, out int link))
                {
                    link = linkCount++;
                    linkByPieceId.Add(pieceId, link);
                }

                return link;
            }

            private void AddContainerJoints()
            {
                for (int index = 0; level.joints != null && index < level.joints.Count; index++)
                {
                    JointDefinition joint = level.joints[index];
                    if (joint == null || joint.endpointA == null || joint.endpointB == null ||
                        string.IsNullOrEmpty(joint.endpointA.pieceId) ||
                        string.IsNullOrEmpty(joint.endpointB.pieceId) ||
                        !slotByPieceId.TryGetValue(joint.endpointA.pieceId, out int slotA) ||
                        !slotByPieceId.TryGetValue(joint.endpointB.pieceId, out int slotB) ||
                        slotA == slotB ||
                        !LevelBoardSnapshotBuilder.TryResolveJointLocalBlock(
                            definitionByPieceId[joint.endpointA.pieceId],
                            joint.endpointA.localBlockOrigin,
                            out GridCoordinate blockA) ||
                        !LevelBoardSnapshotBuilder.TryResolveJointLocalBlock(
                            definitionByPieceId[joint.endpointB.pieceId],
                            joint.endpointB.localBlockOrigin,
                            out GridCoordinate blockB) ||
                        !resolvedJoints.Add(index))
                    {
                        continue;
                    }

                    joints.Add(new HeadlessJointData(index, slotA, slotB, blockA, blockB));
                }
            }

            private List<GridCoordinate> CollectBlockedCells()
            {
                List<GridCoordinate> cells = new List<GridCoordinate>();
                HashSet<GridCoordinate> seen = new HashSet<GridCoordinate>();
                LevelBoardSnapshotBuilder.VisitBlockedCells(level, (cell, source) =>
                {
                    bool insideBoard = cell.X >= 0 && cell.X < level.FineColumns &&
                                       cell.Y >= 0 && cell.Y < level.FineRows;
                    if (insideBoard && seen.Add(cell))
                        cells.Add(cell);
                });
                return cells;
            }

            private List<HeadlessFrozenSectionData> CollectFrozenSections()
            {
                List<HeadlessFrozenSectionData> sections = new List<HeadlessFrozenSectionData>();
                for (int index = 0; level.frozenShredderSections != null && index < level.frozenShredderSections.Count; index++)
                {
                    FrozenShredderSectionDefinition section = level.frozenShredderSections[index];
                    if (section == null || section.requiredPieceCount <= 0)
                        continue;

                    int start = Mathf.Clamp(section.startColumn, 0, level.boardColumns);
                    int end = Mathf.Clamp(section.EndColumnExclusive, 0, level.boardColumns);
                    if (end > start)
                        sections.Add(new HeadlessFrozenSectionData(start, end, section.requiredPieceCount));
                }

                return sections;
            }

            private static bool HasValidBounds(RevealAreaDefinition area)
            {
                return area != null && area.bounds.size.x > 0 && area.bounds.size.y > 0;
            }
        }
    }
}
