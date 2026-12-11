using GravityPuzzle.Core.Grid;

namespace GravityPuzzle.Core.Simulation
{
    /// <summary>
    /// One committed map-exit admission from the board grid. Its cells are
    /// cleared from the grid and destruction counters are updated immediately;
    /// presentation plays any preceding fall moves followed by freefall/feed.
    /// </summary>
    public readonly struct MapExitEvent
    {
        public int PieceId { get; }
        public GridCoordinate ExitAnchor { get; }
        public int LowestExitCellY { get; }

        public MapExitEvent(
            int pieceId,
            GridCoordinate exitAnchor,
            int lowestExitCellY)
        {
            PieceId = pieceId;
            ExitAnchor = exitAnchor;
            LowestExitCellY = lowestExitCellY;
        }
    }
}
