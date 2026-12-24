using System;
using System.Collections.Generic;
using System.Text;
using GravityPuzzle.Core.Simulation.Solver;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    [Serializable]
    public sealed class LevelVariationSettings
    {
        [Min(1)] public int minMoves = 8;
        [Min(1)] public int maxMoves = 14;
        [Min(1)] public int rounds = 8;
        [Min(1)] public int candidatesPerRound = 24;
        [Tooltip("A candidate that takes longer is dropped.")]
        [Min(1f)] public float secondsPerCandidate = 4f;
        [Tooltip("The same seed tries the same candidates, unless some of them hit the time limit.")]
        public int seed = 1;
        public LevelVariationRules rules = new LevelVariationRules();
    }

    /// <summary>One solved candidate. The search owns its level until it is disposed.</summary>
    public sealed class LevelVariation
    {
        public LevelVariation(LevelSolverEntry entry, LevelSolverResult result, GravityLevelDefinition level, int movesOffTarget)
        {
            Entry = entry;
            Result = result;
            Level = level;
            MovesOffTarget = movesOffTarget;
        }

        public LevelSolverEntry Entry { get; }
        public LevelSolverResult Result { get; }
        public GravityLevelDefinition Level { get; }

        /// <summary>0 when the move count is inside the wanted range.</summary>
        public int MovesOffTarget { get; }
        public int MoveCount => Result.Report.Moves.Count;

        /// <summary>False when a shorter solution may exist.</summary>
        public bool IsShortestProven => Result.Report.Method == SolveMethod.ShortestFirst;
    }

    /// <summary>
    /// Looks for variations of a level with a wanted number of moves. Each
    /// round makes changed copies on the main thread and lets
    /// <see cref="LevelSolverBatch"/> solve them in the background; the next
    /// round starts from the best ones, so the search can move away from the
    /// source step by step. Call <see cref="Tick"/> until it is done.
    /// </summary>
    public sealed class LevelVariationSearch : IDisposable
    {
        // Few parents and small steps: with more of either, the move count hardly climbed on campaign levels.
        private const int ParentCount = 6;
        private const int AttemptsPerCandidate = 40;

        // One candidate in this many starts over from the source, to keep variety.
        private const int SourceParentShare = 12;

        // Smaller than a campaign scan's: a candidate that is hard to solve is simply dropped.
        private const int MaxShortestFirstBoards = 3000;
        private const int MaxGuidedBoards = 12000;

        private readonly GravityLevelDefinition source;
        private readonly LevelVariationSettings settings;
        private readonly LevelVariationMutator mutator;
        private readonly System.Random random;
        private readonly HashSet<string> seenLayouts = new HashSet<string>();
        private readonly List<LevelVariation> variations = new List<LevelVariation>();
        private readonly List<GravityLevelDefinition> pendingLevels = new List<GravityLevelDefinition>();
        private LevelSolverBatch batch;
        private int startedRounds;

        public LevelVariationSearch(GravityLevelDefinition source, LevelVariationSettings settings)
        {
            this.source = source != null ? source : throw new ArgumentNullException(nameof(source));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            mutator = new LevelVariationMutator(source, settings.rules, settings.seed);
            random = new System.Random(settings.seed);
            seenLayouts.Add(DescribeLayout(source));
        }

        public string SourceName => source.name;

        /// <summary>Solved candidates, best first.</summary>
        public IReadOnlyList<LevelVariation> Variations => variations;
        public bool IsDone { get; private set; }
        public int TriedCount { get; private set; }
        public int UnsolvableCount { get; private set; }

        /// <summary>Candidates that ran out of boards or time.</summary>
        public int UndecidedCount { get; private set; }

        /// <summary>The source level's own solution, for comparison; null until the first round is done.</summary>
        public LevelSolverResult SourceResult { get; private set; }

        /// <summary>The last solver fault; empty when there was none.</summary>
        public string Error { get; private set; } = string.Empty;

        public float Progress
        {
            get
            {
                if (IsDone)
                    return 1f;

                float current = batch != null && batch.Count > 0 ? (float)batch.CompletedCount / batch.Count : 0f;
                return Mathf.Clamp01((Math.Max(0, startedRounds - 1) + current) / Math.Max(1, settings.rounds));
            }
        }

        /// <summary>Main thread only. Returns true when the results changed.</summary>
        public bool Tick()
        {
            if (IsDone || batch != null && batch.IsRunning)
                return false;

            bool hasNewResults = batch != null;
            if (hasNewResults)
                CollectResults();
            if (startedRounds >= settings.rounds || !TryStartRound())
                IsDone = true;
            return hasNewResults || IsDone;
        }

        /// <summary>Keeps what was found so far.</summary>
        public void Stop()
        {
            if (batch != null)
            {
                batch.Cancel();
                batch.WaitUntilDone();
                CollectResults();
            }

            IsDone = true;
        }

        public void Dispose()
        {
            Stop();
            foreach (LevelVariation variation in variations)
                Object.DestroyImmediate(variation.Level);
            variations.Clear();
        }

        private bool TryStartRound()
        {
            startedRounds++;
            List<LevelSolverEntry> entries = new List<LevelSolverEntry>();
            int attempts = settings.candidatesPerRound * AttemptsPerCandidate;
            for (int attempt = 0; attempt < attempts && entries.Count < settings.candidatesPerRound; attempt++)
            {
                GravityLevelDefinition level = mutator.TryCreate(PickParent());
                if (level == null)
                    continue;

                if (!seenLayouts.Add(DescribeLayout(level)))
                {
                    Object.DestroyImmediate(level);
                    continue;
                }

                TriedCount++;
                level.name = $"{source.name} #{TriedCount}";
                pendingLevels.Add(level);
                entries.Add(new LevelSolverEntry(TriedCount, level));
            }

            if (entries.Count == 0)
                return false;

            if (startedRounds == 1)
                entries.Add(new LevelSolverEntry(0, source));
            batch = new LevelSolverBatch(
                entries,
                new SolverOptions { MaxShortestFirstBoards = MaxShortestFirstBoards, MaxGuidedBoards = MaxGuidedBoards },
                settings.secondsPerCandidate,
                LevelSolverBatch.DefaultThreadCount);
            batch.Start();
            return true;
        }

        private GravityLevelDefinition PickParent()
        {
            int parents = Math.Min(ParentCount, variations.Count);
            return parents == 0 || random.Next(SourceParentShare) == 0
                ? source
                : variations[random.Next(parents)].Level;
        }

        private void CollectResults()
        {
            // The first round carries the source as its last entry.
            if (batch.Count > pendingLevels.Count)
                SourceResult = batch.GetResult(pendingLevels.Count);
            for (int index = 0; index < pendingLevels.Count; index++)
            {
                LevelSolverResult result = batch.GetResult(index);
                if (result?.Report != null && result.Report.Status == SolveStatus.Solved && result.Report.Moves.Count > 0)
                {
                    int moves = result.Report.Moves.Count;
                    int off = Math.Max(0, Math.Max(settings.minMoves - moves, moves - settings.maxMoves));
                    variations.Add(new LevelVariation(batch.GetEntry(index), result, pendingLevels[index], off));
                    continue;
                }

                CountRejected(result);
                Object.DestroyImmediate(pendingLevels[index]);
            }

            variations.Sort(Compare);
            pendingLevels.Clear();
            batch.Dispose();
            batch = null;
        }

        private void CountRejected(LevelSolverResult result)
        {
            if (result == null)
                return;

            if (result.Report == null)
                Error = result.Error;
            else if (result.Report.Status == SolveStatus.UnsolvableExhausted ||
                     result.Report.Status == SolveStatus.UnsolvableTrappedPiece)
                UnsolvableCount++;
            else
                UndecidedCount++;
        }

        /// <summary>
        /// Wanted move count first, then a proven one, then the level whose
        /// solution took more boards to find, which stands in for difficulty.
        /// </summary>
        private static int Compare(LevelVariation first, LevelVariation second)
        {
            int order = first.MovesOffTarget.CompareTo(second.MovesOffTarget);
            if (order == 0)
                order = second.IsShortestProven.CompareTo(first.IsShortestProven);
            if (order == 0)
                order = second.Result.Report.VisitedCount.CompareTo(first.Result.Report.VisitedCount);
            return order != 0 ? order : first.Entry.Number.CompareTo(second.Entry.Number);
        }

        /// <summary>Equal for two levels that play the same; colours and names do not count.</summary>
        public static string DescribeLayout(GravityLevelDefinition level)
        {
            StringBuilder text = new StringBuilder();
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                text.Append((int)piece.specialBlockType).Append('/').Append(piece.frozenMoveCount);
                List<Vector2Int> cells = new List<Vector2Int>();
                foreach (PieceCellDefinition cell in piece.cells)
                    cells.Add(piece.origin + QuarterTurnUtility.Rotate(cell.localCell, piece.quarterTurns));
                cells.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
                foreach (Vector2Int cell in cells)
                    text.Append(' ').Append(cell.x).Append(',').Append(cell.y);
                text.Append(';');
            }

            foreach (ObstacleDefinition wall in level.obstacles)
                text.Append('#').Append(wall.gridCell.x).Append(',').Append(wall.gridCell.y);
            foreach (BoxRevealDefinition box in level.boxes)
                text.Append('b').Append(box.targetShredCount);
            return text.ToString();
        }
    }
}
