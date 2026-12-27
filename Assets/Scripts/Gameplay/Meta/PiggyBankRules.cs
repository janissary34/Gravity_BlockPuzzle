using System;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>Piggy bank rule: every won level adds coins until the bank is full.</summary>
    public static class PiggyBankRules
    {
        public static int Fill(int current, int coinsPerLevel, int capacity)
        {
            int saved = Math.Max(0, current);
            // A lowered capacity never takes away coins that are already saved.
            if (saved >= capacity)
                return saved;

            return (int)Math.Min((long)saved + Math.Max(0, coinsPerLevel), capacity);
        }
    }
}
