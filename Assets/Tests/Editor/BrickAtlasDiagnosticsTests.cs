using GravityPuzzle.Core.Grid;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// Separates the Level 11 / Level 24 L-block look (Docs/KnownIssues.md) from
    /// logic: the grid footprint and the atlas rect scale are sound; the defect is
    /// in the painted pixels, which code does not repair.
    /// </summary>
    public sealed class BrickAtlasDiagnosticsTests
    {
        private const string BrickAtlasPath = "Assets/Art/BrickBlocks.png";
        private const float PixelsPerModule = 155f;

        [TestCase("BB_3x2_L_D", 3, 2)]
        [TestCase("BB_2x2_C", 2, 2)]
        public void LBlockAtlasRect_IsWholeModulesAtSharedScale(string spriteName, int modulesX, int modulesY)
        {
            Sprite sprite = FindSprite(spriteName);
            Assert.That(sprite, Is.Not.Null, spriteName);
            Assert.That(sprite.rect.width, Is.EqualTo(modulesX * PixelsPerModule).Within(.5f));
            Assert.That(sprite.rect.height, Is.EqualTo(modulesY * PixelsPerModule).Within(.5f));
        }

        [TestCase("Assets/Levels/Campaign/Level11.asset")]
        [TestCase("Assets/Levels/Campaign/Level24.asset")]
        public void LBlockLevels_PlaceEveryAuthoredPiece(string levelPath)
        {
            GravityLevelDefinition level = AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(levelPath);
            Assert.That(level, Is.Not.Null, levelPath);
            Assert.That(LevelBoardSnapshotBuilder.Build(level).Issues.Count, Is.EqualTo(0));
        }

        private static Sprite FindSprite(string spriteName)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(BrickAtlasPath);
            for (int index = 0; index < assets.Length; index++)
            {
                if (assets[index] is Sprite sprite && sprite.name == spriteName)
                    return sprite;
            }

            return null;
        }
    }
}
