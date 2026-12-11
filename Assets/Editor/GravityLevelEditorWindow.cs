using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Shredder;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    public sealed class GravityLevelEditorWindow : EditorWindow
    {
        private static GravityLevelEditorWindow openWindow;

        private enum EditTool
        {
            Select,
            MovePiece,
            MapShape,
            PaintBlock,
            Obstacle,
            Shredder,
            BoxArea,
            ElevatorArea,
            Erase
        }

        private const float SidebarWidth = 310f;
        private const float ToolbarHeight = 38f;
        private const string PreviewPathKey = "GravityPuzzle.PreviewLevelPath";
        private const string PieceVisualConfigPath = "Assets/PieceVisualConfig.asset";

        // Editor-only source of truth for the palette preview and generated pieces.
        private static readonly CommonPieceTemplate[] CommonPieceTemplates =
        {
            new CommonPieceTemplate("Single", new[] { new Vector2Int(0, 0) }),
            new CommonPieceTemplate("Double", new[] { new Vector2Int(0, 0), new Vector2Int(1, 0) }),
            new CommonPieceTemplate("Double Vertical", new[] { new Vector2Int(0, 0), new Vector2Int(0, 1) }),
            new CommonPieceTemplate("Triple", new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(2, 0) }),
            new CommonPieceTemplate("Triple Vertical", new[] { new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(0, 2) }),
            new CommonPieceTemplate("L", CreateLCells(2, false, false)),
            new CommonPieceTemplate("L Mirrored", CreateLCells(2, true, false)),
            new CommonPieceTemplate("L Top", CreateLCells(2, false, true)),
            new CommonPieceTemplate("L Top Mirrored", CreateLCells(2, true, true)),
            new CommonPieceTemplate("Square", new[]
            {
                new Vector2Int(0, 0), new Vector2Int(1, 0),
                new Vector2Int(0, 1), new Vector2Int(1, 1)
            })
        };

        private GravityLevelDefinition level;
        private EditTool tool = EditTool.Select;
        private int selectedPiece = -1;
        private int selectedPin = -1;
        private int selectedObstacle = -1;
        private int selectedShredder = -1;
        private int selectedBox = -1;
        private int selectedElevator = -1;
        private int selectedFrozenShredder = -1;
        private readonly HashSet<int> selectedPieceIndices = new HashSet<int>();
        private readonly HashSet<int> selectedObstacleIndices = new HashSet<int>();
        private Vector2Int dragOffset;
        private Vector2 sidebarScroll;
        private bool selectionBoxActive;
        private bool selectionBoxAdditive;
        private Vector2 selectionBoxStart;
        private Vector2 selectionBoxCurrent;
        private Vector2Int lastPaintedCell = new Vector2Int(int.MinValue, int.MinValue);
        private bool mapShapeStrokeActive;
        private bool mapShapeStrokeMakesInactive;
        private bool validationIsCurrent;
        private readonly List<string> validationMessages = new List<string>();
        private static readonly Color InactiveMapShapeColor = new Color(1f, .22f, .58f);
        private PieceVisualConfig cachedVisualConfig;
        private string[] cachedPaletteIds = System.Array.Empty<string>();
        private string[] cachedPaletteLabels = System.Array.Empty<string>();

        [MenuItem("Gravity Puzzle/Level Editor")]
        private static void Open()
        {
            GetWindow<GravityLevelEditorWindow>("Gravity Level Editor");
        }

        [MenuItem("Gravity Puzzle/Level Authoring/Capture Covered Pieces Into Open Editor Boxes")]
        private static void CaptureCoveredPiecesIntoOpenEditorBoxes()
        {
            if (openWindow == null || openWindow.level == null)
            {
                Debug.LogWarning("[GravityLevelEditor] Open a level in the Gravity Level Editor before capturing Box contents.");
                return;
            }

            int capturedPieceCount = 0;
            Undo.RecordObject(openWindow.level, "Capture Box hidden pieces");
            for (int index = 0; index < openWindow.level.boxes.Count; index++)
            {
                BoxRevealDefinition box = openWindow.level.boxes[index];
                if (box != null)
                    capturedPieceCount += openWindow.CaptureBoxHiddenPieces(box);
            }

            if (capturedPieceCount == 0)
            {
                Debug.LogWarning("[GravityLevelEditor] No complete board pieces are inside an open editor Box.");
                return;
            }

            openWindow.MarkDirty();
            openWindow.ShowNotification(new GUIContent(
                $"{capturedPieceCount} piece(s) captured as Box contents."));
            Debug.Log($"[GravityLevelEditor] Captured {capturedPieceCount} piece(s) as Box contents.");
        }

        [MenuItem("Gravity Puzzle/Level Authoring/Play Open Editor Level Preview")]
        private static void PlayOpenEditorLevelPreview()
        {
            if (openWindow == null || openWindow.level == null)
            {
                Debug.LogWarning("[GravityLevelEditor] Open a level in the Gravity Level Editor before starting its preview.");
                return;
            }

            openWindow.PlayPreview();
        }

        private void OnEnable()
        {
            openWindow = this;
        }

        private void OnDisable()
        {
            if (openWindow == this)
                openWindow = null;
        }

        private void OnGUI()
        {
            DrawToolbar();

            if (level == null)
            {
                EditorGUI.HelpBox(
                    new Rect(24f, ToolbarHeight + 24f, position.width - 48f, 54f),
                    "Create a level or choose an existing GravityLevel asset.",
                    MessageType.Info);
                return;
            }

            Rect sidebar = new Rect(0f, ToolbarHeight, SidebarWidth, position.height - ToolbarHeight);
            Rect canvas = new Rect(SidebarWidth, ToolbarHeight, position.width - SidebarWidth, position.height - ToolbarHeight);
            DrawSidebar(sidebar);
            DrawCanvas(canvas);
        }

        private void DrawToolbar()
        {
            GUILayout.BeginArea(new Rect(0f, 0f, position.width, ToolbarHeight), EditorStyles.toolbar);
            GUILayout.BeginHorizontal();

            GravityLevelDefinition chosen = (GravityLevelDefinition)EditorGUILayout.ObjectField(
                level,
                typeof(GravityLevelDefinition),
                false,
                GUILayout.Width(260f));
            if (chosen != level)
            {
                level = chosen;
                ClearSelection();
            }

            if (GUILayout.Button("New Level", EditorStyles.toolbarButton, GUILayout.Width(86f)))
                CreateNewLevel();

            using (new EditorGUI.DisabledScope(level == null))
            {
                if (GUILayout.Button("Save", EditorStyles.toolbarButton, GUILayout.Width(60f)))
                    SaveLevel();

                if (GUILayout.Button("Play Preview", EditorStyles.toolbarButton, GUILayout.Width(100f)))
                    PlayPreview();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label("Map + Block = 1 grid cell   Hook = fine detail", EditorStyles.miniLabel);
            GUILayout.Space(8f);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawSidebar(Rect rect)
        {
            GUILayout.BeginArea(rect, EditorStyles.helpBox);
            sidebarScroll = GUILayout.BeginScrollView(sidebarScroll);

            GUILayout.Label("Map", EditorStyles.boldLabel);
            DrawLevelProperties();
            GUILayout.Space(8f);

            GUILayout.Label("Tools", EditorStyles.boldLabel);
            DrawToolButtons();
            GUILayout.Space(10f);

            DrawCommonPiecePalette();
            GUILayout.Space(10f);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Puzzle Pieces", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ Piece", GUILayout.Width(70f)))
                AddPiece();
            GUILayout.EndHorizontal();

            for (int i = 0; i < level.pieces.Count; i++)
            {
                Color previous = GUI.backgroundColor;
                if (selectedPieceIndices.Contains(i))
                    GUI.backgroundColor = new Color(.55f, .8f, 1f);
                PieceDefinition listPiece = level.pieces[i];
                string pieceLabel = FormatPieceListLabel(listPiece);
                if (GUILayout.Button(pieceLabel))
                    SelectPiece(i, Event.current.command);
                GUI.backgroundColor = previous;
            }

            GUILayout.Space(8f);
            DrawJointAuthoring();
            GUILayout.Space(8f);
            DrawSelectedInspector();
            GUILayout.Space(12f);
            DrawRevealAreas();
            GUILayout.Space(12f);
            if (FrozenShredderEditorStrip.DrawSidebar(level, ref selectedFrozenShredder))
                MarkDirty();
            GUILayout.Space(12f);
            DrawValidation();

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawLevelProperties()
        {
            string newName = EditorGUILayout.TextField("Name", level.levelName);
            LevelDifficulty newDifficulty = (LevelDifficulty)EditorGUILayout.EnumPopup(
                new GUIContent(
                    "Difficulty",
                    "Level UI challenge label. Normal will use the Easy indicator when the UI artwork is wired."),
                level.difficulty);
            float newTimeLimit = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Time Limit (0=infinite)", "Time limit in seconds. 0 for unlimited time."), level.timeLimit));
            int newColumns = Mathf.Max(3, EditorGUILayout.IntField("Columns", level.boardColumns));
            int newRows = Mathf.Max(3, EditorGUILayout.IntField("Rows", level.boardRows));
            float newGravity = Mathf.Max(.1f, EditorGUILayout.FloatField("Gravity", level.gravityScale));
            int newRocketBoosterCount = Mathf.Max(0, EditorGUILayout.IntField(
                new GUIContent("Rocket Count", "Rocket Booster uses available in this level. Set 0 to hide it."),
                level.rocketBoosterCount));
            int newHammerBoosterCount = Mathf.Max(0, EditorGUILayout.IntField(
                new GUIContent("Hammer Count", "Hammer Booster uses available in this level. Set 0 to hide it."),
                level.hammerBoosterCount));
            int newTimerBoosterCount = Mathf.Max(0, EditorGUILayout.IntField(
                new GUIContent("Timer Count", "Timer Booster uses available in this level. Set 0 to hide it."),
                level.timerBoosterCount));
            int newExitWidthCells = EditorGUILayout.IntSlider(
                "Exit Width (cells)",
                Mathf.Clamp(Mathf.RoundToInt(level.exitWidth), 1, newColumns),
                1,
                newColumns);
            float newExitWidth = newExitWidthCells;
            Color newBackground = EditorGUILayout.ColorField("Background", level.backgroundColor);
            Color newFrame = EditorGUILayout.ColorField("Frame Colour", level.frameColor);
            float newFrameThickness = EditorGUILayout.Slider(
                new GUIContent("Frame Thickness (blocks)", "Outside wall thickness expressed in authored board-block units."),
                level.frameThickness,
                .05f,
                1f);

            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.IntField("Internal Fine Grid", level.subdivisions);

            if (level.subdivisions != GravityGridMetrics.FineCellsPerGridCell)
            {
                EditorGUILayout.HelpBox(
                    $"Modular authoring expects {GravityGridMetrics.FineCellsPerGridCell} internal fine cells per grid cell. " +
                    "This legacy level should be rebuilt or migrated before modular editing.",
                    MessageType.Warning);
            }

            float estimatedCellPoints = GravityGridMetrics.EstimatedCellSizeInPoints(newColumns, newRows);
            EditorGUILayout.LabelField("Approx. Cell on Phone", $"{estimatedCellPoints:0} pt");

            if (newName != level.levelName || newDifficulty != level.difficulty ||
                newColumns != level.boardColumns ||
                newRows != level.boardRows ||
                !Mathf.Approximately(newTimeLimit, level.timeLimit) ||
                !Mathf.Approximately(newGravity, level.gravityScale) ||
                newRocketBoosterCount != level.rocketBoosterCount ||
                newHammerBoosterCount != level.hammerBoosterCount ||
                newTimerBoosterCount != level.timerBoosterCount ||
                !Mathf.Approximately(newExitWidth, level.exitWidth) ||
                newBackground != level.backgroundColor ||
                newFrame != level.frameColor ||
                !Mathf.Approximately(newFrameThickness, level.frameThickness))
            {
                Undo.RecordObject(level, "Edit map settings");
                level.levelName = newName;
                level.difficulty = newDifficulty;
                level.timeLimit = newTimeLimit;
                level.boardColumns = newColumns;
                level.boardRows = newRows;
                level.gravityScale = newGravity;
                level.rocketBoosterCount = newRocketBoosterCount;
                level.hammerBoosterCount = newHammerBoosterCount;
                level.timerBoosterCount = newTimerBoosterCount;
                level.exitWidth = newExitWidth;
                level.backgroundColor = newBackground;
                level.frameColor = newFrame;
                level.frameThickness = newFrameThickness;
                MarkDirty();
            }
        }

        private void DrawRevealAreas()
        {
            GUILayout.Label("Reveal Areas", EditorStyles.boldLabel);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Box"))
            {
                ClearSelection();
                tool = EditTool.BoxArea;
                ShowNotification(new GUIContent("Click once to create Box 1, then click more cells to expand the same rectangle."));
            }
            if (GUILayout.Button("+ Elevator"))
            {
                ClearSelection();
                tool = EditTool.ElevatorArea;
                ShowNotification(new GUIContent("Click once to create Elevator 1, then click more cells to expand the same rectangle."));
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Merge Adjacent Boxes"))
                MergeAdjacentRevealAreas(level.boxes, "Merge adjacent boxes");
            if (GUILayout.Button("Merge Adjacent Elevators"))
                MergeAdjacentRevealAreas(level.elevators, "Merge adjacent elevators");
            GUILayout.EndHorizontal();

            EditorGUILayout.HelpBox(
                "Create one rectangular Box/Elevator: the first click creates it and later clicks expand its bounds. Press + Box or + Elevator again to begin a separate area. Merge Adjacent converts existing tile-by-tile areas into one rectangle. Locking a Box captures every complete board piece inside it as hidden Box content; unlocking restores those pieces to the editable board.",
                MessageType.None);

            for (int index = 0; index < level.boxes.Count; index++)
                DrawBoxRevealArea(index, level.boxes[index]);
            for (int index = 0; index < level.elevators.Count; index++)
                DrawElevatorRevealArea(index, level.elevators[index]);
        }

        private void DrawBoxRevealArea(int index, BoxRevealDefinition box)
        {
            if (box == null)
                return;

            GUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Box: {box.name}", EditorStyles.boldLabel))
            {
                ClearSelection();
                selectedBox = index;
            }
            if (GUILayout.Button(box.editorLocked ? "Unlock" : "Lock", GUILayout.Width(64f)))
                ToggleBoxEditorLock(index);
            GUILayout.EndHorizontal();
            string name = EditorGUILayout.TextField("Name", box.name);
            Vector2Int origin = EditorGUILayout.Vector2IntField("Origin (fine)", box.bounds.origin);
            Vector2Int size = EditorGUILayout.Vector2IntField("Size (fine)", box.bounds.size);
            int target = Mathf.Max(0, EditorGUILayout.IntField("Shred target", box.targetShredCount));
            size.x = Mathf.Max(1, size.x);
            size.y = Mathf.Max(1, size.y);
            if (name != box.name || origin != box.bounds.origin || size != box.bounds.size || target != box.targetShredCount)
            {
                Undo.RecordObject(level, "Edit box reveal area");
                box.name = name;
                SetRevealAreaOrigin(box, origin);
                box.bounds.size = size;
                box.targetShredCount = target;
                MarkDirty();
            }

            DrawHiddenPieces(box.hiddenPieces, box.bounds, "Box");
            if (GUILayout.Button("Capture Fully Covered Board Pieces"))
            {
                Undo.RecordObject(level, "Capture box hidden pieces");
                int capturedPieceCount = CaptureBoxHiddenPieces(box);
                MarkDirty();
                ShowNotification(new GUIContent(
                    capturedPieceCount > 0
                        ? $"{capturedPieceCount} piece(s) captured as Box contents."
                        : "No complete board pieces are inside this Box."));
            }
            if (GUILayout.Button("Delete Box"))
            {
                Undo.RecordObject(level, "Delete box reveal area");
                level.boxes.RemoveAt(index);
                MarkDirty();
            }
            GUILayout.EndVertical();
        }

        private void DrawElevatorRevealArea(int index, ElevatorRevealDefinition elevator)
        {
            if (elevator == null)
                return;

            GUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Elevator: {elevator.name}", EditorStyles.boldLabel))
            {
                ClearSelection();
                selectedElevator = index;
            }
            if (GUILayout.Button(elevator.editorLocked ? "Unlock" : "Lock", GUILayout.Width(64f)))
                ToggleElevatorEditorLock(index);
            GUILayout.EndHorizontal();
            string name = EditorGUILayout.TextField("Name", elevator.name);
            Vector2Int origin = EditorGUILayout.Vector2IntField("Origin (fine)", elevator.bounds.origin);
            Vector2Int size = EditorGUILayout.Vector2IntField("Size (fine)", elevator.bounds.size);
            size.x = Mathf.Max(1, size.x);
            size.y = Mathf.Max(1, size.y);
            if (name != elevator.name || origin != elevator.bounds.origin || size != elevator.bounds.size)
            {
                Undo.RecordObject(level, "Edit elevator reveal area");
                elevator.name = name;
                SetRevealAreaOrigin(elevator, origin);
                elevator.bounds.size = size;
                MarkDirty();
            }

            EditorGUILayout.HelpBox(
                "Fixed interior pieces stay hidden and cannot move until this Elevator opens. " +
                "Use normal level pieces for movable pieces placed on top; the Elevator opens when those normal pieces no longer overlap its area.",
                MessageType.None);
            DrawHiddenPieces(
                elevator.hiddenPieces,
                elevator.bounds,
                "Elevator",
                "Fixed Interior Pieces (revealed when open)",
                "+ Fixed Interior Block");
            if (GUILayout.Button("Delete Elevator"))
            {
                Undo.RecordObject(level, "Delete elevator reveal area");
                level.elevators.RemoveAt(index);
                MarkDirty();
            }
            GUILayout.EndVertical();
        }

        private int CaptureBoxHiddenPieces(BoxRevealDefinition box)
        {
            if (box.hiddenPieces == null)
                box.hiddenPieces = new List<PieceDefinition>();

            List<PieceDefinition> capturedPieces = new List<PieceDefinition>();
            for (int index = level.pieces.Count - 1; index >= 0; index--)
            {
                PieceDefinition piece = level.pieces[index];
                if (!PieceIsFullyInsideRevealArea(piece, box.bounds))
                    continue;

                capturedPieces.Insert(0, piece);
                level.pieces.RemoveAt(index);
            }

            if (capturedPieces.Count > 0)
                box.hiddenPieces.AddRange(capturedPieces);
            return capturedPieces.Count;
        }

        private void ToggleBoxEditorLock(int boxIndex)
        {
            if (boxIndex < 0 || boxIndex >= level.boxes.Count)
                return;

            BoxRevealDefinition box = level.boxes[boxIndex];
            if (box == null)
                return;

            bool locking = !box.editorLocked;
            Undo.RecordObject(level, "Toggle box editor lock");
            int capturedPieceCount = locking
                ? CaptureBoxHiddenPieces(box)
                : RestoreRevealAreaInteriorPieces(box);
            box.editorLocked = locking;
            ClearSelection();
            selectedBox = boxIndex;
            MarkDirty();

            if (locking)
            {
                ShowNotification(new GUIContent(
                    capturedPieceCount > 0
                        ? $"{capturedPieceCount} piece(s) captured as Box contents."
                        : "No complete board pieces are inside this Box."));
            }
            else if (capturedPieceCount > 0)
            {
                ShowNotification(new GUIContent(
                    $"{capturedPieceCount} piece(s) restored to the board for editing."));
            }
        }

        private void ToggleElevatorEditorLock(int elevatorIndex)
        {
            if (elevatorIndex < 0 || elevatorIndex >= level.elevators.Count)
                return;

            ElevatorRevealDefinition elevator = level.elevators[elevatorIndex];
            if (elevator == null)
                return;

            bool locking = !elevator.editorLocked;
            Undo.RecordObject(level, "Toggle elevator editor lock");
            int capturedPieceCount = locking
                ? CaptureElevatorInteriorPieces(elevator)
                : RestoreRevealAreaInteriorPieces(elevator);
            elevator.editorLocked = locking;
            ClearSelection();
            selectedElevator = elevatorIndex;
            MarkDirty();

            if (locking && capturedPieceCount > 0)
            {
                ShowNotification(new GUIContent(
                    $"{capturedPieceCount} piece(s) captured as fixed Elevator interior."));
            }
            else if (!locking && capturedPieceCount > 0)
            {
                ShowNotification(new GUIContent(
                    $"{capturedPieceCount} piece(s) restored to the board for editing."));
            }
        }

        private int CaptureElevatorInteriorPieces(ElevatorRevealDefinition elevator)
        {
            if (elevator.hiddenPieces == null)
                elevator.hiddenPieces = new List<PieceDefinition>();

            List<PieceDefinition> capturedPieces = new List<PieceDefinition>();
            for (int index = level.pieces.Count - 1; index >= 0; index--)
            {
                PieceDefinition piece = level.pieces[index];
                if (!PieceIsFullyInsideRevealArea(piece, elevator.bounds))
                    continue;

                capturedPieces.Insert(0, piece);
                level.pieces.RemoveAt(index);
            }

            if (capturedPieces.Count > 0)
                elevator.hiddenPieces.AddRange(capturedPieces);
            return capturedPieces.Count;
        }

        private int RestoreRevealAreaInteriorPieces(RevealAreaDefinition area)
        {
            if (area.hiddenPieces == null || area.hiddenPieces.Count == 0)
                return 0;

            int restoredCount = 0;
            for (int index = 0; index < area.hiddenPieces.Count; index++)
            {
                PieceDefinition piece = area.hiddenPieces[index];
                if (piece == null)
                    continue;

                level.pieces.Add(piece);
                restoredCount++;
            }

            area.hiddenPieces.Clear();
            return restoredCount;
        }

        private static bool PieceIsFullyInsideRevealArea(
            PieceDefinition piece,
            RevealAreaBounds bounds)
        {
            if (piece == null || piece.cells == null || piece.cells.Count == 0)
                return false;

            for (int index = 0; index < piece.cells.Count; index++)
            {
                Vector2Int absoluteCell = piece.origin + QuarterTurnUtility.Rotate(
                    piece.cells[index].localCell,
                    piece.quarterTurns);
                if (absoluteCell.x < bounds.XMin || absoluteCell.x >= bounds.XMaxExclusive ||
                    absoluteCell.y < bounds.YMin || absoluteCell.y >= bounds.YMaxExclusive)
                {
                    return false;
                }
            }

            return true;
        }

        private void DrawHiddenPieces(
            List<PieceDefinition> hiddenPieces,
            RevealAreaBounds bounds,
            string ownerLabel,
            string contentLabel = "Hidden Pieces",
            string addButtonLabel = "+ Hidden Block")
        {
            GUILayout.Label($"{contentLabel} ({hiddenPieces.Count})", EditorStyles.miniBoldLabel);
            for (int index = 0; index < hiddenPieces.Count; index++)
            {
                PieceDefinition piece = hiddenPieces[index];
                if (piece == null)
                    continue;

                GUILayout.BeginHorizontal();
                string name = EditorGUILayout.TextField(piece.name);
                Vector2Int origin = EditorGUILayout.Vector2IntField(
                    GUIContent.none,
                    piece.origin,
                    GUILayout.Width(125f));
                if (name != piece.name || origin != piece.origin)
                {
                    Undo.RecordObject(level, "Edit hidden reveal piece");
                    piece.name = name;
                    piece.origin = origin;
                    MarkDirty();
                }
                if (GUILayout.Button("X", GUILayout.Width(24f)))
                {
                    Undo.RecordObject(level, $"Remove {ownerLabel} hidden piece");
                    hiddenPieces.RemoveAt(index);
                    MarkDirty();
                    GUILayout.EndHorizontal();
                    break;
                }
                GUILayout.EndHorizontal();
            }

            if (GUILayout.Button(addButtonLabel))
            {
                Undo.RecordObject(level, $"Add {ownerLabel} hidden piece");
                var hiddenPiece = new PieceDefinition
                {
                    name = $"{ownerLabel} Hidden {hiddenPieces.Count + 1}",
                    origin = bounds.origin,
                    cells = CreateNormalGridBlockCells()
                };
                hiddenPiece.paletteId = PiecePaletteMigration.ResolvePaletteId(hiddenPiece.color);
                hiddenPieces.Add(hiddenPiece);
                MarkDirty();
            }
        }

        private List<PieceCellDefinition> CreateNormalGridBlockCells()
        {
            int subdivisions = Mathf.Max(1, level.subdivisions);
            List<PieceCellDefinition> cells = new List<PieceCellDefinition>(subdivisions * subdivisions);
            for (int y = 0; y < subdivisions; y++)
            for (int x = 0; x < subdivisions; x++)
                cells.Add(new PieceCellDefinition(new Vector2Int(x, y), PieceCellType.Block));
            return cells;
        }

        private void DrawToolButtons()
        {
            string[] labels = { "Select", "Move", "Map Cell", "Block", "Obstacle", "Shredder", "Box Area", "Elevator Area", "Erase" };
            int chosen = GUILayout.SelectionGrid((int)tool, labels, 2);
            if (chosen != (int)tool)
            {
                tool = (EditTool)chosen;
                mapShapeStrokeActive = false;
            }
        }

        private void DrawCommonPiecePalette()
        {
            GUILayout.Label("Common Pieces", EditorStyles.boldLabel);
            GUILayout.Label("Click to add at the board centre", EditorStyles.miniLabel);

            for (int index = 0; index < CommonPieceTemplates.Length; index += 2)
            {
                GUILayout.BeginHorizontal();
                DrawCommonPieceButton(CommonPieceTemplates[index]);
                if (index + 1 < CommonPieceTemplates.Length)
                    DrawCommonPieceButton(CommonPieceTemplates[index + 1]);
                else
                    GUILayout.Space(138f);
                GUILayout.EndHorizontal();
            }
        }

        private void DrawCommonPieceButton(CommonPieceTemplate template)
        {
            Rect rect = GUILayoutUtility.GetRect(138f, 62f, GUILayout.Width(138f), GUILayout.Height(62f));
            if (GUI.Button(rect, GUIContent.none))
                AddCommonPiece(template);

            GUI.Label(
                new Rect(rect.x + 5f, rect.y + 3f, rect.width - 10f, 16f),
                template.Name,
                EditorStyles.centeredGreyMiniLabel);
            DrawCommonPiecePreview(rect, template);
        }

        private static void DrawCommonPiecePreview(Rect rect, CommonPieceTemplate template)
        {
            template.GetBounds(out Vector2Int minimum, out Vector2Int maximum);
            int width = maximum.x - minimum.x + 1;
            int height = maximum.y - minimum.y + 1;
            float cellSize = Mathf.Min(8f, 42f / Mathf.Max(width, height));
            Vector2 previewSize = new Vector2(width * cellSize, height * cellSize);
            Vector2 origin = new Vector2(
                rect.center.x - previewSize.x * .5f,
                rect.yMax - 5f - previewSize.y);
            Color fill = new Color(.34f, .72f, 1f);

            foreach (Vector2Int cell in template.Cells)
            {
                Rect cellRect = new Rect(
                    origin.x + (cell.x - minimum.x) * cellSize,
                    origin.y + (maximum.y - cell.y) * cellSize,
                    cellSize,
                    cellSize);
                EditorGUI.DrawRect(new Rect(cellRect.x + 1f, cellRect.y + 1f, cellRect.width - 2f, cellRect.height - 2f), fill);
            }
        }

        private void DrawSelectedInspector()
        {
            if (selectedPiece >= 0 && selectedPiece < level.pieces.Count)
            {
                PieceDefinition piece = level.pieces[selectedPiece];
                GUILayout.Label("Selected Piece", EditorStyles.boldLabel);
                string newName = EditorGUILayout.TextField("Name", piece.name);
                Color newColor = EditorGUILayout.ColorField("Color", piece.color);
                string newPaletteId = DrawPiecePaletteSelector(ref newColor, piece.paletteId, newColor != piece.color);
                string newVisualId = EditorGUILayout.TextField(
                    new GUIContent("Visual Id", "Optional key resolved through Piece Visual Config."),
                    piece.visualId);
                Vector2Int newOrigin = EditorGUILayout.Vector2IntField("Origin", piece.origin);
                int rotationSteps = 0;
                GUILayout.BeginHorizontal();
                GUILayout.Label("Rotation", GUILayout.Width(EditorGUIUtility.labelWidth - 4f));
                if (GUILayout.Button("Rotate 90°"))
                    rotationSteps = 1;
                if (GUILayout.Button("Rotate 180°"))
                    rotationSteps = 2;
                GUILayout.EndHorizontal();
                if (rotationSteps > 0)
                {
                    RotatePieceCells(piece, rotationSteps);
                    return;
                }
                bool isIceSelected = piece.specialBlockType == PieceSpecialBlockType.Ice || piece.frozenMoveCount > 0;
                PieceSpecialBlockType displayedPrimaryType = isIceSelected
                    ? PieceSpecialBlockType.Ice
                    : piece.specialBlockType;
                PieceSpecialBlockType selectedPrimaryType = (PieceSpecialBlockType)EditorGUILayout.EnumPopup(
                    new GUIContent("Block Type", "Primary block type. Selecting Ice allows choosing an optional inner Bomb, Key, Lock, Scissor, or Rope block."),
                    displayedPrimaryType);

                int newFrozenMoveCount = piece.frozenMoveCount;
                PieceSpecialBlockType newSpecialBlockType = selectedPrimaryType;
                if (selectedPrimaryType == PieceSpecialBlockType.Ice)
                {
                    IceInnerBlockType currentInnerType = ResolveIceInnerBlockType(piece.specialBlockType);
                    IceInnerBlockType selectedInnerType = (IceInnerBlockType)EditorGUILayout.EnumPopup(
                        new GUIContent("Under Ice Type", "Block type revealed after the ice thaws (None, Bomb, Key, Lock, Scissor, Rope)."),
                        currentInnerType);
                    newSpecialBlockType = MapIceInnerBlockType(selectedInnerType);
                    int defaultFrozenCount = piece.frozenMoveCount > 0 ? piece.frozenMoveCount : 1;
                    newFrozenMoveCount = Mathf.Max(1, EditorGUILayout.IntField(
                        new GUIContent("Frozen Move Count", "The piece unlocks after this many other pieces have been destroyed."),
                        defaultFrozenCount));
                }
                else
                {
                    newFrozenMoveCount = 0;
                }

                float newCounterFontSize = piece.iceCounterFontSize;
                Color newCounterTextColor = piece.iceCounterTextColor;
                Color newCounterOutlineColor = piece.iceCounterOutlineColor;
                float newCounterOutlineWidth = piece.iceCounterOutlineWidth;
                Vector2 newCounterOffset = piece.iceCounterOffset;
                if (selectedPrimaryType == PieceSpecialBlockType.Ice)
                {
                    GUILayout.Label("Ice Counter Text", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox(
                        "Font size and centering are global. Adjust Ice Counter Font Size in PieceVisualConfig.",
                        MessageType.Info);
                    newCounterTextColor = EditorGUILayout.ColorField(
                        "Text Color", piece.iceCounterTextColor);
                    newCounterOutlineColor = EditorGUILayout.ColorField(
                        "Outline Color", piece.iceCounterOutlineColor);
                    newCounterOutlineWidth = EditorGUILayout.Slider(
                        "Outline Width", piece.iceCounterOutlineWidth, 0f, 1f);
                }

                float newBombTimerSeconds = piece.bombTimerSeconds;
                Color newBombCounterTextColor = piece.bombCounterTextColor;
                Color newBombCounterOutlineColor = piece.bombCounterOutlineColor;
                float newBombCounterOutlineWidth = piece.bombCounterOutlineWidth;
                Vector2 newBombCounterOffset = piece.bombCounterOffset;
                if (newSpecialBlockType == PieceSpecialBlockType.Bomb)
                {
                    newBombTimerSeconds = Mathf.Max(1f, EditorGUILayout.FloatField("Bomb Timer (seconds)", piece.bombTimerSeconds));
                    GUILayout.Label("Bomb Counter Text", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox(
                        "Font size is global. Adjust Bomb Counter Font Size in PieceVisualConfig.",
                        MessageType.Info);
                    newBombCounterTextColor = EditorGUILayout.ColorField("Text Color", piece.bombCounterTextColor);
                    newBombCounterOutlineColor = EditorGUILayout.ColorField("Outline Color", piece.bombCounterOutlineColor);
                    newBombCounterOutlineWidth = EditorGUILayout.Slider("Outline Width", piece.bombCounterOutlineWidth, 0f, 1f);
                    newBombCounterOffset = EditorGUILayout.Vector2Field("Position Offset", piece.bombCounterOffset);
                }

                string newLockKeyPieceId = string.Empty;
                if (newSpecialBlockType == PieceSpecialBlockType.Key)
                    DrawKeyPieceStatus(piece);
                else if (newSpecialBlockType == PieceSpecialBlockType.Lock)
                    newLockKeyPieceId = DrawLockKeySelector(piece);
                else if (newSpecialBlockType == PieceSpecialBlockType.Scissor)
                    DrawScissorPieceStatus(piece);
                else if (newSpecialBlockType == PieceSpecialBlockType.Rope)
                    DrawRopeScissorSelector(piece);

                // Rope links belong only to Rope pieces; leaving the type clears them.
                bool clearRopeLinks = newSpecialBlockType != PieceSpecialBlockType.Rope &&
                                      piece.ropeScissorPieceIds != null && piece.ropeScissorPieceIds.Count > 0;

                if (newName != piece.name || newColor != piece.color ||
                    newVisualId != piece.visualId || newPaletteId != piece.paletteId ||
                    newOrigin != piece.origin ||
                    newSpecialBlockType != piece.specialBlockType ||
                    newFrozenMoveCount != piece.frozenMoveCount ||
                    !Mathf.Approximately(newCounterFontSize, piece.iceCounterFontSize) ||
                    newCounterTextColor != piece.iceCounterTextColor ||
                    newCounterOutlineColor != piece.iceCounterOutlineColor ||
                    !Mathf.Approximately(newCounterOutlineWidth, piece.iceCounterOutlineWidth) ||
                    newCounterOffset != piece.iceCounterOffset ||
                    !Mathf.Approximately(newBombTimerSeconds, piece.bombTimerSeconds) ||
                    newBombCounterTextColor != piece.bombCounterTextColor ||
                    newBombCounterOutlineColor != piece.bombCounterOutlineColor ||
                    !Mathf.Approximately(newBombCounterOutlineWidth, piece.bombCounterOutlineWidth) ||
                    newBombCounterOffset != piece.bombCounterOffset ||
                    !string.Equals(newLockKeyPieceId, piece.lockKeyPieceId ?? string.Empty, System.StringComparison.Ordinal) ||
                    clearRopeLinks)
                {
                    Undo.RecordObject(level, "Edit puzzle piece");
                    piece.name = newName;
                    piece.color = newColor;
                    piece.paletteId = newPaletteId;
                    piece.visualId = newVisualId;
                    piece.origin = newOrigin;
                    piece.specialBlockType = newSpecialBlockType;
                    piece.frozenMoveCount = newFrozenMoveCount;
                    piece.iceCounterFontSize = newCounterFontSize;
                    piece.iceCounterTextColor = newCounterTextColor;
                    piece.iceCounterOutlineColor = newCounterOutlineColor;
                    piece.iceCounterOutlineWidth = newCounterOutlineWidth;
                    piece.iceCounterOffset = newCounterOffset;
                    piece.bombTimerSeconds = newBombTimerSeconds;
                    piece.bombCounterTextColor = newBombCounterTextColor;
                    piece.bombCounterOutlineColor = newBombCounterOutlineColor;
                    piece.bombCounterOutlineWidth = newBombCounterOutlineWidth;
                    piece.bombCounterOffset = newBombCounterOffset;
                    piece.lockKeyPieceId = newLockKeyPieceId;
                    if (clearRopeLinks)
                        piece.ropeScissorPieceIds.Clear();
                    MarkDirty();
                }

                EditorGUILayout.LabelField("Fine cells", piece.cells.Count.ToString());
                if (GUILayout.Button("Delete Piece"))
                {
                    Undo.RecordObject(level, "Delete puzzle piece");
                    RemoveJointsForPiece(piece.pieceId);
                    level.pieces.RemoveAt(selectedPiece);
                    ClearSelection();
                    MarkDirty();
                }
                return;
            }

            if (selectedPin >= 0 && selectedPin < level.pins.Count)
            {
                PinDefinition pin = level.pins[selectedPin];
                GUILayout.Label("Selected Pin", EditorStyles.boldLabel);
                string newName = EditorGUILayout.TextField("Name", pin.name);
                Vector2Int newCell = EditorGUILayout.Vector2IntField("Cell", pin.cell);
                float newRadius = Mathf.Max(.1f, EditorGUILayout.FloatField("Radius (fine cells)", pin.radiusInFineCells));
                Color newColor = EditorGUILayout.ColorField("Color", pin.color);
                if (newName != pin.name || newCell != pin.cell || !Mathf.Approximately(newRadius, pin.radiusInFineCells) || newColor != pin.color)
                {
                    Undo.RecordObject(level, "Edit pin");
                    pin.name = newName;
                    pin.cell = newCell;
                    pin.radiusInFineCells = newRadius;
                    pin.color = newColor;
                    MarkDirty();
                }
                if (GUILayout.Button("Delete Pin"))
                {
                    Undo.RecordObject(level, "Delete pin");
                    level.pins.RemoveAt(selectedPin);
                    ClearSelection();
                    MarkDirty();
                }
                return;
            }

            if (selectedObstacle >= 0 && selectedObstacle < level.obstacles.Count)
            {
                ObstacleDefinition obstacle = level.obstacles[selectedObstacle];
                GUILayout.Label("Selected Obstacle", EditorStyles.boldLabel);
                string newName = EditorGUILayout.TextField("Name", obstacle.name);
                int newRotation = EditorGUILayout.Popup("Rotation", obstacle.quarterTurns, new[] { "0°", "90°", "180°", "270°" });
                Color newColor = EditorGUILayout.ColorField("Color", obstacle.color);

                if (obstacle.usesGridCells)
                {
                    Vector2Int newGridCell = EditorGUILayout.Vector2IntField("Grid Cell", obstacle.gridCell);
                    Vector2Int newGridSize = EditorGUILayout.Vector2IntField("Size (cells)", obstacle.sizeInGridCells);
                    newGridSize.x = Mathf.Max(1, newGridSize.x);
                    newGridSize.y = Mathf.Max(1, newGridSize.y);

                    if (newName != obstacle.name || newGridCell != obstacle.gridCell ||
                        newGridSize != obstacle.sizeInGridCells || newRotation != obstacle.quarterTurns ||
                        newColor != obstacle.color)
                    {
                        Undo.RecordObject(level, "Edit modular obstacle");
                        obstacle.name = newName;
                        obstacle.gridCell = newGridCell;
                        obstacle.sizeInGridCells = newGridSize;
                        obstacle.quarterTurns = newRotation;
                        obstacle.color = newColor;
                        MarkDirty();
                    }
                }
                else
                {
                    EditorGUILayout.HelpBox(
                        "This is a fine-grid obstacle. (Thin obstacle or legacy)",
                        MessageType.Info);
                    
                    Vector2Int newCentre = EditorGUILayout.Vector2IntField("Fine Grid Centre", obstacle.centreCell);
                    Vector2Int newFineSize = EditorGUILayout.Vector2IntField("Fine Grid Size", obstacle.sizeInFineCells);
                    
                    if (newName != obstacle.name || newRotation != obstacle.quarterTurns || newColor != obstacle.color ||
                        newCentre != obstacle.centreCell || newFineSize != obstacle.sizeInFineCells)
                    {
                        Undo.RecordObject(level, "Edit fine-grid obstacle");
                        obstacle.name = newName;
                        obstacle.quarterTurns = newRotation;
                        obstacle.color = newColor;
                        obstacle.centreCell = newCentre;
                        obstacle.sizeInFineCells = newFineSize;
                        MarkDirty();
                    }
                    if (GUILayout.Button("Convert Obstacle to Grid Cells"))
                    {
                        Undo.RecordObject(level, "Convert obstacle to modular grid");
                        ConvertObstacleToGrid(obstacle);
                        MarkDirty();
                    }
                }
                if (GUILayout.Button("Delete Obstacle"))
                {
                    Undo.RecordObject(level, "Delete obstacle");
                    level.obstacles.RemoveAt(selectedObstacle);
                    ClearSelection();
                    MarkDirty();
                }
                return;
            }

            if (selectedShredder >= 0 && selectedShredder < level.shredders.Count)
            {
                ShredderDefinition shredder = level.shredders[selectedShredder];
                GUILayout.Label("Selected Shredder", EditorStyles.boldLabel);
                string newName = EditorGUILayout.TextField("Name", shredder.name);
                Vector2Int newCell = EditorGUILayout.Vector2IntField("Cell", shredder.cell);
                float newRadius = Mathf.Max(.5f, EditorGUILayout.FloatField("Radius (fine cells)", shredder.radiusInFineCells));
                float newSpeed = Mathf.Max(0f, EditorGUILayout.FloatField("Rotation Speed", shredder.rotationSpeed));
                bool newClockwise = EditorGUILayout.Toggle("Clockwise", shredder.clockwise);

                if (newName != shredder.name || newCell != shredder.cell ||
                    !Mathf.Approximately(newRadius, shredder.radiusInFineCells) ||
                    !Mathf.Approximately(newSpeed, shredder.rotationSpeed) || newClockwise != shredder.clockwise)
                {
                    Undo.RecordObject(level, "Edit shredder");
                    shredder.name = newName;
                    shredder.cell = newCell;
                    shredder.radiusInFineCells = newRadius;
                    shredder.rotationSpeed = newSpeed;
                    shredder.clockwise = newClockwise;
                    MarkDirty();
                }

                if (GUILayout.Button("Delete Shredder"))
                {
                    Undo.RecordObject(level, "Delete shredder");
                    level.shredders.RemoveAt(selectedShredder);
                    ClearSelection();
                    MarkDirty();
                }
                return;
            }

            if (selectedBox >= 0 && selectedBox < level.boxes.Count)
            {
                BoxRevealDefinition box = level.boxes[selectedBox];
                GUILayout.Label("Selected Box Area", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Bounds", $"{box.bounds.origin} / {box.bounds.size} fine cells");
                if (GUILayout.Button(box.editorLocked ? "Unlock Box Overlay" : "Lock Box Overlay"))
                    ToggleBoxEditorLock(selectedBox);
                return;
            }

            if (selectedElevator >= 0 && selectedElevator < level.elevators.Count)
            {
                ElevatorRevealDefinition elevator = level.elevators[selectedElevator];
                GUILayout.Label("Selected Elevator Area", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Bounds", $"{elevator.bounds.origin} / {elevator.bounds.size} fine cells");
                if (GUILayout.Button(elevator.editorLocked ? "Unlock Elevator Overlay" : "Lock Elevator Overlay"))
                    ToggleElevatorEditorLock(selectedElevator);
                return;
            }

            EditorGUILayout.HelpBox("Select a piece, pin, obstacle, shredder, Box, or Elevator to edit its properties.", MessageType.None);
        }

        private void DrawJointAuthoring()
        {
            GUILayout.Label("Combined Joints", EditorStyles.boldLabel);
            bool canCombine = CanCombineSelectedPieces();
            bool hasSelectedJoints = SelectionContainsJointMember();
            GUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!canCombine))
            {
                if (GUILayout.Button("Combine Selected"))
                    CombineSelectedPieces();
            }

            using (new EditorGUI.DisabledScope(!hasSelectedJoints))
            {
                if (GUILayout.Button("Uncombine"))
                    UncombineSelectedPieces();
            }
            GUILayout.EndHorizontal();

            EditorGUILayout.HelpBox(
                "Combine adds a joint for every touching full block edge. A hammer hit removes joints attached to its block; the group separates only when no graph path remains.",
                MessageType.None);

            if (level.joints == null || level.joints.Count == 0)
                return;

            for (int index = level.joints.Count - 1; index >= 0; index--)
            {
                JointDefinition joint = level.joints[index];
                string label = JointLabel(joint, index);
                GUILayout.BeginHorizontal();
                GUILayout.Label(label, EditorStyles.miniLabel);
                if (GUILayout.Button("Remove", GUILayout.Width(62f)))
                {
                    Undo.RecordObject(level, "Remove combined joint");
                    level.joints.RemoveAt(index);
                    MarkDirty();
                }
                GUILayout.EndHorizontal();
            }
        }

        private void EnsurePaletteOptionsLoaded()
        {
            if (cachedVisualConfig == null)
                cachedVisualConfig = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>(PieceVisualConfigPath);

            int count = cachedVisualConfig != null ? cachedVisualConfig.PaletteDefinitions.Count : 0;
            if (cachedPaletteIds.Length == count + 1)
                return;

            cachedPaletteIds = new string[count + 1];
            cachedPaletteLabels = new string[count + 1];
            for (int index = 0; index < count; index++)
            {
                string id = cachedVisualConfig.PaletteDefinitions[index].PaletteId;
                cachedPaletteIds[index] = id;
                cachedPaletteLabels[index] = id;
            }

            cachedPaletteIds[count] = null;
            cachedPaletteLabels[count] = "Custom / Manual";
        }

        private string DrawPiecePaletteSelector(ref Color color, string currentPaletteId, bool colorChanged)
        {
            string resolvedPalette = colorChanged
                ? PiecePaletteMigration.ResolvePaletteId(color)
                : (currentPaletteId ?? string.Empty);

            EnsurePaletteOptionsLoaded();
            int customIndex = cachedPaletteIds.Length - 1;
            int currentIndex = customIndex;
            for (int index = 0; index < customIndex; index++)
            {
                if (string.Equals(cachedPaletteIds[index], resolvedPalette, System.StringComparison.Ordinal))
                {
                    currentIndex = index;
                    break;
                }
            }

            int chosenIndex = EditorGUILayout.Popup(
                new GUIContent("Material Palette", "PieceVisualConfig palette ID rendered in Play Mode."),
                currentIndex,
                cachedPaletteLabels);
            if (chosenIndex != currentIndex)
            {
                if (chosenIndex >= 0 && chosenIndex < customIndex)
                {
                    resolvedPalette = cachedPaletteIds[chosenIndex] ?? string.Empty;
                    if (cachedVisualConfig != null &&
                        cachedVisualConfig.TryGetPaletteMaterial(resolvedPalette, out Material material))
                    {
                        color = RuntimePieceFactory.ResolvePresentationMaterialColor(material, color);
                    }
                }
                else
                {
                    resolvedPalette = string.Empty;
                }
            }

            if (chosenIndex == customIndex)
            {
                resolvedPalette = EditorGUILayout.TextField(
                    new GUIContent("Custom Palette ID", "Manual PieceVisualConfig palette ID or leave blank for Color tint."),
                    resolvedPalette);
            }

            string suggestedPalette = PiecePaletteMigration.ResolvePaletteId(color);
            if (!string.Equals(suggestedPalette, resolvedPalette, System.StringComparison.Ordinal))
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"Color suggests '{suggestedPalette}'", EditorStyles.miniLabel);
                if (GUILayout.Button($"Use {suggestedPalette}", GUILayout.Width(118f)))
                    resolvedPalette = suggestedPalette;
                EditorGUILayout.EndHorizontal();
            }

            return resolvedPalette;
        }

        private bool CanCombineSelectedPieces()
        {
            if (selectedPieceIndices.Count < 2)
                return false;

            foreach (int index in selectedPieceIndices)
            {
                if (index < 0 || index >= level.pieces.Count)
                    return false;
            }

            return CountCandidateJoints() > 0;
        }

        private bool SelectionContainsJointMember()
        {
            if (selectedPieceIndices.Count == 0 || level.joints == null)
                return false;

            for (int jointIndex = 0; jointIndex < level.joints.Count; jointIndex++)
            {
                JointDefinition joint = level.joints[jointIndex];
                if (joint == null || joint.endpointA == null || joint.endpointB == null)
                    continue;

                if (SelectedPieceIdMatches(joint.endpointA.pieceId) ||
                    SelectedPieceIdMatches(joint.endpointB.pieceId))
                {
                    return true;
                }
            }

            return false;
        }

        private bool SelectedPieceIdMatches(string pieceId)
        {
            foreach (int index in selectedPieceIndices)
            {
                if (index >= 0 && index < level.pieces.Count && level.pieces[index].pieceId == pieceId)
                    return true;
            }

            return false;
        }

        private void CombineSelectedPieces()
        {
            Undo.RecordObject(level, "Combine puzzle pieces");
            EnsurePieceIds();
            if (level.joints == null)
                level.joints = new List<JointDefinition>();

            int added = AddCandidateJoints();
            if (added == 0)
            {
                ShowNotification(new GUIContent("Selected pieces do not share a complete block edge."));
                return;
            }

            MarkDirty();
            ShowNotification(new GUIContent($"Added {added} combined joint{(added == 1 ? string.Empty : "s")}."));
        }

        private void UncombineSelectedPieces()
        {
            Undo.RecordObject(level, "Uncombine puzzle pieces");
            int removed = 0;
            for (int index = level.joints.Count - 1; index >= 0; index--)
            {
                JointDefinition joint = level.joints[index];
                if (joint == null || joint.endpointA == null || joint.endpointB == null ||
                    !SelectedPieceIdMatches(joint.endpointA.pieceId) &&
                    !SelectedPieceIdMatches(joint.endpointB.pieceId))
                {
                    continue;
                }

                level.joints.RemoveAt(index);
                removed++;
            }

            if (removed > 0)
            {
                MarkDirty();
                ShowNotification(new GUIContent($"Removed {removed} combined joint{(removed == 1 ? string.Empty : "s")}."));
            }
        }

        private int CountCandidateJoints()
        {
            int count = 0;
            for (int firstIndex = 0; firstIndex < level.pieces.Count; firstIndex++)
            {
                if (!selectedPieceIndices.Contains(firstIndex))
                    continue;

                for (int secondIndex = firstIndex + 1; secondIndex < level.pieces.Count; secondIndex++)
                {
                    if (!selectedPieceIndices.Contains(secondIndex))
                        continue;

                    count += CountCandidateJoints(level.pieces[firstIndex], level.pieces[secondIndex]);
                }
            }

            return count;
        }

        private int AddCandidateJoints()
        {
            int added = 0;
            for (int firstIndex = 0; firstIndex < level.pieces.Count; firstIndex++)
            {
                if (!selectedPieceIndices.Contains(firstIndex))
                    continue;

                for (int secondIndex = firstIndex + 1; secondIndex < level.pieces.Count; secondIndex++)
                {
                    if (!selectedPieceIndices.Contains(secondIndex))
                        continue;

                    added += AddCandidateJoints(level.pieces[firstIndex], level.pieces[secondIndex]);
                }
            }

            return added;
        }

        private int CountCandidateJoints(PieceDefinition first, PieceDefinition second)
        {
            List<BlockModule> firstModules = CollectBlockModules(first);
            List<BlockModule> secondModules = CollectBlockModules(second);
            int count = 0;
            for (int firstModuleIndex = 0; firstModuleIndex < firstModules.Count; firstModuleIndex++)
            for (int secondModuleIndex = 0; secondModuleIndex < secondModules.Count; secondModuleIndex++)
            {
                if (AreAdjacent(firstModules[firstModuleIndex].GridCell, secondModules[secondModuleIndex].GridCell) &&
                    !JointExists(first, firstModules[firstModuleIndex], second, secondModules[secondModuleIndex]))
                {
                    count++;
                }
            }

            return count;
        }

        private int AddCandidateJoints(PieceDefinition first, PieceDefinition second)
        {
            List<BlockModule> firstModules = CollectBlockModules(first);
            List<BlockModule> secondModules = CollectBlockModules(second);
            int added = 0;
            for (int firstModuleIndex = 0; firstModuleIndex < firstModules.Count; firstModuleIndex++)
            for (int secondModuleIndex = 0; secondModuleIndex < secondModules.Count; secondModuleIndex++)
            {
                BlockModule firstModule = firstModules[firstModuleIndex];
                BlockModule secondModule = secondModules[secondModuleIndex];
                if (!AreAdjacent(firstModule.GridCell, secondModule.GridCell) ||
                    JointExists(first, firstModule, second, secondModule))
                {
                    continue;
                }

                level.joints.Add(new JointDefinition
                {
                    jointId = System.Guid.NewGuid().ToString("N"),
                    endpointA = new JointEndpointDefinition
                    {
                        pieceId = first.pieceId,
                        localBlockOrigin = firstModule.LocalOrigin
                    },
                    endpointB = new JointEndpointDefinition
                    {
                        pieceId = second.pieceId,
                        localBlockOrigin = secondModule.LocalOrigin
                    }
                });
                added++;
            }

            return added;
        }

        private bool JointExists(
            PieceDefinition first,
            BlockModule firstModule,
            PieceDefinition second,
            BlockModule secondModule)
        {
            if (level.joints == null)
                return false;

            for (int index = 0; index < level.joints.Count; index++)
            {
                JointDefinition joint = level.joints[index];
                if (joint == null || joint.endpointA == null || joint.endpointB == null)
                    continue;

                bool direct = joint.endpointA.pieceId == first.pieceId &&
                              joint.endpointA.localBlockOrigin == firstModule.LocalOrigin &&
                              joint.endpointB.pieceId == second.pieceId &&
                              joint.endpointB.localBlockOrigin == secondModule.LocalOrigin;
                bool inverse = joint.endpointB.pieceId == first.pieceId &&
                               joint.endpointB.localBlockOrigin == firstModule.LocalOrigin &&
                               joint.endpointA.pieceId == second.pieceId &&
                               joint.endpointA.localBlockOrigin == secondModule.LocalOrigin;
                if (direct || inverse)
                    return true;
            }

            return false;
        }

        private void RemoveJointsForPiece(string pieceId)
        {
            if (string.IsNullOrEmpty(pieceId) || level.joints == null)
                return;

            for (int index = level.joints.Count - 1; index >= 0; index--)
            {
                JointDefinition joint = level.joints[index];
                if (joint != null && ((joint.endpointA != null && joint.endpointA.pieceId == pieceId) ||
                                      (joint.endpointB != null && joint.endpointB.pieceId == pieceId)))
                {
                    level.joints.RemoveAt(index);
                }
            }
        }

        private void RemoveInvalidJoints()
        {
            if (level.joints == null)
                return;

            for (int index = level.joints.Count - 1; index >= 0; index--)
            {
                JointDefinition joint = level.joints[index];
                if (joint == null || joint.endpointA == null || joint.endpointB == null ||
                    !TryGetJointPieces(joint, out PieceDefinition pieceA, out PieceDefinition pieceB) ||
                    pieceA == pieceB ||
                    !TryGetBlockModule(pieceA, joint.endpointA.localBlockOrigin, out BlockModule moduleA) ||
                    !TryGetBlockModule(pieceB, joint.endpointB.localBlockOrigin, out BlockModule moduleB) ||
                    !AreAdjacent(moduleA.GridCell, moduleB.GridCell))
                {
                    level.joints.RemoveAt(index);
                }
            }
        }

        private string JointLabel(JointDefinition joint, int index)
        {
            if (joint == null || joint.endpointA == null || joint.endpointB == null)
                return $"Joint {index + 1} (invalid)";

            return $"{PieceNameForId(joint.endpointA.pieceId)} ↔ {PieceNameForId(joint.endpointB.pieceId)}";
        }

        private string PieceNameForId(string pieceId)
        {
            return TryGetJointPiece(pieceId, out PieceDefinition piece, out _) ? piece.name : "Missing piece";
        }

        private void DrawValidation()
        {
            GUILayout.Label("Modular Validation", EditorStyles.boldLabel);
            if (GUILayout.Button(validationIsCurrent ? "Re-run Validation" : "Run Validation"))
                RunValidation();

            if (!validationIsCurrent)
            {
                EditorGUILayout.HelpBox(
                    "Run validation after editing to check modular blocks, touch size, exits, and piece routes.",
                    MessageType.None);
                return;
            }

            if (validationMessages.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Modular grid, touch size, and exit paths are valid.",
                    MessageType.Info);
                return;
            }

            foreach (string message in validationMessages)
                EditorGUILayout.HelpBox(message, MessageType.Warning);
        }

        private void RunValidation()
        {
            validationMessages.Clear();
            validationIsCurrent = true;

            if (level.subdivisions != GravityGridMetrics.FineCellsPerGridCell)
            {
                validationMessages.Add(
                    $"Internal fine grid is {level.subdivisions}; modular levels use {GravityGridMetrics.FineCellsPerGridCell}.");
            }

            float estimatedCellPoints = GravityGridMetrics.EstimatedCellSizeInPoints(
                level.boardColumns,
                level.boardRows);
            if (estimatedCellPoints < GravityGridMetrics.MinimumTouchTargetPoints)
            {
                validationMessages.Add(
                    $"A 1-cell block is approximately {estimatedCellPoints:0} pt on a portrait phone. " +
                    $"Keep it at least {GravityGridMetrics.MinimumTouchTargetPoints:0} pt.");
            }

            if (!Mathf.Approximately(level.exitWidth, Mathf.Round(level.exitWidth)))
                validationMessages.Add("Exit width must be a whole number of grid cells.");

            int exitCells = Mathf.Clamp(Mathf.RoundToInt(level.exitWidth), 1, level.boardColumns);
            if ((level.boardColumns - exitCells) % 2 != 0)
            {
                validationMessages.Add(
                    "The centred exit cuts through a grid cell. Use an exit width with the same odd/even parity as Columns.");
            }

            // Validation for legacy fine-cell cut-outs was removed since Thin Map Cell is supported.

            // Validation for legacy fine-grid obstacles was removed 
            // since fine-grid obstacles are now used as thin obstacles.

            foreach (PieceDefinition piece in level.pieces)
            {
                ValidatePieceModules(piece);

                if (!HasExitPath(piece, 0))
                {
                    validationMessages.Add($"{piece.name} has no collision-free route to the bottom exit.");
                }
            }

            ValidateJoints();
            ValidateRevealAreas("Box", level.boxes);
            ValidateRevealAreas("Elevator", level.elevators);
            FrozenShredderLevelValidation.Collect(level, validationMessages);
        }

        private void ValidateRevealAreas<T>(string kindLabel, IReadOnlyList<T> areas)
            where T : RevealAreaDefinition
        {
            if (areas == null)
                return;

            for (int areaIndex = 0; areaIndex < areas.Count; areaIndex++)
            {
                RevealAreaDefinition area = areas[areaIndex];
                if (area == null || area.hiddenPieces == null)
                    continue;

                for (int pieceIndex = 0; pieceIndex < area.hiddenPieces.Count; pieceIndex++)
                {
                    PieceDefinition piece = area.hiddenPieces[pieceIndex];
                    if (piece == null || piece.cells == null || piece.cells.Count == 0)
                        continue;

                    if (!PieceIsFullyInsideRevealArea(piece, area.bounds))
                    {
                        validationMessages.Add(
                            $"{kindLabel} '{area.name}' has hidden piece '{piece.name}' outside its bounds.");
                    }
                }
            }
        }

        private void ValidateJoints()
        {
            if (level.joints == null)
                return;

            HashSet<string> jointIds = new HashSet<string>();
            for (int index = 0; index < level.joints.Count; index++)
            {
                JointDefinition joint = level.joints[index];
                if (joint == null || joint.endpointA == null || joint.endpointB == null ||
                    string.IsNullOrEmpty(joint.jointId) || !jointIds.Add(joint.jointId))
                {
                    validationMessages.Add($"Joint #{index + 1} has a missing or duplicate identity.");
                    continue;
                }

                if (!TryGetJointPieces(joint, out PieceDefinition pieceA, out PieceDefinition pieceB) ||
                    pieceA == pieceB)
                {
                    validationMessages.Add($"Joint #{index + 1} must connect two different pieces owned by the board or by the same Box/Elevator.");
                    continue;
                }

                if (!TryGetBlockModule(pieceA, joint.endpointA.localBlockOrigin, out BlockModule moduleA) ||
                    !TryGetBlockModule(pieceB, joint.endpointB.localBlockOrigin, out BlockModule moduleB) ||
                    !AreAdjacent(moduleA.GridCell, moduleB.GridCell))
                {
                    validationMessages.Add($"Joint #{index + 1} no longer joins two adjacent complete block modules.");
                }
            }
        }

        private void ValidatePieceModules(PieceDefinition piece)
        {
            Dictionary<Vector2Int, HashSet<Vector2Int>> blocksByGridCell =
                new Dictionary<Vector2Int, HashSet<Vector2Int>>();
            int blockCellCount = 0;

            foreach (PieceCellDefinition cell in piece.cells)
            {
                if (cell.type != PieceCellType.Block)
                    continue;

                blockCellCount++;
                Vector2Int absolute = piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns);
                Vector2Int gridCell = FineToGridCell(absolute);
                if (!blocksByGridCell.TryGetValue(gridCell, out HashSet<Vector2Int> occupied))
                {
                    occupied = new HashSet<Vector2Int>();
                    blocksByGridCell.Add(gridCell, occupied);
                }
                occupied.Add(absolute);
            }

            if (blockCellCount == 0)
            {
                validationMessages.Add($"{piece.name} has no full-cell block core; it is made only from fine hook cells.");
                return;
            }

            int expectedCells = level.subdivisions * level.subdivisions;
            foreach (KeyValuePair<Vector2Int, HashSet<Vector2Int>> module in blocksByGridCell)
            {
                if (module.Value.Count != expectedCells)
                {
                    validationMessages.Add(
                        $"{piece.name} has a partial block at grid cell {module.Key}. Repaint or erase the complete module.");
                }
            }

            if (piece.cells.Count == 0)
                return;

            GetPieceFineBounds(piece, out Vector2Int minimum, out Vector2Int maximum);
            float estimatedCellPoints = GravityGridMetrics.EstimatedCellSizeInPoints(
                level.boardColumns,
                level.boardRows);
            float shortSideInCells = Mathf.Min(
                maximum.x - minimum.x + 1,
                maximum.y - minimum.y + 1) / (float)level.subdivisions;
            if (shortSideInCells * estimatedCellPoints < GravityGridMetrics.MinimumTouchTargetPoints)
            {
                validationMessages.Add(
                    $"{piece.name}'s short side is too small for comfortable touch selection at this grid density.");
            }
        }

        private void DrawCanvas(Rect area)
        {
            EditorGUI.DrawRect(area, new Color(.095f, .1f, .13f));
            // Reserve one coarse row (plus a small gap and column labels) under
            // the board for the shredder strip, aligned to the board columns.
            const float StripLabelHeight = 16f;
            float stripFineRows = FrozenShredderEditorStrip.StripHeightInFineCells(level) +
                                  FrozenShredderEditorStrip.GapInFineCells(level);
            float cellSize = Mathf.Min(
                (area.width - 56f) / level.FineColumns,
                (area.height - 56f - StripLabelHeight) / (level.FineRows + stripFineRows));
            cellSize = Mathf.Max(4f, cellSize);
            Vector2 boardSize = new Vector2(level.FineColumns * cellSize, level.FineRows * cellSize);
            float totalHeight = boardSize.y + stripFineRows * cellSize + StripLabelHeight;
            Rect board = new Rect(
                area.center.x - boardSize.x * .5f,
                area.center.y - totalHeight * .5f,
                boardSize.x,
                boardSize.y);
            Rect shredderStrip = FrozenShredderEditorStrip.GetStripRect(level, board, cellSize);

            DrawBoardShape(board, cellSize);
            DrawRevealAreasOnCanvas(board, cellSize);
            DrawObstacles(board, cellSize);
            DrawPins(board, cellSize);
            DrawShredders(board, cellSize);
            DrawPieces(board, cellSize);
            DrawJoints(board, cellSize);
            DrawLockedRevealAreaForeground(board, cellSize);
            DrawGrid(board, cellSize);
            FrozenShredderEditorStrip.Draw(level, shredderStrip, selectedFrozenShredder);
            DrawSelectionBox();
            int previousFrozenSelection = selectedFrozenShredder;
            int frozenSelection = selectedFrozenShredder;
            if (FrozenShredderEditorStrip.HandleInput(
                    level,
                    shredderStrip,
                    tool == EditTool.Erase,
                    ref frozenSelection,
                    out bool frozenDataChanged))
            {
                if (frozenSelection != previousFrozenSelection)
                    ClearSelection();
                selectedFrozenShredder = frozenSelection;
                if (frozenDataChanged)
                    MarkDirty();
                else
                    Repaint();
                return;
            }

            HandleCanvasInput(board, cellSize);
        }

        private void DrawRevealAreasOnCanvas(Rect board, float cellSize)
        {
            // Elevator is drawn first so an overlapping Box remains visibly in
            // front, matching the runtime presentation contract.
            for (int index = 0; index < level.elevators.Count; index++)
                DrawRevealAreaOverlay(
                    board,
                    cellSize,
                    level.elevators[index],
                    new Color(.18f, .62f, .95f, .18f),
                    selectedElevator == index,
                    "ELEVATOR");

            for (int index = 0; index < level.boxes.Count; index++)
                DrawRevealAreaOverlay(
                    board,
                    cellSize,
                    level.boxes[index],
                    new Color(1f, .62f, .18f, .18f),
                    selectedBox == index,
                    "BOX");

        }

        private void DrawRevealAreaOverlay(
            Rect board,
            float cellSize,
            RevealAreaDefinition area,
            Color unlockedColor,
            bool selected,
            string label)
        {
            if (area == null)
                return;

            DrawRevealAreaOverlay(
                board,
                cellSize,
                area.bounds,
                area.editorLocked ? new Color(.34f, .36f, .41f, .58f) : unlockedColor,
                selected,
                area.editorLocked ? $"{label} · LOCKED" : label);
        }

        private void DrawRevealAreaOverlay(
            Rect board,
            float cellSize,
            RevealAreaBounds bounds,
            Color fill,
            bool selected,
            string label)
        {
            Rect rect = RevealAreaRect(board, cellSize, bounds);
            EditorGUI.DrawRect(rect, fill);
            Handles.BeginGUI();
            Handles.color = selected ? Color.white : new Color(fill.r, fill.g, fill.b, .9f);
            Handles.DrawAAPolyLine( selected ? 2.5f : 1.5f,
                new Vector3(rect.xMin, rect.yMin), new Vector3(rect.xMax, rect.yMin),
                new Vector3(rect.xMax, rect.yMax), new Vector3(rect.xMin, rect.yMax),
                new Vector3(rect.xMin, rect.yMin));
            Handles.EndGUI();

            GUIStyle labelStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.UpperLeft,
                normal = { textColor = selected ? Color.white : new Color(1f, 1f, 1f, .78f) }
            };
            GUI.Label(new Rect(rect.x + 4f, rect.y + 3f, rect.width - 8f, 18f), label, labelStyle);
        }

        private void DrawLockedRevealAreaForeground(Rect board, float cellSize)
        {
            for (int index = 0; index < level.elevators.Count; index++)
            {
                ElevatorRevealDefinition elevator = level.elevators[index];
                if (elevator == null || !elevator.editorLocked)
                    continue;

                Rect rect = RevealAreaRect(board, cellSize, elevator.bounds);
                Handles.BeginGUI();
                Handles.color = new Color(.78f, .8f, .86f, 1f);
                Handles.DrawAAPolyLine(2.5f,
                    new Vector3(rect.xMin, rect.yMin), new Vector3(rect.xMax, rect.yMin),
                    new Vector3(rect.xMax, rect.yMax), new Vector3(rect.xMin, rect.yMax),
                    new Vector3(rect.xMin, rect.yMin));
                Handles.EndGUI();

                GUIStyle labelStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    alignment = TextAnchor.UpperLeft,
                    normal = { textColor = new Color(.9f, .92f, .97f, 1f) }
                };
                GUI.Label(
                    new Rect(rect.x + 4f, rect.y + 3f, rect.width - 8f, 18f),
                    "ELEVATOR · LOCKED",
                    labelStyle);
            }
        }

        private void DrawSelectionBox()
        {
            if (!selectionBoxActive)
                return;

            Rect rect = Rect.MinMaxRect(
                Mathf.Min(selectionBoxStart.x, selectionBoxCurrent.x),
                Mathf.Min(selectionBoxStart.y, selectionBoxCurrent.y),
                Mathf.Max(selectionBoxStart.x, selectionBoxCurrent.x),
                Mathf.Max(selectionBoxStart.y, selectionBoxCurrent.y));
            EditorGUI.DrawRect(rect, new Color(.35f, .7f, 1f, .16f));
            Handles.BeginGUI();
            Handles.color = new Color(.55f, .82f, 1f);
            Handles.DrawAAPolyLine(1.5f,
                new Vector3(rect.xMin, rect.yMin), new Vector3(rect.xMax, rect.yMin),
                new Vector3(rect.xMax, rect.yMax), new Vector3(rect.xMin, rect.yMax),
                new Vector3(rect.xMin, rect.yMin));
            Handles.EndGUI();
        }

        private void DrawBoardShape(Rect board, float cellSize)
        {
            EditorGUI.DrawRect(board, new Color(.035f, .04f, .055f));
            Color alternate = Color.Lerp(level.backgroundColor, Color.white, .08f);

            for (int y = 0; y < level.FineRows; y++)
            {
                for (int x = 0; x < level.FineColumns; x++)
                {
                    Vector2Int cell = new Vector2Int(x, y);
                    if (!IsFineCellActive(cell))
                    {
                        EditorGUI.DrawRect(CellRect(board, cellSize, cell), InactiveMapShapeColor);
                        continue;
                    }

                    Rect rect = CellRect(board, cellSize, cell);
                    EditorGUI.DrawRect(
                        rect,
                        (x / level.subdivisions + y / level.subdivisions) % 2 == 0
                            ? level.backgroundColor
                            : alternate);
                }
            }

            Handles.BeginGUI();
            Handles.color = level.frameColor;
            float framePreviewThickness = Mathf.Max(
                1f,
                cellSize * level.subdivisions * level.frameThickness);
            for (int y = 0; y < level.FineRows; y++)
            {
                for (int x = 0; x < level.FineColumns; x++)
                {
                    Vector2Int cell = new Vector2Int(x, y);
                    if (!IsFineCellActive(cell))
                        continue;

                    Rect rect = CellRect(board, cellSize, cell);
                    if (!IsFineCellActive(cell + Vector2Int.left))
                        Handles.DrawAAPolyLine(framePreviewThickness, new Vector3(rect.x, rect.y), new Vector3(rect.x, rect.yMax));
                    if (!IsFineCellActive(cell + Vector2Int.right))
                        Handles.DrawAAPolyLine(framePreviewThickness, new Vector3(rect.xMax, rect.y), new Vector3(rect.xMax, rect.yMax));
                    if (!IsFineCellActive(cell + Vector2Int.up))
                        Handles.DrawAAPolyLine(framePreviewThickness, new Vector3(rect.x, rect.y), new Vector3(rect.xMax, rect.y));
                    if (!IsFineCellActive(cell + Vector2Int.down) &&
                        !(cell.y == 0 && IsFineColumnInsideExit(cell.x)))
                        Handles.DrawAAPolyLine(framePreviewThickness, new Vector3(rect.x, rect.yMax), new Vector3(rect.xMax, rect.yMax));
                }
            }
            Handles.EndGUI();
        }

        private void DrawGrid(Rect board, float cellSize)
        {
            Handles.BeginGUI();
            for (int x = 0; x <= level.FineColumns; x++)
            {
                bool major = x % level.subdivisions == 0;
                Handles.color = major ? new Color(1f, 1f, 1f, .28f) : new Color(1f, 1f, 1f, .09f);
                float px = board.x + x * cellSize;
                Handles.DrawLine(new Vector3(px, board.y), new Vector3(px, board.yMax));
            }
            for (int y = 0; y <= level.FineRows; y++)
            {
                bool major = y % level.subdivisions == 0;
                Handles.color = major ? new Color(1f, 1f, 1f, .28f) : new Color(1f, 1f, 1f, .09f);
                float py = board.y + y * cellSize;
                Handles.DrawLine(new Vector3(board.x, py), new Vector3(board.xMax, py));
            }
            Handles.color = Color.white;
            Handles.DrawAAPolyLine(2f,
                new Vector3(board.x, board.y), new Vector3(board.xMax, board.y),
                new Vector3(board.xMax, board.yMax), new Vector3(board.x, board.yMax),
                new Vector3(board.x, board.y));
            Handles.EndGUI();
        }

        private void DrawPieces(Rect board, float cellSize)
        {
            for (int pieceIndex = 0; pieceIndex < level.pieces.Count; pieceIndex++)
            {
                PieceDefinition piece = level.pieces[pieceIndex];
                Rect pieceBounds = default;
                bool hasVisibleCell = false;
                foreach (PieceCellDefinition cell in piece.cells)
                {
                    Vector2Int absolute = piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns);
                    if (!IsInside(absolute))
                        continue;

                    Rect rect = CellRect(board, cellSize, absolute);
                    if (hasVisibleCell)
                    {
                        float xMin = Mathf.Min(pieceBounds.xMin, rect.xMin);
                        float yMin = Mathf.Min(pieceBounds.yMin, rect.yMin);
                        float xMax = Mathf.Max(pieceBounds.xMax, rect.xMax);
                        float yMax = Mathf.Max(pieceBounds.yMax, rect.yMax);
                        pieceBounds = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
                    }
                    else
                    {
                        pieceBounds = rect;
                        hasVisibleCell = true;
                    }

                    Color color = cell.type == PieceCellType.Hook
                        ? Color.Lerp(piece.color, Color.white, .22f)
                        : piece.color;
                    EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), color);
                    if (piece.specialBlockType == PieceSpecialBlockType.Bomb)
                    {
                        EditorGUI.DrawRect(
                            new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f),
                            new Color(.35f, .08f, .06f, .52f));
                    }
                    else if (piece.specialBlockType == PieceSpecialBlockType.Key ||
                             piece.specialBlockType == PieceSpecialBlockType.Lock)
                    {
                        Color keyLockTint = piece.specialBlockType == PieceSpecialBlockType.Key
                            ? new Color(1f, .82f, .2f, .45f)
                            : new Color(.2f, .2f, .25f, .45f);
                        EditorGUI.DrawRect(
                            new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f),
                            keyLockTint);
                    }
                    else if (piece.specialBlockType == PieceSpecialBlockType.Scissor ||
                             piece.specialBlockType == PieceSpecialBlockType.Rope)
                    {
                        Color ropeScissorTint = piece.specialBlockType == PieceSpecialBlockType.Scissor
                            ? new Color(.85f, .85f, .9f, .4f)
                            : new Color(.45f, .3f, .15f, .45f);
                        EditorGUI.DrawRect(
                            new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f),
                            ropeScissorTint);
                    }
                    else if (piece.frozenMoveCount > 0)
                    {
                        Color ice = new Color(.55f, .9f, 1f, .48f);
                        EditorGUI.DrawRect(
                            new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f),
                            ice);
                    }
                }

                if (piece.specialBlockType == PieceSpecialBlockType.Bomb && hasVisibleCell)
                {
                    float worldToEditorPixels = cellSize * level.subdivisions;
                    pieceBounds.position += new Vector2(
                        piece.bombCounterOffset.x * worldToEditorPixels,
                        -piece.bombCounterOffset.y * worldToEditorPixels);
                    DrawBombCounterPreview(pieceBounds, piece);
                }
                else if ((piece.specialBlockType == PieceSpecialBlockType.Key ||
                          piece.specialBlockType == PieceSpecialBlockType.Lock) && hasVisibleCell)
                {
                    DrawKeyLockPreview(pieceBounds, piece);
                }
                else if (piece.specialBlockType == PieceSpecialBlockType.Scissor && hasVisibleCell)
                {
                    DrawScissorPreview(pieceBounds, piece);
                }
                else if (piece.specialBlockType == PieceSpecialBlockType.Rope && hasVisibleCell)
                {
                    DrawRopePreview(pieceBounds, piece);
                }
                else if (piece.frozenMoveCount > 0 && hasVisibleCell)
                {
                    DrawIceCounterPreview(pieceBounds, piece);
                }

                if (selectedPieceIndices.Contains(pieceIndex) && hasVisibleCell)
                {
                    Handles.BeginGUI();
                    Handles.color = Color.white;
                    Handles.DrawAAPolyLine(2f,
                        new Vector3(pieceBounds.xMin, pieceBounds.yMin), new Vector3(pieceBounds.xMax, pieceBounds.yMin),
                        new Vector3(pieceBounds.xMax, pieceBounds.yMax), new Vector3(pieceBounds.xMin, pieceBounds.yMax),
                        new Vector3(pieceBounds.xMin, pieceBounds.yMin));
                    Handles.EndGUI();
                }

                if (pieceIndex == selectedPiece && IsInside(piece.origin))
                {
                    Rect origin = CellRect(board, cellSize, piece.origin);
                    EditorGUI.DrawRect(new Rect(origin.center.x - 3f, origin.center.y - 3f, 6f, 6f), Color.white);
                }
            }
        }

        private void DrawJoints(Rect board, float cellSize)
        {
            if (level.joints == null)
                return;

            Handles.BeginGUI();
            for (int index = 0; index < level.joints.Count; index++)
            {
                JointDefinition joint = level.joints[index];
                if (joint == null || joint.endpointA == null || joint.endpointB == null ||
                    !TryGetJointPieces(joint, out PieceDefinition pieceA, out PieceDefinition pieceB) ||
                    !TryGetBlockModule(pieceA, joint.endpointA.localBlockOrigin, out BlockModule moduleA) ||
                    !TryGetBlockModule(pieceB, joint.endpointB.localBlockOrigin, out BlockModule moduleB))
                {
                    continue;
                }

                Rect a = GridRect(board, cellSize, moduleA.GridCell, Vector2Int.one);
                Rect b = GridRect(board, cellSize, moduleB.GridCell, Vector2Int.one);
                Vector3 midpoint = (a.center + b.center) * .5f;
                Handles.color = new Color(1f, .82f, .18f, 1f);
                Handles.DrawAAPolyLine(3f, a.center, b.center);
                Handles.DrawSolidDisc(midpoint, Vector3.forward, Mathf.Max(3f, cellSize * .23f));
            }
            Handles.EndGUI();
        }

        private static void DrawIceCounterPreview(
            Rect bounds,
            PieceDefinition piece)
        {
            // The Level Editor is the visual source of truth: this value is a
            // normal GUI point size. Runtime converts the same value to TMP's
            // much larger world-space typography scale.
            int previewFontSize = 20;
            GUIStyle textStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = previewFontSize
            };

            string count = piece.frozenMoveCount.ToString();
            int outlinePixels = Mathf.Max(
                1,
                Mathf.RoundToInt(previewFontSize * piece.iceCounterOutlineWidth * .08f));
            textStyle.normal.textColor = piece.iceCounterOutlineColor;
            GUI.Label(new Rect(bounds.x - outlinePixels, bounds.y, bounds.width, bounds.height), count, textStyle);
            GUI.Label(new Rect(bounds.x + outlinePixels, bounds.y, bounds.width, bounds.height), count, textStyle);
            GUI.Label(new Rect(bounds.x, bounds.y - outlinePixels, bounds.width, bounds.height), count, textStyle);
            GUI.Label(new Rect(bounds.x, bounds.y + outlinePixels, bounds.width, bounds.height), count, textStyle);

            textStyle.normal.textColor = piece.iceCounterTextColor;
            GUI.Label(bounds, count, textStyle);
        }

        private void DrawKeyLockPreview(Rect bounds, PieceDefinition piece)
        {
            GUIStyle textStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14
            };
            bool isKey = piece.specialBlockType == PieceSpecialBlockType.Key;
            PieceVisualConfig config = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>(
                "Assets/PieceVisualConfig.asset");
            Color badgeColor = config != null ? config.KeyLockBadgeColor : Color.white;

            // Dark backing keeps the icon colour readable on any block colour.
            GUIContent label = new GUIContent(isKey ? "KEY" : "LOCK");
            Vector2 size = textStyle.CalcSize(label);
            Rect backing = new Rect(
                bounds.center.x - size.x * .5f - 3f,
                bounds.center.y - size.y * .5f,
                size.x + 6f,
                size.y);
            EditorGUI.DrawRect(backing, new Color(0f, 0f, 0f, .55f));
            textStyle.normal.textColor = badgeColor;
            GUI.Label(bounds, label, textStyle);
        }

        /// <summary>Short pair label: the Key's 1-based order among the level's Key pieces.</summary>
        private string GetKeyPairLabel(string keyPieceId)
        {
            int pairIndex = level.GetKeyPairIndex(keyPieceId);
            return pairIndex >= 0 ? "#" + (pairIndex + 1) : "?";
        }

        private void DrawKeyPieceStatus(PieceDefinition keyPiece)
        {
            int lockCount = 0;
            string lockName = null;
            foreach (PieceDefinition candidate in level.EnumerateAllPieceDefinitions())
            {
                if (candidate == null || candidate.specialBlockType != PieceSpecialBlockType.Lock ||
                    candidate.lockKeyPieceId != keyPiece.pieceId)
                    continue;

                lockCount++;
                lockName = candidate.name;
            }

            string pair = GetKeyPairLabel(keyPiece.pieceId);
            if (lockCount == 0)
                EditorGUILayout.HelpBox($"Key {pair}: no Lock uses this Key yet. Select a Lock piece and choose this Key.", MessageType.Warning);
            else if (lockCount > 1)
                EditorGUILayout.HelpBox($"Key {pair}: {lockCount} Locks use this Key. Each Key should open exactly one Lock.", MessageType.Warning);
            else
                EditorGUILayout.HelpBox($"Key {pair} opens '{lockName}'.", MessageType.Info);
        }

        /// <summary>
        /// Draws the Lock's Key selector. The menu is rebuilt every time it
        /// opens, so newly added pieces appear at once, and its callback
        /// writes the choice directly instead of relying on popup control IDs.
        /// Returns the Lock's current Key id so the panel's change check is a no-op.
        /// </summary>
        private string DrawLockKeySelector(PieceDefinition lockPiece)
        {
            string currentKeyId = lockPiece.lockKeyPieceId ?? string.Empty;
            PieceDefinition currentKey = FindPieceById(currentKeyId);
            string currentLabel = string.IsNullOrEmpty(currentKeyId)
                ? "None"
                : currentKey != null && currentKey.specialBlockType == PieceSpecialBlockType.Key
                    ? $"{GetKeyPairLabel(currentKeyId)} {currentKey.name}"
                    : "Missing Key";

            Rect controlRect = EditorGUILayout.GetControlRect();
            Rect buttonRect = EditorGUI.PrefixLabel(
                controlRect,
                new GUIContent("Opened By Key", "The piece whose destruction opens this Lock. Choosing a normal piece makes it a Key."));
            if (EditorGUI.DropdownButton(buttonRect, new GUIContent(currentLabel), FocusType.Keyboard))
                ShowLockKeyMenu(lockPiece, buttonRect);

            if (string.IsNullOrEmpty(currentKeyId))
            {
                EditorGUILayout.HelpBox(
                    "Choose the Key that opens this Lock. Without a Key it plays as a normal piece.",
                    MessageType.Warning);
            }
            else if (currentKey == null || currentKey.specialBlockType != PieceSpecialBlockType.Key)
            {
                EditorGUILayout.HelpBox("The linked Key piece no longer exists. Choose another Key.", MessageType.Warning);
            }
            else
            {
                foreach (PieceDefinition candidate in level.EnumerateAllPieceDefinitions())
                {
                    if (candidate != null && candidate != lockPiece &&
                        candidate.specialBlockType == PieceSpecialBlockType.Lock &&
                        candidate.lockKeyPieceId == currentKeyId)
                    {
                        EditorGUILayout.HelpBox(
                            $"'{candidate.name}' already uses this Key. Each Key should open exactly one Lock.",
                            MessageType.Warning);
                        break;
                    }
                }
            }

            return currentKeyId;
        }

        private void ShowLockKeyMenu(PieceDefinition lockPiece, Rect buttonRect)
        {
            if (EnsurePieceIds())
                MarkDirty();

            string currentKeyId = lockPiece.lockKeyPieceId ?? string.Empty;
            GenericMenu menu = new GenericMenu();
            menu.AddItem(new GUIContent("None"), string.IsNullOrEmpty(currentKeyId), () => AssignLockKey(lockPiece, null));

            bool hasKey = false;
            foreach (PieceDefinition candidate in level.EnumerateAllPieceDefinitions())
            {
                if (candidate == null || candidate.specialBlockType != PieceSpecialBlockType.Key)
                    continue;

                if (!hasKey)
                {
                    menu.AddSeparator(string.Empty);
                    hasKey = true;
                }

                PieceDefinition key = candidate;
                menu.AddItem(
                    new GUIContent($"{GetKeyPairLabel(key.pieceId)} {key.name}"),
                    key.pieceId == currentKeyId,
                    () => AssignLockKey(lockPiece, key));
            }

            bool hasNormal = false;
            for (int index = 0; index < level.pieces.Count; index++)
            {
                PieceDefinition candidate = level.pieces[index];
                if (candidate == null || candidate == lockPiece ||
                    (candidate.specialBlockType != PieceSpecialBlockType.Normal &&
                     candidate.specialBlockType != PieceSpecialBlockType.Ice))
                    continue;

                if (!hasNormal)
                {
                    menu.AddSeparator(string.Empty);
                    hasNormal = true;
                }

                PieceDefinition piece = candidate;
                menu.AddItem(
                    new GUIContent($"Make Key/{piece.name}"),
                    false,
                    () => AssignLockKey(lockPiece, piece));
            }

            menu.DropDown(buttonRect);
        }

        private void AssignLockKey(PieceDefinition lockPiece, PieceDefinition keyPiece)
        {
            if (level == null || lockPiece == null)
                return;

            Undo.RecordObject(level, "Assign Lock Key");
            if (keyPiece != null && keyPiece.specialBlockType != PieceSpecialBlockType.Key)
            {
                keyPiece.specialBlockType = PieceSpecialBlockType.Key;
            }

            lockPiece.lockKeyPieceId = keyPiece != null ? keyPiece.pieceId : string.Empty;
            MarkDirty();
        }

        private Color GetScissorPairColor(string scissorPieceId)
        {
            PieceVisualConfig config = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>(
                "Assets/PieceVisualConfig.asset");
            int pairIndex = level.GetScissorPairIndex(scissorPieceId);
            return config != null && pairIndex >= 0
                ? config.GetScissorRopePairColor(pairIndex)
                : Color.white;
        }

        /// <summary>Short pair label: the Scissor's 1-based order among the level's Scissor pieces.</summary>
        private string GetScissorPairLabel(string scissorPieceId)
        {
            int pairIndex = level.GetScissorPairIndex(scissorPieceId);
            return pairIndex >= 0 ? "#" + (pairIndex + 1) : "?";
        }

        private void DrawScissorPreview(Rect bounds, PieceDefinition piece)
        {
            GUIStyle textStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12
            };
            GUIContent label = new GUIContent("SCISSOR " + GetScissorPairLabel(piece.pieceId));
            Vector2 size = textStyle.CalcSize(label);
            Rect backing = new Rect(
                bounds.center.x - size.x * .5f - 3f,
                bounds.center.y - size.y * .5f,
                size.x + 6f,
                size.y);
            EditorGUI.DrawRect(backing, new Color(0f, 0f, 0f, .55f));
            textStyle.normal.textColor = GetScissorPairColor(piece.pieceId);
            GUI.Label(bounds, label, textStyle);
        }

        /// <summary>One straight horizontal line per linked Scissor, in its pair colour, stacked without overlap.</summary>
        private void DrawRopePreview(Rect bounds, PieceDefinition piece)
        {
            List<string> links = piece.ropeScissorPieceIds;
            int count = links != null ? links.Count : 0;
            if (count == 0)
            {
                GUIStyle warningStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
                warningStyle.normal.textColor = new Color(1f, .45f, .2f);
                GUI.Label(bounds, "ROPE ?", warningStyle);
                return;
            }

            float lineHeight = Mathf.Clamp(bounds.height / (count * 2f + 1f), 1f, 4f);
            float step = bounds.height / (count + 1f);
            float width = bounds.width * .9f;
            float x = bounds.center.x - width * .5f;
            for (int index = 0; index < count; index++)
            {
                float y = bounds.yMin + step * (index + 1) - lineHeight * .5f;
                EditorGUI.DrawRect(new Rect(x - 1f, y - 1f, width + 2f, lineHeight + 2f), new Color(0f, 0f, 0f, .55f));
                EditorGUI.DrawRect(new Rect(x, y, width, lineHeight), GetScissorPairColor(links[index]));
            }
        }

        private void DrawScissorPieceStatus(PieceDefinition scissorPiece)
        {
            int ropeCount = 0;
            string ropeName = null;
            foreach (PieceDefinition candidate in level.EnumerateAllPieceDefinitions())
            {
                if (candidate == null || candidate.specialBlockType != PieceSpecialBlockType.Rope ||
                    candidate.ropeScissorPieceIds == null ||
                    !candidate.ropeScissorPieceIds.Contains(scissorPiece.pieceId))
                    continue;

                ropeCount++;
                ropeName = candidate.name;
            }

            string pair = GetScissorPairLabel(scissorPiece.pieceId);
            if (ropeCount == 0)
                EditorGUILayout.HelpBox($"Scissor {pair}: no Rope uses this Scissor yet. Select a Rope piece and add this Scissor.", MessageType.Warning);
            else if (ropeCount > 1)
                EditorGUILayout.HelpBox($"Scissor {pair}: {ropeCount} Ropes use this Scissor. Each Scissor should cut exactly one rope.", MessageType.Warning);
            else
                EditorGUILayout.HelpBox($"Scissor {pair} cuts a rope of '{ropeName}'.", MessageType.Info);
        }

        /// <summary>
        /// Lists the Rope's linked Scissors with remove buttons and an Add menu.
        /// Edits are written directly through Undo-recorded callbacks, as for
        /// the Lock's Key selector.
        /// </summary>
        private void DrawRopeScissorSelector(PieceDefinition ropePiece)
        {
            if (ropePiece.ropeScissorPieceIds == null)
                ropePiece.ropeScissorPieceIds = new List<string>();

            List<string> links = ropePiece.ropeScissorPieceIds;
            GUILayout.Label($"Ropes ({links.Count}/{PieceDefinition.MaxRopeScissorCount})", EditorStyles.boldLabel);
            for (int index = 0; index < links.Count; index++)
            {
                string scissorId = links[index];
                PieceDefinition scissor = FindPieceById(scissorId);
                bool valid = scissor != null && scissor.specialBlockType == PieceSpecialBlockType.Scissor;
                string label = valid
                    ? $"{GetScissorPairLabel(scissorId)} {scissor.name}"
                    : "Missing Scissor";

                GUILayout.BeginHorizontal();
                Rect swatch = GUILayoutUtility.GetRect(14f, 14f, GUILayout.Width(14f));
                EditorGUI.DrawRect(swatch, valid ? GetScissorPairColor(scissorId) : Color.gray);
                GUILayout.Label(label);
                bool remove = GUILayout.Button("X", GUILayout.Width(24f));
                GUILayout.EndHorizontal();
                if (remove)
                {
                    RemoveRopeScissor(ropePiece, index);
                    GUIUtility.ExitGUI();
                }

                if (!valid)
                {
                    EditorGUILayout.HelpBox("This linked Scissor piece no longer exists. Remove it.", MessageType.Warning);
                }
                else if (IsLinkedToAnotherRope(ropePiece, scissorId, out string otherRopeName))
                {
                    EditorGUILayout.HelpBox(
                        $"'{scissor.name}' also cuts a rope of '{otherRopeName}'. Each Scissor should cut exactly one rope.",
                        MessageType.Warning);
                }
            }

            if (links.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Add at least one Scissor. Without Scissors the Rope plays as a normal piece.",
                    MessageType.Warning);
            }

            using (new EditorGUI.DisabledScope(links.Count >= PieceDefinition.MaxRopeScissorCount))
            {
                Rect buttonRect = EditorGUILayout.GetControlRect();
                if (EditorGUI.DropdownButton(buttonRect, new GUIContent("Add Scissor"), FocusType.Keyboard))
                    ShowRopeScissorMenu(ropePiece, buttonRect);
            }
        }

        private bool IsLinkedToAnotherRope(PieceDefinition ropePiece, string scissorId, out string otherRopeName)
        {
            return IsScissorLinkedToAnotherRope(level, ropePiece, scissorId, out otherRopeName);
        }

        /// <summary>
        /// Returns true if another Rope piece in <paramref name="level"/> already links
        /// <paramref name="scissorId"/>.
        /// </summary>
        public static bool IsScissorLinkedToAnotherRope(
            GravityLevelDefinition level,
            PieceDefinition ropePiece,
            string scissorId,
            out string otherRopeName)
        {
            otherRopeName = null;
            if (level == null || string.IsNullOrEmpty(scissorId))
                return false;

            foreach (PieceDefinition candidate in level.EnumerateAllPieceDefinitions())
            {
                if (candidate == null || candidate == ropePiece ||
                    candidate.specialBlockType != PieceSpecialBlockType.Rope ||
                    candidate.ropeScissorPieceIds == null ||
                    !candidate.ropeScissorPieceIds.Contains(scissorId))
                    continue;

                otherRopeName = candidate.name;
                return true;
            }

            return false;
        }

        /// <summary>
        /// A Scissor piece appears in a Rope's Add Scissor menu only when it is not
        /// already bound to another Rope piece.
        /// </summary>
        public static bool CanShowScissorInRopeMenu(
            GravityLevelDefinition level,
            PieceDefinition ropePiece,
            PieceDefinition candidate)
        {
            if (level == null || ropePiece == null || candidate == null || candidate == ropePiece ||
                candidate.specialBlockType != PieceSpecialBlockType.Scissor ||
                string.IsNullOrEmpty(candidate.pieceId))
                return false;

            return !IsScissorLinkedToAnotherRope(level, ropePiece, candidate.pieceId, out _);
        }

        /// <summary>
        /// Returns true when <paramref name="scissorPiece"/> can be added as a new link
        /// on <paramref name="ropePiece"/> (under cap, not duplicate, not bound to another Rope).
        /// </summary>
        public static bool CanAddRopeScissor(
            GravityLevelDefinition level,
            PieceDefinition ropePiece,
            PieceDefinition scissorPiece)
        {
            if (level == null || ropePiece == null || scissorPiece == null || scissorPiece == ropePiece ||
                string.IsNullOrEmpty(scissorPiece.pieceId))
                return false;

            if (ropePiece.ropeScissorPieceIds != null &&
                (ropePiece.ropeScissorPieceIds.Count >= PieceDefinition.MaxRopeScissorCount ||
                 ropePiece.ropeScissorPieceIds.Contains(scissorPiece.pieceId)))
                return false;

            return !IsScissorLinkedToAnotherRope(level, ropePiece, scissorPiece.pieceId, out _);
        }

        private void ShowRopeScissorMenu(PieceDefinition ropePiece, Rect buttonRect)
        {
            if (EnsurePieceIds())
                MarkDirty();

            GenericMenu menu = new GenericMenu();
            bool hasScissor = false;
            foreach (PieceDefinition candidate in level.EnumerateAllPieceDefinitions())
            {
                if (!CanShowScissorInRopeMenu(level, ropePiece, candidate))
                    continue;

                hasScissor = true;
                PieceDefinition scissor = candidate;
                string itemLabel = $"{GetScissorPairLabel(scissor.pieceId)} {scissor.name}";
                if (ropePiece.ropeScissorPieceIds != null &&
                    ropePiece.ropeScissorPieceIds.Contains(scissor.pieceId))
                    menu.AddDisabledItem(new GUIContent(itemLabel + " (linked)"));
                else
                    menu.AddItem(new GUIContent(itemLabel), false, () => AddRopeScissor(ropePiece, scissor));
            }

            bool hasNormal = false;
            for (int index = 0; index < level.pieces.Count; index++)
            {
                PieceDefinition candidate = level.pieces[index];
                if (candidate == null || candidate == ropePiece ||
                    (candidate.specialBlockType != PieceSpecialBlockType.Normal &&
                     candidate.specialBlockType != PieceSpecialBlockType.Ice) ||
                    IsScissorLinkedToAnotherRope(level, ropePiece, candidate.pieceId, out _))
                    continue;

                if (!hasNormal && hasScissor)
                    menu.AddSeparator(string.Empty);
                hasNormal = true;
                PieceDefinition piece = candidate;
                menu.AddItem(
                    new GUIContent($"Make Scissor/{piece.name}"),
                    false,
                    () => AddRopeScissor(ropePiece, piece));
            }

            if (!hasScissor && !hasNormal)
                menu.AddDisabledItem(new GUIContent("No Scissor or normal piece available"));

            menu.DropDown(buttonRect);
        }

        private void AddRopeScissor(PieceDefinition ropePiece, PieceDefinition scissorPiece)
        {
            if (!CanAddRopeScissor(level, ropePiece, scissorPiece))
                return;

            if (ropePiece.ropeScissorPieceIds == null)
                ropePiece.ropeScissorPieceIds = new List<string>();

            Undo.RecordObject(level, "Add Rope Scissor");
            if (scissorPiece.specialBlockType != PieceSpecialBlockType.Scissor)
                scissorPiece.specialBlockType = PieceSpecialBlockType.Scissor;
            ropePiece.ropeScissorPieceIds.Add(scissorPiece.pieceId);
            MarkDirty();
        }

        private void RemoveRopeScissor(PieceDefinition ropePiece, int linkIndex)
        {
            if (level == null || ropePiece == null || ropePiece.ropeScissorPieceIds == null ||
                linkIndex < 0 || linkIndex >= ropePiece.ropeScissorPieceIds.Count)
                return;

            Undo.RecordObject(level, "Remove Rope Scissor");
            ropePiece.ropeScissorPieceIds.RemoveAt(linkIndex);
            MarkDirty();
        }

        private enum IceInnerBlockType
        {
            None = 0,
            Bomb = 1,
            Key = 2,
            Lock = 3,
            Scissor = 4,
            Rope = 5
        }

        private static IceInnerBlockType ResolveIceInnerBlockType(PieceSpecialBlockType specialBlockType)
        {
            return specialBlockType switch
            {
                PieceSpecialBlockType.Bomb => IceInnerBlockType.Bomb,
                PieceSpecialBlockType.Key => IceInnerBlockType.Key,
                PieceSpecialBlockType.Lock => IceInnerBlockType.Lock,
                PieceSpecialBlockType.Scissor => IceInnerBlockType.Scissor,
                PieceSpecialBlockType.Rope => IceInnerBlockType.Rope,
                _ => IceInnerBlockType.None
            };
        }

        private static PieceSpecialBlockType MapIceInnerBlockType(IceInnerBlockType innerType)
        {
            return innerType switch
            {
                IceInnerBlockType.Bomb => PieceSpecialBlockType.Bomb,
                IceInnerBlockType.Key => PieceSpecialBlockType.Key,
                IceInnerBlockType.Lock => PieceSpecialBlockType.Lock,
                IceInnerBlockType.Scissor => PieceSpecialBlockType.Scissor,
                IceInnerBlockType.Rope => PieceSpecialBlockType.Rope,
                _ => PieceSpecialBlockType.Ice
            };
        }

        private string FormatPieceListLabel(PieceDefinition listPiece)
        {
            if (listPiece == null)
                return string.Empty;

            bool hasIce = listPiece.frozenMoveCount > 0 || listPiece.specialBlockType == PieceSpecialBlockType.Ice;
            string innerTag = listPiece.specialBlockType switch
            {
                PieceSpecialBlockType.Bomb => $"Bomb {listPiece.bombTimerSeconds:0.#}s",
                PieceSpecialBlockType.Key => $"Key {GetKeyPairLabel(listPiece.pieceId)}",
                PieceSpecialBlockType.Lock => $"Lock {GetKeyPairLabel(listPiece.lockKeyPieceId)}",
                PieceSpecialBlockType.Scissor => $"Scissor {GetScissorPairLabel(listPiece.pieceId)}",
                PieceSpecialBlockType.Rope => $"Rope x{(listPiece.ropeScissorPieceIds != null ? listPiece.ropeScissorPieceIds.Count : 0)}",
                _ => null
            };

            if (hasIce && !string.IsNullOrEmpty(innerTag))
                return $"{listPiece.name} [Ice {Mathf.Max(1, listPiece.frozenMoveCount)} -> {innerTag}]";
            if (hasIce)
                return $"{listPiece.name} [Ice {Mathf.Max(1, listPiece.frozenMoveCount)}]";
            if (!string.IsNullOrEmpty(innerTag))
                return $"{listPiece.name} [{innerTag}]";
            return listPiece.name;
        }

        private PieceDefinition FindPieceById(string pieceId)
        {
            if (string.IsNullOrEmpty(pieceId))
                return null;

            foreach (PieceDefinition candidate in level.EnumerateAllPieceDefinitions())
            {
                if (candidate != null && candidate.pieceId == pieceId)
                    return candidate;
            }

            return null;
        }

        private static void DrawBombCounterPreview(Rect bounds, PieceDefinition piece)
        {
            PieceVisualConfig config = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>(
                "Assets/PieceVisualConfig.asset");
            float globalFontSize = config != null ? config.BombCounterFontSize : .65f;
            int previewFontSize = Mathf.Clamp(
                Mathf.RoundToInt(globalFontSize / .65f * 36f),
                8,
                96);
            GUIStyle textStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = previewFontSize
            };

            string count = Mathf.CeilToInt(piece.bombTimerSeconds).ToString();
            int outlinePixels = Mathf.Max(
                1,
                Mathf.RoundToInt(previewFontSize * piece.bombCounterOutlineWidth * .08f));
            textStyle.normal.textColor = piece.bombCounterOutlineColor;
            GUI.Label(new Rect(bounds.x - outlinePixels, bounds.y, bounds.width, bounds.height), count, textStyle);
            GUI.Label(new Rect(bounds.x + outlinePixels, bounds.y, bounds.width, bounds.height), count, textStyle);
            GUI.Label(new Rect(bounds.x, bounds.y - outlinePixels, bounds.width, bounds.height), count, textStyle);
            GUI.Label(new Rect(bounds.x, bounds.y + outlinePixels, bounds.width, bounds.height), count, textStyle);
            textStyle.normal.textColor = piece.bombCounterTextColor;
            GUI.Label(bounds, count, textStyle);
        }

        private void DrawPins(Rect board, float cellSize)
        {
            for (int i = 0; i < level.pins.Count; i++)
            {
                PinDefinition pin = level.pins[i];
                Vector2 centre = CellRect(board, cellSize, pin.cell).center;
                float diameter = pin.radiusInFineCells * cellSize * 2f;
                Rect pinRect = new Rect(centre.x - diameter * .5f, centre.y - diameter * .5f, diameter, diameter);
                Handles.BeginGUI();
                Handles.color = pin.color;
                Handles.DrawSolidDisc(centre, Vector3.forward, diameter * .5f);
                if (i == selectedPin)
                {
                    Handles.color = Color.white;
                    Handles.DrawWireDisc(centre, Vector3.forward, diameter * .5f + 2f);
                }
                Handles.EndGUI();
            }
        }

        private void DrawShredders(Rect board, float cellSize)
        {
            for (int i = 0; i < level.shredders.Count; i++)
            {
                ShredderDefinition shredder = level.shredders[i];
                Vector2 centre = CellRect(board, cellSize, shredder.cell).center;
                float radius = shredder.radiusInFineCells * cellSize;

                Handles.BeginGUI();
                Handles.color = new Color(.32f, .36f, .48f);
                Handles.DrawSolidDisc(centre, Vector3.forward, radius * .78f);
                Handles.color = new Color(.75f, .8f, .92f);
                Handles.DrawWireDisc(centre, Vector3.forward, radius);

                for (int tooth = 0; tooth < 12; tooth++)
                {
                    float angle = tooth * Mathf.PI * 2f / 12f;
                    Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Handles.DrawLine(centre + direction * radius * .72f, centre + direction * radius);
                }

                if (i == selectedShredder)
                {
                    Handles.color = Color.white;
                    Handles.DrawWireDisc(centre, Vector3.forward, radius + 3f);
                }
                Handles.EndGUI();
            }
        }

        private void DrawObstacles(Rect board, float cellSize)
        {
            for (int i = 0; i < level.obstacles.Count; i++)
            {
                ObstacleDefinition obstacle = level.obstacles[i];
                Rect rect;
                if (obstacle.usesGridCells)
                {
                    Vector2Int gridSize = RotatedGridSize(obstacle);
                    rect = GridRect(board, cellSize, obstacle.gridCell, gridSize);
                }
                else
                {
                    Vector2Int fineSize = RotatedFineSize(obstacle);
                    Vector2 centre = CellRect(board, cellSize, obstacle.centreCell).center;
                    rect = new Rect(
                        centre.x - fineSize.x * cellSize * .5f,
                        centre.y - fineSize.y * cellSize * .5f,
                        fineSize.x * cellSize,
                        fineSize.y * cellSize);
                }
                EditorGUI.DrawRect(rect, obstacle.color);
                if (selectedObstacleIndices.Contains(i))
                {
                    Handles.BeginGUI();
                    Handles.color = Color.white;
                    Handles.DrawAAPolyLine(2f,
                        new Vector3(rect.x, rect.y), new Vector3(rect.xMax, rect.y),
                        new Vector3(rect.xMax, rect.yMax), new Vector3(rect.x, rect.yMax),
                        new Vector3(rect.x, rect.y));
                    Handles.EndGUI();
                }
            }
        }

        private void HandleCanvasInput(Rect board, float cellSize)
        {
            Event current = Event.current;
            if (current.type == EventType.MouseUp && current.button == 0)
            {
                if (selectionBoxActive)
                {
                    selectionBoxCurrent = current.mousePosition;
                    CompleteSelectionBox(board, cellSize);
                    selectionBoxActive = false;
                    current.Use();
                    Repaint();
                }
                mapShapeStrokeActive = false;
                lastPaintedCell = new Vector2Int(int.MinValue, int.MinValue);
                return;
            }

            bool pointerEvent = current.type == EventType.MouseDown || current.type == EventType.MouseDrag;
            if (!pointerEvent || current.button != 0)
                return;

            bool isInsideBoard = board.Contains(current.mousePosition);
            if (current.type == EventType.MouseDown && !isInsideBoard)
                return;
            // MouseToCell deliberately supports arbitrary positions for the
            // editor's drawing math, but a move must never use coordinates
            // outside the visible board. Doing so made a piece appear to jump
            // into an invisible continuation of the map.
            if (current.type == EventType.MouseDrag && !isInsideBoard)
                return;

            Vector2Int cell = MouseToCell(board, cellSize, current.mousePosition);
            if (current.type == EventType.MouseDrag && cell == lastPaintedCell)
                return;
            lastPaintedCell = cell;

            switch (tool)
            {
            case EditTool.Select:
            case EditTool.MovePiece:
                    if (current.type == EventType.MouseDown)
                    {
                        bool additive = current.command;
                        if (SelectAt(cell, additive))
                        {
                            selectionBoxActive = false;
                            SetDragOffset(cell);
                        }
                        else
                        {
                            if (!additive)
                                ClearSelection();
                            selectionBoxActive = true;
                            selectionBoxAdditive = additive;
                            selectionBoxStart = current.mousePosition;
                            selectionBoxCurrent = current.mousePosition;
                        }
                    }
                    else if (current.type == EventType.MouseDrag && selectionBoxActive)
                    {
                        selectionBoxCurrent = current.mousePosition;
                    }
                    else if (tool == EditTool.MovePiece && current.type == EventType.MouseDrag)
                    {
                        MoveSelectedItemTo(cell + dragOffset);
                    }
                    break;
                case EditTool.MapShape:
                    if (current.type == EventType.MouseDown)
                    {
                        mapShapeStrokeActive = true;
                        mapShapeStrokeMakesInactive = IsFineCellActive(cell);
                    }
                    if (mapShapeStrokeActive)
                        PaintBoardCell(cell, mapShapeStrokeMakesInactive);
                    break;
                case EditTool.PaintBlock: PaintBlock(cell); break;
                case EditTool.Obstacle: AddObstacle(cell); break;
                case EditTool.Shredder: if (current.type == EventType.MouseDown) AddShredder(cell); break;
                case EditTool.BoxArea:
                case EditTool.ElevatorArea:
                    if (current.type == EventType.MouseDown)
                        AddRevealArea(cell);
                    break;
                case EditTool.Erase: EraseAt(cell); break;
            }

            current.Use();
            Repaint();
        }

        private void AddRevealArea(Vector2Int clickedCell)
        {
            if (!IsInside(clickedCell))
                return;

            int subdivisions = Mathf.Max(1, level.subdivisions);
            Vector2Int gridCell = FineToGridCell(clickedCell);
            RevealAreaBounds bounds = new RevealAreaBounds
            {
                origin = gridCell * subdivisions,
                size = new Vector2Int(subdivisions, subdivisions)
            };

            if (tool == EditTool.BoxArea && selectedBox >= 0 && selectedBox < level.boxes.Count)
            {
                ExpandRevealAreaToInclude(level.boxes[selectedBox], bounds, "Expand box reveal area");
                return;
            }

            if (tool == EditTool.ElevatorArea && selectedElevator >= 0 && selectedElevator < level.elevators.Count)
            {
                ExpandRevealAreaToInclude(level.elevators[selectedElevator], bounds, "Expand elevator reveal area");
                return;
            }

            Undo.RecordObject(level, tool == EditTool.BoxArea ? "Add box reveal area" : "Add elevator reveal area");
            ClearSelection();
            if (tool == EditTool.BoxArea)
            {
                level.boxes.Add(new BoxRevealDefinition
                {
                    name = $"Box {level.boxes.Count + 1}",
                    areaId = System.Guid.NewGuid().ToString(),
                    bounds = bounds
                });
                selectedBox = level.boxes.Count - 1;
            }
            else
            {
                level.elevators.Add(new ElevatorRevealDefinition
                {
                    name = $"Elevator {level.elevators.Count + 1}",
                    areaId = System.Guid.NewGuid().ToString(),
                    bounds = bounds
                });
                selectedElevator = level.elevators.Count - 1;
            }

            MarkDirty();
        }

        private void ExpandRevealAreaToInclude(
            RevealAreaDefinition area,
            RevealAreaBounds additionalBounds,
            string undoName)
        {
            if (area == null)
                return;

            RevealAreaBounds current = area.bounds;
            int minX = Mathf.Min(current.XMin, additionalBounds.XMin);
            int minY = Mathf.Min(current.YMin, additionalBounds.YMin);
            int maxX = Mathf.Max(current.XMaxExclusive, additionalBounds.XMaxExclusive);
            int maxY = Mathf.Max(current.YMaxExclusive, additionalBounds.YMaxExclusive);
            RevealAreaBounds expanded = new RevealAreaBounds
            {
                origin = new Vector2Int(minX, minY),
                size = new Vector2Int(maxX - minX, maxY - minY)
            };
            if (expanded.origin == current.origin && expanded.size == current.size)
                return;

            Undo.RecordObject(level, undoName);
            area.bounds = expanded;
            MarkDirty();
        }

        private void MergeAdjacentRevealAreas<TDefinition>(
            List<TDefinition> areas,
            string undoName)
            where TDefinition : RevealAreaDefinition
        {
            if (areas == null || areas.Count < 2)
                return;

            Undo.RecordObject(level, undoName);
            int mergedCount = 0;
            for (int primaryIndex = 0; primaryIndex < areas.Count; primaryIndex++)
            {
                TDefinition primary = areas[primaryIndex];
                if (primary == null)
                    continue;

                bool mergedThisPrimary;
                do
                {
                    mergedThisPrimary = false;
                    for (int candidateIndex = areas.Count - 1; candidateIndex > primaryIndex; candidateIndex--)
                    {
                        TDefinition candidate = areas[candidateIndex];
                        if (candidate == null || !RevealAreaBoundsTouchOrOverlap(primary.bounds, candidate.bounds))
                            continue;

                        primary.bounds = UnionRevealAreaBounds(primary.bounds, candidate.bounds);
                        if (candidate.hiddenPieces != null && candidate.hiddenPieces.Count > 0)
                        {
                            if (primary.hiddenPieces == null)
                                primary.hiddenPieces = new List<PieceDefinition>();
                            primary.hiddenPieces.AddRange(candidate.hiddenPieces);
                        }

                        areas.RemoveAt(candidateIndex);
                        mergedCount++;
                        mergedThisPrimary = true;
                    }
                }
                while (mergedThisPrimary);
            }

            if (mergedCount == 0)
                return;

            ClearSelection();
            MarkDirty();
            ShowNotification(new GUIContent($"Merged {mergedCount} reveal-area tile(s) into rectangular areas."));
        }

        private static bool RevealAreaBoundsTouchOrOverlap(
            RevealAreaBounds first,
            RevealAreaBounds second)
        {
            return first.XMin <= second.XMaxExclusive &&
                   first.XMaxExclusive >= second.XMin &&
                   first.YMin <= second.YMaxExclusive &&
                   first.YMaxExclusive >= second.YMin;
        }

        private static RevealAreaBounds UnionRevealAreaBounds(
            RevealAreaBounds first,
            RevealAreaBounds second)
        {
            int minX = Mathf.Min(first.XMin, second.XMin);
            int minY = Mathf.Min(first.YMin, second.YMin);
            int maxX = Mathf.Max(first.XMaxExclusive, second.XMaxExclusive);
            int maxY = Mathf.Max(first.YMaxExclusive, second.YMaxExclusive);
            return new RevealAreaBounds
            {
                origin = new Vector2Int(minX, minY),
                size = new Vector2Int(maxX - minX, maxY - minY)
            };
        }

        private void PaintBlock(Vector2Int clickedCell)
        {
            if (!HasSelectedPiece() || !IsInside(clickedCell))
                return;

            Vector2Int coarseOrigin = new Vector2Int(
                clickedCell.x / level.subdivisions * level.subdivisions,
                clickedCell.y / level.subdivisions * level.subdivisions);
            if (IntersectsLockedBox(coarseOrigin, new Vector2Int(level.subdivisions, level.subdivisions)))
            {
                ShowNotification(new GUIContent("A locked Box cannot receive normal board pieces."));
                return;
            }
            Undo.RecordObject(level, "Paint block");

            PieceDefinition piece = level.pieces[selectedPiece];
            // A newly created piece has no geometry and its default origin is
            // only a placeholder. Anchor its first block at the painted grid
            // cell before authoring local cells. Otherwise the first block is
            // stored as a large offset from the board centre, which lets a
            // later selection/move interaction appear to discard it.
            if (piece.cells.Count == 0)
                piece.origin = coarseOrigin;

            for (int y = 0; y < level.subdivisions; y++)
            for (int x = 0; x < level.subdivisions; x++)
            {
                Vector2Int fineCell = coarseOrigin + new Vector2Int(x, y);
                if (IsInside(fineCell))
                    SetPieceCell(piece, fineCell, PieceCellType.Block);
            }
            MarkDirty();
        }

        private void PaintBoardCell(Vector2Int fineCell, bool makeInactive)
        {
            Undo.RecordObject(level, "Edit map shape");

            if (level.inactiveFineCells == null)
                level.inactiveFineCells = new List<Vector2Int>();
            if (level.inactiveBoardCells == null)
                level.inactiveBoardCells = new List<Vector2Int>();

            Vector2Int coarseCell = new Vector2Int(
                fineCell.x / level.subdivisions,
                fineCell.y / level.subdivisions);
            Vector2Int coarseOrigin = coarseCell * level.subdivisions;
            level.inactiveFineCells.RemoveAll(cell =>
                cell.x >= coarseOrigin.x && cell.x < coarseOrigin.x + level.subdivisions &&
                cell.y >= coarseOrigin.y && cell.y < coarseOrigin.y + level.subdivisions);

            if (makeInactive)
            {
                if (!level.inactiveBoardCells.Contains(coarseCell))
                    level.inactiveBoardCells.Add(coarseCell);
            }
            else
            {
                level.inactiveBoardCells.Remove(coarseCell);
            }

            ClearSelection();
            MarkDirty();
        }

        private void SetPieceCell(PieceDefinition piece, Vector2Int absoluteCell, PieceCellType type)
        {
            Vector2Int local = QuarterTurnUtility.InverseRotate(absoluteCell - piece.origin, piece.quarterTurns);
            PieceCellDefinition existing = piece.cells.Find(c => c.localCell == local);
            if (existing != null)
                existing.type = type;
            else
                piece.cells.Add(new PieceCellDefinition(local, type));
        }

        private void EraseAt(Vector2Int absoluteCell)
        {
            Undo.RecordObject(level, "Erase level item");
            for (int i = level.pieces.Count - 1; i >= 0; i--)
            {
                PieceDefinition piece = level.pieces[i];
                Vector2Int local = QuarterTurnUtility.InverseRotate(absoluteCell - piece.origin, piece.quarterTurns);
                PieceCellDefinition hitCell = piece.cells.Find(c => c.localCell == local);
                if (hitCell == null)
                    continue;

                int removed;
                if (hitCell.type == PieceCellType.Hook)
                {
                    removed = piece.cells.RemoveAll(c => c.localCell == local);
                }
                else
                {
                    Vector2Int gridCell = FineToGridCell(absoluteCell);
                    removed = piece.cells.RemoveAll(c =>
                    {
                        Vector2Int absolute = piece.origin + QuarterTurnUtility.Rotate(c.localCell, piece.quarterTurns);
                        return c.type == PieceCellType.Block && FineToGridCell(absolute) == gridCell;
                    });
                }
                if (removed > 0)
                {
                    RemoveInvalidJoints();
                    SelectPiece(i);
                    MarkDirty();
                    return;
                }
            }

            int pinIndex = level.pins.FindIndex(p => p.cell == absoluteCell);
            if (pinIndex >= 0)
            {
                level.pins.RemoveAt(pinIndex);
                ClearSelection();
                MarkDirty();
                return;
            }

            int shredderIndex = FindShredderAt(absoluteCell);
            if (shredderIndex >= 0)
            {
                level.shredders.RemoveAt(shredderIndex);
                ClearSelection();
                MarkDirty();
                return;
            }

            // Box is checked first because it is the foreground reveal area.
            int boxIndex = level.boxes.FindLastIndex(box =>
                box != null && RevealAreaContains(box.bounds, absoluteCell));
            if (boxIndex >= 0)
            {
                level.boxes.RemoveAt(boxIndex);
                ClearSelection();
                MarkDirty();
                return;
            }

            int elevatorIndex = level.elevators.FindLastIndex(elevator =>
                elevator != null && RevealAreaContains(elevator.bounds, absoluteCell));
            if (elevatorIndex >= 0)
            {
                level.elevators.RemoveAt(elevatorIndex);
                ClearSelection();
                MarkDirty();
                return;
            }

            int obstacleIndex = level.obstacles.FindIndex(o => ObstacleContains(o, absoluteCell));
            if (obstacleIndex >= 0)
            {
                level.obstacles.RemoveAt(obstacleIndex);
                ClearSelection();
                MarkDirty();
            }
        }

        private static Vector2Int GetPieceFineMinimumRotated(PieceDefinition piece)
        {
            if (piece == null || piece.cells == null || piece.cells.Count == 0)
                return Vector2Int.zero;

            Vector2Int minimum = QuarterTurnUtility.Rotate(piece.cells[0].localCell, piece.quarterTurns);
            for (int i = 1; i < piece.cells.Count; i++)
            {
                Vector2Int rotated = QuarterTurnUtility.Rotate(piece.cells[i].localCell, piece.quarterTurns);
                minimum = new Vector2Int(
                    Mathf.Min(minimum.x, rotated.x),
                    Mathf.Min(minimum.y, rotated.y));
            }
            return minimum;
        }

        private static Vector2Int GetPieceFineMaximumRotated(PieceDefinition piece)
        {
            if (piece == null || piece.cells == null || piece.cells.Count == 0)
                return Vector2Int.zero;

            Vector2Int maximum = QuarterTurnUtility.Rotate(piece.cells[0].localCell, piece.quarterTurns);
            for (int i = 1; i < piece.cells.Count; i++)
            {
                Vector2Int rotated = QuarterTurnUtility.Rotate(piece.cells[i].localCell, piece.quarterTurns);
                maximum = new Vector2Int(
                    Mathf.Max(maximum.x, rotated.x),
                    Mathf.Max(maximum.y, rotated.y));
            }
            return maximum;
        }

        private bool SelectAt(Vector2Int cell, bool additive)
        {
            for (int i = level.pieces.Count - 1; i >= 0; i--)
            {
                PieceDefinition piece = level.pieces[i];
                Vector2Int local = QuarterTurnUtility.InverseRotate(cell - piece.origin, piece.quarterTurns);
                if (piece.cells.Exists(c => c.localCell == local))
                {
                    if (!additive && tool == EditTool.MovePiece && selectedPieceIndices.Contains(i))
                    {
                        SetPrimaryPiece(i);
                        return true;
                    }
                    SelectPiece(i, additive);
                    return true;
                }
            }

            int obstacle = level.obstacles.FindIndex(o => ObstacleContains(o, cell));
            if (obstacle >= 0)
            {
                if (!additive && tool == EditTool.MovePiece && selectedObstacleIndices.Contains(obstacle))
                {
                    SetPrimaryObstacle(obstacle);
                    return true;
                }
                SelectObstacle(obstacle, additive);
                return true;
            }

            int shredder = FindShredderAt(cell);
            if (shredder >= 0)
            {
                ClearSelection();
                selectedShredder = shredder;
                dragOffset = level.shredders[shredder].cell - cell;
                return true;
            }

            // Box wins the overlap hit test so its editor selection mirrors
            // the runtime/presentation layering above an Elevator.
            for (int index = level.boxes.Count - 1; index >= 0; index--)
            {
                if (!RevealAreaContains(level.boxes[index].bounds, cell))
                    continue;

                ClearSelection();
                selectedBox = index;
                return true;
            }

            for (int index = level.elevators.Count - 1; index >= 0; index--)
            {
                if (!RevealAreaContains(level.elevators[index].bounds, cell))
                    continue;

                ClearSelection();
                selectedElevator = index;
                return true;
            }

            return false;
        }

        private void MoveSelectedItemTo(Vector2Int targetFineCell)
        {
            if (selectedPieceIndices.Count > 0 || selectedObstacleIndices.Count > 0)
            {
                MoveSelectedItemsTo(targetFineCell);
                return;
            }

            if (HasSelectedPiece())
            {
                PieceDefinition piece = level.pieces[selectedPiece];
                int subs = Mathf.Max(1, level.subdivisions);
                Vector2Int snappedBoundMin = new Vector2Int(
                    Mathf.RoundToInt((float)targetFineCell.x / subs) * subs,
                    Mathf.RoundToInt((float)targetFineCell.y / subs) * subs);
                Vector2Int rotMin = GetPieceFineMinimumRotated(piece);
                Vector2Int rotMax = GetPieceFineMaximumRotated(piece);
                Vector2Int minimumBoundOrigin = -rotMin;
                Vector2Int maximumBoundOrigin = new Vector2Int(
                    level.FineColumns - 1 - rotMax.x,
                    level.FineRows - 1 - rotMax.y);
                Vector2Int newOrigin = snappedBoundMin - rotMin;
                newOrigin = new Vector2Int(
                    Mathf.Clamp(newOrigin.x, minimumBoundOrigin.x, maximumBoundOrigin.x),
                    Mathf.Clamp(newOrigin.y, minimumBoundOrigin.y, maximumBoundOrigin.y));
                if (PieceIntersectsLockedBox(piece, newOrigin))
                {
                    ShowNotification(new GUIContent("A locked Box cannot receive normal board pieces."));
                    return;
                }

                Undo.RecordObject(level, "Move puzzle piece");
                piece.origin = newOrigin;
                MarkDirty();
            }
            else if (selectedObstacle >= 0 && selectedObstacle < level.obstacles.Count)
            {
                Undo.RecordObject(level, "Move obstacle");
                ObstacleDefinition obstacle = level.obstacles[selectedObstacle];
                if (obstacle.usesGridCells)
                    obstacle.gridCell = FineToGridCell(targetFineCell);
                else
                    obstacle.centreCell = targetFineCell;
                MarkDirty();
            }
            else if (selectedShredder >= 0 && selectedShredder < level.shredders.Count)
            {
                Undo.RecordObject(level, "Move shredder");
                level.shredders[selectedShredder].cell = targetFineCell;
                MarkDirty();
            }
            else if (selectedBox >= 0 && selectedBox < level.boxes.Count)
            {
                MoveRevealArea(level.boxes[selectedBox], targetFineCell, "Move box reveal area");
            }
            else if (selectedElevator >= 0 && selectedElevator < level.elevators.Count)
            {
                MoveRevealArea(level.elevators[selectedElevator], targetFineCell, "Move elevator reveal area");
            }
        }

        private void MoveRevealArea(RevealAreaDefinition area, Vector2Int targetFineCell, string undoName)
        {
            if (area == null)
                return;

            int subdivisions = Mathf.Max(1, level.subdivisions);
            Vector2Int size = new Vector2Int(
                Mathf.Max(1, area.bounds.size.x),
                Mathf.Max(1, area.bounds.size.y));
            Vector2Int snappedOrigin = new Vector2Int(
                Mathf.RoundToInt((float)targetFineCell.x / subdivisions) * subdivisions,
                Mathf.RoundToInt((float)targetFineCell.y / subdivisions) * subdivisions);
            Vector2Int maximumOrigin = new Vector2Int(
                Mathf.Max(0, level.FineColumns - size.x),
                Mathf.Max(0, level.FineRows - size.y));
            snappedOrigin = new Vector2Int(
                Mathf.Clamp(snappedOrigin.x, 0, maximumOrigin.x),
                Mathf.Clamp(snappedOrigin.y, 0, maximumOrigin.y));

            if (area.bounds.origin == snappedOrigin)
                return;

            Undo.RecordObject(level, undoName);
            SetRevealAreaOrigin(area, snappedOrigin);
            MarkDirty();
        }

        /// <summary>
        /// Moves a reveal area's fine-grid origin and shifts its hidden pieces by
        /// the same delta so captured interior pieces stay inside the area.
        /// </summary>
        internal static void SetRevealAreaOrigin(RevealAreaDefinition area, Vector2Int newOrigin)
        {
            if (area == null)
                return;

            Vector2Int delta = newOrigin - area.bounds.origin;
            area.bounds.origin = newOrigin;
            if (delta == Vector2Int.zero || area.hiddenPieces == null)
                return;

            for (int index = 0; index < area.hiddenPieces.Count; index++)
            {
                PieceDefinition piece = area.hiddenPieces[index];
                if (piece != null)
                    piece.origin += delta;
            }
        }

        private void SetDragOffset(Vector2Int clickedCell)
        {
            if (TryGetSelectionAnchor(out Vector2Int anchor))
                dragOffset = anchor - clickedCell;
        }

        private bool TryGetSelectionAnchor(out Vector2Int anchor)
        {
            if (selectedPiece >= 0 && selectedPieceIndices.Contains(selectedPiece) &&
                selectedPiece < level.pieces.Count)
            {
                anchor = level.pieces[selectedPiece].origin + GetPieceFineMinimumRotated(level.pieces[selectedPiece]);
                return true;
            }

            if (selectedObstacle >= 0 && selectedObstacleIndices.Contains(selectedObstacle) &&
                selectedObstacle < level.obstacles.Count)
            {
                ObstacleDefinition obstacle = level.obstacles[selectedObstacle];
                anchor = obstacle.usesGridCells
                    ? obstacle.gridCell * level.subdivisions
                    : obstacle.centreCell;
                return true;
            }

            if (selectedBox >= 0 && selectedBox < level.boxes.Count && level.boxes[selectedBox] != null)
            {
                anchor = level.boxes[selectedBox].bounds.origin;
                return true;
            }

            if (selectedElevator >= 0 && selectedElevator < level.elevators.Count && level.elevators[selectedElevator] != null)
            {
                anchor = level.elevators[selectedElevator].bounds.origin;
                return true;
            }

            anchor = Vector2Int.zero;
            return false;
        }

        private void MoveSelectedItemsTo(Vector2Int targetFineCell)
        {
            if (!TryGetSelectionAnchor(out Vector2Int anchor))
                return;

            int subdivisions = Mathf.Max(1, level.subdivisions);
            Vector2Int snappedTarget = new Vector2Int(
                Mathf.RoundToInt((float)targetFineCell.x / subdivisions) * subdivisions,
                Mathf.RoundToInt((float)targetFineCell.y / subdivisions) * subdivisions);
            Vector2Int delta = ClampSelectionDeltaToBoard(snappedTarget - anchor);
            if (delta == Vector2Int.zero)
                return;

            foreach (int index in selectedPieceIndices)
            {
                if (index >= 0 && index < level.pieces.Count &&
                    PieceIntersectsLockedBox(level.pieces[index], level.pieces[index].origin + delta))
                {
                    ShowNotification(new GUIContent("A locked Box cannot receive normal board pieces."));
                    return;
                }
            }

            Undo.RecordObject(level, "Move selected level items");
            foreach (int index in selectedPieceIndices)
            {
                if (index >= 0 && index < level.pieces.Count)
                    level.pieces[index].origin += delta;
            }
            foreach (int index in selectedObstacleIndices)
            {
                if (index < 0 || index >= level.obstacles.Count)
                    continue;

                ObstacleDefinition obstacle = level.obstacles[index];
                if (obstacle.usesGridCells)
                    obstacle.gridCell += new Vector2Int(delta.x / subdivisions, delta.y / subdivisions);
                else
                    obstacle.centreCell += delta;
            }
            MarkDirty();
        }

        private Vector2Int ClampSelectionDeltaToBoard(Vector2Int requestedDelta)
        {
            int minimumX = int.MinValue;
            int maximumX = int.MaxValue;
            int minimumY = int.MinValue;
            int maximumY = int.MaxValue;

            foreach (int index in selectedPieceIndices)
            {
                if (index < 0 || index >= level.pieces.Count)
                    continue;
                GetPieceFineBounds(level.pieces[index], out Vector2Int minimum, out Vector2Int maximum);
                ConstrainDeltaToBounds(minimum, maximum, ref minimumX, ref maximumX, ref minimumY, ref maximumY);
            }
            foreach (int index in selectedObstacleIndices)
            {
                if (index < 0 || index >= level.obstacles.Count)
                    continue;
                GetObstacleFineBounds(level.obstacles[index], out Vector2Int minimum, out Vector2Int maximum);
                ConstrainDeltaToBounds(minimum, maximum, ref minimumX, ref maximumX, ref minimumY, ref maximumY);
            }

            return new Vector2Int(
                Mathf.Clamp(requestedDelta.x, minimumX, maximumX),
                Mathf.Clamp(requestedDelta.y, minimumY, maximumY));
        }

        private void ConstrainDeltaToBounds(
            Vector2Int minimum,
            Vector2Int maximum,
            ref int minimumX,
            ref int maximumX,
            ref int minimumY,
            ref int maximumY)
        {
            minimumX = Mathf.Max(minimumX, -minimum.x);
            maximumX = Mathf.Min(maximumX, level.FineColumns - 1 - maximum.x);
            minimumY = Mathf.Max(minimumY, -minimum.y);
            maximumY = Mathf.Min(maximumY, level.FineRows - 1 - maximum.y);
        }

        private void GetObstacleFineBounds(
            ObstacleDefinition obstacle,
            out Vector2Int minimum,
            out Vector2Int maximum)
        {
            if (obstacle.usesGridCells)
            {
                minimum = obstacle.gridCell * level.subdivisions;
                maximum = minimum + RotatedGridSize(obstacle) * level.subdivisions - Vector2Int.one;
                return;
            }

            Vector2Int size = RotatedFineSize(obstacle);
            minimum = obstacle.centreCell - size / 2;
            maximum = minimum + size - Vector2Int.one;
        }

        private void AddObstacle(Vector2Int cell)
        {
            if (!IsInside(cell))
                return;

            Vector2Int gridCell = FineToGridCell(cell);
            if (level.obstacles.Exists(o => o.usesGridCells && o.gridCell == gridCell))
                return;

            Undo.RecordObject(level, "Add obstacle");
            level.obstacles.Add(new ObstacleDefinition
            {
                name = $"Obstacle {level.obstacles.Count + 1}",
                usesGridCells = true,
                gridCell = gridCell,
                sizeInGridCells = Vector2Int.one
            });
            SelectObstacle(level.obstacles.Count - 1, false);
            MarkDirty();
        }

        private void AddShredder(Vector2Int cell)
        {
            if (!IsInside(cell))
                return;

            Undo.RecordObject(level, "Add shredder");
            level.shredders.Add(new ShredderDefinition
            {
                name = $"Shredder {level.shredders.Count + 1}",
                cell = cell,
                clockwise = level.shredders.Count % 2 == 0
            });
            ClearSelection();
            selectedShredder = level.shredders.Count - 1;
            MarkDirty();
        }

        private void AddPiece()
        {
            Undo.RecordObject(level, "Add puzzle piece");
            PieceDefinition piece = new PieceDefinition
            {
                pieceId = System.Guid.NewGuid().ToString("N"),
                name = $"Piece {level.pieces.Count + 1}",
                origin = new Vector2Int(level.FineColumns / 2, level.FineRows / 2),
                color = Color.HSVToRGB((level.pieces.Count * .19f) % 1f, .7f, 1f)
            };
            piece.paletteId = PiecePaletteMigration.ResolvePaletteId(piece.color);
            level.pieces.Add(piece);
            SelectPiece(level.pieces.Count - 1);
            tool = EditTool.PaintBlock;
            MarkDirty();
        }

        private void AddCommonPiece(CommonPieceTemplate template)
        {
            template.GetBounds(out Vector2Int minimum, out Vector2Int maximum);
            int widthInBoardCells = maximum.x - minimum.x + 1;
            int heightInBoardCells = maximum.y - minimum.y + 1;
            int boardX = Mathf.FloorToInt((level.boardColumns - widthInBoardCells) * .5f);
            int boardY = Mathf.FloorToInt((level.boardRows - heightInBoardCells) * .5f);
            int subdivisions = level.subdivisions;

            PieceDefinition piece = new PieceDefinition
            {
                pieceId = System.Guid.NewGuid().ToString("N"),
                name = $"{template.Name} {level.pieces.Count + 1}",
                origin = new Vector2Int(
                    boardX * subdivisions - minimum.x * subdivisions,
                    boardY * subdivisions - minimum.y * subdivisions),
                color = Color.HSVToRGB((level.pieces.Count * .19f) % 1f, .7f, 1f)
            };
            piece.paletteId = PiecePaletteMigration.ResolvePaletteId(piece.color);
            foreach (Vector2Int boardCell in template.Cells)
            {
                Vector2Int fineOrigin = boardCell * subdivisions;
                for (int y = 0; y < subdivisions; y++)
                for (int x = 0; x < subdivisions; x++)
                    piece.cells.Add(new PieceCellDefinition(fineOrigin + new Vector2Int(x, y), PieceCellType.Block));
            }

            Undo.RecordObject(level, "Add common puzzle piece");
            level.pieces.Add(piece);
            SelectPiece(level.pieces.Count - 1);
            tool = EditTool.MovePiece;
            MarkDirty();
        }

        private void RotatePieceCells(PieceDefinition piece, int quarterTurns)
        {
            if (piece.cells == null || piece.cells.Count == 0)
                return;

            GetPieceFineBounds(piece, out Vector2Int currentMinimum, out Vector2Int currentMaximum);
            int currentWidth = currentMaximum.x - currentMinimum.x + 1;
            int currentHeight = currentMaximum.y - currentMinimum.y + 1;
            int turns = (quarterTurns % 4 + 4) % 4;
            List<PieceCellDefinition> rotatedCells = new List<PieceCellDefinition>(piece.cells.Count);

            for (int index = 0; index < piece.cells.Count; index++)
            {
                PieceCellDefinition source = piece.cells[index];
                Vector2Int absolute = piece.origin + QuarterTurnUtility.Rotate(source.localCell, piece.quarterTurns);
                Vector2Int rotated = absolute - currentMinimum;
                int width = currentWidth;
                int height = currentHeight;
                for (int turn = 0; turn < turns; turn++)
                {
                    rotated = new Vector2Int(height - 1 - rotated.y, rotated.x);
                    int previousWidth = width;
                    width = height;
                    height = previousWidth;
                }
                rotatedCells.Add(new PieceCellDefinition(rotated, source.type));
            }

            if (turns % 2 != 0)
            {
                int previousWidth = currentWidth;
                currentWidth = currentHeight;
                currentHeight = previousWidth;
            }

            // The centre is preserved as closely as the modular grid allows,
            // then the rotated bounding box is snapped to a complete board cell.
            Vector2Int currentCentreDoubled = currentMinimum + currentMaximum + Vector2Int.one;
            Vector2Int nextCentreLocalDoubled = new Vector2Int(currentWidth, currentHeight);
            Vector2Int intendedMinimum = new Vector2Int(
                Mathf.RoundToInt((currentCentreDoubled.x - nextCentreLocalDoubled.x) * .5f),
                Mathf.RoundToInt((currentCentreDoubled.y - nextCentreLocalDoubled.y) * .5f));
            int gridSize = Mathf.Max(1, level.subdivisions);
            Vector2Int snappedMinimum = new Vector2Int(
                Mathf.RoundToInt((float)intendedMinimum.x / gridSize) * gridSize,
                Mathf.RoundToInt((float)intendedMinimum.y / gridSize) * gridSize);

            Undo.RecordObject(level, "Rotate puzzle piece");
            piece.cells = rotatedCells;
            piece.origin = snappedMinimum;
            piece.quarterTurns = 0;
            RemoveInvalidJoints();
            MarkDirty();
        }

        private void CreateNewLevel()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Create Gravity Puzzle Level",
                "GravityLevel_01",
                "asset",
                "Choose where to save the level asset.");
            if (string.IsNullOrEmpty(path))
                return;

            GravityLevelDefinition created = CreateInstance<GravityLevelDefinition>();
            created.subdivisions = GravityGridMetrics.FineCellsPerGridCell;
            int modularExitWidth = Mathf.Clamp(Mathf.RoundToInt(created.exitWidth), 1, created.boardColumns);
            if ((created.boardColumns - modularExitWidth) % 2 != 0)
                modularExitWidth = Mathf.Min(created.boardColumns, modularExitWidth + 1);
            created.exitWidth = modularExitWidth;
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssets();
            level = created;
            ClearSelection();
            AddPiece();
            Selection.activeObject = created;
        }

        private void SaveLevel()
        {
            EditorUtility.SetDirty(level);
            AssetDatabase.SaveAssets();
        }

        private void PlayPreview()
        {
            SaveLevel();
            EditorPrefs.SetString(PreviewPathKey, AssetDatabase.GetAssetPath(level));
            EditorApplication.isPlaying = true;
        }

        private void CompleteSelectionBox(Rect board, float cellSize)
        {
            Rect selectionRect = Rect.MinMaxRect(
                Mathf.Min(selectionBoxStart.x, selectionBoxCurrent.x),
                Mathf.Min(selectionBoxStart.y, selectionBoxCurrent.y),
                Mathf.Max(selectionBoxStart.x, selectionBoxCurrent.x),
                Mathf.Max(selectionBoxStart.y, selectionBoxCurrent.y));
            if (!selectionBoxAdditive)
                ClearSelection();

            for (int index = 0; index < level.pieces.Count; index++)
            {
                if (TryGetPieceEditorBounds(board, cellSize, level.pieces[index], out Rect bounds) &&
                    selectionRect.Overlaps(bounds, true))
                {
                    selectedPieceIndices.Add(index);
                    selectedPiece = index;
                    selectedObstacle = -1;
                }
            }

            for (int index = 0; index < level.obstacles.Count; index++)
            {
                Rect bounds = GetObstacleEditorRect(board, cellSize, level.obstacles[index]);
                if (!selectionRect.Overlaps(bounds, true))
                    continue;

                selectedObstacleIndices.Add(index);
                selectedObstacle = index;
                selectedPiece = -1;
            }
        }

        private bool TryGetPieceEditorBounds(
            Rect board,
            float cellSize,
            PieceDefinition piece,
            out Rect bounds)
        {
            bounds = default;
            bool hasVisibleCell = false;
            foreach (PieceCellDefinition cell in piece.cells)
            {
                Vector2Int absolute = piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns);
                if (!IsInside(absolute))
                    continue;

                Rect cellRect = CellRect(board, cellSize, absolute);
                if (!hasVisibleCell)
                {
                    bounds = cellRect;
                    hasVisibleCell = true;
                    continue;
                }

                bounds = Rect.MinMaxRect(
                    Mathf.Min(bounds.xMin, cellRect.xMin),
                    Mathf.Min(bounds.yMin, cellRect.yMin),
                    Mathf.Max(bounds.xMax, cellRect.xMax),
                    Mathf.Max(bounds.yMax, cellRect.yMax));
            }
            return hasVisibleCell;
        }

        private Rect GetObstacleEditorRect(Rect board, float cellSize, ObstacleDefinition obstacle)
        {
            if (obstacle.usesGridCells)
                return GridRect(board, cellSize, obstacle.gridCell, RotatedGridSize(obstacle));

            Vector2Int fineSize = RotatedFineSize(obstacle);
            Vector2 centre = CellRect(board, cellSize, obstacle.centreCell).center;
            return new Rect(
                centre.x - fineSize.x * cellSize * .5f,
                centre.y - fineSize.y * cellSize * .5f,
                fineSize.x * cellSize,
                fineSize.y * cellSize);
        }

        private void SelectPiece(int index, bool additive = false)
        {
            if (!additive)
                ClearSelection();
            else
            {
                selectedPin = -1;
                selectedShredder = -1;
            }

            if (additive && selectedPieceIndices.Contains(index))
            {
                selectedPieceIndices.Remove(index);
                SetPrimaryToRemainingSelection();
                return;
            }

            selectedPieceIndices.Add(index);
            SetPrimaryPiece(index);
        }

        private void SelectObstacle(int index, bool additive)
        {
            if (!additive)
                ClearSelection();
            else
            {
                selectedPin = -1;
                selectedShredder = -1;
            }

            if (additive && selectedObstacleIndices.Contains(index))
            {
                selectedObstacleIndices.Remove(index);
                SetPrimaryToRemainingSelection();
                return;
            }

            selectedObstacleIndices.Add(index);
            SetPrimaryObstacle(index);
        }

        private void SetPrimaryPiece(int index)
        {
            selectedPiece = -1;
            selectedPin = -1;
            selectedPiece = index;
            selectedObstacle = -1;
            selectedShredder = -1;
        }

        private void SetPrimaryObstacle(int index)
        {
            selectedPiece = -1;
            selectedPin = -1;
            selectedObstacle = index;
            selectedShredder = -1;
        }

        private void SetPrimaryToRemainingSelection()
        {
            selectedPiece = -1;
            selectedObstacle = -1;
            foreach (int index in selectedPieceIndices)
            {
                selectedPiece = index;
                return;
            }
            foreach (int index in selectedObstacleIndices)
            {
                selectedObstacle = index;
                return;
            }
        }

        private void ClearSelection()
        {
            selectedPiece = -1;
            selectedPin = -1;
            selectedObstacle = -1;
            selectedShredder = -1;
            selectedBox = -1;
            selectedElevator = -1;
            selectedFrozenShredder = -1;
            selectedPieceIndices.Clear();
            selectedObstacleIndices.Clear();
        }

        private bool HasSelectedPiece()
        {
            return selectedPiece >= 0 && selectedPiece < level.pieces.Count;
        }

        private bool IsInside(Vector2Int cell)
        {
            if (cell.x < 0 || cell.y < 0 || cell.x >= level.FineColumns || cell.y >= level.FineRows)
                return false;

            return IsFineCellActive(cell);
        }

        private bool IntersectsLockedBox(Vector2Int origin, Vector2Int size)
        {
            for (int index = 0; index < level.boxes.Count; index++)
            {
                BoxRevealDefinition box = level.boxes[index];
                if (box == null || !box.editorLocked)
                    continue;

                RevealAreaBounds bounds = box.bounds;
                int boxMaxX = bounds.origin.x + Mathf.Max(1, bounds.size.x);
                int boxMaxY = bounds.origin.y + Mathf.Max(1, bounds.size.y);
                int candidateMaxX = origin.x + Mathf.Max(1, size.x);
                int candidateMaxY = origin.y + Mathf.Max(1, size.y);
                if (origin.x < boxMaxX && candidateMaxX > bounds.origin.x &&
                    origin.y < boxMaxY && candidateMaxY > bounds.origin.y)
                    return true;
            }

            return false;
        }

        private bool PieceIntersectsLockedBox(PieceDefinition piece, Vector2Int candidateOrigin)
        {
            if (piece == null || piece.cells == null)
                return false;

            for (int index = 0; index < piece.cells.Count; index++)
            {
                Vector2Int cell = candidateOrigin + QuarterTurnUtility.Rotate(
                    piece.cells[index].localCell,
                    piece.quarterTurns);
                if (IntersectsLockedBox(cell, Vector2Int.one))
                    return true;
            }

            return false;
        }

        private bool IsFineCellActive(Vector2Int cell)
        {
            if (cell.x < 0 || cell.y < 0 || cell.x >= level.FineColumns || cell.y >= level.FineRows)
                return false;

            if (level.inactiveFineCells != null && level.inactiveFineCells.Contains(cell))
                return false;

            Vector2Int coarseCell = new Vector2Int(cell.x / level.subdivisions, cell.y / level.subdivisions);
            return level.inactiveBoardCells == null || !level.inactiveBoardCells.Contains(coarseCell);
        }

        private bool ObstacleContains(ObstacleDefinition obstacle, Vector2Int cell)
        {
            if (obstacle.usesGridCells)
            {
                Vector2Int gridCell = FineToGridCell(cell);
                Vector2Int gridSize = RotatedGridSize(obstacle);
                return gridCell.x >= obstacle.gridCell.x &&
                       gridCell.y >= obstacle.gridCell.y &&
                       gridCell.x < obstacle.gridCell.x + gridSize.x &&
                       gridCell.y < obstacle.gridCell.y + gridSize.y;
            }

            Vector2Int fineSize = RotatedFineSize(obstacle);
            Vector2 delta = (Vector2)cell - obstacle.centreCell;
            return Mathf.Abs(delta.x) <= fineSize.x * .5f && Mathf.Abs(delta.y) <= fineSize.y * .5f;
        }

        private static bool RevealAreaContains(RevealAreaBounds bounds, Vector2Int cell)
        {
            return cell.x >= bounds.origin.x &&
                   cell.y >= bounds.origin.y &&
                   cell.x < bounds.origin.x + Mathf.Max(1, bounds.size.x) &&
                   cell.y < bounds.origin.y + Mathf.Max(1, bounds.size.y);
        }

        private int FindShredderAt(Vector2Int cell)
        {
            for (int i = level.shredders.Count - 1; i >= 0; i--)
            {
                ShredderDefinition shredder = level.shredders[i];
                if (Vector2.Distance(shredder.cell, cell) <= shredder.radiusInFineCells)
                    return i;
            }

            return -1;
        }

        private static Vector2Int RotatedFineSize(ObstacleDefinition obstacle)
        {
            return obstacle.quarterTurns % 2 == 0
                ? obstacle.sizeInFineCells
                : new Vector2Int(obstacle.sizeInFineCells.y, obstacle.sizeInFineCells.x);
        }

        private static Vector2Int RotatedGridSize(ObstacleDefinition obstacle)
        {
            Vector2Int size = new Vector2Int(
                Mathf.Max(1, obstacle.sizeInGridCells.x),
                Mathf.Max(1, obstacle.sizeInGridCells.y));
            return obstacle.quarterTurns % 2 == 0
                ? size
                : new Vector2Int(size.y, size.x);
        }

        private Vector2Int FineToGridCell(Vector2Int fineCell)
        {
            return new Vector2Int(
                Mathf.FloorToInt((float)fineCell.x / level.subdivisions),
                Mathf.FloorToInt((float)fineCell.y / level.subdivisions));
        }

        private Vector2Int MouseToCell(Rect board, float cellSize, Vector2 mouse)
        {
            int x = Mathf.FloorToInt((mouse.x - board.x) / cellSize);
            int rowFromTop = Mathf.FloorToInt((mouse.y - board.y) / cellSize);
            return new Vector2Int(x, level.FineRows - 1 - rowFromTop);
        }

        private Rect CellRect(Rect board, float cellSize, Vector2Int cell)
        {
            return new Rect(
                board.x + cell.x * cellSize,
                board.y + (level.FineRows - 1 - cell.y) * cellSize,
                cellSize,
                cellSize);
        }

        private Rect GridRect(Rect board, float fineCellSize, Vector2Int gridCell, Vector2Int gridSize)
        {
            float width = gridSize.x * level.subdivisions * fineCellSize;
            float height = gridSize.y * level.subdivisions * fineCellSize;
            return new Rect(
                board.x + gridCell.x * level.subdivisions * fineCellSize,
                board.y + (level.FineRows - (gridCell.y + gridSize.y) * level.subdivisions) * fineCellSize,
                width,
                height);
        }

        private Rect RevealAreaRect(Rect board, float cellSize, RevealAreaBounds bounds)
        {
            int width = Mathf.Max(1, bounds.size.x);
            int height = Mathf.Max(1, bounds.size.y);
            return new Rect(
                board.x + bounds.origin.x * cellSize,
                board.y + (level.FineRows - (bounds.origin.y + height)) * cellSize,
                width * cellSize,
                height * cellSize);
        }

        private void ConvertObstacleToGrid(ObstacleDefinition obstacle)
        {
            Vector2Int fineSize = RotatedFineSize(obstacle);
            Vector2 fineMinimum = (Vector2)obstacle.centreCell - (Vector2)fineSize * .5f;
            obstacle.gridCell = new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(fineMinimum.x / level.subdivisions), 0, level.boardColumns - 1),
                Mathf.Clamp(Mathf.RoundToInt(fineMinimum.y / level.subdivisions), 0, level.boardRows - 1));
            obstacle.sizeInGridCells = new Vector2Int(
                Mathf.Max(1, Mathf.RoundToInt((float)fineSize.x / level.subdivisions)),
                Mathf.Max(1, Mathf.RoundToInt((float)fineSize.y / level.subdivisions)));
            obstacle.quarterTurns = 0;
            obstacle.usesGridCells = true;
        }

        private bool HasExitPath(PieceDefinition piece, int clearanceInFineCells)
        {
            if (piece.cells == null || piece.cells.Count == 0)
                return false;

            HashSet<Vector2Int> pieceCells = new HashSet<Vector2Int>();
            foreach (PieceCellDefinition cell in piece.cells)
            {
                pieceCells.Add(
                    piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns));
            }

            HashSet<Vector2Int> blockedCells = BuildObstacleCells();
            Queue<Vector2Int> frontier = new Queue<Vector2Int>();
            HashSet<Vector2Int> visited = new HashSet<Vector2Int>();
            Vector2Int start = Vector2Int.zero;
            if (!CanPlacePiece(pieceCells, start, clearanceInFineCells, blockedCells))
                return false;

            frontier.Enqueue(start);
            visited.Add(start);
            Vector2Int[] directions =
            {
                Vector2Int.left,
                Vector2Int.right,
                Vector2Int.up,
                Vector2Int.down
            };

            while (frontier.Count > 0)
            {
                Vector2Int translation = frontier.Dequeue();
                bool belowBoard = true;
                foreach (Vector2Int cell in pieceCells)
                {
                    if (cell.y + translation.y >= 0)
                    {
                        belowBoard = false;
                        break;
                    }
                }
                if (belowBoard)
                    return true;

                foreach (Vector2Int direction in directions)
                {
                    Vector2Int next = translation + direction;
                    if (visited.Contains(next))
                        continue;
                    if (!CanPlacePiece(pieceCells, next, clearanceInFineCells, blockedCells))
                        continue;

                    visited.Add(next);
                    frontier.Enqueue(next);
                }
            }

            return false;
        }

        private bool CanPlacePiece(
            HashSet<Vector2Int> pieceCells,
            Vector2Int translation,
            int clearance,
            HashSet<Vector2Int> blockedCells)
        {
            foreach (Vector2Int sourceCell in pieceCells)
            {
                Vector2Int translatedCell = sourceCell + translation;
                for (int y = -clearance; y <= clearance; y++)
                for (int x = -clearance; x <= clearance; x++)
                {
                    Vector2Int testCell = translatedCell + new Vector2Int(x, y);
                    if (testCell.x < 0 || testCell.x >= level.FineColumns || testCell.y >= level.FineRows)
                        return false;

                    if (testCell.y < 0)
                    {
                        if (!IsFineColumnInsideExit(testCell.x))
                            return false;
                        continue;
                    }

                    if (!IsFineCellActive(testCell) || blockedCells.Contains(testCell))
                        return false;
                }
            }

            return true;
        }

        private HashSet<Vector2Int> BuildObstacleCells()
        {
            HashSet<Vector2Int> blockedCells = new HashSet<Vector2Int>();
            foreach (ObstacleDefinition obstacle in level.obstacles)
            {
                if (obstacle.usesGridCells)
                {
                    Vector2Int size = RotatedGridSize(obstacle);
                    Vector2Int fineOrigin = obstacle.gridCell * level.subdivisions;
                    Vector2Int fineSize = size * level.subdivisions;
                    for (int y = 0; y < fineSize.y; y++)
                    for (int x = 0; x < fineSize.x; x++)
                        blockedCells.Add(fineOrigin + new Vector2Int(x, y));
                    continue;
                }

                for (int y = 0; y < level.FineRows; y++)
                for (int x = 0; x < level.FineColumns; x++)
                {
                    Vector2Int fineCell = new Vector2Int(x, y);
                    if (ObstacleContains(obstacle, fineCell))
                        blockedCells.Add(fineCell);
                }
            }
            return blockedCells;
        }

        private bool IsFineColumnInsideExit(int fineColumn)
        {
            float fineCellSize = 1f / level.subdivisions;
            float cellLeft = -level.boardColumns * .5f + fineColumn * fineCellSize;
            float cellRight = cellLeft + fineCellSize;
            float halfExit = Mathf.Clamp(level.exitWidth, 1f, level.boardColumns) * .5f;
            const float tolerance = .0001f;
            return cellLeft >= -halfExit - tolerance && cellRight <= halfExit + tolerance;
        }

        private static void GetPieceFineBounds(
            PieceDefinition piece,
            out Vector2Int minimum,
            out Vector2Int maximum)
        {
            minimum = new Vector2Int(int.MaxValue, int.MaxValue);
            maximum = new Vector2Int(int.MinValue, int.MinValue);
            foreach (PieceCellDefinition cell in piece.cells)
            {
                Vector2Int absolute = piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns);
                minimum = Vector2Int.Min(minimum, absolute);
                maximum = Vector2Int.Max(maximum, absolute);
            }
        }

        /// <summary>
        /// Resolves both joint endpoints. Joints may join board pieces or the
        /// content of one Box/Elevator: locking a reveal area moves its pieces
        /// into hiddenPieces and their joints must survive that capture. An
        /// edge crossing ownership boundaries is invalid.
        /// </summary>
        private bool TryGetJointPieces(
            JointDefinition joint,
            out PieceDefinition pieceA,
            out PieceDefinition pieceB)
        {
            pieceB = null;
            if (!TryGetJointPiece(joint.endpointA.pieceId, out pieceA, out object ownerA))
                return false;

            return TryGetJointPiece(joint.endpointB.pieceId, out pieceB, out object ownerB) &&
                   ReferenceEquals(ownerA, ownerB);
        }

        private bool TryGetJointPiece(string pieceId, out PieceDefinition piece, out object owner)
        {
            piece = null;
            owner = null;
            if (string.IsNullOrEmpty(pieceId))
                return false;

            if (TryFindPieceById(level.pieces, pieceId, out piece))
            {
                owner = level;
                return true;
            }

            if (level.boxes != null)
            {
                for (int index = 0; index < level.boxes.Count; index++)
                {
                    BoxRevealDefinition box = level.boxes[index];
                    if (box != null && TryFindPieceById(box.hiddenPieces, pieceId, out piece))
                    {
                        owner = box;
                        return true;
                    }
                }
            }

            if (level.elevators != null)
            {
                for (int index = 0; index < level.elevators.Count; index++)
                {
                    ElevatorRevealDefinition elevator = level.elevators[index];
                    if (elevator != null && TryFindPieceById(elevator.hiddenPieces, pieceId, out piece))
                    {
                        owner = elevator;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryFindPieceById(
            IReadOnlyList<PieceDefinition> pieces,
            string pieceId,
            out PieceDefinition piece)
        {
            piece = null;
            if (pieces == null)
                return false;

            for (int index = 0; index < pieces.Count; index++)
            {
                PieceDefinition candidate = pieces[index];
                if (candidate != null && candidate.pieceId == pieceId)
                {
                    piece = candidate;
                    return true;
                }
            }

            return false;
        }

        private List<BlockModule> CollectBlockModules(PieceDefinition piece)
        {
            List<BlockModule> modules = new List<BlockModule>();
            if (piece == null || piece.cells == null)
                return modules;

            int subdivisions = Mathf.Max(1, level.subdivisions);
            // A piece's local origin is not required to be aligned with a
            // standard block. Derive modules from absolute fine-grid cells so
            // a complete 4x4 world block is recognised even when its local
            // coordinates straddle zero (or the piece is rotated).
            Dictionary<Vector2Int, Vector2Int> localCellByWorldCell =
                new Dictionary<Vector2Int, Vector2Int>();
            HashSet<Vector2Int> candidateSet = new HashSet<Vector2Int>();
            List<Vector2Int> candidateWorldOrigins = new List<Vector2Int>();
            for (int index = 0; index < piece.cells.Count; index++)
            {
                PieceCellDefinition cell = piece.cells[index];
                if (cell.type != PieceCellType.Block)
                    continue;

                Vector2Int worldCell = piece.origin + QuarterTurnUtility.Rotate(
                    cell.localCell,
                    piece.quarterTurns);
                localCellByWorldCell[worldCell] = cell.localCell;
                Vector2Int worldBlockOrigin = new Vector2Int(
                    FloorToMultiple(worldCell.x, subdivisions),
                    FloorToMultiple(worldCell.y, subdivisions));
                if (candidateSet.Add(worldBlockOrigin))
                    candidateWorldOrigins.Add(worldBlockOrigin);
            }

            candidateWorldOrigins.Sort(CompareGridCoordinates);
            for (int candidateIndex = 0; candidateIndex < candidateWorldOrigins.Count; candidateIndex++)
            {
                Vector2Int worldBlockOrigin = candidateWorldOrigins[candidateIndex];
                if (!TryGetCompleteBlockModuleLocalOrigin(
                        localCellByWorldCell,
                        worldBlockOrigin,
                        subdivisions,
                        out Vector2Int localOrigin))
                {
                    continue;
                }

                modules.Add(new BlockModule(
                    localOrigin,
                    new Vector2Int(
                        worldBlockOrigin.x / subdivisions,
                        worldBlockOrigin.y / subdivisions)));
            }

            return modules;
        }

        private bool TryGetBlockModule(
            PieceDefinition piece,
            Vector2Int localOrigin,
            out BlockModule module)
        {
            List<BlockModule> modules = CollectBlockModules(piece);
            for (int index = 0; index < modules.Count; index++)
            {
                if (modules[index].LocalOrigin == localOrigin)
                {
                    module = modules[index];
                    return true;
                }
            }

            module = default;
            return false;
        }

        private static bool TryGetCompleteBlockModuleLocalOrigin(
            Dictionary<Vector2Int, Vector2Int> localCellByWorldCell,
            Vector2Int worldBlockOrigin,
            int subdivisions,
            out Vector2Int localOrigin)
        {
            localOrigin = new Vector2Int(int.MaxValue, int.MaxValue);
            for (int y = 0; y < subdivisions; y++)
            for (int x = 0; x < subdivisions; x++)
            {
                Vector2Int worldCell = worldBlockOrigin + new Vector2Int(x, y);
                if (!localCellByWorldCell.TryGetValue(worldCell, out Vector2Int localCell))
                    return false;

                localOrigin = Vector2Int.Min(localOrigin, localCell);
            }

            return localOrigin.x != int.MaxValue && localOrigin.y != int.MaxValue;
        }

        private static int CompareGridCoordinates(Vector2Int first, Vector2Int second)
        {
            int xComparison = first.x.CompareTo(second.x);
            return xComparison != 0 ? xComparison : first.y.CompareTo(second.y);
        }

        private static bool AreAdjacent(Vector2Int first, Vector2Int second)
        {
            int distance = Mathf.Abs(first.x - second.x) + Mathf.Abs(first.y - second.y);
            return distance == 1;
        }

        private static int FloorToMultiple(int value, int multiple)
        {
            int remainder = value % multiple;
            if (remainder < 0)
                remainder += multiple;
            return value - remainder;
        }

        private bool EnsurePieceIds()
        {
            string assetPath = AssetDatabase.GetAssetPath(level);
            string assetGuid = string.IsNullOrEmpty(assetPath)
                ? level.name
                : AssetDatabase.AssetPathToGUID(assetPath);
            HashSet<string> assigned = new HashSet<string>();
            int ordinal = 0;
            bool changed = false;
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece == null)
                    continue;

                if (string.IsNullOrEmpty(piece.pieceId) || !assigned.Add(piece.pieceId))
                {
                    string candidate;
                    int duplicate = 0;
                    do
                    {
                        candidate = $"piece-{assetGuid}-{ordinal:x4}-{duplicate:x2}";
                        duplicate++;
                    }
                    while (!assigned.Add(candidate));

                    piece.pieceId = candidate;
                    changed = true;
                }

                ordinal++;
            }

            return changed;
        }

        private readonly struct BlockModule
        {
            public BlockModule(Vector2Int localOrigin, Vector2Int gridCell)
            {
                LocalOrigin = localOrigin;
                GridCell = gridCell;
            }

            public Vector2Int LocalOrigin { get; }
            public Vector2Int GridCell { get; }
        }

        // Corner flags pick which bounding-box corner joins the two arms (y up).
        private static Vector2Int[] CreateLCells(int armLength, bool cornerRight, bool cornerTop)
        {
            int last = armLength - 1;
            int cornerX = cornerRight ? last : 0;
            int cornerY = cornerTop ? last : 0;
            List<Vector2Int> cells = new List<Vector2Int>(armLength * 2 - 1);
            for (int y = 0; y < armLength; y++)
                cells.Add(new Vector2Int(cornerX, y));
            for (int x = 0; x < armLength; x++)
            {
                if (x != cornerX)
                    cells.Add(new Vector2Int(x, cornerY));
            }
            return cells.ToArray();
        }

        private sealed class CommonPieceTemplate
        {
            public readonly string Name;
            public readonly Vector2Int[] Cells;

            public CommonPieceTemplate(string name, Vector2Int[] cells)
            {
                Name = name;
                Cells = cells;
            }

            public void GetBounds(out Vector2Int minimum, out Vector2Int maximum)
            {
                minimum = Cells[0];
                maximum = Cells[0];
                for (int index = 1; index < Cells.Length; index++)
                {
                    minimum = Vector2Int.Min(minimum, Cells[index]);
                    maximum = Vector2Int.Max(maximum, Cells[index]);
                }
            }
        }

        private void MarkDirty()
        {
            validationIsCurrent = false;
            EditorUtility.SetDirty(level);
            Repaint();
        }
    }
}
