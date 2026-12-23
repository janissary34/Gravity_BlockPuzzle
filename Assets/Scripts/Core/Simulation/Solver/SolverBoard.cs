using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// One reusable board that a search moves between <see cref="SolverState"/>s.
    /// Capturing is only valid at rest, after a settle that did not hit its limit.
    ///
    /// Layout: one word per piece slot, then one bit per Box and per Elevator
    /// (open or not). A piece word holds its status, whether it has left its
    /// closed Box, its place in the id order and its anchor. Hidden and exited
    /// pieces store nothing but the status.
    /// </summary>
    public sealed class SolverBoard
    {
        internal const uint Hidden = 0;
        internal const uint Exited = 1;
        internal const uint OnBoard = 2;

        /// <summary>In the player's hand: known to the board but on no cell.</summary>
        internal const uint Held = 3;

        private const uint StatusMask = 3;
        private const uint LeftBoxBit = 4;
        private const int OrderShift = 3;
        private const uint OrderMask = 0xFF;
        private const int AnchorXShift = 11;
        private const int AnchorYShift = 21;
        private const uint AnchorMask = 0x3FF;
        private const int AnchorBias = 256;
        private const int BitsPerWord = 32;
        private const int MaxPieces = (int)OrderMask + 1;
        private const int MaxFineSize = (int)AnchorMask + 1 - 2 * AnchorBias;

        private readonly SimulationBoardState.RestingPiece[] piecesByOrder;
        private readonly List<SimulationBoardState.RestingPiece> restingPieces =
            new List<SimulationBoardState.RestingPiece>();
        private readonly bool[] exitedSlots;
        private readonly bool[] leftBoxSlots;
        private readonly bool[] openBoxes;
        private readonly bool[] openElevators;

        public SolverBoard(HeadlessLevelData level)
        {
            Simulator = new HeadlessBoardSimulator(level);
            if (!CanRepresent(level))
                throw new ArgumentException($"{level.Name} is too large for the solver.", nameof(level));

            piecesByOrder = new SimulationBoardState.RestingPiece[level.Pieces.Count];
            exitedSlots = new bool[level.Pieces.Count];
            leftBoxSlots = new bool[level.Pieces.Count];
            openBoxes = new bool[level.Boxes.Count];
            openElevators = new bool[level.Elevators.Count];
        }

        public HeadlessBoardSimulator Simulator { get; }
        public HeadlessLevelData Level => Simulator.State.Level;

        public static bool CanRepresent(HeadlessLevelData level)
        {
            return level.Pieces.Count <= MaxPieces &&
                   level.FineColumns <= BitsPerWord * 2 &&
                   level.FineRows <= MaxFineSize;
        }

        public SolverState Capture()
        {
            SimulationBoardState board = Simulator.State;
            int slotCount = Level.Pieces.Count;
            uint[] words = new uint[slotCount + GetAreaWordCount()];
            for (int slot = 0; slot < slotCount; slot++)
                words[slot] = board.IsActivated(slot) ? Exited : Hidden;

            uint order = 0;
            IReadOnlyList<PieceModel> pieces = board.Snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PieceModel piece = pieces[index];
                if (!piece.IsOnBoard)
                    continue;

                int slot = board.GetSlot(piece.Id);
                words[slot] = OnBoard | order++ << OrderShift |
                    (board.RevealAreas.HasLeftClosedBox(slot) ? LeftBoxBit : 0);
                words[slot] = WithAnchor(words[slot], piece.Anchor);
            }

            for (int index = 0; index < openBoxes.Length; index++)
            {
                if (board.RevealAreas.IsBoxOpen(index))
                    SetAreaBit(words, index);
            }

            for (int index = 0; index < openElevators.Length; index++)
            {
                if (board.RevealAreas.IsElevatorOpen(index))
                    SetAreaBit(words, openBoxes.Length + index);
            }

            return new SolverState(words);
        }

        public void Restore(SolverState state)
        {
            uint[] words = state.Words;
            int pieceCount = 0;
            for (int slot = 0; slot < exitedSlots.Length; slot++)
            {
                uint status = GetStatus(words[slot]);
                exitedSlots[slot] = status == Exited;
                leftBoxSlots[slot] = (words[slot] & LeftBoxBit) != 0;
                if (status != OnBoard && status != Held)
                    continue;

                piecesByOrder[words[slot] >> OrderShift & OrderMask] =
                    new SimulationBoardState.RestingPiece(slot, GetAnchor(words[slot]), status == Held);
                pieceCount++;
            }

            restingPieces.Clear();
            for (int order = 0; order < pieceCount; order++)
                restingPieces.Add(piecesByOrder[order]);

            for (int index = 0; index < openBoxes.Length; index++)
                openBoxes[index] = GetAreaBit(words, index);
            for (int index = 0; index < openElevators.Length; index++)
                openElevators[index] = GetAreaBit(words, openBoxes.Length + index);

            Simulator.State.RestoreAtRest(restingPieces, exitedSlots);
            Simulator.State.RevealAreas.RestoreAtRest(openBoxes, openElevators, leftBoxSlots);
        }

        /// <summary>True when every piece has left and no area hides anything.</summary>
        public bool IsWon(SolverState state)
        {
            if (CountRemainingPieces(state) > 0)
                return false;

            for (int area = 0; area < openBoxes.Length + openElevators.Length; area++)
            {
                if (!GetAreaBit(state.Words, area))
                    return false;
            }

            return true;
        }

        /// <summary>Pieces still on the board or hidden.</summary>
        public int CountRemainingPieces(SolverState state)
        {
            int count = 0;
            for (int slot = 0; slot < exitedSlots.Length; slot++)
            {
                if (GetStatus(state.Words[slot]) != Exited)
                    count++;
            }

            return count;
        }

        internal static uint GetStatus(uint word)
        {
            return word & StatusMask;
        }

        internal static int GetOrder(uint word)
        {
            return (int)(word >> OrderShift & OrderMask);
        }

        internal static GridCoordinate GetAnchor(uint word)
        {
            return new GridCoordinate(
                (int)(word >> AnchorXShift & AnchorMask) - AnchorBias,
                (int)(word >> AnchorYShift & AnchorMask) - AnchorBias);
        }

        /// <summary>The word of the same piece resting on the board at another anchor.</summary>
        internal static uint PlaceAt(uint word, GridCoordinate anchor)
        {
            return WithAnchor(word & ~StatusMask | OnBoard, anchor);
        }

        /// <summary>The word of the same piece in the player's hand, wherever that is.</summary>
        internal static uint Lift(uint word)
        {
            return WithAnchor(word | Held, default);
        }

        private static uint WithAnchor(uint word, GridCoordinate anchor)
        {
            uint x = (uint)(anchor.X + AnchorBias);
            uint y = (uint)(anchor.Y + AnchorBias);
            if (x > AnchorMask || y > AnchorMask)
                throw new InvalidOperationException($"Anchor {anchor.X},{anchor.Y} does not fit a solver state.");

            return word & ((1u << AnchorXShift) - 1) | x << AnchorXShift | y << AnchorYShift;
        }

        private int GetAreaWordCount()
        {
            return (openBoxes.Length + openElevators.Length + BitsPerWord - 1) / BitsPerWord;
        }

        private void SetAreaBit(uint[] words, int area)
        {
            words[exitedSlots.Length + area / BitsPerWord] |= 1u << area % BitsPerWord;
        }

        private bool GetAreaBit(uint[] words, int area)
        {
            return (words[exitedSlots.Length + area / BitsPerWord] & 1u << area % BitsPerWord) != 0;
        }
    }
}
