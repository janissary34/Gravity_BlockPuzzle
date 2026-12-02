using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Shredder;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Level-editor preview of the bottom shredder row, aligned 1:1 with the
    /// board's coarse columns. Wheels use <see cref="ShredderWheelLayout"/>,
    /// the same formula as runtime construction. Clicking the strip selects a
    /// frozen section or adds one; Shift-click extends the selected section;
    /// the Erase tool deletes. Every edit is recorded with Undo.
    /// </summary>
    internal static class FrozenShredderEditorStrip
    {
        private const string ShredderConfigPath = "Assets/ShredderConfig.asset";
        private const int DefaultRequiredPieceCount = 3;

        private static readonly Color StripBackground = new Color(.06f, .07f, .09f);
        private static readonly Color ColumnLine = new Color(1f, 1f, 1f, .12f);
        private static readonly Color WheelDisc = new Color(.32f, .36f, .48f);
        private static readonly Color WheelTooth = new Color(.75f, .8f, .92f);
        private static readonly Color WheelHub = new Color(.1f, .12f, .18f);
        private static readonly Color FrozenWheelDisc = new Color(.45f, .65f, .85f);
        private static readonly Color FrozenWheelTooth = new Color(.8f, .93f, 1f);
        private static readonly Color IceFill = new Color(.55f, .85f, 1f, .38f);
        private static readonly Color IceBorder = new Color(.7f, .93f, 1f, 1f);
        private static readonly Color SelectionBorder = Color.white;

        private static ShredderConfig cachedConfig;
        private static GUIStyle counterStyle;
        private static GUIStyle columnLabelStyle;

        /// <summary>Strip height in fine-cell units (one coarse board cell).</summary>
        public static int StripHeightInFineCells(GravityLevelDefinition level) => Mathf.Max(1, level.subdivisions);

        /// <summary>Gap between the board and the strip, in fine-cell units.</summary>
        public static float GapInFineCells(GravityLevelDefinition level) => Mathf.Max(1, level.subdivisions) * .35f;

        public static Rect GetStripRect(GravityLevelDefinition level, Rect board, float fineCellSize)
        {
            float gap = GapInFineCells(level) * fineCellSize;
            return new Rect(
                board.x,
                board.yMax + gap,
                board.width,
                StripHeightInFineCells(level) * fineCellSize);
        }

        public static void Draw(GravityLevelDefinition level, Rect strip, int selectedSection)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            EnsureStyles();
            float columnWidth = strip.width / Mathf.Max(1, level.boardColumns);
            EditorGUI.DrawRect(strip, StripBackground);

            List<FrozenShredderSectionDefinition> sections = level.frozenShredderSections;
            for (int index = 0; sections != null && index < sections.Count; index++)
            {
                if (sections[index] != null)
                    EditorGUI.DrawRect(SectionRect(level, strip, columnWidth, sections[index]), IceFill);
            }

            DrawWheels(level, strip, columnWidth);

            for (int column = 0; column <= level.boardColumns; column++)
            {
                float x = strip.x + column * columnWidth;
                EditorGUI.DrawRect(new Rect(x - .5f, strip.y, 1f, strip.height), ColumnLine);
            }

            for (int column = 0; column < level.boardColumns; column++)
            {
                Rect label = new Rect(strip.x + column * columnWidth, strip.yMax + 1f, columnWidth, 14f);
                GUI.Label(label, column.ToString(), columnLabelStyle);
            }

            for (int index = 0; sections != null && index < sections.Count; index++)
            {
                FrozenShredderSectionDefinition section = sections[index];
                if (section == null)
                    continue;

                Rect rect = SectionRect(level, strip, columnWidth, section);
                if (rect.width <= 0f)
                    continue;

                DrawFrame(rect, index == selectedSection ? SelectionBorder : IceBorder, index == selectedSection ? 3f : 2f);
                GUI.Label(rect, section.requiredPieceCount.ToString(), counterStyle);
            }
        }

        /// <summary>
        /// Handles a left click inside the strip. Returns the selected section
        /// index (or -1) through <paramref name="selectedSection"/>; true when
        /// the event was consumed.
        /// </summary>
        public static bool HandleInput(
            GravityLevelDefinition level,
            Rect strip,
            bool eraseTool,
            ref int selectedSection,
            out bool dataChanged)
        {
            dataChanged = false;
            Event current = Event.current;
            if (current.type != EventType.MouseDown || current.button != 0 ||
                !strip.Contains(current.mousePosition))
                return false;

            float columnWidth = strip.width / Mathf.Max(1, level.boardColumns);
            int column = Mathf.Clamp(
                Mathf.FloorToInt((current.mousePosition.x - strip.x) / columnWidth),
                0,
                level.boardColumns - 1);
            int hitSection = FindSectionAt(level, column);

            if (eraseTool)
            {
                if (hitSection >= 0)
                {
                    Undo.RecordObject(level, "Delete frozen shredder");
                    level.frozenShredderSections.RemoveAt(hitSection);
                    selectedSection = -1;
                    EditorUtility.SetDirty(level);
                    dataChanged = true;
                }
            }
            else if (current.shift && IsValidIndex(level, selectedSection))
            {
                FrozenShredderSectionDefinition selected = level.frozenShredderSections[selectedSection];
                int start = Mathf.Min(selected.startColumn, column);
                int end = Mathf.Max(selected.EndColumnExclusive, column + 1);
                if (!OverlapsOther(level, selectedSection, start, end))
                {
                    Undo.RecordObject(level, "Extend frozen shredder");
                    selected.startColumn = start;
                    selected.columnCount = end - start;
                    EditorUtility.SetDirty(level);
                    dataChanged = true;
                }
            }
            else if (hitSection >= 0)
            {
                selectedSection = hitSection;
            }
            else
            {
                Undo.RecordObject(level, "Add frozen shredder");
                if (level.frozenShredderSections == null)
                    level.frozenShredderSections = new List<FrozenShredderSectionDefinition>();
                level.frozenShredderSections.Add(new FrozenShredderSectionDefinition
                {
                    name = $"Frozen Shredder {level.frozenShredderSections.Count + 1}",
                    startColumn = column,
                    columnCount = 1,
                    requiredPieceCount = DefaultRequiredPieceCount
                });
                selectedSection = level.frozenShredderSections.Count - 1;
                EditorUtility.SetDirty(level);
                dataChanged = true;
            }

            current.Use();
            return true;
        }

        /// <summary>Sidebar list + selected-section inspector. Returns true when data changed.</summary>
        public static bool DrawSidebar(GravityLevelDefinition level, ref int selectedSection)
        {
            bool changed = false;
            GUILayout.Label("Frozen Shredders", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Click the shredder strip under the board: an empty column adds a 1-column frozen section, a section selects it, " +
                "Shift-click extends the selected section, and the Erase tool deletes it. Every destroyed piece and every Hammer hit lowers the counter by one.",
                MessageType.None);

            List<FrozenShredderSectionDefinition> sections = level.frozenShredderSections;
            for (int index = 0; sections != null && index < sections.Count; index++)
            {
                FrozenShredderSectionDefinition section = sections[index];
                if (section == null)
                    continue;

                Color previous = GUI.backgroundColor;
                if (index == selectedSection)
                    GUI.backgroundColor = new Color(.55f, .85f, 1f);
                string label = $"{section.name}  [cols {section.startColumn}-{section.EndColumnExclusive - 1}]  x{section.requiredPieceCount}";
                if (GUILayout.Button(label))
                    selectedSection = index;
                GUI.backgroundColor = previous;
            }

            if (!IsValidIndex(level, selectedSection))
                return false;

            FrozenShredderSectionDefinition selected = sections[selectedSection];
            GUILayout.Label("Selected Frozen Shredder", EditorStyles.boldLabel);
            string newName = EditorGUILayout.TextField("Name", selected.name);
            int newStart = EditorGUILayout.IntSlider("Start Column", selected.startColumn, 0, Mathf.Max(0, level.boardColumns - 1));
            int newCount = EditorGUILayout.IntSlider(
                "Column Count",
                selected.columnCount,
                1,
                Mathf.Max(1, level.boardColumns - newStart));
            int newRequired = Mathf.Max(1, EditorGUILayout.IntField(
                new GUIContent("Required Piece Count", "Destroyed pieces (or Hammer hits) needed to thaw this section."),
                selected.requiredPieceCount));

            if (newName != selected.name || newStart != selected.startColumn ||
                newCount != selected.columnCount || newRequired != selected.requiredPieceCount)
            {
                Undo.RecordObject(level, "Edit frozen shredder");
                selected.name = newName;
                selected.startColumn = newStart;
                selected.columnCount = newCount;
                selected.requiredPieceCount = newRequired;
                EditorUtility.SetDirty(level);
                changed = true;
            }

            if (GUILayout.Button("Delete Frozen Shredder"))
            {
                Undo.RecordObject(level, "Delete frozen shredder");
                sections.RemoveAt(selectedSection);
                selectedSection = -1;
                EditorUtility.SetDirty(level);
                changed = true;
            }

            return changed;
        }

        private static void DrawWheels(GravityLevelDefinition level, Rect strip, float columnWidth)
        {
            ShredderConfig config = LoadConfig();
            ShredderWheelLayout layout = ShredderWheelLayout.Compute(level, config);
            int toothCount = config != null ? Mathf.Clamp(config.WheelToothCount, 3, 32) : 12;
            float radiusPixels = layout.Radius * columnWidth;
            float centerY = strip.center.y;
            Vector3[] toothLine = new Vector3[2];
            for (int wheel = 0; wheel < layout.Count; wheel++)
            {
                bool frozen = IsWheelFrozen(level, layout, wheel);
                float centerX = strip.x + (layout.GetWheelX(wheel) + level.boardColumns * .5f) * columnWidth;
                Vector3 center = new Vector3(centerX, centerY, 0f);

                Handles.color = frozen ? FrozenWheelDisc : WheelDisc;
                Handles.DrawSolidDisc(center, Vector3.forward, radiusPixels * .82f);

                Handles.color = frozen ? FrozenWheelTooth : WheelTooth;
                for (int tooth = 0; tooth < toothCount; tooth++)
                {
                    float angle = tooth * Mathf.PI * 2f / toothCount;
                    Vector3 direction = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
                    toothLine[0] = center + direction * radiusPixels * .7f;
                    toothLine[1] = center + direction * radiusPixels;
                    Handles.DrawAAPolyLine(Mathf.Max(2f, radiusPixels * .22f), toothLine);
                }

                Handles.color = WheelHub;
                Handles.DrawSolidDisc(center, Vector3.forward, radiusPixels * .3f);
            }

            Handles.color = Color.white;
        }

        private static bool IsWheelFrozen(GravityLevelDefinition level, ShredderWheelLayout layout, int wheel)
        {
            List<FrozenShredderSectionDefinition> sections = level.frozenShredderSections;
            for (int index = 0; sections != null && index < sections.Count; index++)
            {
                FrozenShredderSectionDefinition section = sections[index];
                if (section != null && section.requiredPieceCount > 0 &&
                    layout.IsWheelUnderColumns(wheel, section.startColumn, section.EndColumnExclusive))
                    return true;
            }

            return false;
        }

        private static Rect SectionRect(
            GravityLevelDefinition level,
            Rect strip,
            float columnWidth,
            FrozenShredderSectionDefinition section)
        {
            int start = Mathf.Clamp(section.startColumn, 0, level.boardColumns);
            int end = Mathf.Clamp(section.EndColumnExclusive, 0, level.boardColumns);
            return new Rect(strip.x + start * columnWidth, strip.y, Mathf.Max(0, end - start) * columnWidth, strip.height);
        }

        private static void DrawFrame(Rect rect, Color color, float thickness)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        private static int FindSectionAt(GravityLevelDefinition level, int column)
        {
            List<FrozenShredderSectionDefinition> sections = level.frozenShredderSections;
            for (int index = 0; sections != null && index < sections.Count; index++)
            {
                FrozenShredderSectionDefinition section = sections[index];
                if (section != null && column >= section.startColumn && column < section.EndColumnExclusive)
                    return index;
            }

            return -1;
        }

        private static bool OverlapsOther(GravityLevelDefinition level, int selfIndex, int start, int end)
        {
            List<FrozenShredderSectionDefinition> sections = level.frozenShredderSections;
            for (int index = 0; index < sections.Count; index++)
            {
                FrozenShredderSectionDefinition other = sections[index];
                if (index != selfIndex && other != null &&
                    start < other.EndColumnExclusive && other.startColumn < end)
                    return true;
            }

            return false;
        }

        private static bool IsValidIndex(GravityLevelDefinition level, int index)
        {
            return level.frozenShredderSections != null && index >= 0 && index < level.frozenShredderSections.Count &&
                   level.frozenShredderSections[index] != null;
        }

        private static ShredderConfig LoadConfig()
        {
            if (cachedConfig == null)
                cachedConfig = AssetDatabase.LoadAssetAtPath<ShredderConfig>(ShredderConfigPath);
            return cachedConfig;
        }

        private static void EnsureStyles()
        {
            if (counterStyle == null)
            {
                counterStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 16
                };
                counterStyle.normal.textColor = Color.white;
            }

            if (columnLabelStyle == null)
            {
                columnLabelStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.UpperCenter
                };
                columnLabelStyle.normal.textColor = new Color(1f, 1f, 1f, .55f);
            }
        }
    }
}
