using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Editor;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Plays one move script in the real Scene1 and on the scene-free board at
    /// the same time and compares both boards after every drag step. It lives
    /// here, not in the PlayMode assembly, because that one cannot reference
    /// the game types; HeadlessGameParityPlayModeTests starts it.
    /// </summary>
    public static class HeadlessGameParityDriver
    {
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string PreviewPathKey = "GravityPuzzle.PreviewLevelPath";
        private const float FrameSeconds = .02f;
        private const int MaxPlacementAttempts = 300;

        // Longer than a Key or Scissor flight, during which nothing on the board changes.
        private const float RestSeconds = 2.5f;
        private const float RestTimeoutSeconds = 60f;
        private const float LoadTimeoutSeconds = 20f;

        /// <summary>
        /// Adds exactly one line to <paramref name="report"/>: "SAME ..." with
        /// what the script exercised, or "DIFFERENT ..." at the first mismatch.
        /// </summary>
        public static IEnumerator Play(string levelPath, int moveCount, uint seed, List<string> report)
        {
            return Run(levelPath, report, comparison => comparison.Play(moveCount, seed));
        }

        /// <summary>
        /// Plays the solution saved with the level, or the solver's if there is
        /// none, in both and expects the real game to be won. Reports like
        /// <see cref="Play"/>, or "STALE ..." when the level was edited after
        /// its solution was saved.
        /// </summary>
        public static IEnumerator PlaySolution(string levelPath, List<string> report)
        {
            return Run(levelPath, report, comparison => comparison.PlaySolution());
        }

        private static IEnumerator Run(string levelPath, List<string> report, Func<Comparison, IEnumerator> play)
        {
            float previousCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = FrameSeconds;
            EditorPrefs.SetString(PreviewPathKey, levelPath);
            GravityLevelRuntime.ResetCampaignState();
            Comparison comparison = new Comparison(levelPath, report);
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                    ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                IEnumerator script = play(comparison);
                while (script.MoveNext())
                    yield return script.Current;
            }
            finally
            {
                EditorPrefs.DeleteKey(PreviewPathKey);
                Time.captureDeltaTime = previousCaptureDelta;
            }
        }

        private sealed class Comparison
        {
            private readonly string levelPath;
            private readonly List<string> report;
            private readonly GameBoard game = new GameBoard();
            private HeadlessRun headless;
            private string where = "at the start";
            private bool failed;

            public Comparison(string levelPath, List<string> report)
            {
                this.levelPath = levelPath;
                this.report = report;
            }

            private LevelBoardSnapshot Snapshot => headless.Simulator.State.Snapshot;

            public IEnumerator Play(int moveCount, uint seed)
            {
                for (IEnumerator start = Start(); start.MoveNext();)
                    yield return start.Current;
                if (failed)
                    yield break;

                HeadlessMoveScript script = new HeadlessMoveScript(seed);
                int played = 0;
                for (int attempt = 0; attempt < MaxPlacementAttempts && played < moveCount; attempt++)
                {
                    if (failed || headless.Simulator.EvaluateOutcome().IsLogicallyWon)
                        break;

                    HeadlessMove move = script.Next(Snapshot, headless.Simulator.State.Level.Subdivisions);
                    if (!move.Piece.IsOnBoard)
                        continue;

                    where = $"move {played} (attempt {attempt}, piece {move.Piece.Id} by {move.FineX},{move.FineY})";
                    int pieceId = move.Piece.Id;
                    bool gameCanBegin = game.TryBeginDrag(pieceId);
                    bool headlessCanBegin = headless.TryBeginDrag(move.Piece);
                    if (gameCanBegin != headlessCanBegin)
                    {
                        Fail($"the game {(gameCanBegin ? "allows" : "refuses")} the drag, the scene-free board does not agree");
                        break;
                    }

                    if (!headlessCanBegin)
                        continue;

                    GridCoordinate start = move.Piece.Anchor;
                    for (IEnumerator drag = Drag(GetSteps(move)); drag.MoveNext();)
                        yield return drag.Current;
                    if (!move.Piece.Anchor.Equals(start) || !move.Piece.IsOnBoard)
                        played++;
                }

                if (!failed)
                    report.Add($"SAME {levelPath} seed={seed} moves={played} {Coverage()}");
            }

            public IEnumerator PlaySolution()
            {
                for (IEnumerator start = Start(); start.MoveNext();)
                    yield return start.Current;
                if (failed)
                    yield break;

                IReadOnlyList<SolverMove> moves = LevelVariationRecord.Load(levelPath)?.GetSolution();
                if (moves == null)
                {
                    SolveReport solution = LevelSolver.Solve(headless.Simulator.State.Level);
                    if (solution.Status != SolveStatus.Solved)
                    {
                        Fail($"the solver ended with {solution.Status}");
                        yield break;
                    }

                    moves = solution.Moves;
                }
                else if (!SolutionReplay.Wins(headless.Simulator.State.Level, moves))
                {
                    report.Add($"STALE {levelPath}");
                    yield break;
                }

                for (int index = 0; index < moves.Count && !failed; index++)
                {
                    SolverMove move = moves[index];
                    PieceModel piece = headless.FindSlot(move.PieceSlot);
                    where = $"solution move {index + 1}/{moves.Count} (piece {piece.Id})";
                    if (!game.TryBeginDrag(piece.Id) || !headless.TryBeginDrag(piece))
                    {
                        Fail("the drag could not begin");
                        break;
                    }

                    for (IEnumerator drag = Drag(move.Path); drag.MoveNext();)
                        yield return drag.Current;
                }

                float deadline = Time.time + RestTimeoutSeconds;
                while (!failed && !game.IsWon && Time.time < deadline)
                    yield return null;
                if (!failed && !game.IsWon)
                    Fail("the solution did not win the real game");
                if (!failed)
                    report.Add($"SAME {levelPath} solution={moves.Count} {Coverage()}");
            }

            private IEnumerator Start()
            {
                float deadline = Time.time + LoadTimeoutSeconds;
                while (!game.TryBind() && Time.time < deadline)
                    yield return null;

                if (!game.IsBound)
                {
                    Fail("the scene did not become playable");
                    yield break;
                }

                headless = new HeadlessRun(AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(levelPath));
                headless.Settle();
                for (IEnumerator rest = WaitForRest(); rest.MoveNext();)
                    yield return rest.Current;
                Compare();
            }

            private static List<GridCoordinate> GetSteps(HeadlessMove move)
            {
                List<GridCoordinate> steps = new List<GridCoordinate>();
                int count = Math.Max(Math.Abs(move.FineX), Math.Abs(move.FineY));
                for (int step = 0; step < count; step++)
                    steps.Add(new GridCoordinate(Math.Sign(move.FineX), Math.Sign(move.FineY)));
                return steps;
            }

            private IEnumerator Drag(IReadOnlyList<GridCoordinate> steps)
            {
                string moveLabel = where;
                for (int step = 0; step < steps.Count && !failed; step++)
                {
                    where = $"{moveLabel} step {step}";
                    string before = Describe();
                    headless.StepDrag(steps[step].X, steps[step].Y);
                    string after = Describe();
                    game.PushDrag(steps[step].X, steps[step].Y);
                    yield return null;
                    yield return null;

                    // Pushing down on an open lane ends the drag by itself in the game.
                    if (!game.IsHolding)
                        break;

                    // Only wait when more than the held piece may be moving.
                    if (before != after || game.Describe() != after)
                    {
                        for (IEnumerator rest = WaitForRest(); rest.MoveNext();)
                            yield return rest.Current;
                    }

                    Compare();
                }

                if (failed)
                    yield break;

                where = $"{moveLabel} after the release";
                headless.ReleaseDrag();
                headless.Settle();
                game.Release();
                for (IEnumerator rest = WaitForRest(); rest.MoveNext();)
                    yield return rest.Current;
                Compare();
            }

            private IEnumerator WaitForRest()
            {
                float deadline = Time.time + RestTimeoutSeconds;
                float restingSince = Time.time;
                string last = game.Describe();
                while (Time.time - restingSince < RestSeconds)
                {
                    if (Time.time > deadline)
                    {
                        Fail("the game never came to rest");
                        yield break;
                    }

                    yield return null;
                    string current = game.Describe();
                    if (current == last && !game.IsMoving)
                        continue;

                    last = current;
                    restingSince = Time.time;
                }
            }

            private void Compare()
            {
                if (failed)
                    return;

                string expected = game.Describe();
                string actual = Describe();
                if (expected != actual)
                    Fail($"\n  game:       {expected}\n  scene-free: {actual}\n ");
            }

            private void Fail(string reason)
            {
                failed = true;
                report.Add($"DIFFERENT {levelPath} {where}: {reason} {(headless != null ? Coverage() : string.Empty)}");
            }

            private string Describe()
            {
                SimulationBoardState state = headless.Simulator.State;
                List<int> group = new List<int>();
                BoardText text = new BoardText();
                foreach (PieceModel piece in state.Snapshot.Pieces)
                {
                    if (!piece.IsOnBoard)
                        continue;

                    state.Joints.CollectGroupMembers(piece.Id, group);
                    text.Add(piece, state.IsMovementLocked(piece.Id), group.Count);
                }

                return text.Build(state.DestroyedPieceCount);
            }

            /// <summary>Which special mechanics the script actually set off.</summary>
            private string Coverage()
            {
                SimulationBoardState state = headless.Simulator.State;
                HeadlessLevelData level = state.Level;
                int thawed = 0, opened = 0, boxContent = 0, elevatorContent = 0;
                foreach (PieceModel piece in state.Snapshot.Pieces)
                {
                    HeadlessPieceData data = state.GetPieceData(piece.Id);
                    if (data.IceCount > 0 && state.DestroyedPieceCount >= data.IceCount)
                        thawed++;
                    if (data.WaitsForLinks.Count > 0 && !state.IsMovementLocked(piece.Id))
                        opened++;
                    if (data.BoardPieceId != HeadlessPieceData.Hidden)
                        continue;

                    if (IsContentOf(level.Boxes, level, data))
                        boxContent++;
                    else
                        elevatorContent++;
                }

                return $"exits={state.DestroyedPieceCount} thawed={thawed} unlocked={opened} " +
                       $"boxContent={boxContent} elevatorContent={elevatorContent} " +
                       $"won={headless.Simulator.EvaluateOutcome().IsLogicallyWon}";
            }

            private static bool IsContentOf(
                IReadOnlyList<HeadlessRevealAreaData> areas, HeadlessLevelData level, HeadlessPieceData piece)
            {
                foreach (HeadlessRevealAreaData area in areas)
                foreach (int slot in area.ContentSlots)
                {
                    if (level.Pieces[slot] == piece)
                        return true;
                }

                return false;
            }
        }

        /// <summary>The live board, driven through the drag controller's own input path.</summary>
        private sealed class GameBoard
        {
            private static readonly Type ControllerType = typeof(PuzzleDragController);
            private static readonly MethodInfo SelectMethod = Method("TrySelectPiece");
            private static readonly MethodInfo ReleaseMethod = Method("ReleasePiece");
            private static readonly FieldInfo SelectedField = Field("selectedPiece");
            private static readonly FieldInfo DragIntentField = Field("pendingDragIntent");
            private static readonly FieldInfo FallingField = Field("gridFallingPieces");
            private static readonly FieldInfo HoldsField = Field("pendingOffBoardSettlingHolds");

            private readonly List<PuzzlePiece> group = new List<PuzzlePiece>();
            private PrototypeBoard board;
            private PuzzleDragController controller;
            private GravityLevelDefinition level;

            public bool IsBound { get; private set; }
            public bool IsWon => board.HasCleared;
            public bool IsHolding => (PuzzlePiece)SelectedField.GetValue(controller) != null;

            public bool IsMoving =>
                ((ICollection)FallingField.GetValue(controller)).Count > 0 ||
                ((ICollection)HoldsField.GetValue(controller)).Count > 0 ||
                (BlockShredder.Instance != null && BlockShredder.Instance.HasActiveOffBoardPieces);

            /// <summary>True once the level is built and accepts input. Closes a feature intro panel on the way.</summary>
            public bool TryBind()
            {
                board = PrototypeBoard.Active;
                controller = PuzzleDragController.Instance;
                if (board == null || controller == null || board.BoardSnapshot == null || !board.IsLevelRunning)
                    return false;

                if (board.IsAwaitingBoosterRewardDismissal)
                {
                    NewBoosterPanelView panel = Object.FindFirstObjectByType<NewBoosterPanelView>();
                    if (panel != null)
                        panel.Continue();
                    return false;
                }

                level = GravityLevelRuntime.FindLevelToPlay();
                IsBound = !board.IsEntranceInputLocked;
                return IsBound;
            }

            public bool TryBeginDrag(int pieceId)
            {
                if (!board.BoardSnapshot.TryGetPiece(pieceId, out PieceModel model) || !model.IsOnBoard)
                    return false;

                Vector2 pointer = GravityLevelGridCoordinates.FineCellToWorld(level, model.GetWorldCell(0));
                SelectMethod.Invoke(controller, new object[] { pointer });

                // Time and bombs are not part of the comparison.
                board.TryPauseTimer(this);
                PuzzlePiece selected = (PuzzlePiece)SelectedField.GetValue(controller);
                return selected != null && selected.SourcePieceId == pieceId;
            }

            /// <summary>Queues one fine cell of pointer motion for the controller's next Update.</summary>
            public void PushDrag(int directionX, int directionY)
            {
                board.TryPauseTimer(this);
                DragIntentField.SetValue(controller, new Vector2(directionX, directionY) / level.subdivisions);
            }

            public void Release()
            {
                if (IsHolding)
                    ReleaseMethod.Invoke(controller, null);
            }

            public string Describe()
            {
                BoardText text = new BoardText();
                foreach (PieceModel model in board.BoardSnapshot.Pieces)
                {
                    if (!model.IsOnBoard)
                        continue;

                    PuzzlePiece piece = FindPiece(model.Id);
                    group.Clear();
                    if (piece != null)
                        board.CollectJointGroupPieces(piece, group);
                    text.Add(model, piece != null && piece.IsMovementLocked, group.Count);
                }

                return text.Build(board.DestroyedPieceCount);
            }

            private static PuzzlePiece FindPiece(int pieceId)
            {
                IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
                for (int index = 0; index < pieces.Count; index++)
                {
                    if (pieces[index] != null && pieces[index].SourcePieceId == pieceId)
                        return pieces[index];
                }

                return null;
            }

            private static MethodInfo Method(string name) =>
                ControllerType.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance) ??
                throw new MissingMethodException(ControllerType.Name, name);

            private static FieldInfo Field(string name) =>
                ControllerType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance) ??
                throw new MissingFieldException(ControllerType.Name, name);
        }

        /// <summary>One comparable line per board: "id@x,y:cells", "L" when locked, "g" with its group size.</summary>
        private sealed class BoardText
        {
            private readonly SortedDictionary<int, string> pieces = new SortedDictionary<int, string>();

            public void Add(PieceModel piece, bool locked, int groupSize)
            {
                pieces[piece.Id] = $"{piece.Id}@{piece.Anchor.X},{piece.Anchor.Y}:{piece.LocalCells.Count}" +
                                   $"{(locked ? "L" : string.Empty)}{(groupSize > 1 ? "g" + groupSize : string.Empty)}";
            }

            public string Build(int exitCount)
            {
                StringBuilder text = new StringBuilder($"exits={exitCount}");
                foreach (string piece in pieces.Values)
                    text.Append(' ').Append(piece);
                return text.ToString();
            }
        }
    }
}
