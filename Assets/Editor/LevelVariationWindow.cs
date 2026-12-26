using System.Collections.Generic;
using GravityPuzzle.Core.Simulation.Solver;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Makes new levels with the difficulty and the blockers of a source level
    /// and saves the chosen ones as new assets. The source level and the
    /// campaign are never changed.
    /// </summary>
    public sealed class LevelVariationWindow : EditorWindow
    {
        private const string SequencePath = "Assets/Resources/LevelSequence.asset";
        private const float PreviewSize = 200f;
        private const float SourcePreviewSize = 260f;
        private const float NameWidth = 170f;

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

        /// <summary>Every level saved in the output folder, whoever made it.</summary>
        public static List<GravityLevelDefinition> LoadSavedVariations()
        {
            List<GravityLevelDefinition> levels = new List<GravityLevelDefinition>();
            if (!AssetDatabase.IsValidFolder(LevelVariationWriter.OutputFolder))
                return levels;

            foreach (string guid in AssetDatabase.FindAssets(
                         $"t:{nameof(GravityLevelDefinition)}", new[] { LevelVariationWriter.OutputFolder }))
            {
                levels.Add(AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(AssetDatabase.GUIDToAssetPath(guid)));
            }

            return levels;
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

        private void TickSearch()
        {
            if (search != null && !search.IsDone && search.Tick())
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
                    (settings.keepWalls
                        ? "Keeps the source's board and builds new pieces on it from the patterns of the whole campaign. "
                        : "Builds new boards from the patterns of the whole campaign. Only the difficulty and the kinds " +
                          "of blockers come from the source. ") +
                    "A level is kept when few pieces can leave at once, taking " +
                    "every exit at once does not win it, it resembles no other level and its solution was played back.",
                    MessageType.Info);
                return;
            }

            DrawProgress();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (LevelVariation variation in search.Variations)
                DrawVariation(variation);
            EditorGUILayout.EndScrollView();
        }

        private void DrawSettings()
        {
            using (new EditorGUI.DisabledScope(search != null && !search.IsDone))
            {
                serializedWindow.Update();
                EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(source)));
                EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(settings)), true);
                serializedWindow.ApplyModifiedProperties();

                GravityLevelSequence campaign = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(SequencePath);
                string problem = source == null ? string.Empty
                    : campaign == null ? $"{SequencePath} is missing."
                    : LevelVariationSearch.FindProblem(source);
                if (problem.Length > 0)
                    EditorGUILayout.HelpBox(problem, MessageType.Error);
                using (new EditorGUI.DisabledScope(source == null || problem.Length > 0))
                {
                    if (GUILayout.Button("Find variations"))
                    {
                        ClearSearch();
                        search = new LevelVariationSearch(source, campaign.levels, LoadSavedVariations(), settings);
                        GUIUtility.ExitGUI();
                    }
                }
            }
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
                EditorGUI.ProgressBar(bar, search.Progress, $"{search.TriedCount} tried, {search.Variations.Count} accepted");
                using (new EditorGUI.DisabledScope(search.IsDone))
                {
                    if (GUILayout.Button("Stop", GUILayout.Width(60f)))
                    {
                        search.Stop();
                        GUIUtility.ExitGUI();
                    }
                }
            }

            SolveReport sourceSolution = search.Goal?.Solution;
            if (sourceSolution != null)
            {
                EditorGUILayout.LabelField(
                    $"{search.SourceName} itself",
                    sourceSolution.Status == SolveStatus.Solved
                        ? $"{sourceSolution.Moves.Count} moves; variations may take {search.Goal.MinMoves} to {search.Goal.MaxMoves}"
                        : $"not solved in time; variations may take {search.Goal.MinMoves} to {search.Goal.MaxMoves} moves");
            }

            EditorGUILayout.LabelField("Rejected", DescribeRejected(), EditorStyles.wordWrappedLabel);
            if (search.Error.Length > 0)
                EditorGUILayout.HelpBox(search.Error, MessageType.Error);
            if (search.IsDone && search.Error.Length == 0 && search.Variations.Count < settings.wantedVariations)
            {
                EditorGUILayout.HelpBox(
                    "Fewer levels than wanted passed every check. Try another seed or more tries.", MessageType.Info);
            }
        }

        private string DescribeRejected()
        {
            return $"{search.CountTries(LevelVariationVerdict.NoPlayableBoard)} no playable board, " +
                   $"{search.CountTries(LevelVariationVerdict.TooEasyToEmpty)} too easy to empty, " +
                   $"{search.CountTries(LevelVariationVerdict.LikeCampaignLevel)} like a campaign level, " +
                   $"{search.CountTries(LevelVariationVerdict.LikeOtherVariation)} like another variation, " +
                   $"{search.CountTries(LevelVariationVerdict.NoSolution)} without solution, " +
                   $"{search.CountTries(LevelVariationVerdict.SolverGaveUp)} not solved in time, " +
                   $"{search.CountTries(LevelVariationVerdict.ReplayFailed)} failed the replay, " +
                   $"{search.CountTries(LevelVariationVerdict.WrongLength)} too short or too long";
        }

        private void DrawVariation(LevelVariation variation)
        {
            LevelVariationRecord record = variation.Record;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                LevelPreviewDrawer.DrawLayout(variation.Level, PreviewSize);
                using (new EditorGUILayout.VerticalScope())
                {
                    DrawRow("Pieces / walls", $"{record.pieceCount} / {record.wallCount}{(record.keepsWalls ? " (kept)" : string.Empty)}");
                    DrawRow("Blockers", record.blockers);
                    DrawRow("Solution", $"{record.solution.Count} moves, played back");
                    DrawRow("Can leave in one move", $"{record.openingExits} of {record.openingPieces} ({record.OpeningExitShare:P0})");
                    DrawRow("Similarity to source", $"{record.similarityToSource:0.00}");
                    DrawRow("... to the campaign", $"{record.similarityToCampaign:0.00} ({record.closestCampaignLevel})");
                    DrawRow("... to variations", $"{record.similarityToVariations:0.00}");
                    DrawSaveButtons(variation);
                }
            }
        }

        private static void DrawRow(string name, string value)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(name, GUILayout.Width(NameWidth));
                EditorGUILayout.LabelField(value, EditorStyles.boldLabel);
            }
        }

        private void DrawSaveButtons(LevelVariation variation)
        {
            if (!savedPaths.TryGetValue(variation, out string path))
            {
                if (GUILayout.Button("Save as new level", GUILayout.Width(150f)))
                {
                    savedPaths.Add(variation, LevelVariationWriter.Save(variation.Level, variation.Record));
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
