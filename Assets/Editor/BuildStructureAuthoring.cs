using System.IO;
using System.Linq;
using GravityPuzzle.Config;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Imports the pixel pictures of the build structures and fills the catalog. Pictures are
    /// named "01_Car": the number is the order, the rest the name. Structures already in the
    /// catalog keep their place, name and reward.
    /// </summary>
    internal static class BuildStructureAuthoring
    {
        internal const string CatalogPath = "Assets/Config/BuildStructureCatalog.asset";
        private const string PictureFolder = "Assets/Art/BuildStructures";
        private const int FirstReward = 100;
        private const int RewardStep = 50;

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
            string[] paths = Directory.GetFiles(PictureFolder, "*.png").Select(path => path.Replace('\\', '/'))
                .OrderBy(path => path, System.StringComparer.Ordinal).ToArray();
            foreach (string path in paths)
            {
                Import(path);
                var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (Contains(structures, picture))
                    continue;

                int index = structures.arraySize++;
                SerializedProperty structure = structures.GetArrayElementAtIndex(index);
                structure.FindPropertyRelative("picture").objectReferenceValue = picture;
                structure.FindPropertyRelative("displayName").stringValue = DisplayName(path);
                structure.FindPropertyRelative("coinReward").intValue = FirstReward + RewardStep * index;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return catalog;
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

        /// <summary>"12_PirateShip" becomes "Pirate Ship".</summary>
        private static string DisplayName(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            return ObjectNames.NicifyVariableName(name.Substring(name.IndexOf('_') + 1));
        }

        /// <summary>Makes a picture readable, pixel for pixel.</summary>
        internal static void Import(string path)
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
