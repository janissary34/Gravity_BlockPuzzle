#if UNITY_EDITOR
using System.IO;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Creates the shredder mouth shade: a vertical white-to-clear gradient
    /// sprite asset and a "Mouth Shade" child of the BlockShredder wired to it.
    /// The level build fits and tints it from ShredderConfig. Safe to run again.
    /// </summary>
    internal static class ShredderMouthShadeAuthoring
    {
        private const string SpritePath = "Assets/Sprites/ShredderMouthShade.png";
        private const string ChildName = "Mouth Shade";
        private const string LogPrefix = "[Shredder Mouth Shade]";
        private const int TextureWidth = 8;
        private const int TextureHeight = 128;

        [MenuItem("Gravity Puzzle/Art/Setup Shredder Mouth Shade")]
        private static void Setup()
        {
            BlockShredder shredder = FindInActiveScene<BlockShredder>();
            if (shredder == null)
            {
                Debug.LogError($"{LogPrefix} Needs a BlockShredder in the open scene.");
                return;
            }

            Sprite sprite = EnsureGradientSprite();
            if (sprite == null)
            {
                Debug.LogError($"{LogPrefix} Could not import {SpritePath} as a sprite.");
                return;
            }

            Transform child = shredder.transform.Find(ChildName);
            if (child == null)
            {
                GameObject created = new GameObject(ChildName, typeof(SpriteRenderer));
                Undo.RegisterCreatedObjectUndo(created, "Create " + ChildName);
                created.layer = shredder.gameObject.layer;
                created.transform.SetParent(shredder.transform, false);
                child = created.transform;
            }

            SpriteRenderer renderer = child.GetComponent<SpriteRenderer>();
            if (renderer == null)
                renderer = Undo.AddComponent<SpriteRenderer>(child.gameObject);
            renderer.sprite = sprite;
            renderer.drawMode = SpriteDrawMode.Simple;
            renderer.enabled = false;

            ShredderMouthShadeView view = child.GetComponent<ShredderMouthShadeView>();
            if (view == null)
                view = Undo.AddComponent<ShredderMouthShadeView>(child.gameObject);

            SerializedObject shredderObject = new SerializedObject(shredder);
            shredderObject.FindProperty("mouthShadeView").objectReferenceValue = view;
            shredderObject.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(shredder.gameObject.scene);
            Selection.activeGameObject = child.gameObject;
            Debug.Log($"{LogPrefix} Wired. Save the scene (Ctrl/Cmd+S).", child.gameObject);
        }

        private static Sprite EnsureGradientSprite()
        {
            if (!File.Exists(SpritePath))
            {
                Texture2D texture = new Texture2D(TextureWidth, TextureHeight, TextureFormat.RGBA32, false);
                for (int y = 0; y < TextureHeight; y++)
                {
                    // Row 0 is the bottom: fully opaque there, clear at the top.
                    float fromTop = 1f - y / (TextureHeight - 1f);
                    float alpha = Mathf.SmoothStep(0f, 1f, fromTop);
                    Color color = new Color(1f, 1f, 1f, alpha);
                    for (int x = 0; x < TextureWidth; x++)
                        texture.SetPixel(x, y, color);
                }

                File.WriteAllBytes(SpritePath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(SpritePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(SpritePath) as TextureImporter;
            // A 2D project imports new PNGs as sprites already; still apply the
            // gradient's settings once so the import is deterministic.
            if (importer != null && (importer.textureType != TextureImporterType.Sprite ||
                                     !Mathf.Approximately(importer.spritePixelsPerUnit, TextureHeight)))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePivot = new Vector2(.5f, .5f);
                importer.spritePixelsPerUnit = TextureHeight;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
        }

        private static T FindInActiveScene<T>() where T : Component
        {
            GameObject[] rootObjects = SceneManager.GetActiveScene().GetRootGameObjects();
            for (int index = 0; index < rootObjects.Length; index++)
            {
                T component = rootObjects[index].GetComponentInChildren<T>(true);
                if (component != null)
                    return component;
            }

            return null;
        }
    }
}
#endif
