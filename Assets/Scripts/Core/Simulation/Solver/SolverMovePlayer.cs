using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Plays moves on a <see cref="SolverBoard"/> the way the game does: through
    /// the drag and release resolvers, one fine cell at a time, settling after
    /// every step and after the release. It shares none of the move generator's
    /// shortcuts, so it can confirm what a search found.
    /// </summary>
    public sealed class SolverMovePlayer
    {
        private readonly SolverBoard board;
        private readonly DragMoveResolver drag;
        private readonly ReleaseSnapResolver release;
        private readonly List<int> memberIds = new List<int>();
        private readonly List<GridGravityMove> moves = new List<GridGravityMove>();
        private DragSessionState session;
        private PieceModel held;

        public SolverMovePlayer(SolverBoard board)
        {
            this.board = board ?? throw new ArgumentNullException(nameof(board));
            drag = new DragMoveResolver(board.Simulator.Rules);
            release = new ReleaseSnapResolver(drag, board.Simulator.Rules);
        }

        /// <summary>Pieces that left during the last <see cref="TryPlay"/>, by piece slot.</summary>
        public List<int> ExitedSlots { get; } = new List<int>();

        private SimulationBoardState State => board.Simulator.State;
        private int Stride => board.Level.Subdivisions;

        /// <summary>Plays one move. False when the board did not allow every part of it.</summary>
        public bool TryPlay(SolverMove move)
        {
            ExitedSlots.Clear();
            if (!TryPickUp(move.PieceSlot))
                return false;

            for (int index = 0; index < move.Path.Count; index++)
            {
                if (!TryStep(move.Path[index]))
                    return false;
            }

            return held.Anchor.Equals(move.Target) && TryRelease();
        }

        public bool TryPickUp(int pieceSlot)
        {
            return TryFindPiece(pieceSlot) && board.Simulator.CanBeginDrag(held) && BeginSession();
        }

        /// <summary>
        /// Continues a drag on a restored board that was captured during it.
        /// The pick-up rule does not apply there: it was checked at the start.
        /// </summary>
        public bool TryResumeDrag(int pieceSlot)
        {
            return TryFindPiece(pieceSlot) && BeginSession();
        }

        private bool TryFindPiece(int pieceSlot)
        {
            held = null;
            IReadOnlyList<PieceModel> pieces = State.Snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                if (pieces[index].IsOnBoard && State.GetSlot(pieces[index].Id) == pieceSlot)
                    held = pieces[index];
            }

            return held != null;
        }

        private bool BeginSession()
        {
            HoldGroup();
            session = default;
            session.Begin(held.Id, held.Anchor, hasStartAnchor: true);
            return true;
        }

        /// <summary>Moves the held piece by one fine cell and lets the board react.</summary>
        public bool TryStep(GridCoordinate step)
        {
            GridCoordinate target = held.Anchor.Offset(step);
            drag.TryApplyDragDeltaFixed(
                State.Snapshot,
                State.Joints,
                Stride,
                held,
                step.X * DragSessionState.FixedScale,
                step.Y * DragSessionState.FixedScale,
                ref session,
                out bool committed);
            if (!committed || !held.Anchor.Equals(target))
                return false;

            drag.TryRecordCanonicalAnchor(State.Snapshot, State.Joints, Stride, held, held.Anchor, ref session);
            return TrySettle();
        }

        /// <summary>Lets go where the piece is. False when the snap would move it elsewhere.</summary>
        public bool TryRelease()
        {
            GridCoordinate target = held.Anchor;
            return release.TryCommitCanonicalSnapRelease(
                       State.Snapshot,
                       State.Joints,
                       Stride,
                       held,
                       target,
                       session,
                       out GridCoordinate committed) &&
                   committed.Equals(target) &&
                   TrySettle();
        }

        private void HoldGroup()
        {
            State.Joints.CollectGroupMembers(held.Id, memberIds);
            for (int index = 0; index < memberIds.Count; index++)
            {
                if (State.Snapshot.TryGetPiece(memberIds[index], out PieceModel member))
                    member.TrySetState(PieceState.Dragging);
            }
        }

        private bool TrySettle()
        {
            moves.Clear();
            List<MapExitEvent> exits = new List<MapExitEvent>();
            board.Simulator.Settle(moves, exits, out bool hitLimit);
            for (int index = 0; index < exits.Count; index++)
                ExitedSlots.Add(State.GetSlot(exits[index].PieceId));
            return !hitLimit;
        }
    }
}
