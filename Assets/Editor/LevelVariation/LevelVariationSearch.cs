using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GravityPuzzle.Core.Simulation.Solver;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>A new level that passed every check. The search owns it until it is disposed.</summary>
    public sealed class LevelVariation
    {
        public LevelVariation(GravityLevelDefinition level, LevelVariationRecord record, LevelFingerprint fingerprint)
        {
            Level = level;
            Record = record;
            Fingerprint = fingerprint;
        }

        public GravityLevelDefinition Level { get; }
        public LevelVariationRecord Record { get; }
        public LevelFingerprint Fingerprint { get; }
    }

    /// <summary>
    /// Makes new levels with the source's difficulty and blockers, on new boards
    /// or on the source's own. Background threads run
    /// <see cref="LevelVariationFactory"/>; <see cref="Tick"/>, on the main
    /// thread, takes the tries in seed order, so the outcome does not depend on
    /// which thread was faster.
    /// </summary>
    public sealed class LevelVariationSearch : IDisposable
    {
        private readonly GravityLevelDefinition source;
        private readonly LevelVariationSettings settings;
        private readonly LevelDesignCatalog catalog;
        private readonly LevelVariationFactory factory;
        private readonly List<LevelFingerprint> savedVariations = new List<LevelFingerprint>();
        private readonly List<LevelVariation> variations = new List<LevelVariation>();
        private readonly int[] verdictCounts = new int[Enum.GetValues(typeof(LevelVariationVerdict)).Length];
        private readonly LevelVariationTry[] tries;
        private readonly Thread[] threads;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly ManualResetEventSlim goalIsKnown = new ManualResetEventSlim();
        private LevelVariationGoal goal;
        private string error = string.Empty;
        private int nextTry = -1;

        /// <param name="campaign">The hand-made levels to learn from and to stay away from. They are only read.</param>
        /// <param name="saved">Variations of earlier searches, which new ones must not resemble either.</param>
        public LevelVariationSearch(
            GravityLevelDefinition source,
            IEnumerable<GravityLevelDefinition> campaign,
            IEnumerable<GravityLevelDefinition> saved,
            LevelVariationSettings settings)
        {
            this.source = source != null ? source : throw new ArgumentNullException(nameof(source));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            string problem = FindProblem(source);
            if (problem.Length > 0)
                throw new ArgumentException(problem, nameof(source));

            catalog = new LevelDesignCatalog(campaign);
            factory = new LevelVariationFactory(catalog, LevelBlueprint.FromDefinition(source), settings);
            foreach (GravityLevelDefinition level in saved)
            {
                if (level != null && level != source)
                    savedVariations.Add(new LevelFingerprint(LevelBlueprint.FromDefinition(level)));
            }

            tries = new LevelVariationTry[Math.Max(1, settings.maxTries)];
            threads = new Thread[LevelSolverBatch.DefaultThreadCount];
            for (int index = 0; index < threads.Length; index++)
            {
                threads[index] = new Thread(index == 0 ? (ThreadStart)MeasureSourceAndRunTries : RunTries)
                {
                    IsBackground = true,
                    Name = $"Level variation {index + 1}",
                    Priority = System.Threading.ThreadPriority.BelowNormal
                };
                threads[index].Start();
            }
        }

        public string SourceName => source.name;
        public IReadOnlyList<LevelVariation> Variations => variations;
        public bool IsDone { get; private set; }
        public int TriedCount { get; private set; }
        public float Progress => IsDone
            ? 1f
            : Mathf.Max((float)TriedCount / tries.Length, (float)variations.Count / Math.Max(1, settings.wantedVariations));

        /// <summary>The source's own solution and what it asks for; null until it is known.</summary>
        public LevelVariationGoal Goal => goalIsKnown.IsSet ? goal : null;

        /// <summary>The first fault of a background thread; empty when there was none.</summary>
        public string Error => Volatile.Read(ref error);

        /// <summary>Why no variation can be made from this level; empty when one can.</summary>
        public static string FindProblem(GravityLevelDefinition source)
        {
            if (!source.EnumerateAllPieceDefinitions().Any())
                return $"{source.name} has no pieces.";
            if (source.frozenShredderSections.Count > 0 || source.pins.Count > 0)
                return $"{source.name} uses frozen shredders or pins. No campaign level does, so there is nothing to learn them from.";
            return string.Empty;
        }

        public int CountTries(LevelVariationVerdict verdict)
        {
            return verdictCounts[(int)verdict];
        }

        /// <summary>Main thread only. Returns true when the results changed.</summary>
        public bool Tick()
        {
            bool hasChanged = false;
            while (!IsDone && TriedCount < tries.Length)
            {
                LevelVariationTry result = Volatile.Read(ref tries[TriedCount]);
                if (result == null)
                    break;

                int seed = settings.seed + TriedCount;
                TriedCount++;
                verdictCounts[(int)(result.Verdict == LevelVariationVerdict.Accepted ? TryAccept(result, seed) : result.Verdict)]++;
                hasChanged = true;
                IsDone = variations.Count >= settings.wantedVariations;
            }

            if (!IsDone && (TriedCount >= tries.Length || Error.Length > 0))
            {
                IsDone = true;
                hasChanged = true;
            }

            if (IsDone)
                cancellation.Cancel();
            return hasChanged;
        }

        /// <summary>Keeps what was found so far.</summary>
        public void Stop()
        {
            cancellation.Cancel();
            IsDone = true;
        }

        public void Dispose()
        {
            Stop();
            foreach (Thread thread in threads)
                thread.Join();
            foreach (LevelVariation variation in variations)
                Object.DestroyImmediate(variation.Level);
            variations.Clear();
            cancellation.Dispose();
            goalIsKnown.Dispose();
        }

        /// <summary>
        /// The last two checks: unlike every other variation, and won by its
        /// recorded moves on the board the finished asset itself describes.
        /// </summary>
        private LevelVariationVerdict TryAccept(LevelVariationTry result, int seed)
        {
            float likeOthers = 0f;
            foreach (LevelFingerprint other in savedVariations)
                likeOthers = Mathf.Max(likeOthers, result.Fingerprint.Compare(other, settings.keepWalls).Total);
            foreach (LevelVariation other in variations)
                likeOthers = Mathf.Max(likeOthers, result.Fingerprint.Compare(other.Fingerprint, settings.keepWalls).Total);
            if (likeOthers > settings.maxSimilarity)
                return LevelVariationVerdict.LikeOtherVariation;

            LevelVariationRecord record = new LevelVariationRecord
            {
                source = source.name,
                seed = seed,
                keepsWalls = settings.keepWalls,
                pieceCount = result.Level.Pieces.Count,
                wallCount = result.Level.WallCount,
                blockers = result.Level.DescribeBlockers(),
                openingExits = result.Bot.OpeningExitCount,
                openingPieces = result.Bot.OpeningPieceCount,
                similarityToSource = result.LikeSource.Total,
                similarityToCampaign = result.LikeCampaign.Total,
                closestCampaignLevel = result.ClosestCampaignLevel,
                similarityToVariations = likeOthers
            };
            record.SetSolution(result.Solution.Moves);
            GravityLevelDefinition level =
                LevelVariationWriter.CreateLevel(result.Level, result.Solution, source, goal.Solution, catalog, settings.keepWalls);
            level.hideFlags = HideFlags.HideAndDontSave;
            if (!SolutionReplay.Wins(HeadlessLevelDataBuilder.Build(level), record.GetSolution()))
            {
                Object.DestroyImmediate(level);
                return LevelVariationVerdict.ReplayFailed;
            }

            foreach (LevelVariation other in variations)
            {
                other.Record.similarityToVariations = Mathf.Max(
                    other.Record.similarityToVariations, result.Fingerprint.Compare(other.Fingerprint, settings.keepWalls).Total);
            }

            variations.Add(new LevelVariation(level, record, result.Fingerprint));
            return LevelVariationVerdict.Accepted;
        }

        private void MeasureSourceAndRunTries()
        {
            RunGuarded(() =>
            {
                goal = factory.MeasureSource(cancellation.Token);
                goalIsKnown.Set();
                CreateTries();
            });
        }

        private void RunTries()
        {
            RunGuarded(() =>
            {
                goalIsKnown.Wait(cancellation.Token);
                CreateTries();
            });
        }

        private void CreateTries()
        {
            while (!cancellation.IsCancellationRequested)
            {
                int index = Interlocked.Increment(ref nextTry);
                if (index >= tries.Length)
                    return;

                LevelVariationTry result = factory.Create(goal, settings.seed + index, cancellation.Token);
                if (!cancellation.IsCancellationRequested)
                    Volatile.Write(ref tries[index], result);
            }
        }

        /// <summary>An exception on a thread would end the Editor; its message reaches the window instead.</summary>
        private void RunGuarded(Action work)
        {
            try
            {
                work();
            }
            catch (OperationCanceledException)
            {
                // The search was stopped while this thread waited.
            }
            catch (Exception exception)
            {
                Volatile.Write(ref error, exception.ToString());
                cancellation.Cancel();
            }
        }
    }
}
