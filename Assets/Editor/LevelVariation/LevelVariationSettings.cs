using System;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    [Serializable]
    public sealed class LevelVariationSettings
    {
        [Tooltip("On: the board size, walls, shredder openings, Boxes and Elevators stay where the source has them and " +
                 "only the pieces are new. Similarity then compares the pieces alone.")]
        public bool keepWalls;
        [Tooltip("The search ends once it has this many. It may find fewer: nothing is let through to fill the list.")]
        [Min(1)] public int wantedVariations = 3;
        [Tooltip("New levels to try before giving up. Most tries fail one of the checks.")]
        [Min(1)] public int maxTries = 300;
        [Tooltip("A level the solver cannot win within this time is dropped.")]
        [Min(1f)] public float secondsPerSolve = 20f;
        [Tooltip("Largest share of the pieces on the opening board that a single move may send into the shredder.")]
        [Range(0f, 1f)] public float maxOpeningExitShare = .2f;
        [Tooltip("Largest similarity to the source, to any campaign level and to the other variations. " +
                 "0.35 is what only 1 in 100 pairs of hand-made levels exceeds.")]
        [Range(.1f, 1f)] public float maxSimilarity = .35f;
        [Tooltip("The same seed makes the same levels, unless some of them hit the time limit.")]
        public int seed = 1;
    }
}
