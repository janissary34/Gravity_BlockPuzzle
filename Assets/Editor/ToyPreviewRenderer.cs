using System;
using System.Collections.Generic;
using System.IO;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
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
        private const float Pitch = 16f;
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
            Directory.CreateDirectory(OutputFolder);
            using var photographer = new ToyPhotographer(ViewSize, Backdrop);
            foreach (ToyShelf shelf in catalog.CreateShelves().All)
                RenderCategory(shelf, catalog, photographer);
        }

        private static void RenderCategory(ToyShelf shelf, BuildStructureCatalog catalog, ToyPhotographer photographer)
        {
            IReadOnlyList<int> toys = shelf.Toys;
            var image = new Texture2D(ViewSize * Yaws.Length, ViewSize * toys.Count, TextureFormat.RGB24, false);
            try
            {
                for (int row = 0; row < toys.Count; row++)
                {
                    BuildPlan plan = catalog.CreatePlan(toys[row]);
                    photographer.Place(catalog.CreateSolid(toys[row]), Pitch);
                    for (int view = 0; view < Yaws.Length; view++)
                    {
                        image.SetPixels32(
                            view * ViewSize, (toys.Count - 1 - row) * ViewSize, ViewSize, ViewSize,
                            photographer.Take(Yaws[view]));
                    }

                    Debug.Log($"[Toys] {shelf.Category} {plan.Name}: {plan.Blocks.Count} blocks, {photographer.VertexCount} vertices, {plan.CoinReward} coins.");
                }

                File.WriteAllBytes(OutputFolder + shelf.Category + ".png", image.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }
    }
}
