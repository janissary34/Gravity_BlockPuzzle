using System;
using System.Collections.Generic;
using System.Threading;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>Why a try did not become a variation, in the order the checks run.</summary>
    public enum LevelVariationVerdict
    {
        Accepted,
        NoPlayableBoard,
        TooEasyToEmpty,
        LikeCampaignLevel,
        NoSolution,
        SolverGaveUp,
        ReplayFailed,
        WrongLength,
        LikeOtherVariation
    }

    /// <summary>One try. Everything but the verdict is empty unless a level came out of it.</summary>
    public sealed class LevelVariationTry
    {
        public LevelVariationVerdict Verdict;
        public LevelBlueprint Level;
        public LevelFingerprint Fingerprint;
        public SolveReport Solution;
        public ExitFirstReport Bot;
        public LevelSimilarityScore LikeSource;
        public LevelSimilarityScore LikeCampaign;
        public string ClosestCampaignLevel = string.Empty;
    }

    /// <summary>What the source level asks of its variations.</summary>
    public sealed class LevelVariationGoal
    {
        private const int VeryEasyMoves = 8;
        private const float ShortestShare = .7f;
        private const float LongestShare = 1.6f;

        // Campaign solutions take between these many moves per piece.
        private const float FewestMovesPerPiece = .7f;
        private const float MostMovesPerPiece = 1.8f;

        public LevelVariationGoal(LevelBlueprint source, SolveReport solution, ExitFirstReport bot)
        {
            Solution = solution;
            bool isSolved = solution != null && solution.Status == SolveStatus.Solved;
            float shortest = isSolved ? solution.Moves.Count * ShortestShare : source.Pieces.Count * FewestMovesPerPiece;
            float longest = isSolved ? solution.Moves.Count * LongestShare : source.Pieces.Count * MostMovesPerPiece;
            MinMoves = Mathf.Max(2, Mathf.FloorToInt(shortest));
            MaxMoves = Mathf.FloorToInt(longest) + 1;
            MinPieces = Mathf.Max(3, Mathf.FloorToInt(source.Pieces.Count * ShortestShare));
            MaxPieces = Mathf.FloorToInt(source.Pieces.Count * LongestShare) + 1;
            IsVeryEasy = source.Difficulty == LevelDifficulty.Normal &&
                         isSolved && solution.Moves.Count <= VeryEasyMoves && bot.CanWin;
        }

        /// <summary>The source's own solution; not solved when the solver gave up on it.</summary>
        public SolveReport Solution { get; }
        public int MinMoves { get; }
        public int MaxMoves { get; }
        public int MinPieces { get; }
        public int MaxPieces { get; }

        /// <summary>
        /// A Normal level of at most eight moves that the exit-first bot wins
        /// itself. Only its variations may be won by that bot.
        /// </summary>
        public bool IsVeryEasy { get; }
    }

    /// <summary>
    /// Makes one variation per seed: a new board from campaign patterns, or new
    /// pieces on the source's own board, changed until it resists the exit-first
    /// bot, then compared, solved and measured. Has no state of its own, so any
    /// number of threads may use it.
    /// </summary>
    public sealed class LevelVariationFactory
    {
        private const int BoardAttempts = 40;
        private const int MaxChanges = 80;
        private const int SolveAttempts = 3;
        private const int ChangesBetweenSolves = 8;
        private const int BotBoards = 80;

        // Accepted levels were solved within 2000 boards. One that needs far more is dropped, not waited for.
        private const int MaxShortestFirstBoards = 1000;
        private const int MaxGuidedBoards = 8000;
        private const float WorseStepChance = .05f;

        private readonly LevelDesignCatalog catalog;
        private readonly LevelBlueprint source;
        private readonly LevelFingerprint sourceFingerprint;
        private readonly List<LevelBlueprint> peers;
        private readonly LevelVariationSettings settings;

        public LevelVariationFactory(LevelDesignCatalog catalog, LevelBlueprint source, LevelVariationSettings settings)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            sourceFingerprint = new LevelFingerprint(source);
            peers = catalog.GetPeers(source);
        }

        public LevelVariationGoal MeasureSource(CancellationToken cancellation)
        {
            HeadlessLevelData data = source.ToHeadlessData();
            return new LevelVariationGoal(source, Solve(data, new SolverOptions(), cancellation), ExitFirstBot.Play(data, BotBoards));
        }

        public LevelVariationTry Create(LevelVariationGoal goal, int seed, CancellationToken cancellation)
        {
            System.Random random = new System.Random(seed);
            LevelPieceComposer pieces = new LevelPieceComposer(catalog, source, random);
            LevelBlueprint level = TryCompose(goal, random, pieces);
            if (level == null)
                return Reject(LevelVariationVerdict.NoPlayableBoard);

            LevelVariationVerdict verdict = LevelVariationVerdict.NoSolution;
            for (int attempt = 0; attempt < SolveAttempts && !cancellation.IsCancellationRequested; attempt++)
            {
                if (attempt > 0)
                    level = Disturb(level, goal, pieces);
                level = Harden(level, goal, random, pieces, cancellation, out ExitFirstReport bot);
                if (!Resists(bot, goal))
                    return Reject(LevelVariationVerdict.TooEasyToEmpty);

                LevelVariationTry result = new LevelVariationTry { Level = level, Bot = bot };
                if (IsLikeCampaignLevel(result))
                    return Reject(LevelVariationVerdict.LikeCampaignLevel);

                result.Solution = Solve(
                    level.ToHeadlessData(),
                    new SolverOptions { MaxShortestFirstBoards = MaxShortestFirstBoards, MaxGuidedBoards = MaxGuidedBoards },
                    cancellation);
                if (result.Solution.Status == SolveStatus.Cancelled || result.Solution.Status == SolveStatus.BudgetExceeded)
                    return Reject(LevelVariationVerdict.SolverGaveUp);
                if (result.Solution.Status != SolveStatus.Solved)
                    continue;

                int moves = result.Solution.Moves.Count;
                if (moves < goal.MinMoves || moves > goal.MaxMoves)
                    verdict = LevelVariationVerdict.WrongLength;
                else if (!SolutionReplay.Wins(level.ToHeadlessData(), result.Solution.Moves))
                    verdict = LevelVariationVerdict.ReplayFailed;
                else
                {
                    pieces.Paint(level);
                    return result;
                }
            }

            return Reject(verdict);
        }

        private static LevelVariationTry Reject(LevelVariationVerdict verdict)
        {
            return new LevelVariationTry { Verdict = verdict };
        }

        private LevelBlueprint TryCompose(LevelVariationGoal goal, System.Random random, LevelPieceComposer pieces)
        {
            LevelBoardComposer boards = new LevelBoardComposer(catalog, source, random);
            for (int attempt = 0; attempt < BoardAttempts; attempt++)
            {
                LevelBlueprint sizeDonor = peers[random.Next(peers.Count)];
                LevelBlueprint level = settings.keepWalls ? boards.CopySource() : boards.TryCompose(sizeDonor);
                int pieceCount = Mathf.Clamp(sizeDonor.Pieces.Count, goal.MinPieces, goal.MaxPieces);
                if (level != null && pieces.TryFill(level, pieceCount) && TryRest(level) && level.Blockers == source.Blockers)
                    return level;
            }

            return null;
        }

        /// <summary>Lets the board settle and keeps the result. False when a piece leaves or an area opens by itself.</summary>
        private static bool TryRest(LevelBlueprint level)
        {
            HeadlessBoardSimulator simulator = new HeadlessBoardSimulator(level.ToHeadlessData());
            LevelBoardSnapshot board = simulator.State.Snapshot;
            if (board.Issues.Count > 0)
                return false;

            int pieceCount = board.Pieces.Count;
            List<MapExitEvent> exits = new List<MapExitEvent>();
            simulator.Settle(new List<GridGravityMove>(), exits, out bool hitLimit);
            if (hitLimit || exits.Count > 0 || board.Pieces.Count != pieceCount)
                return false;

            foreach (PieceModel piece in board.Pieces)
            {
                if (piece.Anchor.X % LevelBlueprint.Subdivisions != 0 || piece.Anchor.Y % LevelBlueprint.Subdivisions != 0)
                    return false;

                level.Pieces[simulator.State.GetSlot(piece.Id)].Position = new Vector2Int(
                    piece.Anchor.X / LevelBlueprint.Subdivisions, piece.Anchor.Y / LevelBlueprint.Subdivisions);
            }

            return true;
        }

        /// <summary>Changes the level step by step until no wall traps a piece, few pieces can leave at once and the bot gets stuck.</summary>
        private LevelBlueprint Harden(
            LevelBlueprint level,
            LevelVariationGoal goal,
            System.Random random,
            LevelPieceComposer pieces,
            CancellationToken cancellation,
            out ExitFirstReport bot)
        {
            List<int> trapped = FindTrapped(level);
            bot = ExitFirstBot.Play(level.ToHeadlessData(), BotBoards);
            for (int change = 0;
                 change < MaxChanges && (trapped.Count > 0 || !Resists(bot, goal)) && !cancellation.IsCancellationRequested;
                 change++)
            {
                LevelBlueprint changed = level.Clone();
                bool isChanged = trapped.Count > 0
                    ? pieces.TryFree(changed, changed.Pieces[trapped[random.Next(trapped.Count)]], goal.MinPieces)
                    : pieces.TryChange(changed, goal.MinPieces, goal.MaxPieces);
                if (!isChanged || !TryRest(changed))
                    continue;

                List<int> changedTrapped = FindTrapped(changed);
                if (changedTrapped.Count > trapped.Count)
                    continue;

                ExitFirstReport changedBot = ExitFirstBot.Play(changed.ToHeadlessData(), BotBoards);
                if (changedTrapped.Count == trapped.Count &&
                    Rate(changedBot, goal) > Rate(bot, goal) && random.NextDouble() >= WorseStepChance)
                {
                    continue;
                }

                level = changed;
                trapped = changedTrapped;
                bot = changedBot;
            }

            return level;
        }

        /// <summary>Pieces the walls alone keep from the shredder: the most common reason a new level cannot be won.</summary>
        private static List<int> FindTrapped(LevelBlueprint level)
        {
            return new SolverEscapeCheck(level.ToHeadlessData()).FindAllTrappedPieces();
        }

        private static LevelBlueprint Disturb(LevelBlueprint level, LevelVariationGoal goal, LevelPieceComposer pieces)
        {
            for (int change = 0; change < ChangesBetweenSolves; change++)
            {
                LevelBlueprint changed = level.Clone();
                if (pieces.TryChange(changed, goal.MinPieces, goal.MaxPieces) && TryRest(changed))
                    level = changed;
            }

            return level;
        }

        private bool Resists(ExitFirstReport bot, LevelVariationGoal goal)
        {
            return bot.OpeningBoardRests &&
                   bot.OpeningExitShare <= settings.maxOpeningExitShare &&
                   (goal.IsVeryEasy || bot.IsStuck);
        }

        /// <summary>Lower is harder to empty without a plan.</summary>
        private float Rate(ExitFirstReport bot, LevelVariationGoal goal)
        {
            if (!bot.OpeningBoardRests)
                return float.MaxValue;

            float tooManyExits = Mathf.Max(0f, bot.OpeningExitShare - settings.maxOpeningExitShare) * bot.OpeningPieceCount;
            return tooManyExits + (goal.IsVeryEasy ? 0f : bot.IsStuck ? 0f : 2f) - bot.FewestPiecesLeft * .1f;
        }

        private bool IsLikeCampaignLevel(LevelVariationTry result)
        {
            result.Fingerprint = new LevelFingerprint(result.Level);
            result.LikeSource = result.Fingerprint.Compare(sourceFingerprint, settings.keepWalls);
            result.LikeCampaign = default;
            foreach (LevelFingerprint other in catalog.Fingerprints)
            {
                LevelSimilarityScore score = result.Fingerprint.Compare(other, settings.keepWalls);
                if (score.Total <= result.LikeCampaign.Total)
                    continue;

                result.LikeCampaign = score;
                result.ClosestCampaignLevel = other.Name;
            }

            return Mathf.Max(result.LikeSource.Total, result.LikeCampaign.Total) > settings.maxSimilarity;
        }

        private SolveReport Solve(HeadlessLevelData level, SolverOptions options, CancellationToken cancellation)
        {
            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1f, settings.secondsPerSolve)));
                return LevelSolver.Solve(level, options, limit.Token);
            }
        }
    }
}
