using System;
using System.Collections.Generic;
using System.IO;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Renders every toy of the catalog solid into Logs/ToyPreviews, to judge them without
    /// playing: one image for each category, one row for each toy, turned a little further in
    /// every column. Nothing in the project changes.
    /// </summary>
    internal static class ToyPreviewRenderer
    {
        private const string OutputFolder = "Logs/ToyPreviews/";
        private const int ViewSize = 320;
        private const float FieldOfView = 24f;
        private const float Pitch = 16f;
        private const float Margin = 1.02f;
        private static readonly float[] Yaws = { 0f, 35f, 90f, 215f };
        private static readonly Color Backdrop = new Color(.24f, .12f, .62f, 1f);

        [MenuItem("Gravity Puzzle/Art/Render Toy Previews")]
        private static void RenderFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Render();
            EditorUtility.RevealInFinder(OutputFolder);
        }

        /// <summary>Batch-mode entry point. Refreshes the catalog first; needs graphics, so run it without -nographics.</summary>
        public static void RefreshAndRender()
        {
            BuildStructureAuthoring.Refresh();
            Render();
        }

        private static void Render()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<BuildStructureCatalog>(BuildStructureAuthoring.CatalogPath);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/ToyBlock.shader");
            if (shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("The Toy Block shader does not compile.");

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(OutputFolder);
            var created = new List<Object>();
            try
            {
                var material = new Material(shader);
                created.Add(material);
                var target = new RenderTexture(ViewSize, ViewSize, 24) { antiAliasing = 4 };
                created.Add(target);
                var mesh = new Mesh();
                created.Add(mesh);
                Camera camera = new GameObject("Camera").AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Backdrop;
                camera.fieldOfView = FieldOfView;
                camera.targetTexture = target;
                camera.transform.rotation = Quaternion.Euler(Pitch, 0f, 0f);
                var filter = new GameObject("Toy").AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                filter.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
                foreach (ToyCategory category in Enum.GetValues(typeof(ToyCategory)))
                    RenderCategory(category, catalog, camera, filter, created);
            }
            finally
            {
                RenderTexture.active = null;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                foreach (Object item in created)
                    Object.DestroyImmediate(item);
            }
        }

        private static void RenderCategory(
            ToyCategory category, BuildStructureCatalog catalog, Camera camera, MeshFilter filter, List<Object> created)
        {
            var toys = new List<int>();
            for (int index = 0; index < catalog.Count; index++)
            {
                if (catalog.GetCategory(index) == category)
                    toys.Add(index);
            }

            if (toys.Count == 0)
                return;

            var image = new Texture2D(ViewSize * Yaws.Length, ViewSize * toys.Count, TextureFormat.RGB24, false);
            created.Add(image);
            for (int row = 0; row < toys.Count; row++)
            {
                BuildPlan plan = catalog.CreatePlan(toys[row]);
                Mesh mesh = filter.sharedMesh;
                ToyMeshBuilder.Fill(mesh, catalog.CreateSolid(toys[row]));
                float distance = mesh.bounds.extents.magnitude * Margin / Mathf.Sin(FieldOfView * .5f * Mathf.Deg2Rad);
                camera.farClipPlane = distance * 2f;
                camera.transform.position = camera.transform.forward * -distance;
                for (int view = 0; view < Yaws.Length; view++)
                {
                    filter.transform.rotation = Quaternion.Euler(0f, Yaws[view], 0f);
                    camera.Render();
                    RenderTexture.active = camera.targetTexture;
                    image.ReadPixels(
                        new Rect(0f, 0f, ViewSize, ViewSize), view * ViewSize, (toys.Count - 1 - row) * ViewSize);
                }

                Debug.Log($"[Toys] {category} {plan.Name}: {plan.Blocks.Count} blocks, {mesh.vertexCount} vertices, {plan.CoinReward} coins.");
            }

            File.WriteAllBytes(OutputFolder + category + ".png", image.EncodeToPNG());
        }
    }
}
