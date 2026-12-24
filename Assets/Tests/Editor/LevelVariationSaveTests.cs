using System.Linq;
using GravityPuzzle.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>Saving a variation makes a normal level asset outside the campaign.</summary>
    public sealed class LevelVariationSaveTests
    {
        [Test]
        public void SavedVariation_IsAnIndependentLevelAsset()
        {
            bool folderExisted = AssetDatabase.IsValidFolder(LevelVariationWindow.OutputFolder);
            GravityLevelDefinition source = HeadlessTestLevels.LoadCampaign().First(level => level.name == "Level8");
            LevelVariationMutator mutator = new LevelVariationMutator(source, new LevelVariationRules(), 1);
            GravityLevelDefinition variation = null;
            for (int attempt = 0; attempt < 100 && variation == null; attempt++)
                variation = mutator.TryCreate(source);
            Assert.That(variation, Is.Not.Null);

            string path = LevelVariationWindow.Save(variation, source.name);
            try
            {
                GravityLevelDefinition saved = AssetDatabase.LoadAssetAtPath<GravityLevelDefinition>(path);
                Assert.That(path, Does.StartWith(LevelVariationWindow.OutputFolder + "/Level8_Variation"));
                Assert.That(saved, Is.Not.SameAs(variation));
                Assert.That(saved.hideFlags, Is.EqualTo(HideFlags.None), "It must be editable.");
                Assert.That(saved.levelName, Is.EqualTo(saved.name));
                Assert.That(
                    LevelVariationSearch.DescribeLayout(saved), Is.EqualTo(LevelVariationSearch.DescribeLayout(variation)));
                Assert.That(EditorUtility.IsDirty(source), Is.False);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
                if (!folderExisted)
                    AssetDatabase.DeleteAsset(LevelVariationWindow.OutputFolder);
                Object.DestroyImmediate(variation);
            }
        }
    }
}
