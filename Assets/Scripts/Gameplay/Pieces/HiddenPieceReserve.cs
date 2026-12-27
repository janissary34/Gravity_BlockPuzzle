using System.Collections;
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

        /// <summary>Builds one hidden piece in each step.</summary>
        public IEnumerator Prepare(GravityLevelDefinition level)
        {
            waiting.Clear();
            if (level == null)
                yield break;

            foreach (PieceDefinition definition in HiddenPieces(level))
            {
                if (!LevelBoardSnapshotBuilder.HasBlockCells(definition) || waiting.ContainsKey(definition))
                    continue;

                PuzzlePiece piece = RuntimePieceFactory.Create(level, definition, PuzzlePiece.UnassignedPieceId);
                piece.SuspendUntilReveal();
                waiting.Add(definition, piece);
                yield return null;
            }
        }

        /// <summary>
        /// Hands out the piece with its state brought up to date. A piece that
        /// was not prepared is built now.
        /// </summary>
        public PuzzlePiece Take(GravityLevelDefinition level, PieceDefinition definition, int pieceId)
        {
            if (waiting.TryGetValue(definition, out PuzzlePiece piece))
            {
                waiting.Remove(definition);
                if (piece != null)
                {
                    piece.ResumeForReveal(pieceId);
                    return piece;
                }
            }

            return RuntimePieceFactory.Create(level, definition, pieceId);
        }

        private static IEnumerable<PieceDefinition> HiddenPieces(GravityLevelDefinition level)
        {
            if (level.boxes != null)
            {
                for (int index = 0; index < level.boxes.Count; index++)
                {
                    if (level.boxes[index]?.hiddenPieces == null)
                        continue;
                    foreach (PieceDefinition definition in level.boxes[index].hiddenPieces)
                        yield return definition;
                }
            }

            if (level.elevators != null)
            {
                for (int index = 0; index < level.elevators.Count; index++)
                {
                    if (level.elevators[index]?.hiddenPieces == null)
                        continue;
                    foreach (PieceDefinition definition in level.elevators[index].hiddenPieces)
                        yield return definition;
                }
            }
        }
    }
}
