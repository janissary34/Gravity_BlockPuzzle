using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>Level sources shared by the scene-free simulation tests.</summary>
    internal static class HeadlessTestLevels
    {
        public const int Subdivisions = 4;
        private const string SequencePath = "Assets/Resources/LevelSequence.asset";

        /// <summary>Every playable campaign level in HUD order.</summary>
        public static IEnumerable<GravityLevelDefinition> LoadCampaign()
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(SequencePath);
            Assert.That(sequence, Is.Not.Null, SequencePath);
            for (int index = 0; index < sequence.levels.Count; index++)
            {
                // The sequence still points at deleted assets (HUD 89 and 99).
                if (sequence.levels[index] != null)
                    yield return sequence.levels[index];
            }
        }

        public static GravityLevelDefinition CreateLevel(int columns, int rows)
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            level.boardColumns = columns;
            level.boardRows = rows;
            level.subdivisions = Subdivisions;
            return level;
        }

        /// <summary>A solid rectangle; the origin is in fine cells, the size in blocks.</summary>
        public static PieceDefinition CreateBlock(string id, int fineX, int fineY, int columns = 1, int rows = 1)
        {
            PieceDefinition piece = new PieceDefinition
            {
                pieceId = id,
                name = id,
                origin = new Vector2Int(fineX, fineY)
            };
            for (int y = 0; y < rows * Subdivisions; y++)
            for (int x = 0; x < columns * Subdivisions; x++)
                piece.cells.Add(new PieceCellDefinition(new Vector2Int(x, y), PieceCellType.Block));
            return piece;
        }

        /// <summary>Blocks one coarse cell for the whole level.</summary>
        public static void AddWall(GravityLevelDefinition level, int column, int row)
        {
            level.inactiveBoardCells.Add(new Vector2Int(column, row));
        }

        public static void AddJoint(GravityLevelDefinition level, string pieceA, string pieceB)
        {
            level.joints.Add(new JointDefinition
            {
                jointId = pieceA + pieceB,
                endpointA = new JointEndpointDefinition { pieceId = pieceA },
                endpointB = new JointEndpointDefinition { pieceId = pieceB }
            });
        }
    }
}
