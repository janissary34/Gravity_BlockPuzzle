using System.IO;
using System.Linq;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Imports the toys Tools/toys draws and fills the catalog. They lie in one folder for each
    /// category, "2_Vehicles/09_RaceCar" with "09_RaceCar_solid" beside it: the numbers are the
    /// order, the rest the names. Toys already in the catalog keep their place, name and reward;
    /// those without a picture leave it.
    /// </summary>
    internal static class BuildStructureAuthoring
    {
        internal const string CatalogPath = "Assets/Config/BuildStructureCatalog.asset";
        private const string PictureFolder = "Assets/Art/Toys";
        private const string SolidSuffix = "_solid.png";
        private const int FirstReward = 100;
        private const int RewardStep = 10;

        [MenuItem("Gravity Puzzle/Art/Refresh Build Structures")]
        internal static void Build()
        {
            Refresh();
        }

        internal static BuildStructureCatalog Refresh()
        {
            BuildStructureCatalog catalog = UiAuthoringKit.LoadOrCreate<BuildStructureCatalog>(CatalogPath);
            var data = new SerializedObject(catalog);
            SerializedProperty structures = data.FindProperty("structures");
            RemoveMissing(structures);
            string[] paths = Directory.GetFiles(PictureFolder, "*.png", SearchOption.AllDirectories)
                .Select(path => path.Replace('\\', '/')).Where(path => !path.EndsWith(SolidSuffix))
                .OrderBy(path => path, System.StringComparer.Ordinal).ToArray();
            foreach (string path in paths)
            {
                string solidPath = path.Replace(".png", SolidSuffix);
                Import(path);
                Import(solidPath);
                var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (Contains(structures, picture))
                    continue;

                int index = structures.arraySize++;
                SerializedProperty structure = structures.GetArrayElementAtIndex(index);
                structure.FindPropertyRelative("picture").objectReferenceValue = picture;
                structure.FindPropertyRelative("solidPicture").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<Texture2D>(solidPath);
                structure.FindPropertyRelative("category").intValue = (int)ReadCategory(path);
                structure.FindPropertyRelative("displayName").stringValue = DisplayName(path);
                structure.FindPropertyRelative("coinReward").intValue = FirstReward + RewardStep * index;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return catalog;
        }

        private static void RemoveMissing(SerializedProperty structures)
        {
            for (int index = structures.arraySize - 1; index >= 0; index--)
            {
                SerializedProperty structure = structures.GetArrayElementAtIndex(index);
                if (structure.FindPropertyRelative("picture").objectReferenceValue == null)
                    structures.DeleteArrayElementAtIndex(index);
            }
        }

        /// <summary>"2_Vehicles" is the folder of <see cref="ToyCategory.Vehicles"/>.</summary>
        private static ToyCategory ReadCategory(string path)
        {
            string folder = Path.GetFileName(Path.GetDirectoryName(path));
            return (ToyCategory)System.Enum.Parse(typeof(ToyCategory), folder.Substring(folder.IndexOf('_') + 1));
        }

        private static bool Contains(SerializedProperty structures, Texture2D picture)
        {
            for (int index = 0; index < structures.arraySize; index++)
            {
                SerializedProperty structure = structures.GetArrayElementAtIndex(index);
                if (structure.FindPropertyRelative("picture").objectReferenceValue == picture)
                    return true;
            }

            return false;
        }

        /// <summary>"14_FireTruck" becomes "Fire Truck".</summary>
        private static string DisplayName(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            return ObjectNames.NicifyVariableName(name.Substring(name.IndexOf('_') + 1));
        }

        /// <summary>Makes a picture readable, pixel for pixel.</summary>
        private static void Import(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
    }
}
