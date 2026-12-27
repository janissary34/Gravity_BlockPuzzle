using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Plays one level without a scene. The caller moves pieces with
    /// <see cref="DragMoveResolver"/> and <see cref="ReleaseSnapResolver"/>
    /// using <see cref="Rules"/> and calls <see cref="Settle"/> after every
    /// committed drag step and after the release, because the game resolves
    /// gravity while a piece is still held. The player is assumed to wait
    /// until everything has come to rest.
    /// </summary>
    public sealed class HeadlessBoardSimulator
    {
        private readonly BoardSimulationResolver resolver;
        private readonly List<int> groupMemberIds = new List<int>();

        public HeadlessBoardSimulator(HeadlessLevelData level)
        {
            State = SimulationBoardState.Create(level);
            Rules = new HeadlessBoardRuleQueries(State);
            resolver = new BoardSimulationResolver(Rules);
            State.RevealAreas.OpenZeroTargetBoxes();
        }

        public SimulationBoardState State { get; }
        public HeadlessBoardRuleQueries Rules { get; }

        /// <summary>True when the player may pick up this piece and everything joined to it.</summary>
        public bool CanBeginDrag(PieceModel piece)
        {
            if (piece == null)
                return false;

            State.Joints.CollectGroupMembers(piece.Id, groupMemberIds);
            for (int index = 0; index < groupMemberIds.Count; index++)
            {
                if (!State.Snapshot.TryGetPiece(groupMemberIds[index], out PieceModel member) ||
                    !Rules.CanBeginInteraction(member))
                {
                    return false;
                }
            }

            return groupMemberIds.Count > 0;
        }

        /// <summary>
        /// Runs the board until nothing moves any more, appending what happened
        /// in commit order. Between cascades it advances whatever the game ties
        /// to an animation, in a fixed order: opening elevators finish, cleared
        /// elevators start opening, and only then flying Keys and Scissors arrive.
        /// </summary>
        public void Settle(
            List<GridGravityMove> committedMoves,
            List<MapExitEvent> committedExits,
            out bool hitIterationLimit)
        {
            // The game re-evaluates finished Boxes and its elevators on every
            // occupancy change, before gravity: one can open while the player
            // still holds a piece.
            State.RevealAreas.RefreshLeftContent();
            State.RevealAreas.OpenFinishedBoxes();
            State.RevealAreas.OpenClearedElevators();
            do
            {
                resolver.ResolveToRest(
                    State.Snapshot,
                    State.Joints,
                    State.Level.Subdivisions,
                    committedMoves,
                    committedExits,
                    out hitIterationLimit);
            }
            while (!hitIterationLimit && AdvanceBetweenCascades());
        }

        private bool AdvanceBetweenCascades()
        {
            bool anyCounted = Rules.CountExits();
            State.RevealAreas.RefreshLeftContent();

            // Finish first: an elevator that starts opening now must stay in
            // its opening phase for the whole next cascade.
            bool anyFinished = State.RevealAreas.CompleteOpeningElevators();
            anyFinished |= State.RevealAreas.OpenFinishedBoxes();
            bool anyStarted = State.RevealAreas.OpenClearedElevators();
            return anyCounted || anyFinished || anyStarted || State.ReleaseConsumedLinks();
        }

        /// <summary>Win state of the board; time and bombs are reported separately.</summary>
        public BoardOutcome EvaluateOutcome()
        {
            return BoardOutcomeResolver.Evaluate(
                State.Snapshot,
                hasPendingRevealContent: State.RevealAreas.HasPendingContent,
                undefusedBombRemoved: false,
                bombExpired: false,
                hasTimeLimit: false,
                timeRemaining: 0f,
                areVisualBodiesSettled: true);
        }
    }
}
