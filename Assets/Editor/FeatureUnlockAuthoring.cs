using GravityPuzzle.Config;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Reassigns the Box and Elevator sprites in RevealPresentationConfig when
    /// a script reload finds them missing or pointing at another sprite.
    /// </summary>
    internal static class FeatureUnlockAuthoring
    {
        private const string RevealPresentationConfigPath = "Assets/Config/RevealPresentationConfig.asset";
        private const string ElevatorSpritePath = "Assets/Art/map.png";
        private const string BoxSpritePath = "Assets/Art/map.png";
        private const string BoxCoverSpriteName = "Tunnel";
        private const string ElevatorFrameSpriteName = "Elevator";
        private const string ElevatorDoorSpriteName = "Elevator_Door";

        [InitializeOnLoadMethod]
        private static void RestoreRevealArtSlicesAfterAssemblyReload()
        {
            EditorApplication.delayCall += RestoreRevealArtSlices;
        }

        private static void RestoreRevealArtSlices()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RestoreRevealArtSlices;
                return;
            }

            RevealPresentationConfig revealConfig =
                AssetDatabase.LoadAssetAtPath<RevealPresentationConfig>(RevealPresentationConfigPath);
            if (revealConfig == null || HasExpectedRevealArtSprites(revealConfig))
            {
                return;
            }

            ConfigureRevealArtSprites(out Sprite boxCover, out Sprite elevatorFrame, out Sprite leftDoor, out Sprite rightDoor);
            if (boxCover == null || elevatorFrame == null || leftDoor == null || rightDoor == null)
                return;

            SerializedObject serializedRevealConfig = new SerializedObject(revealConfig);
            serializedRevealConfig.FindProperty("boxCoverSprite").objectReferenceValue = boxCover;
            serializedRevealConfig.FindProperty("elevatorFrameSprite").objectReferenceValue = elevatorFrame;
            serializedRevealConfig.FindProperty("elevatorLeftDoorSprite").objectReferenceValue = leftDoor;
            serializedRevealConfig.FindProperty("elevatorRightDoorSprite").objectReferenceValue = rightDoor;
            serializedRevealConfig.FindProperty("elevatorDoorSprite").objectReferenceValue = elevatorFrame;
            serializedRevealConfig.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        private static bool HasExpectedRevealArtSprites(RevealPresentationConfig revealConfig)
        {
            return IsExpectedSprite(revealConfig.boxCoverSprite, BoxSpritePath, BoxCoverSpriteName) &&
                   IsExpectedSprite(revealConfig.elevatorFrameSprite, ElevatorSpritePath, ElevatorFrameSpriteName) &&
                   IsExpectedSprite(revealConfig.elevatorLeftDoorSprite, ElevatorSpritePath, ElevatorDoorSpriteName) &&
                   IsExpectedSprite(revealConfig.elevatorRightDoorSprite, ElevatorSpritePath, ElevatorDoorSpriteName);
        }

        private static bool IsExpectedSprite(Sprite sprite, string expectedAssetPath, string expectedName)
        {
            return sprite != null &&
                   sprite.name == expectedName &&
                   AssetDatabase.GetAssetPath(sprite) == expectedAssetPath;
        }

        /// <summary>
        /// Runtime receives the authored Tunnel and Elevator sprites directly;
        /// the Elevator uses one shared panel mirrored by its view.
        /// </summary>
        private static void ConfigureRevealArtSprites(
            out Sprite boxCover,
            out Sprite elevatorFrame,
            out Sprite leftDoor,
            out Sprite rightDoor)
        {
            boxCover = ConfigureBoxCoverSprite();
            elevatorFrame = FindSprite(ElevatorSpritePath, ElevatorFrameSpriteName);
            leftDoor = FindSprite(ElevatorSpritePath, ElevatorDoorSpriteName);
            rightDoor = leftDoor;
        }

        private static Sprite ConfigureBoxCoverSprite()
        {
            return FindSprite(BoxSpritePath, BoxCoverSpriteName);
        }

        private static Sprite FindSprite(string assetPath, string spriteName)
        {
            Object[] importedAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int index = 0; index < importedAssets.Length; index++)
            {
                Sprite sprite = importedAssets[index] as Sprite;
                if (sprite != null && sprite.name == spriteName)
                    return sprite;
            }

            return null;
        }
    }
}
