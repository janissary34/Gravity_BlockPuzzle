using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle
{
    /// <summary>
    /// Author-selected challenge label for the active level. This is presentation
    /// metadata; it does not alter board rules or gameplay tuning by itself.
    /// </summary>
    public enum LevelDifficulty
    {
        Normal,
        Hard,
        VeryHard
    }

    public static class LevelDifficultyExtensions
    {
        public static bool ShowsDifficultyTag(this LevelDifficulty difficulty)
        {
            return difficulty == LevelDifficulty.Hard || difficulty == LevelDifficulty.VeryHard;
        }
    }

    public static class GravityGridMetrics
    {
        public const int FineCellsPerGridCell = 4;
        public const float BoardViewportWidth = .88f;
        public const float BoardViewportHeight = .70f;
        public const float ReferencePortraitWidth = 375f;
        public const float ReferencePortraitHeight = 812f;
        public const float MinimumTouchTargetPoints = 44f;
        // Normal board colliders exist for selection and are not gameplay
        // movement geometry. Shredder handoff restores full geometry.
        public const float RestingPieceCollisionSkinInCells = .005f;

        public static float EstimatedCellSizeInPoints(int columns, int rows)
        {
            float widthLimited = ReferencePortraitWidth * BoardViewportWidth / Mathf.Max(1, columns);
            float heightLimited = ReferencePortraitHeight * BoardViewportHeight / Mathf.Max(1, rows);
            return Mathf.Min(widthLimited, heightLimited);
        }

        public static float CameraSize(
            int columns,
            int rows,
            float aspect,
            float safeWidthFraction = 1f,
            float safeHeightFraction = 1f)
        {
            return CameraSize(
                columns,
                rows,
                aspect,
                safeWidthFraction,
                safeHeightFraction,
                BoardViewportWidth,
                BoardViewportHeight);
        }

        public static float CameraSize(
            int columns,
            int rows,
            float aspect,
            float safeWidthFraction,
            float safeHeightFraction,
            float viewportWidth,
            float viewportHeight)
        {
            float widthLimited = columns * .5f /
                                 (Mathf.Max(.25f, aspect) * Mathf.Clamp(viewportWidth, .1f, 1f) *
                                  Mathf.Clamp(safeWidthFraction, .5f, 1f));
            float heightLimited = rows * .5f /
                                  (Mathf.Clamp(viewportHeight, .1f, 1f) *
                                   Mathf.Clamp(safeHeightFraction, .5f, 1f));
            return Mathf.Max(widthLimited, heightLimited);
        }

        /// <summary>
        /// Computes an orthographic camera size that fits both the board width
        /// (with its presentation margin) and the full vertical board+shredder
        /// span inside the viewport band between top HUD and bottom Booster UI.
        /// </summary>
        public static float FramedCameraSize(
            float columns,
            float framedHeight,
            float aspect,
            float safeWidthFraction,
            float safeHeightFraction,
            float viewportWidth,
            float horizontalMarginMultiplier,
            float topViewportInset,
            float bottomViewportInset,
            float frameSideAllowance = 0f)
        {
            float clampedSafeWidth = Mathf.Clamp(safeWidthFraction, .5f, 1f);
            float clampedSafeHeight = Mathf.Clamp(safeHeightFraction, .5f, 1f);
            float clampedAspect = Mathf.Max(.25f, aspect);
            float marginMultiplier = Mathf.Max(1f, horizontalMarginMultiplier);
            float widthLimited = frameSideAllowance > 0f
                ? (columns + frameSideAllowance * 2f) * .5f /
                  (clampedAspect * clampedSafeWidth) *
                  marginMultiplier
                : columns * .5f /
                  (clampedAspect * Mathf.Clamp(viewportWidth, .1f, 1f) *
                   clampedSafeWidth) *
                  marginMultiplier;
            float clampedTop = Mathf.Clamp(topViewportInset, .05f, .45f);
            float clampedBottom = Mathf.Clamp(bottomViewportInset, .05f, .45f);
            float usableVerticalBand = Mathf.Max(.1f, 1f - clampedTop - clampedBottom);
            float heightLimited = Mathf.Max(.001f, framedHeight) * .5f /
                                  (usableVerticalBand * clampedSafeHeight);
            return Mathf.Max(widthLimited, heightLimited);
        }

        /// <summary>
        /// Vertically centers the world-space interval [framedBottom, framedTop]
        /// inside the normalized viewport safe band [bottomViewportInset, 1 - topViewportInset].
        /// </summary>
        public static float CenteredCameraVerticalPosition(
            float framedTop,
            float framedBottom,
            float cameraSize,
            float topViewportInset,
            float bottomViewportInset)
        {
            float safeTop = 1f - Mathf.Clamp(topViewportInset, .05f, .45f);
            float safeBottom = Mathf.Clamp(bottomViewportInset, .05f, .45f);
            float safeMid = (safeTop + safeBottom) * .5f;
            float framedMid = (framedTop + framedBottom) * .5f;
            return framedMid - (safeMid - .5f) * cameraSize * 2f;
        }

        /// <summary>
        /// Counts contiguous coarse rows at the bottom of the board (y = 0, 1, ...)
        /// that contain no authored gameplay content or map cut-outs. Used only to
        /// avoid stacking empty authored bottom rows on top of the shredder drop gap.
        /// </summary>
        public static int CountOpenEmptyBottomRows(GravityLevelDefinition level)
        {
            if (level == null || level.boardRows <= 0)
                return 0;

            int subdivisions = Mathf.Max(1, level.subdivisions);
            int lowestOccupiedRow = level.boardRows;
            bool hasAnyContent = false;

            if (level.obstacles != null)
            {
                for (int index = 0; index < level.obstacles.Count; index++)
                {
                    ObstacleDefinition obstacle = level.obstacles[index];
                    if (obstacle == null)
                        continue;

                    hasAnyContent = true;
                    int minRow;
                    if (obstacle.usesGridCells)
                    {
                        minRow = obstacle.gridCell.y;
                    }
                    else
                    {
                        int fineHeight = obstacle.quarterTurns % 2 == 0
                            ? obstacle.sizeInFineCells.y
                            : obstacle.sizeInFineCells.x;
                        int bottomFineY = obstacle.centreCell.y - fineHeight / 2;
                        minRow = Mathf.FloorToInt((float)bottomFineY / subdivisions);
                    }

                    if (minRow < lowestOccupiedRow)
                        lowestOccupiedRow = minRow;
                }
            }

            ConsiderPieceListBottomRow(level.pieces, subdivisions, ref lowestOccupiedRow, ref hasAnyContent);

            if (level.boxes != null)
            {
                for (int index = 0; index < level.boxes.Count; index++)
                {
                    BoxRevealDefinition box = level.boxes[index];
                    if (box == null)
                        continue;

                    hasAnyContent = true;
                    int minRow = Mathf.FloorToInt((float)box.bounds.origin.y / subdivisions);
                    if (minRow < lowestOccupiedRow)
                        lowestOccupiedRow = minRow;
                    ConsiderPieceListBottomRow(box.hiddenPieces, subdivisions, ref lowestOccupiedRow, ref hasAnyContent);
                }
            }

            if (level.elevators != null)
            {
                for (int index = 0; index < level.elevators.Count; index++)
                {
                    ElevatorRevealDefinition elevator = level.elevators[index];
                    if (elevator == null)
                        continue;

                    hasAnyContent = true;
                    int minRow = Mathf.FloorToInt((float)elevator.bounds.origin.y / subdivisions);
                    if (minRow < lowestOccupiedRow)
                        lowestOccupiedRow = minRow;
                    ConsiderPieceListBottomRow(elevator.hiddenPieces, subdivisions, ref lowestOccupiedRow, ref hasAnyContent);
                }
            }

            if (level.pins != null)
            {
                for (int index = 0; index < level.pins.Count; index++)
                {
                    PinDefinition pin = level.pins[index];
                    if (pin == null)
                        continue;

                    hasAnyContent = true;
                    int minRow = Mathf.FloorToInt((float)pin.cell.y / subdivisions);
                    if (minRow < lowestOccupiedRow)
                        lowestOccupiedRow = minRow;
                }
            }

            if (level.inactiveBoardCells != null)
            {
                for (int index = 0; index < level.inactiveBoardCells.Count; index++)
                {
                    int minRow = level.inactiveBoardCells[index].y;
                    if (minRow < lowestOccupiedRow)
                        lowestOccupiedRow = minRow;
                }
            }

            if (level.inactiveFineCells != null)
            {
                for (int index = 0; index < level.inactiveFineCells.Count; index++)
                {
                    int minRow = Mathf.FloorToInt((float)level.inactiveFineCells[index].y / subdivisions);
                    if (minRow < lowestOccupiedRow)
                        lowestOccupiedRow = minRow;
                }
            }

            if (!hasAnyContent)
                return 0;

            return Mathf.Clamp(lowestOccupiedRow, 0, level.boardRows);
        }

        /// <summary>
        /// Computes the world-space distance between the board bottom (-halfHeight)
        /// and the shredder top mouth. Compensates for trailing empty authored bottom
        /// rows while always preserving at least <paramref name="handoffDistanceBelowMap"/>
        /// clearance below the authoritative grid bottom.
        /// </summary>
        public static float EffectiveShredderDropBelowBoard(
            GravityLevelDefinition level,
            float handoffDistanceBelowMap,
            float freefallDistanceBelowHandoff)
        {
            float minClearance = Mathf.Max(0f, handoffDistanceBelowMap);
            float configuredTotalDrop = minClearance + Mathf.Max(0f, freefallDistanceBelowHandoff);
            int openEmptyBottomRows = CountOpenEmptyBottomRows(level);
            return Mathf.Max(minClearance, configuredTotalDrop - openEmptyBottomRows);
        }

        private static void ConsiderPieceListBottomRow(
            List<PieceDefinition> pieces,
            int subdivisions,
            ref int lowestOccupiedRow,
            ref bool hasAnyContent)
        {
            if (pieces == null)
                return;

            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                PieceDefinition piece = pieces[pieceIndex];
                if (piece == null || piece.cells == null || piece.cells.Count == 0)
                    continue;

                hasAnyContent = true;
                for (int cellIndex = 0; cellIndex < piece.cells.Count; cellIndex++)
                {
                    Vector2Int rotated = QuarterTurnUtility.Rotate(
                        piece.cells[cellIndex].localCell,
                        piece.quarterTurns);
                    int worldFineY = piece.origin.y + rotated.y;
                    int minRow = Mathf.FloorToInt((float)worldFineY / subdivisions);
                    if (minRow < lowestOccupiedRow)
                        lowestOccupiedRow = minRow;
                }
            }
        }
    }

    [CreateAssetMenu(fileName = "GravityLevel", menuName = "Gravity Puzzle/Level")]
    public sealed class GravityLevelDefinition : ScriptableObject
    {
        public string levelName = "New Level";
        [Tooltip("Challenge label shown by the level UI. Normal is presented by the Easy UI indicator.")]
        public LevelDifficulty difficulty = LevelDifficulty.Normal;
        [Tooltip("Time limit in seconds. Set to 0 for unlimited time.")]
        [Min(0f)] public float timeLimit = 60f;
        [Min(3)] public int boardColumns = 5;
        [Min(3)] public int boardRows = 7;
        [Range(2, 8)] public int subdivisions = 4;
        public Color backgroundColor = new Color(.06f, .07f, .14f);

        [Header("Board Frame")]
        [Tooltip("Colour used by this level's outside board frame.")]
        public Color frameColor = new Color(.16f, .18f, .32f);
        [Range(.05f, 1f)]
        [Tooltip("Outside wall thickness in authored board-block units.")]
        public float frameThickness = .5f;

        [Min(.1f)] public float gravityScale = 1.5f;

        [Header("Level Reward")]
        [Tooltip("Coin amount displayed on the Win Panel when this level is completed.")]
        [Min(0)] public int coinAmount = 40;

        [Header("Boosters")]
        [Tooltip("Rocket Booster uses available in this level. Set to 0 to hide the Rocket Booster.")]
        [Min(0)] public int rocketBoosterCount = 3;
        [Tooltip("Hammer Booster uses available in this level. Set to 0 to hide the Hammer Booster.")]
        [Min(0)] public int hammerBoosterCount = 3;
        [Tooltip("Timer Booster uses available in this level. Set to 0 to hide the Timer Booster.")]
        [Min(0)] public int timerBoosterCount = 3;

        [Header("Camera Framing")]
        [Tooltip("If disabled, the level uses Fixed Camera Size instead of fitting the camera from board dimensions.")]
        public bool useAutomaticCameraFit = true;
        [Min(.1f)] public float fixedCameraSize = 6f;
        [Range(.1f, 1f)] public float cameraViewportWidth = GravityGridMetrics.BoardViewportWidth;
        [Range(.1f, 1f)] public float cameraViewportHeight = GravityGridMetrics.BoardViewportHeight;
        [Tooltip("Enable only if the camera should react to the current device safe area. Off keeps editor/simulator framing stable across machines.")]
        public bool useRuntimeSafeAreaForCameraFit;

        [Header("Bottom Exit & Shredders")]
        [Min(1f)] public float exitWidth = 3f;
        [Range(1, 3)] public int shredderCount = 2;
        [Range(.2f, .65f)] public float shredderRadius = .42f;
        [Min(0f)] public float shredderRotationSpeed = 220f;

        public List<PieceDefinition> pieces = new List<PieceDefinition>();
        [Header("Combined Piece Joints")]
        [Tooltip("Edges that join authored pieces into one runtime movement group. A group is derived from the connected joint graph.")]
        public List<JointDefinition> joints = new List<JointDefinition>();
        [Header("Reveal Areas")]
        [Tooltip("Closed boxes whose hidden contents are released after their shred target is met.")]
        public List<BoxRevealDefinition> boxes = new List<BoxRevealDefinition>();
        [Tooltip("Elevator areas that open permanently once no live piece overlaps their bounds.")]
        public List<ElevatorRevealDefinition> elevators = new List<ElevatorRevealDefinition>();
        public List<PinDefinition> pins = new List<PinDefinition>();
        public List<ObstacleDefinition> obstacles = new List<ObstacleDefinition>();
        public List<ShredderDefinition> shredders = new List<ShredderDefinition>();
        [Tooltip("Bottom shredder sections that stay frozen until their piece counter reaches zero. Authored in coarse board columns.")]
        public List<FrozenShredderSectionDefinition> frozenShredderSections = new List<FrozenShredderSectionDefinition>();
        [Tooltip("Coarse board cells removed with the Map Shape tool.")]
        public List<Vector2Int> inactiveBoardCells = new List<Vector2Int>();
        [Tooltip("Fine-grid cells removed with the Map Shape tool.")]
        public List<Vector2Int> inactiveFineCells = new List<Vector2Int>();

        public int FineColumns => boardColumns * subdivisions;
        public int FineRows => boardRows * subdivisions;

        /// <summary>
        /// Zero-based order of the Key piece with this Piece Id among the
        /// level's Key pieces (board first, then reveal content), or -1. The
        /// level editor's "#n" label and the runtime pair colour both use it.
        /// </summary>
        public int GetKeyPairIndex(string keyPieceId)
        {
            if (string.IsNullOrEmpty(keyPieceId))
                return -1;

            int keyIndex = 0;
            foreach (PieceDefinition piece in EnumerateAllPieceDefinitions())
            {
                if (piece == null || piece.specialBlockType != PieceSpecialBlockType.Key)
                    continue;

                if (piece.pieceId == keyPieceId)
                    return keyIndex;
                keyIndex++;
            }

            return -1;
        }

        /// <summary>
        /// Zero-based order of the Scissor piece with this Piece Id among the
        /// level's Scissor pieces (board first, then reveal content), or -1.
        /// Counted independently of Key pieces. The level editor's "#n" label
        /// and the runtime Scissor/rope colour both use it.
        /// </summary>
        public int GetScissorPairIndex(string scissorPieceId)
        {
            if (string.IsNullOrEmpty(scissorPieceId))
                return -1;

            int scissorIndex = 0;
            foreach (PieceDefinition piece in EnumerateAllPieceDefinitions())
            {
                if (piece == null || piece.specialBlockType != PieceSpecialBlockType.Scissor)
                    continue;

                if (piece.pieceId == scissorPieceId)
                    return scissorIndex;
                scissorIndex++;
            }

            return -1;
        }

        /// <summary>
        /// Enumerates every authored gameplay piece, including content that is
        /// initially hidden by a reveal area. Callers that calculate a level
        /// total or pool capacity must use this rather than only <see cref="pieces"/>.
        /// </summary>
        public IEnumerable<PieceDefinition> EnumerateAllPieceDefinitions()
        {
            if (pieces != null)
            {
                for (int index = 0; index < pieces.Count; index++)
                    yield return pieces[index];
            }

            if (boxes != null)
            {
                for (int boxIndex = 0; boxIndex < boxes.Count; boxIndex++)
                {
                    BoxRevealDefinition box = boxes[boxIndex];
                    if (box == null || box.hiddenPieces == null)
                        continue;

                    for (int pieceIndex = 0; pieceIndex < box.hiddenPieces.Count; pieceIndex++)
                        yield return box.hiddenPieces[pieceIndex];
                }
            }

            if (elevators != null)
            {
                for (int elevatorIndex = 0; elevatorIndex < elevators.Count; elevatorIndex++)
                {
                    ElevatorRevealDefinition elevator = elevators[elevatorIndex];
                    if (elevator == null || elevator.hiddenPieces == null)
                        continue;

                    for (int pieceIndex = 0; pieceIndex < elevator.hiddenPieces.Count; pieceIndex++)
                        yield return elevator.hiddenPieces[pieceIndex];
                }
            }
        }

        /// <summary>
        /// Captures any board pieces in <see cref="pieces"/> that lie completely
        /// inside an unlocked Box reveal area's bounds into that Box's
        /// <see cref="RevealAreaDefinition.hiddenPieces"/> and marks the Box locked.
        /// Ensures boxes left unlocked in the Level Editor still behave as locked boxes at runtime.
        /// </summary>
        public int LockUnlockedBoxes()
        {
            if (boxes == null || boxes.Count == 0)
                return 0;

            int totalCaptured = 0;
            for (int boxIndex = 0; boxIndex < boxes.Count; boxIndex++)
            {
                BoxRevealDefinition box = boxes[boxIndex];
                if (box == null || box.bounds.size.x <= 0 || box.bounds.size.y <= 0)
                    continue;

                if (!box.editorLocked)
                {
                    totalCaptured += CapturePiecesInsideBox(box);
                    box.editorLocked = true;
                }
            }

            return totalCaptured;
        }

        private int CapturePiecesInsideBox(BoxRevealDefinition box)
        {
            if (pieces == null || pieces.Count == 0)
                return 0;

            if (box.hiddenPieces == null)
                box.hiddenPieces = new List<PieceDefinition>();

            int insertIndex = box.hiddenPieces.Count;
            int capturedCount = 0;
            for (int index = pieces.Count - 1; index >= 0; index--)
            {
                PieceDefinition piece = pieces[index];
                if (!IsPieceFullyInsideRevealArea(piece, box.bounds))
                    continue;

                box.hiddenPieces.Insert(insertIndex, piece);
                pieces.RemoveAt(index);
                capturedCount++;
            }

            return capturedCount;
        }

        public static bool IsPieceFullyInsideRevealArea(
            PieceDefinition piece,
            RevealAreaBounds bounds)
        {
            if (piece == null || piece.cells == null || piece.cells.Count == 0)
                return false;

            bool hasBlockCell = false;
            for (int index = 0; index < piece.cells.Count; index++)
            {
                if (piece.cells[index].type == PieceCellType.Block)
                    hasBlockCell = true;

                Vector2Int absoluteCell = piece.origin + QuarterTurnUtility.Rotate(
                    piece.cells[index].localCell,
                    piece.quarterTurns);
                if (absoluteCell.x < bounds.XMin || absoluteCell.x >= bounds.XMaxExclusive ||
                    absoluteCell.y < bounds.YMin || absoluteCell.y >= bounds.YMaxExclusive)
                {
                    return false;
                }
            }

            return hasBlockCell;
        }
    }

    public enum PieceCellType
    {
        Block,
        Hook
    }

    public enum PieceSpecialBlockType
    {
        Normal,
        Ice,
        Bomb,
        Key,
        Lock,
        Scissor,
        Rope
    }

    [Serializable]
    public sealed class PieceDefinition
    {
        [Tooltip("Stable level-local identity used by combined-piece joints. Do not reuse this value for another piece.")]
        public string pieceId;
        public string name = "Puzzle Piece";
        [Tooltip("Stable authoring key used only by a first-use booster tutorial. Keep unique within this level.")]
        public string tutorialTargetId;
        [Tooltip("Optional key resolved through PieceVisualConfig. Leave empty to use this piece's legacy colour.")]
        public string visualId;
        [Tooltip("Semantic presentation palette resolved through PieceVisualConfig (for example Red, BlueLight or Purple). The assigned material owns the rendered colour.")]
        public string paletteId;
        public Color color = new Color(.2f, .65f, 1f);
        public Vector2Int origin = new Vector2Int(8, 10);
        [Range(0, 3)] public int quarterTurns;
        /// <summary>Upper bound of Scissor links one Rope piece can carry.</summary>
        public const int MaxRopeScissorCount = 10;

        [Tooltip("Normal pieces have no special behaviour. Ice, Bomb, Key, Lock, Scissor and Rope are mutually exclusive.")]
        public PieceSpecialBlockType specialBlockType;
        [Tooltip("Piece stays frozen until this many other pieces have been destroyed. 0 disables ice.")]
        [Min(0)] public int frozenMoveCount;
        [Min(1f)] public float iceCounterFontSize = 36f;
        public Color iceCounterTextColor = Color.black;
        public Color iceCounterOutlineColor = Color.white;
        [Range(0f, 1f)] public float iceCounterOutlineWidth = .18f;
        public Vector2 iceCounterOffset = Vector2.zero;
        [Tooltip("Seconds available to shred this bomb after the player's first action. Values below 1 are invalid for bomb pieces.")]
        [Min(1f)] public float bombTimerSeconds = 10f;
        public Color bombCounterTextColor = new Color(.95f, .18f, .12f);
        public Color bombCounterOutlineColor = Color.white;
        [Range(0f, 1f)] public float bombCounterOutlineWidth = .18f;
        public Vector2 bombCounterOffset = Vector2.zero;
        [Tooltip("Lock pieces only: Piece Id of the Key piece whose destruction opens this lock.")]
        public string lockKeyPieceId;
        [Tooltip("Rope pieces only: Piece Ids of the Scissor pieces whose destruction each cuts one rope. The piece stays fixed until every rope is cut. At most MaxRopeScissorCount entries.")]
        public List<string> ropeScissorPieceIds = new List<string>();
        public List<PieceCellDefinition> cells = new List<PieceCellDefinition>();
    }

    /// <summary>
    /// Identifies one complete authored block module. The local origin always
    /// refers to the unrotated piece definition; runtime resolves its current
    /// world position from the owning piece model.
    /// </summary>
    [Serializable]
    public sealed class JointEndpointDefinition
    {
        public string pieceId;
        public Vector2Int localBlockOrigin;
    }

    /// <summary>
    /// A removable edge between two adjacent complete block modules. Combined
    /// groups are deliberately not serialized: they are the connected
    /// components of the current joint graph.
    /// </summary>
    [Serializable]
    public sealed class JointDefinition
    {
        public string jointId;
        public JointEndpointDefinition endpointA = new JointEndpointDefinition();
        public JointEndpointDefinition endpointB = new JointEndpointDefinition();
    }

    [Serializable]
    public sealed class PieceCellDefinition
    {
        public Vector2Int localCell;
        public PieceCellType type;

        public PieceCellDefinition(Vector2Int localCell, PieceCellType type)
        {
            this.localCell = localCell;
            this.type = type;
        }
    }

    [Serializable]
    public sealed class PinDefinition
    {
        public string name = "Pin";
        public Vector2Int cell;
        [Min(.1f)] public float radiusInFineCells = .45f;
        public Color color = new Color(1f, .74f, .12f);
    }

    [Serializable]
    public sealed class ObstacleDefinition
    {
        public string name = "Obstacle";
        [Tooltip("New obstacles use whole board cells. Legacy obstacles retain their fine-grid data until converted in the level editor.")]
        public bool usesGridCells;
        public Vector2Int gridCell;
        public Vector2Int sizeInGridCells = Vector2Int.one;

        [Tooltip("Legacy fine-grid centre. Only used when Uses Grid Cells is disabled.")]
        public Vector2Int centreCell;
        [Tooltip("Legacy fine-grid size. Only used when Uses Grid Cells is disabled.")]
        public Vector2Int sizeInFineCells = Vector2Int.one;
        [Range(0, 3)] public int quarterTurns;
        public Color color = new Color(.38f, .42f, .55f);
    }

    [Serializable]
    public sealed class ShredderDefinition
    {
        public string name = "Shredder";
        public Vector2Int cell;
        [Min(.5f)] public float radiusInFineCells = 1.7f;
        [Min(0f)] public float rotationSpeed = 220f;
        public bool clockwise;
    }

    /// <summary>
    /// A run of coarse board columns whose bottom shredder is frozen until
    /// <see cref="requiredPieceCount"/> pieces have been destroyed (or the
    /// Hammer chips it down). Pieces cannot enter a frozen column.
    /// </summary>
    [Serializable]
    public sealed class FrozenShredderSectionDefinition
    {
        public string name = "Frozen Shredder";
        [Tooltip("0-based coarse board column where the frozen section starts.")]
        [Min(0)] public int startColumn;
        [Min(1)] public int columnCount = 1;
        [Tooltip("Pieces that must be destroyed before this section thaws. Each Hammer hit lowers it by one as well.")]
        [Min(1)] public int requiredPieceCount = 3;

        public int EndColumnExclusive => startColumn + columnCount;
    }

    public static class QuarterTurnUtility
    {
        public static Vector2Int Rotate(Vector2Int point, int quarterTurns)
        {
            switch ((quarterTurns % 4 + 4) % 4)
            {
                case 1: return new Vector2Int(-point.y, point.x);
                case 2: return new Vector2Int(-point.x, -point.y);
                case 3: return new Vector2Int(point.y, -point.x);
                default: return point;
            }
        }

        public static Vector2Int InverseRotate(Vector2Int point, int quarterTurns)
        {
            return Rotate(point, 4 - quarterTurns);
        }
    }
}
