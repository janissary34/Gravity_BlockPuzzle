using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>The Project window and the asset picker show each level's board instead of the same icon.</summary>
    public sealed class LevelThumbnailTests
    {
        private const int Size = 128;

        [Test]
        public void EveryCampaignLevel_HasABoardThumbnail()
        {
            foreach (GravityLevelDefinition level in HeadlessTestLevels.LoadCampaign())
            {
                UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(level);
                Texture2D thumbnail = null;
                try
                {
                    thumbnail = editor.RenderStaticPreview(AssetDatabase.GetAssetPath(level), null, Size, Size);
                    Assert.That(thumbnail, Is.Not.Null, level.name);
                    Assert.That(thumbnail.width, Is.EqualTo(Size), level.name);
                    Assert.That(thumbnail.GetPixels32().Distinct().Count(), Is.GreaterThan(2), level.name);
                }
                finally
                {
                    Object.DestroyImmediate(thumbnail);
                    Object.DestroyImmediate(editor);
                }
            }
        }
    }
}
