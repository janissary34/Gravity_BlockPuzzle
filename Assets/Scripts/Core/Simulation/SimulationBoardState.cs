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
        private readonly Dictionary<int, int> slotByPieceId = new Dictionary<int, int>();

        // A Key or Scissor consumes its link the moment it leaves; the pieces
        // waiting on the board are released later, by ReleaseConsumedLinks.
        private readonly bool[] consumedLinks;
        private readonly bool[] releasedLinks;

        private SimulationBoardState(HeadlessLevelData level, LevelBoardSnapshot snapshot)
        {
            Level = level;
            Snapshot = snapshot;
            consumedLinks = new bool[level.LinkCount];
            releasedLinks = new bool[level.LinkCount];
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

                PieceModel model = CreateModel(piece, piece.BoardPieceId);
                if (!grid.TryPlace(model, out GridPlacementResult result))
                    issues.Add(new LevelBoardSnapshotIssue(model.Id, piece.Name, result));

                models.Add(model);
                memberIds.Add(model.Id);
                state.slotByPieceId.Add(model.Id, slot);
            }

            state.Joints.Configure(memberIds, state.CollectBoardJoints());
            return state;
        }

        /// <summary>Authored data of a piece that has entered the board.</summary>
        public HeadlessPieceData GetPieceData(int pieceId)
        {
            return Level.Pieces[slotByPieceId[pieceId]];
        }

        /// <summary>True while ice, a lock or a rope keeps this piece from moving.</summary>
        public bool IsMovementLocked(int pieceId)
        {
            HeadlessPieceData piece = GetPieceData(pieceId);
            if (DestroyedPieceCount < piece.IceCount)
                return true;

            for (int index = 0; index < piece.WaitsForLinks.Count; index++)
            {
                if (!releasedLinks[piece.WaitsForLinks[index]])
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
                PieceModel model = CreateModel(Level.Pieces[slots[index]], firstPieceId + index);
                if (!Snapshot.Grid.TryPlace(model))
                {
                    RemoveActivatedContent(firstPieceId, index);
                    return false;
                }

                Snapshot.TryRegisterPlacedPiece(model);
                slotByPieceId.Add(model.Id, slots[index]);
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
                slotByPieceId.Remove(id);
            }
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

        private static PieceModel CreateModel(HeadlessPieceData piece, int pieceId)
        {
            return new PieceModel(
                pieceId,
                piece.Anchor,
                piece.PivotOffset,
                new List<GridCoordinate>(piece.LocalCells));
        }
    }
}
