using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// Plays one level without a scene. The caller moves pieces with
    /// <see cref="DragMoveResolver"/> and <see cref="ReleaseSnapResolver"/>
    /// using <see cref="Rules"/>, then calls <see cref="Settle"/>. The player
    /// is assumed to wait until everything has come to rest.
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
        /// Runs gravity and map exits until nothing moves any more, appending
        /// what happened in commit order. Locks and ropes open between
        /// cascades: the game opens them when a flying Key or Scissor arrives,
        /// which is modelled as "after the board has come to rest".
        /// </summary>
        public void Settle(
            List<GridGravityMove> committedMoves,
            List<MapExitEvent> committedExits,
            out bool hitIterationLimit)
        {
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
            while (!hitIterationLimit && State.ReleaseConsumedLinks());
        }

        /// <summary>Win state of the board; time and bombs are reported separately.</summary>
        public BoardOutcome EvaluateOutcome()
        {
            return BoardOutcomeResolver.Evaluate(
                State.Snapshot,
                hasPendingRevealContent: State.HasPendingRevealContent,
                undefusedBombRemoved: false,
                bombExpired: false,
                hasTimeLimit: false,
                timeRemaining: 0f,
                areVisualBodiesSettled: true);
        }
    }
}
