using System;
using System.Collections.Generic;
using System.Text;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// One scene-free play-through of a level. A drag is played as the game
    /// plays it: the board settles after every committed step, not only after
    /// the release.
    /// </summary>
    internal sealed class HeadlessRun
    {
        private readonly DragMoveResolver drag;
        private readonly ReleaseSnapResolver release;
        private readonly List<int> memberIds = new List<int>();
        private PieceModel held;
        private DragSessionState session;

        public HeadlessRun(GravityLevelDefinition level)
            : this(new HeadlessBoardSimulator(HeadlessLevelDataBuilder.Build(level)))
        {
        }

        public HeadlessRun(HeadlessBoardSimulator simulator)
        {
            Simulator = simulator;
            drag = new DragMoveResolver(Simulator.Rules);
            release = new ReleaseSnapResolver(drag, Simulator.Rules);
        }

        public HeadlessBoardSimulator Simulator { get; }
        public List<GridGravityMove> Moves { get; } = new List<GridGravityMove>();
        public List<MapExitEvent> Exits { get; } = new List<MapExitEvent>();
        private SimulationBoardState State => Simulator.State;

        public void Settle()
        {
            Simulator.Settle(Moves, Exits, out bool hitLimit);
            Assert.That(hitLimit, Is.False, $"{State.Level.Name}: the settle loop hit its limit.");
        }

        public string[] ExitOrder()
        {
            string[] names = new string[Exits.Count];
            for (int index = 0; index < names.Length; index++)
                names[index] = State.GetPieceData(Exits[index].PieceId).Name;
            return names;
        }

        public PieceModel Find(string name)
        {
            foreach (PieceModel piece in State.Snapshot.Pieces)
            {
                if (State.GetPieceData(piece.Id).Name == name)
                    return piece;
            }

            return null;
        }

        public PieceModel FindSlot(int slot)
        {
            foreach (PieceModel piece in State.Snapshot.Pieces)
            {
                if (State.GetSlot(piece.Id) == slot)
                    return piece;
            }

            return null;
        }

        /// <summary>Drags by fine cells and releases, without the settle that follows the release.</summary>
        public bool TryDrag(string name, int fineX, int fineY)
        {
            PieceModel piece = Find(name);
            return piece != null && TryDrag(piece, fineX, fineY);
        }

        public bool TryDrag(PieceModel piece, int fineX, int fineY)
        {
            GridCoordinate start = piece.Anchor;
            if (!TryBeginDrag(piece))
                return false;

            int steps = Math.Max(Math.Abs(fineX), Math.Abs(fineY));
            for (int step = 0; step < steps; step++)
                StepDrag(Math.Sign(fineX), Math.Sign(fineY));

            ReleaseDrag();
            return !piece.Anchor.Equals(start);
        }

        public bool TryBeginDrag(PieceModel piece)
        {
            if (!Simulator.CanBeginDrag(piece))
                return false;

            State.Joints.CollectGroupMembers(piece.Id, memberIds);
            foreach (int member in memberIds)
            {
                Assert.That(State.Snapshot.TryGetPiece(member, out PieceModel model), Is.True);
                Assert.That(model.TrySetState(PieceState.Dragging), Is.True);
            }

            held = piece;
            session = default;
            session.Begin(piece.Id, piece.Anchor, hasStartAnchor: true);
            return true;
        }

        /// <summary>Moves the held piece by one fine cell where the board allows it.</summary>
        public void StepDrag(int directionX, int directionY)
        {
            drag.TryApplyDragDeltaFixed(
                State.Snapshot,
                State.Joints,
                State.Level.Subdivisions,
                held,
                directionX * DragSessionState.FixedScale,
                directionY * DragSessionState.FixedScale,
                ref session,
                out bool committed);
            if (!committed)
                return;

            drag.TryRecordCanonicalAnchor(
                State.Snapshot, State.Joints, State.Level.Subdivisions, held, held.Anchor, ref session);
            Settle();
        }

        public void ReleaseDrag()
        {
            if (!release.TryCommitCanonicalSnapRelease(
                    State.Snapshot,
                    State.Joints,
                    State.Level.Subdivisions,
                    held,
                    held.Anchor,
                    session,
                    out _))
            {
                Assert.That(
                    release.TryRestoreDragEndFallback(
                        State.Snapshot, State.Joints, State.Level.Subdivisions, held, session, out _),
                    Is.Not.EqualTo(ReleaseFallbackOutcome.Failed),
                    $"{State.Level.Name}: piece {held.Id} could not be released.");
            }

            held = null;
        }

        /// <summary>Plays a fixed pseudo-random move script, checking the board after each move.</summary>
        public void PlayScript(string label, int moveCount)
        {
            Settle();
            HeadlessMoveScript script = new HeadlessMoveScript(17);
            for (int move = 0; move < moveCount; move++)
            {
                HeadlessMove next = script.Next(State.Snapshot, State.Level.Subdivisions);
                if (next.Piece.IsOnBoard && TryDrag(next.Piece, next.FineX, next.FineY))
                {
                    Settle();
                    AssertConsistent($"{label} move {move}");
                }
            }
        }

        public string Describe()
        {
            StringBuilder text = new StringBuilder();
            foreach (PieceModel piece in State.Snapshot.Pieces)
                text.Append($"{piece.Id}:{piece.State}@{piece.Anchor.X},{piece.Anchor.Y} ");
            foreach (MapExitEvent exit in Exits)
                text.Append($"x{exit.PieceId}");
            return text.ToString();
        }

        /// <summary>The grid and the piece models must describe the same board.</summary>
        public void AssertConsistent(string label)
        {
            int occupiedCells = 0;
            GravityBoardGrid grid = State.Snapshot.Grid;
            for (int y = 0; y < grid.Rows; y++)
            for (int x = 0; x < grid.Columns; x++)
            {
                if (grid.GetCellState(new GridCoordinate(x, y)) == GridCellState.Occupied)
                    occupiedCells++;
            }

            int modelCells = 0;
            foreach (PieceModel piece in State.Snapshot.Pieces)
            {
                if (!piece.IsOnBoard)
                    continue;

                Assert.That(piece.State, Is.EqualTo(PieceState.Placed), $"{label}: piece {piece.Id}");
                modelCells += piece.LocalCells.Count;
                for (int index = 0; index < piece.LocalCells.Count; index++)
                {
                    bool owned = grid.TryGetOccupantId(piece.GetWorldCell(index), out int occupant) && occupant == piece.Id;
                    if (!owned)
                        Assert.Fail($"{label}: piece {piece.Id} does not own its cells.");
                }
            }

            Assert.That(occupiedCells, Is.EqualTo(modelCells), $"{label}: ghost cells.");
        }
    }

    /// <summary>One straight drag, in fine cells.</summary>
    internal readonly struct HeadlessMove
    {
        public HeadlessMove(PieceModel piece, int fineX, int fineY)
        {
            Piece = piece;
            FineX = fineX;
            FineY = fineY;
        }

        public PieceModel Piece { get; }
        public int FineX { get; }
        public int FineY { get; }
    }

    /// <summary>Repeatable pseudo-random drags; the same seed always gives the same script.</summary>
    internal sealed class HeadlessMoveScript
    {
        private uint seed;

        public HeadlessMoveScript(uint seed)
        {
            this.seed = seed;
        }

        public HeadlessMove Next(LevelBoardSnapshot snapshot, int subdivisions)
        {
            seed = seed * 1664525 + 1013904223;
            PieceModel piece = snapshot.Pieces[(int)((seed >> 8) % (uint)snapshot.Pieces.Count)];
            int distance = (int)((seed >> 20) % 4 + 1) * subdivisions;
            int signed = (seed >> 18 & 1) == 0 ? distance : -distance;
            bool horizontal = (seed >> 19 & 1) == 0;
            return new HeadlessMove(piece, horizontal ? signed : 0, horizontal ? 0 : signed);
        }
    }
}
