using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.Simulation.Solver;

namespace GravityPuzzle.Editor
{
    /// <summary>Turns solver results into words, a move list and CSV.</summary>
    public static class LevelSolverReportText
    {
        /// <summary>Seconds a player needs for one drag; below this a timer or bomb is flagged.</summary>
        public const float TightSecondsPerMove = 3f;

        private const string CsvHeader =
            "HUD,Level,Result,Moves,Shortest,Pieces,Time limit,Seconds per move,Boards visited,Boards tried," +
            "Max frontier,Branching,Dead ends,Solver seconds,Notes";

        public static string DescribeStatus(LevelSolverResult result)
        {
            if (result == null)
                return "Waiting";
            if (result.Report == null)
                return "Solver error";

            switch (result.Report.Status)
            {
                case SolveStatus.Solved:
                    return "Solvable";
                case SolveStatus.UnsolvableExhausted:
                case SolveStatus.UnsolvableTrappedPiece:
                    return "No solution";
                case SolveStatus.InvalidLevel:
                    return "Invalid level";
                default:
                    return "Unknown";
            }
        }

        /// <summary>What a designer must know before trusting the status.</summary>
        public static List<string> CollectNotes(LevelSolverEntry entry, LevelSolverResult result)
        {
            List<string> notes = new List<string>();
            if (result == null)
                return notes;
            if (result.Report == null)
            {
                notes.Add(result.Error);
                return notes;
            }

            SolveReport report = result.Report;
            switch (report.Status)
            {
                case SolveStatus.InvalidLevel:
                    notes.Add(report.Detail);
                    return notes;
                case SolveStatus.UnsolvableTrappedPiece:
                    notes.Add($"Certain: the walls never let {DescribePieces(entry.Data, report.TrappedSlots)} reach the shredder");
                    return notes;
                case SolveStatus.BudgetExceeded:
                    notes.Add("Board budget ran out: this says nothing about the level");
                    return notes;
                case SolveStatus.Cancelled:
                    notes.Add("Time limit reached: this says nothing about the level");
                    return notes;
                case SolveStatus.UnsolvableExhausted:
                    notes.Add("Not a proof: assumes the player waits until everything rests");
                    break;
                case SolveStatus.Solved:
                    AddSolutionNotes(notes, entry, report);
                    break;
            }

            if (report.DependsOnIceOrBoxTiming)
                notes.Add("Not certain: ice and boxes open a moment later in the game");
            return notes;
        }

        private static string DescribePieces(HeadlessLevelData level, IReadOnlyList<int> slots)
        {
            List<string> names = new List<string>();
            for (int index = 0; index < slots.Count; index++)
            {
                GridCoordinate corner = GetCorner(level.Pieces[slots[index]]);
                names.Add(Format(
                    "{0} (column {1:0.##}, row {2:0.##})",
                    level.Pieces[slots[index]].Name,
                    ToBlock(level, corner.X + level.Pieces[slots[index]].Anchor.X),
                    ToBlock(level, corner.Y + level.Pieces[slots[index]].Anchor.Y)));
            }

            return string.Join(" + ", names);
        }

        /// <summary>Lower-left cell of the piece, relative to its anchor.</summary>
        private static GridCoordinate GetCorner(HeadlessPieceData piece)
        {
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            for (int cell = 0; cell < piece.LocalCells.Count; cell++)
            {
                minX = Math.Min(minX, piece.LocalCells[cell].X);
                minY = Math.Min(minY, piece.LocalCells[cell].Y);
            }

            return new GridCoordinate(minX, minY);
        }

        private static float ToBlock(HeadlessLevelData level, int fine)
        {
            return (float)fine / level.Subdivisions + 1f;
        }

        /// <summary>One line per drag, in blocks from the lower-left corner, counted from 1.</summary>
        public static List<string> DescribeMoves(HeadlessLevelData level, SolveReport report)
        {
            List<string> lines = new List<string>();
            for (int index = 0; index < report.Moves.Count; index++)
            {
                SolverMove move = report.Moves[index];
                HeadlessPieceData piece = level.Pieces[move.PieceSlot];
                GridCoordinate corner = GetCorner(piece);
                lines.Add(Format(
                    "{0}. {1}: column {2:0.##}, row {3:0.##} to column {4:0.##}, row {5:0.##}",
                    index + 1,
                    piece.Name,
                    ToBlock(level, move.Start.X + corner.X),
                    ToBlock(level, move.Start.Y + corner.Y),
                    ToBlock(level, move.Target.X + corner.X),
                    ToBlock(level, move.Target.Y + corner.Y)));
            }

            return lines;
        }

        public static string BuildCsv(LevelSolverBatch batch)
        {
            StringBuilder csv = new StringBuilder();
            csv.AppendLine(CsvHeader);
            for (int index = 0; index < batch.Count; index++)
                AppendRow(csv, batch.GetEntry(index), batch.GetResult(index));
            return csv.ToString();
        }

        private static void AddSolutionNotes(List<string> notes, LevelSolverEntry entry, SolveReport report)
        {
            if (report.Method == SolveMethod.Guided)
                notes.Add("May not be the shortest solution");

            float secondsPerMove = GetSecondsPerMove(entry, report);
            if (secondsPerMove > 0f && secondsPerMove < TightSecondsPerMove)
                notes.Add(Format("Tight timer: {0:0.#} s per move", secondsPerMove));

            for (int index = 0; index < report.BombExits.Count; index++)
            {
                BombExit bomb = report.BombExits[index];
                if (bomb.MovesWhileTicking > 0 && bomb.Seconds / bomb.MovesWhileTicking < TightSecondsPerMove)
                {
                    notes.Add(Format(
                        "Tight bomb: {0} has {1:0.#} s for {2} moves",
                        entry.Data.Pieces[bomb.PieceSlot].Name,
                        bomb.Seconds,
                        bomb.MovesWhileTicking));
                }
            }
        }

        /// <summary>0 when the level has no timer or needs no move.</summary>
        private static float GetSecondsPerMove(LevelSolverEntry entry, SolveReport report)
        {
            return report.Moves.Count > 0 ? entry.TimeLimit / report.Moves.Count : 0f;
        }

        private static void AppendRow(StringBuilder csv, LevelSolverEntry entry, LevelSolverResult result)
        {
            SolveReport report = result?.Report;
            bool isSolved = report != null && report.Status == SolveStatus.Solved;
            string[] fields =
            {
                Format("{0}", entry.Number),
                entry.Name,
                DescribeStatus(result),
                isSolved ? Format("{0}", report.Moves.Count) : string.Empty,
                isSolved ? report.Method == SolveMethod.ShortestFirst ? "yes" : "unknown" : string.Empty,
                entry.Data != null ? Format("{0}", entry.Data.Pieces.Count) : string.Empty,
                Format("{0:0.#}", entry.TimeLimit),
                isSolved ? Format("{0:0.0}", GetSecondsPerMove(entry, report)) : string.Empty,
                report != null ? Format("{0}", report.VisitedCount) : string.Empty,
                report != null ? Format("{0}", report.ExpandedCount) : string.Empty,
                report != null ? Format("{0}", report.MaxFrontierSize) : string.Empty,
                report != null ? Format("{0:0.0}", report.AverageBranching) : string.Empty,
                report != null ? Format("{0:0.000}", report.DeadEndRatio) : string.Empty,
                result != null ? Format("{0:0.0}", result.Seconds) : string.Empty,
                string.Join("; ", CollectNotes(entry, result))
            };

            for (int index = 0; index < fields.Length; index++)
            {
                if (index > 0)
                    csv.Append(',');
                csv.Append('"').Append(fields[index].Replace("\"", "\"\"")).Append('"');
            }

            csv.AppendLine();
        }

        private static string Format(string format, params object[] values)
        {
            return string.Format(CultureInfo.InvariantCulture, format, values);
        }
    }
}
