using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>Gives level assets a board picture as their thumbnail. The inspector itself stays the default one.</summary>
    [CustomEditor(typeof(GravityLevelDefinition))]
    [CanEditMultipleObjects]
    public sealed class GravityLevelDefinitionEditor : UnityEditor.Editor
    {
        public override Texture2D RenderStaticPreview(string assetPath, Object[] subAssets, int width, int height)
        {
            return LevelPreviewDrawer.CreateTexture((GravityLevelDefinition)target, width, height);
        }
    }
}
