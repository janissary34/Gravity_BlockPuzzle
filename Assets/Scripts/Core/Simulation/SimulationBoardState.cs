using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Mutable state of one scene-free board: the authoritative grid, its
    /// piece models and the live joints. The level description it was created
    /// from is shared and read-only.
    /// </summary>
    public sealed class SimulationBoardState
    {
        private const int NoSlot = -1;

        // Indexed by piece id.
        private readonly int[] slotByPieceId;

        // A Key or Scissor consumes its link the moment it leaves; the pieces
        // waiting on the board are released later, by ReleaseConsumedLinks.
        private readonly bool[] consumedLinks;
        private readonly bool[] releasedLinks;

        // Per slot, a bit for each awaited link that was already consumed when
        // the piece entered the board: such a lock or rope starts open.
        private readonly int[] linksOpenOnEntry;
        private readonly bool[] activatedSlots;

        // One cell list per slot, shared by every model of that slot: the
        // shape of a piece never changes here.
        private readonly List<GridCoordinate>[] localCellsBySlot;

        // Models kept from the last restore, so that a search does not build
        // new ones for every board it visits.
        private readonly PieceModel[] reusableModels;
        private readonly List<PieceJointGraph.Joint> jointBuffer = new List<PieceJointGraph.Joint>();
        private readonly List<PieceJointGraph.Joint> liveJointBuffer = new List<PieceJointGraph.Joint>();
        private readonly List<int> memberIdBuffer = new List<int>();
        private int registeredMemberCount;

        private SimulationBoardState(HeadlessLevelData level, LevelBoardSnapshot snapshot)
        {
            Level = level;
            Snapshot = snapshot;
            consumedLinks = new bool[level.LinkCount];
            releasedLinks = new bool[level.LinkCount];
            linksOpenOnEntry = new int[level.Pieces.Count];
            activatedSlots = new bool[level.Pieces.Count];
            localCellsBySlot = new List<GridCoordinate>[level.Pieces.Count];
            reusableModels = new PieceModel[level.Pieces.Count];
            int highestBoardId = -1;
            for (int slot = 0; slot < level.Pieces.Count; slot++)
            {
                localCellsBySlot[slot] = new List<GridCoordinate>(level.Pieces[slot].LocalCells);
                highestBoardId = Math.Max(highestBoardId, level.Pieces[slot].BoardPieceId);
            }

            slotByPieceId = new int[highestBoardId + 1 + level.Pieces.Count];
            for (int id = 0; id < slotByPieceId.Length; id++)
                slotByPieceId[id] = NoSlot;
            RevealAreas = new HeadlessRevealAreas(this);
        }

        public HeadlessLevelData Level { get; }
        public LevelBoardSnapshot Snapshot { get; }
        public PieceJointGraph Joints { get; } = new PieceJointGraph();
        public HeadlessRevealAreas RevealAreas { get; }

        /// <summary>Pieces that have left through the shredder so far.</summary>
        public int DestroyedPieceCount { get; internal set; }

        /// <summary>
        /// Places the opening board. Pieces that do not fit are kept as models
        /// and reported through <see cref="LevelBoardSnapshot.Issues"/>, as the
        /// runtime snapshot does.
        /// </summary>
        public static SimulationBoardState Create(HeadlessLevelData level)
        {
            if (level == null)
                throw new ArgumentNullException(nameof(level));

            GravityBoardGrid grid = new GravityBoardGrid(level.FineColumns, level.FineRows);
            for (int index = 0; index < level.BlockedCells.Count; index++)
                grid.SetBlocked(level.BlockedCells[index]);

            List<PieceModel> models = new List<PieceModel>(level.Pieces.Count);
            List<LevelBoardSnapshotIssue> issues = new List<LevelBoardSnapshotIssue>();
            SimulationBoardState state = new SimulationBoardState(
                level,
                new LevelBoardSnapshot(grid, models, issues));

            List<int> memberIds = new List<int>();
            for (int slot = 0; slot < level.Pieces.Count; slot++)
            {
                HeadlessPieceData piece = level.Pieces[slot];
                if (piece.BoardPieceId == HeadlessPieceData.Hidden)
                    continue;

                PieceModel model = state.CreateModel(slot, piece.BoardPieceId, piece.Anchor);
                if (!grid.TryPlace(model, out GridPlacementResult result))
                    issues.Add(new LevelBoardSnapshotIssue(model.Id, piece.Name, result));

                models.Add(model);
                memberIds.Add(model.Id);
                state.RegisterSlot(model.Id, slot);
            }

            state.Joints.Configure(memberIds, state.CollectBoardJoints());
            return state;
        }

        /// <summary>Authored data of a piece that has entered the board.</summary>
        public HeadlessPieceData GetPieceData(int pieceId)
        {
            return Level.Pieces[GetSlot(pieceId)];
        }

        /// <summary>Index in <see cref="HeadlessLevelData.Pieces"/> of a piece that has entered the board.</summary>
        public int GetSlot(int pieceId)
        {
            return slotByPieceId[pieceId];
        }

        /// <summary>True once the piece of this slot has entered the board.</summary>
        internal bool IsActivated(int slot)
        {
            return activatedSlots[slot];
        }

        private void RegisterSlot(int pieceId, int slot)
        {
            slotByPieceId[pieceId] = slot;
            activatedSlots[slot] = true;
            linksOpenOnEntry[slot] = 0;
            IReadOnlyList<int> links = Level.Pieces[slot].WaitsForLinks;
            for (int index = 0; index < links.Count; index++)
            {
                if (consumedLinks[links[index]])
                    linksOpenOnEntry[slot] |= 1 << index;
            }
        }

        /// <summary>True while ice, a lock or a rope keeps this piece from moving.</summary>
        public bool IsMovementLocked(int pieceId)
        {
            int slot = GetSlot(pieceId);
            HeadlessPieceData piece = Level.Pieces[slot];
            if (DestroyedPieceCount < piece.IceCount)
                return true;

            for (int index = 0; index < piece.WaitsForLinks.Count; index++)
            {
                bool openedOnEntry = (linksOpenOnEntry[slot] & 1 << index) != 0;
                if (!openedOnEntry && !releasedLinks[piece.WaitsForLinks[index]])
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Puts hidden pieces on the board as one batch, or none of them. Each
        /// takes the next free id in the given order, and joints with both ends
        /// in the batch come with them.
        /// </summary>
        internal bool TryActivateContent(IReadOnlyList<int> slots)
        {
            int firstPieceId = Snapshot.NextPieceId;
            for (int index = 0; index < slots.Count; index++)
            {
                PieceModel model = CreateModel(slots[index], firstPieceId + index, Level.Pieces[slots[index]].Anchor);
                if (!Snapshot.Grid.TryPlace(model))
                {
                    RemoveActivatedContent(firstPieceId, index);
                    return false;
                }

                Snapshot.TryRegisterPlacedPiece(model);
                RegisterSlot(model.Id, slots[index]);
            }

            for (int index = 0; index < slots.Count; index++)
                Joints.RegisterMember(firstPieceId + index);

            AddBatchJoints(slots, firstPieceId);
            return true;
        }

        private void AddBatchJoints(IReadOnlyList<int> slots, int firstPieceId)
        {
            for (int index = 0; index < Level.Joints.Count; index++)
            {
                HeadlessJointData joint = Level.Joints[index];
                int memberA = HeadlessPieceData.Hidden;
                int memberB = HeadlessPieceData.Hidden;
                for (int entry = 0; entry < slots.Count; entry++)
                {
                    if (slots[entry] == joint.SlotA)
                        memberA = firstPieceId + entry;
                    if (slots[entry] == joint.SlotB)
                        memberB = firstPieceId + entry;
                }

                if (memberA != HeadlessPieceData.Hidden && memberB != HeadlessPieceData.Hidden)
                    Joints.TryAddJoint(new PieceJointGraph.Joint(joint.Id, memberA, memberB, joint.BlockA, joint.BlockB));
            }
        }

        private void RemoveActivatedContent(int firstPieceId, int count)
        {
            for (int id = firstPieceId; id < firstPieceId + count; id++)
            {
                Snapshot.TryGetPiece(id, out PieceModel model);
                Snapshot.Grid.ClearPiece(model);
                Snapshot.TryRemoveRegisteredPiece(model);
                activatedSlots[GetSlot(id)] = false;
                slotByPieceId[id] = NoSlot;
            }
        }

        /// <summary>
        /// True while the shredder below this fine column is frozen. Every exit
        /// lowers every section, so the exit count alone decides it.
        /// </summary>
        public bool IsShredderFrozen(int fineColumn)
        {
            int column = fineColumn / Level.Subdivisions;
            for (int index = 0; index < Level.FrozenSections.Count; index++)
            {
                HeadlessFrozenSectionData section = Level.FrozenSections[index];
                if (DestroyedPieceCount < section.RequiredCount &&
                    column >= section.StartColumn && column < section.EndColumnExclusive)
                {
                    return true;
                }
            }

            return false;
        }

        internal void ConsumeLink(int link)
        {
            if (link != HeadlessPieceData.NoLink)
                consumedLinks[link] = true;
        }

        /// <summary>
        /// Lets every consumed Key and Scissor reach its Lock or Rope. Returns
        /// true when a new link was released, so the board must settle again.
        /// </summary>
        internal bool ReleaseConsumedLinks()
        {
            bool anyReleased = false;
            for (int link = 0; link < consumedLinks.Length; link++)
            {
                if (!consumedLinks[link] || releasedLinks[link])
                    continue;

                releasedLinks[link] = true;
                anyReleased = true;
            }

            return anyReleased;
        }

        private List<PieceJointGraph.Joint> CollectBoardJoints()
        {
            List<PieceJointGraph.Joint> joints = new List<PieceJointGraph.Joint>();
            for (int index = 0; index < Level.Joints.Count; index++)
            {
                HeadlessJointData joint = Level.Joints[index];
                int memberA = Level.Pieces[joint.SlotA].BoardPieceId;
                int memberB = Level.Pieces[joint.SlotB].BoardPieceId;
                if (memberA != HeadlessPieceData.Hidden && memberB != HeadlessPieceData.Hidden)
                    joints.Add(new PieceJointGraph.Joint(joint.Id, memberA, memberB, joint.BlockA, joint.BlockB));
            }

            return joints;
        }

        private PieceModel CreateModel(int slot, int pieceId, GridCoordinate anchor)
        {
            return new PieceModel(pieceId, anchor, Level.Pieces[slot].PivotOffset, localCellsBySlot[slot]);
        }

        /// <summary>
        /// Replaces the whole board with a resting one. Pieces get the ids
        /// 0, 1, 2... in list order, so only the order of ids survives, which is
        /// all the resolvers use them for. Exited pieces have no model any more.
        /// At rest every consumed link has been released and a joint lives
        /// exactly while both of its pieces are on the board, so exits decide
        /// both. A held piece gets a model but no cells. Pieces that are already
        /// in place are left alone, because boards of one search are alike.
        /// </summary>
        internal void RestoreAtRest(IReadOnlyList<RestingPiece> pieces, bool[] exitedSlots)
        {
            for (int index = 0; index < Snapshot.Pieces.Count; index++)
            {
                PieceModel model = Snapshot.Pieces[index];
                int slot = slotByPieceId[model.Id];
                slotByPieceId[model.Id] = NoSlot;
                reusableModels[slot] = model;
                if (model.IsOnBoard && !IsInPlace(model, slot, pieces))
                    Snapshot.Grid.ClearPiece(model);
            }

            Snapshot.ClearPieces();
            Array.Clear(consumedLinks, 0, consumedLinks.Length);
            Array.Clear(linksOpenOnEntry, 0, linksOpenOnEntry.Length);
            DestroyedPieceCount = 0;
            for (int slot = 0; slot < exitedSlots.Length; slot++)
            {
                activatedSlots[slot] = exitedSlots[slot];
                if (!exitedSlots[slot])
                    continue;

                DestroyedPieceCount++;
                ConsumeLink(Level.Pieces[slot].ReleasesLink);
            }

            Array.Copy(consumedLinks, releasedLinks, consumedLinks.Length);
            for (int id = 0; id < pieces.Count; id++)
                RestorePiece(id, pieces[id]);

            RestoreJoints(pieces.Count);
        }

        private static bool IsInPlace(PieceModel model, int slot, IReadOnlyList<RestingPiece> pieces)
        {
            return model.Id < pieces.Count &&
                   pieces[model.Id].Slot == slot &&
                   !pieces[model.Id].IsHeld &&
                   pieces[model.Id].Anchor.Equals(model.Anchor) &&
                   model.TrySetState(PieceState.Placed);
        }

        private void RestorePiece(int id, RestingPiece piece)
        {
            PieceModel model = reusableModels[piece.Slot];
            if (model == null || model.Id != id || !model.TrySetState(PieceState.Placed))
            {
                model = CreateModel(piece.Slot, id, piece.Anchor);
                model.MarkOffBoard();
                reusableModels[piece.Slot] = model;
            }

            // Only a piece that is already in place was left on the grid.
            bool isInPlace = model.IsOnBoard;
            model.SetAnchor(piece.Anchor);
            Snapshot.TryRegisterPlacedPiece(model);
            slotByPieceId[id] = piece.Slot;
            activatedSlots[piece.Slot] = true;
            if (piece.IsHeld)
                model.MarkOffBoard();
            else if (!isInPlace && !Snapshot.Grid.TryPlace(model))
                throw new InvalidOperationException($"{Level.Name}: piece slot {piece.Slot} does not fit the restored board.");
        }

        private void RestoreJoints(int pieceCount)
        {
            for (; registeredMemberCount < pieceCount; registeredMemberCount++)
                Joints.RegisterMember(registeredMemberCount);

            if (Level.Joints.Count == 0)
                return;

            jointBuffer.Clear();
            for (int index = 0; index < Level.Joints.Count; index++)
            {
                HeadlessJointData joint = Level.Joints[index];
                int memberA = FindPieceId(joint.SlotA, pieceCount);
                int memberB = FindPieceId(joint.SlotB, pieceCount);
                if (memberA != NoSlot && memberB != NoSlot)
                    jointBuffer.Add(new PieceJointGraph.Joint(joint.Id, memberA, memberB, joint.BlockA, joint.BlockB));
            }

            Joints.CollectJoints(liveJointBuffer);
            if (HaveSameEdges(jointBuffer, liveJointBuffer))
                return;

            memberIdBuffer.Clear();
            for (int id = 0; id < registeredMemberCount; id++)
                memberIdBuffer.Add(id);
            Joints.Configure(memberIdBuffer, jointBuffer);
        }

        private int FindPieceId(int slot, int pieceCount)
        {
            for (int id = 0; id < pieceCount; id++)
            {
                if (slotByPieceId[id] == slot)
                    return id;
            }

            return NoSlot;
        }

        private static bool HaveSameEdges(List<PieceJointGraph.Joint> first, List<PieceJointGraph.Joint> second)
        {
            if (first.Count != second.Count)
                return false;

            for (int index = 0; index < first.Count; index++)
            {
                if (first[index].Id != second[index].Id ||
                    first[index].MemberA != second[index].MemberA ||
                    first[index].MemberB != second[index].MemberB)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>One piece of a restored board, listed in id order.</summary>
        internal readonly struct RestingPiece
        {
            public RestingPiece(int slot, GridCoordinate anchor, bool isHeld)
            {
                Slot = slot;
                Anchor = anchor;
                IsHeld = isHeld;
            }

            public int Slot { get; }
            public GridCoordinate Anchor { get; }
            public bool IsHeld { get; }
        }
    }
}
