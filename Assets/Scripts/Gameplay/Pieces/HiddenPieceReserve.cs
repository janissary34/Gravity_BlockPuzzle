using System.Collections.Generic;
using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Gameplay.Pieces
{
    /// <summary>
    /// Builds the hidden Box and Elevator pieces of a level behind the loading
    /// screen and keeps them switched off until their area opens. Building
    /// several pieces at once is too slow for a gameplay frame. A waiting piece
    /// has no id, is not in the grid and is not an active piece.
    /// </summary>
    public sealed class HiddenPieceReserve
    {
        private readonly Dictionary<PieceDefinition, PuzzlePiece> waiting =
            new Dictionary<PieceDefinition, PuzzlePiece>();

        public void Prepare(GravityLevelDefinition level)
        {
            waiting.Clear();
            if (level == null)
                return;

            if (level.boxes != null)
            {
                for (int index = 0; index < level.boxes.Count; index++)
                    Prepare(level, level.boxes[index]?.hiddenPieces);
            }

            if (level.elevators != null)
            {
                for (int index = 0; index < level.elevators.Count; index++)
                    Prepare(level, level.elevators[index]?.hiddenPieces);
            }
        }

        /// <summary>
        /// Hands out the piece with its state brought up to date. A piece that
        /// was not prepared, or whose Key or Scissor was used up meanwhile, is
        /// built now.
        /// </summary>
        public PuzzlePiece Take(GravityLevelDefinition level, PieceDefinition definition, int pieceId)
        {
            if (waiting.TryGetValue(definition, out PuzzlePiece piece))
            {
                waiting.Remove(definition);
                if (piece != null)
                {
                    if (piece.TryResumeForReveal(pieceId))
                        return piece;

                    piece.ReleaseInstance();
                }
            }

            return RuntimePieceFactory.Create(level, definition, pieceId);
        }

        private void Prepare(GravityLevelDefinition level, IReadOnlyList<PieceDefinition> definitions)
        {
            if (definitions == null)
                return;

            for (int index = 0; index < definitions.Count; index++)
            {
                PieceDefinition definition = definitions[index];
                if (!LevelBoardSnapshotBuilder.HasBlockCells(definition) || waiting.ContainsKey(definition))
                    continue;

                PuzzlePiece piece = RuntimePieceFactory.Create(level, definition, PuzzlePiece.UnassignedPieceId);
                piece.SuspendUntilReveal();
                waiting.Add(definition, piece);
            }
        }
    }
}
