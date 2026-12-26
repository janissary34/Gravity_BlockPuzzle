using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation.Solver;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>One move of a saved solution. Everything is in fine cells.</summary>
    [Serializable]
    public sealed class LevelVariationStep
    {
        [Tooltip("Place of the piece in the level: board pieces first, then Box and Elevator contents.")]
        public int piece;
        public Vector2Int start;
        public Vector2Int target;

        [Tooltip("The drag, one letter per fine cell: L, R, U or D.")]
        public string path = string.Empty;
    }

    /// <summary>
    /// What was measured on a variation and the moves that win it. Saved next
    /// to the level as JSON, so the solution can be played back later without
    /// solving the level again.
    /// </summary>
    [Serializable]
    public sealed class LevelVariationRecord
    {
        private const string Letters = "LRUD";
        private static readonly GridCoordinate[] Directions =
        {
            new GridCoordinate(-1, 0), new GridCoordinate(1, 0), new GridCoordinate(0, 1), new GridCoordinate(0, -1)
        };

        public string source = string.Empty;
        public int seed;

        [Tooltip("The walls, Boxes and Elevators are the source's own. The similarities below then compare the pieces alone.")]
        public bool keepsWalls;
        public int pieceCount;
        public int wallCount;
        public string blockers = string.Empty;

        [Tooltip("Pieces a single move can send into the shredder at the start.")]
        public int openingExits;
        public int openingPieces;
        public float similarityToSource;
        public float similarityToCampaign;
        public string closestCampaignLevel = string.Empty;

        [Tooltip("Compared with the variations saved before and the others of the same search.")]
        public float similarityToVariations;
        public List<LevelVariationStep> solution = new List<LevelVariationStep>();

        public float OpeningExitShare => openingPieces > 0 ? (float)openingExits / openingPieces : 0f;

        public static string GetPath(string levelPath)
        {
            return Path.ChangeExtension(levelPath, null) + "_Solution.json";
        }

        /// <summary>The record saved with a level, or null when there is none.</summary>
        public static LevelVariationRecord Load(string levelPath)
        {
            string path = GetPath(levelPath);
            return File.Exists(path) ? JsonUtility.FromJson<LevelVariationRecord>(File.ReadAllText(path)) : null;
        }

        public void SetSolution(IReadOnlyList<SolverMove> moves)
        {
            solution.Clear();
            foreach (SolverMove move in moves)
            {
                StringBuilder path = new StringBuilder(move.Path.Count);
                foreach (GridCoordinate step in move.Path)
                    path.Append(Letters[Array.IndexOf(Directions, step)]);
                solution.Add(new LevelVariationStep
                {
                    piece = move.PieceSlot,
                    start = new Vector2Int(move.Start.X, move.Start.Y),
                    target = new Vector2Int(move.Target.X, move.Target.Y),
                    path = path.ToString()
                });
            }
        }

        public List<SolverMove> GetSolution()
        {
            List<SolverMove> moves = new List<SolverMove>();
            foreach (LevelVariationStep step in solution)
            {
                List<GridCoordinate> path = new List<GridCoordinate>(step.path.Length);
                foreach (char letter in step.path)
                    path.Add(Directions[Letters.IndexOf(letter)]);
                moves.Add(new SolverMove(
                    step.piece,
                    new GridCoordinate(step.start.x, step.start.y),
                    new GridCoordinate(step.target.x, step.target.y),
                    path));
            }

            return moves;
        }
    }
}
