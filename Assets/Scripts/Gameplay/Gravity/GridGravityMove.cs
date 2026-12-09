using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Gameplay.Gravity
{
    /// <summary>
    /// One committed gravity move of a piece anchor, from its resting cell to
    /// its landing cell. Presentation plays it; the grid already holds the target.
    /// </summary>
    public readonly struct GridGravityMove
    {
        public int PieceId { get; }
        public GridCoordinate FromAnchor { get; }
        public GridCoordinate ToAnchor { get; }

        public GridGravityMove(
            int pieceId,
            GridCoordinate fromAnchor,
            GridCoordinate toAnchor)
        {
            PieceId = pieceId;
            FromAnchor = fromAnchor;
            ToAnchor = toAnchor;
        }
    }
}
