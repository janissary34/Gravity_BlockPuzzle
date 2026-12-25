using System.Collections.Generic;
using System.IO;
using GravityPuzzle.Core.Simulation.Solver;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Checks one level or the whole play order for a solution without
    /// boosters. Reads level assets only: no scene is opened and nothing is saved.
    /// </summary>
    public sealed class LevelSolverWindow : EditorWindow
    {
        private const string SequencePath = "Assets/Resources/LevelSequence.asset";
        private const float NumberWidth = 36f;
        private const float NameWidth = 130f;
        private const float StatusWidth = 90f;
        private const float MovesWidth = 50f;
        private const float DetailHeight = 260f;
        private const float SingleLevelPreviewSize = 180f;

        [SerializeField] private GravityLevelSequence sequence;
        [SerializeField] private GravityLevelDefinition singleLevel;
        [SerializeField] private int shortestFirstBoards = new SolverOptions().MaxShortestFirstBoards;
        [SerializeField] private int guidedBoards = new SolverOptions().MaxGuidedBoards;
        [SerializeField] private float secondsPerLevel = 60f;

        private LevelSolverBatch batch;
        private int selectedIndex = -1;
        private int drawnCount;
        private Vector2 tableScroll;
        private Vector2 detailScroll;

        [MenuItem("Gravity Puzzle/Level Solver", priority = 1)]
        private static void Open()
        {
            GetWindow<LevelSolverWindow>("Level Solver").minSize = new Vector2(620f, 460f);
        }

        private void OnEnable()
        {
            if (sequence == null)
                sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(SequencePath);
        }

        // Also runs before a script reload, which must not leave threads behind.
        private void OnDisable()
        {
            batch?.Dispose();
            batch = null;
        }

        private void OnInspectorUpdate()
        {
            if (batch == null || drawnCount == batch.CompletedCount)
                return;

            drawnCount = batch.CompletedCount;
            Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                LevelPreviewDrawer.DrawLayout(singleLevel, SingleLevelPreviewSize);
                using (new EditorGUILayout.VerticalScope())
                    DrawSettings();
            }

            if (batch == null)
            {
                EditorGUILayout.HelpBox(
                    "Finds a way to win without boosters. Timers and bombs do not stop the search; tight ones are noted.",
                    MessageType.Info);
                return;
            }

            DrawProgress();
            DrawTable();
            DrawDetails();
        }

        private void DrawSettings()
        {
            shortestFirstBoards = Mathf.Max(1, EditorGUILayout.IntField(
                new GUIContent("Boards, shortest first", "Search that proves the shortest solution."),
                shortestFirstBoards));
            guidedBoards = Mathf.Max(0, EditorGUILayout.IntField(
                new GUIContent("Boards, guided", "Search for any solution, used when the first one runs out of boards."),
                guidedBoards));
            secondsPerLevel = Mathf.Max(1f, EditorGUILayout.FloatField(
                new GUIContent("Seconds per level", "A level that takes longer ends without an answer."),
                secondsPerLevel));

            using (new EditorGUI.DisabledScope(batch != null && batch.IsRunning))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    sequence = (GravityLevelSequence)EditorGUILayout.ObjectField(
                        "Play order", sequence, typeof(GravityLevelSequence), false);
                    using (new EditorGUI.DisabledScope(sequence == null))
                    {
                        if (GUILayout.Button("Scan all", GUILayout.Width(90f)))
                            StartBatch(LevelSolverEntry.FromSequence(sequence));
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    singleLevel = (GravityLevelDefinition)EditorGUILayout.ObjectField(
                        "Single level", singleLevel, typeof(GravityLevelDefinition), false);
                    using (new EditorGUI.DisabledScope(singleLevel == null))
                    {
                        if (GUILayout.Button("Solve", GUILayout.Width(90f)))
                            StartBatch(new List<LevelSolverEntry> { new LevelSolverEntry(0, singleLevel) });
                    }
                }
            }
        }

        private void StartBatch(List<LevelSolverEntry> entries)
        {
            batch?.Dispose();
            batch = new LevelSolverBatch(
                entries,
                new SolverOptions { MaxShortestFirstBoards = shortestFirstBoards, MaxGuidedBoards = guidedBoards },
                secondsPerLevel,
                LevelSolverBatch.DefaultThreadCount);
            selectedIndex = entries.Count == 1 ? 0 : -1;
            drawnCount = 0;
            batch.Start();
        }

        private void DrawProgress()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect bar = GUILayoutUtility.GetRect(100f, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                float progress = batch.Count > 0 ? (float)batch.CompletedCount / batch.Count : 1f;
                EditorGUI.ProgressBar(bar, progress, $"{batch.CompletedCount} / {batch.Count}");
                using (new EditorGUI.DisabledScope(!batch.IsRunning))
                {
                    if (GUILayout.Button("Stop", GUILayout.Width(60f)))
                        batch.Cancel();
                }

                if (GUILayout.Button("Export CSV", GUILayout.Width(90f)))
                    ExportCsv();
            }
        }

        private void ExportCsv()
        {
            string path = EditorUtility.SaveFilePanel("Export solver report", string.Empty, "LevelSolverReport", "csv");
            if (!string.IsNullOrEmpty(path))
                File.WriteAllText(path, LevelSolverReportText.BuildCsv(batch));
        }

        private void DrawTable()
        {
            tableScroll = EditorGUILayout.BeginScrollView(tableScroll, GUILayout.ExpandHeight(true));
            for (int index = 0; index < batch.Count; index++)
            {
                LevelSolverEntry entry = batch.GetEntry(index);
                LevelSolverResult result = batch.GetResult(index);
                bool isSolved = result?.Report != null && result.Report.Status == SolveStatus.Solved;
                GUIStyle style = index == selectedIndex ? EditorStyles.boldLabel : EditorStyles.label;
                Rect row = EditorGUILayout.BeginHorizontal();
                GUILayout.Label(entry.Number > 0 ? entry.Number.ToString() : string.Empty, style, GUILayout.Width(NumberWidth));
                GUILayout.Label(entry.Name, style, GUILayout.Width(NameWidth));
                GUILayout.Label(LevelSolverReportText.DescribeStatus(result), style, GUILayout.Width(StatusWidth));
                GUILayout.Label(isSolved ? result.Report.Moves.Count.ToString() : string.Empty, style, GUILayout.Width(MovesWidth));
                GUILayout.Label(string.Join("; ", LevelSolverReportText.CollectNotes(entry, result)), style);
                EditorGUILayout.EndHorizontal();

                if (Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition))
                {
                    selectedIndex = index;
                    Event.current.Use();
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawDetails()
        {
            if (selectedIndex < 0 || selectedIndex >= batch.Count)
                return;

            // The board is shown before its result is ready.
            LevelSolverEntry entry = batch.GetEntry(selectedIndex);
            LevelSolverResult result = batch.GetResult(selectedIndex);
            SolveReport report = result?.Report;
            EditorGUILayout.LabelField(
                entry.Name,
                report == null
                    ? LevelSolverReportText.DescribeStatus(result)
                    : $"{report.VisitedCount} boards, {report.AverageBranching:0.0} moves per board, " +
                      $"{report.DeadEndRatio:P1} dead ends, {result.Seconds:0.0} s");
            using (new EditorGUILayout.HorizontalScope())
            {
                LevelPreviewDrawer.DrawLayout(entry.Level, DetailHeight);
                if (report == null)
                    return;

                detailScroll = EditorGUILayout.BeginScrollView(detailScroll, GUILayout.Height(DetailHeight));
                List<string> lines = LevelSolverReportText.DescribeMoves(entry.Data, report);
                for (int index = 0; index < lines.Count; index++)
                    EditorGUILayout.LabelField(lines[index]);
                EditorGUILayout.EndScrollView();
            }
        }
    }
}
