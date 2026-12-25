using System.Collections.Generic;
using GravityPuzzle.Core.Simulation.Solver;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Makes solvable variations of a level and saves the chosen ones as new
    /// assets. The source level and the campaign order are never changed.
    /// </summary>
    public sealed class LevelVariationWindow : EditorWindow
    {
        public const string OutputFolder = "Assets/Levels/Generated";
        private const int MaxShown = 30;
        private const float PreviewSize = 200f;
        private const float SourcePreviewSize = 260f;

        [SerializeField] private GravityLevelDefinition source;
        [SerializeField] private LevelVariationSettings settings = new LevelVariationSettings();

        private readonly Dictionary<LevelVariation, string> savedPaths = new Dictionary<LevelVariation, string>();
        private SerializedObject serializedWindow;
        private LevelVariationSearch search;
        private Vector2 scroll;

        [MenuItem("Gravity Puzzle/Level Variations", priority = 2)]
        private static void Open()
        {
            GetWindow<LevelVariationWindow>("Level Variations").minSize = new Vector2(560f, 420f);
        }

        /// <summary>Saves a copy as a new asset and returns its path.</summary>
        public static string Save(GravityLevelDefinition level, string sourceName)
        {
            if (!AssetDatabase.IsValidFolder(OutputFolder))
            {
                int slash = OutputFolder.LastIndexOf('/');
                AssetDatabase.CreateFolder(OutputFolder.Substring(0, slash), OutputFolder.Substring(slash + 1));
            }

            string path = AssetDatabase.GenerateUniqueAssetPath($"{OutputFolder}/{sourceName}_Variation.asset");
            GravityLevelDefinition copy = Object.Instantiate(level);
            copy.hideFlags = HideFlags.None;
            copy.levelName = System.IO.Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssetIfDirty(copy);
            return path;
        }

        private void OnEnable()
        {
            serializedWindow = new SerializedObject(this);
            EditorApplication.update += TickSearch;
        }

        // Also runs before a script reload, which must not leave threads or unsaved levels behind.
        private void OnDisable()
        {
            EditorApplication.update -= TickSearch;
            ClearSearch();
        }

        private void OnInspectorUpdate()
        {
            if (search != null && !search.IsDone)
                Repaint();
        }

        private void TickSearch()
        {
            if (search != null && search.Tick())
                Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                LevelPreviewDrawer.DrawLayout(source, SourcePreviewSize);
                using (new EditorGUILayout.VerticalScope())
                    DrawSettings();
            }

            if (search == null)
            {
                EditorGUILayout.HelpBox(
                    "Changes the source level at random, keeps what the solver can win without boosters and " +
                    "sorts it by how well the move count fits. Play a variation before using it: the solver " +
                    "cannot tell whether a level is fun.",
                    MessageType.Info);
                return;
            }

            DrawProgress();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            for (int index = 0; index < Mathf.Min(MaxShown, search.Variations.Count); index++)
                DrawVariation(search.Variations[index]);
            EditorGUILayout.EndScrollView();
        }

        private void DrawSettings()
        {
            bool isRunning = search != null && !search.IsDone;
            using (new EditorGUI.DisabledScope(isRunning))
            {
                serializedWindow.Update();
                EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(source)));
                EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(settings)), true);
                serializedWindow.ApplyModifiedProperties();
                settings.maxMoves = Mathf.Max(settings.minMoves, settings.maxMoves);

                bool canStart = source != null && source.pieces.Count > 0;
                using (new EditorGUI.DisabledScope(!canStart))
                {
                    if (GUILayout.Button("Find variations"))
                    {
                        StartSearch();
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        private void StartSearch()
        {
            ClearSearch();
            search = new LevelVariationSearch(source, settings);
        }

        private void ClearSearch()
        {
            search?.Dispose();
            search = null;
            savedPaths.Clear();
        }

        private void DrawProgress()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect bar = GUILayoutUtility.GetRect(100f, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                EditorGUI.ProgressBar(
                    bar,
                    search.Progress,
                    $"{search.TriedCount} tried, {search.Variations.Count} solved, " +
                    $"{search.UnsolvableCount} without solution, {search.UndecidedCount} undecided");
                using (new EditorGUI.DisabledScope(search.IsDone))
                {
                    if (GUILayout.Button("Stop", GUILayout.Width(60f)))
                    {
                        search.Stop();
                        GUIUtility.ExitGUI();
                    }
                }
            }

            if (search.SourceResult?.Report != null)
            {
                SolveReport report = search.SourceResult.Report;
                EditorGUILayout.LabelField(
                    $"{search.SourceName} itself",
                    report.Status == SolveStatus.Solved
                        ? $"{report.Moves.Count}{(report.Method == SolveMethod.Guided ? " moves or fewer" : " moves")}"
                        : LevelSolverReportText.DescribeStatus(search.SourceResult));
            }

            if (search.Error.Length > 0)
                EditorGUILayout.HelpBox($"Solver error: {search.Error}", MessageType.Error);
            if (search.IsDone && (search.Variations.Count == 0 || search.Variations[0].MovesOffTarget > 0))
            {
                EditorGUILayout.HelpBox(
                    "No variation reached the wanted move count. Try more rounds, another seed or a larger " +
                    "piece count change, or save a close one and use it as the next source.",
                    MessageType.Warning);
            }
        }

        private void DrawVariation(LevelVariation variation)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                LevelPreviewDrawer.DrawLayout(variation.Level, PreviewSize);
                using (new EditorGUILayout.VerticalScope())
                {
                    SolveReport report = variation.Result.Report;
                    string count = variation.IsShortestProven ? $"{variation.MoveCount}" : $"{variation.MoveCount} or fewer";
                    string range = variation.MovesOffTarget > 0 ? "  (outside the wanted range)" : string.Empty;
                    EditorGUILayout.LabelField($"{count} moves, {variation.Level.pieces.Count} pieces on the board{range}", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"{report.VisitedCount} boards searched, {report.AverageBranching:0.0} choices per move");
                    EditorGUILayout.LabelField(
                        string.Join("; ", LevelSolverReportText.CollectNotes(variation.Entry, variation.Result)),
                        EditorStyles.wordWrappedMiniLabel);
                    DrawSaveButtons(variation);
                }
            }
        }

        private void DrawSaveButtons(LevelVariation variation)
        {
            if (!savedPaths.TryGetValue(variation, out string path))
            {
                if (GUILayout.Button("Save as new level", GUILayout.Width(150f)))
                {
                    savedPaths.Add(variation, Save(variation.Level, search.SourceName));
                    GUIUtility.ExitGUI();
                }

                return;
            }

            EditorGUILayout.LabelField(path, EditorStyles.miniLabel);
            if (GUILayout.Button("Open in Level Editor", GUILayout.Width(150f)))
                GravityLevelEditorWindow.Open(AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(path));
        }
    }
}
