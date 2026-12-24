using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;

namespace GravityPuzzle.Editor
{
    /// <summary>One level to solve. Built on the main thread, because it reads assets.</summary>
    public sealed class LevelSolverEntry
    {
        public LevelSolverEntry(int number, GravityLevelDefinition level)
        {
            Number = number;
            Level = level;
            Name = level != null ? level.name : "(missing asset)";
            TimeLimit = level != null ? level.timeLimit : 0f;
            if (level == null)
                return;

            try
            {
                Data = HeadlessLevelDataBuilder.Build(level);
            }
            catch (Exception exception)
            {
                LoadError = exception.Message;
            }
        }

        /// <summary>Place in the play order, from 1; 0 for a level solved on its own.</summary>
        public int Number { get; }
        public string Name { get; }

        /// <summary>The asset itself, for drawing; null when it is missing. The search only reads <see cref="Data"/>.</summary>
        public GravityLevelDefinition Level { get; }

        /// <summary>Seconds the player has; 0 when the level is not timed.</summary>
        public float TimeLimit { get; }

        /// <summary>Null when the asset is missing or cannot be read.</summary>
        public HeadlessLevelData Data { get; }
        public string LoadError { get; } = string.Empty;

        public static List<LevelSolverEntry> FromSequence(GravityLevelSequence sequence)
        {
            List<LevelSolverEntry> entries = new List<LevelSolverEntry>();
            for (int index = 0; sequence != null && index < sequence.levels.Count; index++)
                entries.Add(new LevelSolverEntry(index + 1, sequence.levels[index]));
            return entries;
        }
    }

    /// <summary>What happened to one entry. Exactly one of the two is set.</summary>
    public sealed class LevelSolverResult
    {
        public LevelSolverResult(SolveReport report, string error, double seconds)
        {
            Report = report;
            Error = error;
            Seconds = seconds;
        }

        public SolveReport Report { get; }

        /// <summary>A solver fault, never a property of the level.</summary>
        public string Error { get; }
        public double Seconds { get; }
    }

    /// <summary>
    /// Solves many levels on background threads. The board budgets keep the
    /// answers repeatable; the time limit per level only guards the Editor and
    /// makes a level that hits it end without an answer.
    /// </summary>
    public sealed class LevelSolverBatch : IDisposable
    {
        private readonly IReadOnlyList<LevelSolverEntry> entries;
        private readonly SolverOptions options;
        private readonly TimeSpan timePerLevel;
        private readonly LevelSolverResult[] results;
        private readonly Thread[] threads;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private int nextEntry = -1;
        private int completedCount;

        public LevelSolverBatch(
            IReadOnlyList<LevelSolverEntry> entries,
            SolverOptions options,
            float secondsPerLevel,
            int threadCount)
        {
            this.entries = entries ?? throw new ArgumentNullException(nameof(entries));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            timePerLevel = TimeSpan.FromSeconds(Math.Max(1f, secondsPerLevel));
            results = new LevelSolverResult[entries.Count];
            threads = new Thread[Math.Max(1, Math.Min(threadCount, Math.Max(1, entries.Count)))];
        }

        /// <summary>Leaves room for the Editor and for everything else on the machine.</summary>
        public static int DefaultThreadCount => Math.Max(1, Math.Min(6, Environment.ProcessorCount - 2));

        public int Count => entries.Count;
        public int CompletedCount => Volatile.Read(ref completedCount);
        public bool IsRunning => !cancellation.IsCancellationRequested && CompletedCount < Count;

        public void Start()
        {
            for (int index = 0; index < threads.Length; index++)
            {
                threads[index] = new Thread(SolveEntries)
                {
                    IsBackground = true,
                    Name = $"Level solver {index + 1}",
                    Priority = ThreadPriority.BelowNormal
                };
                threads[index].Start();
            }
        }

        public LevelSolverEntry GetEntry(int index)
        {
            return entries[index];
        }

        /// <summary>Null until this entry is done.</summary>
        public LevelSolverResult GetResult(int index)
        {
            return Volatile.Read(ref results[index]);
        }

        /// <summary>Stops soon; entries that are not done keep no result.</summary>
        public void Cancel()
        {
            cancellation.Cancel();
        }

        public void WaitUntilDone()
        {
            for (int index = 0; index < threads.Length; index++)
                threads[index]?.Join();
        }

        public void Dispose()
        {
            Cancel();
            WaitUntilDone();
            cancellation.Dispose();
        }

        private void SolveEntries()
        {
            while (!cancellation.IsCancellationRequested)
            {
                int index = Interlocked.Increment(ref nextEntry);
                if (index >= entries.Count)
                    return;

                LevelSolverResult result = Solve(entries[index]);
                if (cancellation.IsCancellationRequested)
                    return;

                Volatile.Write(ref results[index], result);
                Interlocked.Increment(ref completedCount);
            }
        }

        private LevelSolverResult Solve(LevelSolverEntry entry)
        {
            Stopwatch watch = Stopwatch.StartNew();
            if (entry.LoadError.Length > 0)
                return new LevelSolverResult(null, entry.LoadError, 0d);

            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token))
            {
                limit.CancelAfter(timePerLevel);
                try
                {
                    SolveReport report = LevelSolver.Solve(entry.Data, options, limit.Token);
                    return new LevelSolverResult(report, null, watch.Elapsed.TotalSeconds);
                }
                catch (Exception exception)
                {
                    // One broken level must not end the scan; the message reaches the report.
                    return new LevelSolverResult(null, exception.Message, watch.Elapsed.TotalSeconds);
                }
            }
        }
    }
}
