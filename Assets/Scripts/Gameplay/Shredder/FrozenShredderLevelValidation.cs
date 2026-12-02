using System.Collections.Generic;

namespace GravityPuzzle.Gameplay.Shredder
{
    /// <summary>
    /// Authoring checks for frozen shredder sections, shared by the level
    /// editor and the runtime snapshot validator. Messages only; runtime
    /// clamps invalid data defensively.
    /// </summary>
    public static class FrozenShredderLevelValidation
    {
        public static void Collect(GravityLevelDefinition level, List<string> messages)
        {
            if (level == null || messages == null || level.frozenShredderSections == null ||
                level.frozenShredderSections.Count == 0)
                return;

            List<FrozenShredderSectionDefinition> sections = level.frozenShredderSections;
            int breakablePieceCount = CountBreakablePieces(level);
            bool[] frozenColumns = new bool[level.boardColumns];
            for (int index = 0; index < sections.Count; index++)
            {
                FrozenShredderSectionDefinition section = sections[index];
                if (section == null)
                    continue;

                string label = $"Frozen Shredder '{section.name}' (#{index + 1})";
                if (section.startColumn < 0 || section.columnCount < 1 ||
                    section.EndColumnExclusive > level.boardColumns)
                {
                    messages.Add(
                        $"{label} covers columns {section.startColumn}..{section.EndColumnExclusive - 1}, " +
                        $"outside the board's 0..{level.boardColumns - 1}.");
                }

                for (int other = 0; other < index; other++)
                {
                    FrozenShredderSectionDefinition previous = sections[other];
                    if (previous != null &&
                        section.startColumn < previous.EndColumnExclusive &&
                        previous.startColumn < section.EndColumnExclusive)
                    {
                        messages.Add($"{label} overlaps Frozen Shredder '{previous.name}' (#{other + 1}).");
                    }
                }

                if (section.requiredPieceCount > breakablePieceCount)
                {
                    messages.Add(
                        $"{label} needs {section.requiredPieceCount} destroyed pieces, but the level has only " +
                        $"{breakablePieceCount}. It can only be opened with the Hammer.");
                }

                int start = section.startColumn < 0 ? 0 : section.startColumn;
                int end = section.EndColumnExclusive > level.boardColumns
                    ? level.boardColumns
                    : section.EndColumnExclusive;
                for (int column = start; column < end; column++)
                    frozenColumns[column] = true;
            }

            int openColumns = 0;
            for (int column = 0; column < frozenColumns.Length; column++)
            {
                if (!frozenColumns[column])
                    openColumns++;
            }

            if (openColumns == 0)
            {
                messages.Add(
                    "DEADLOCK: every shredder column is frozen. No piece can be shredded to lower the counters; " +
                    "leave at least one column open.");
            }
        }

        private static int CountBreakablePieces(GravityLevelDefinition level)
        {
            int count = 0;
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece != null && piece.cells != null && piece.cells.Count > 0)
                    count++;
            }

            return count;
        }
    }
}
