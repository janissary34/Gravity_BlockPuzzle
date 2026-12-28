using System.IO;
using GravityPuzzle.Config;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static GravityPuzzle.Editor.UiAuthoringKit;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Bakes the picture every toy shows on its shelf into one sheet and hands the sprites to
    /// the catalog, so the shop opens without rendering 27 toys on the device.
    /// </summary>
    internal static class ToyThumbnailAuthoring
    {
        private const string SheetPath = "Assets/Art/UI/Home/ToyThumbnails.png";
        private const int CellSize = 256;
        private const int Padding = 6;
        private const int Columns = 6;
        private const int PhotoSize = 1024;
        private const float Yaw = 28f;
        private const float Pitch = 14f;

        [MenuItem("Gravity Puzzle/Art/Refresh Toys And Thumbnails")]
        private static void RefreshFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Refresh();
        }

        /// <summary>Refreshes the catalog and its thumbnails. Replaces the open scene with an empty one.</summary>
        internal static BuildStructureCatalog Refresh()
        {
            BuildStructureCatalog catalog = BuildStructureAuthoring.Refresh();
            if (!ToyPhotographer.HasGraphics)
            {
                Debug.LogWarning("[Toys] No graphics device, so the thumbnails stay as they are.");
                return catalog;
            }

            Bake(catalog);
            // A new scene may have unloaded it.
            catalog = AssetDatabase.LoadAssetAtPath<BuildStructureCatalog>(BuildStructureAuthoring.CatalogPath);
            var sprites = LoadSprites(SheetPath);
            var data = new SerializedObject(catalog);
            SerializedProperty structures = data.FindProperty("structures");
            for (int index = 0; index < structures.arraySize; index++)
            {
                structures.GetArrayElementAtIndex(index).FindPropertyRelative("thumbnail").objectReferenceValue =
                    sprites[SpriteName(index)];
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return catalog;
        }

        private static string SpriteName(int toy) => "Toy " + (toy + 1);

        private static void Bake(BuildStructureCatalog catalog)
        {
            int rows = (catalog.Count + Columns - 1) / Columns;
            var pixels = new Color32[Columns * CellSize * rows * CellSize];
            var pieces = new SpritePiece[catalog.Count];
            using (var photographer = new ToyPhotographer(PhotoSize, Color.clear))
            {
                for (int toy = 0; toy < pieces.Length; toy++)
                {
                    int x = toy % Columns * CellSize;
                    int y = (rows - 1 - toy / Columns) * CellSize;
                    photographer.Place(catalog.CreateSolid(toy), Pitch);
                    DrawOnFloor(photographer.Take(Yaw), pixels, x, y);
                    pieces[toy] = new SpritePiece(SpriteName(toy), x, y, CellSize, CellSize);
                }
            }

            // Made last, because the photographer's change of scenes would unload it.
            var sheet = new Texture2D(Columns * CellSize, rows * CellSize, TextureFormat.RGBA32, false);
            sheet.SetPixels32(pixels);
            File.WriteAllBytes(SheetPath, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            AssetDatabase.ImportAsset(SheetPath, ImportAssetOptions.ForceSynchronousImport);
            ImportPieces(SheetPath, pieces);
        }

        /// <summary>Shrinks the toy to its cell, in the middle and standing on the lower edge.</summary>
        private static void DrawOnFloor(Color32[] photo, Color32[] sheet, int cellX, int cellY)
        {
            RectInt toy = FindToy(photo);
            const float room = CellSize - Padding * 2;
            float step = Mathf.Max(toy.width, toy.height) / room;
            float left = toy.center.x - CellSize * .5f * step;
            float bottom = toy.yMin - Padding * step;
            for (int y = 0; y < CellSize; y++)
            for (int x = 0; x < CellSize; x++)
            {
                sheet[cellX + x + (cellY + y) * Columns * CellSize] =
                    Average(photo, left + x * step, bottom + y * step, step);
            }
        }

        private static RectInt FindToy(Color32[] photo)
        {
            int minX = PhotoSize, minY = PhotoSize, maxX = 0, maxY = 0;
            for (int index = 0; index < photo.Length; index++)
            {
                if (photo[index].a == 0)
                    continue;

                int x = index % PhotoSize;
                int y = index / PhotoSize;
                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x + 1);
                minY = Mathf.Min(minY, y);
                maxY = Mathf.Max(maxY, y + 1);
            }

            return new RectInt(minX, minY, maxX - minX, maxY - minY);
        }

        /// <summary>Mean of a square of the photo. The photo faded its edges to black, which this undoes.</summary>
        private static Color Average(Color32[] photo, float left, float bottom, float size)
        {
            const int samples = 4;
            var sum = new Vector4();
            for (int row = 0; row < samples; row++)
            for (int column = 0; column < samples; column++)
            {
                int x = Mathf.FloorToInt(left + (column + .5f) * size / samples);
                int y = Mathf.FloorToInt(bottom + (row + .5f) * size / samples);
                if (x >= 0 && x < PhotoSize && y >= 0 && y < PhotoSize)
                    sum += (Vector4)(Color)photo[x + y * PhotoSize];
            }

            return sum.w <= 0f
                ? Color.clear
                : new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, sum.w / (samples * samples));
        }
    }
}
