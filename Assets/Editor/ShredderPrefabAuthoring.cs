using TMPro;
using UnityEditor;
using UnityEngine;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;

namespace GravityPuzzle.EditorTools
{
    public static class ShredderPrefabAuthoring
    {
        private const string MainPrefabFolder = "Assets/MainPrefabs";
        private const string FrozenOverlayPrefabPath = MainPrefabFolder + "/FrozenShredderOverlay.prefab";

        [MenuItem("Gravity Puzzle/Refactor/Create And Configure Frozen Shredder Overlay")]
        private static void CreateFrozenShredderOverlayPrefab()
        {
            if (!AssetDatabase.IsValidFolder(MainPrefabFolder))
                AssetDatabase.CreateFolder("Assets", "MainPrefabs");

            ShredderConfig config = AssetDatabase.LoadAssetAtPath<ShredderConfig>("Assets/ShredderConfig.asset");
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(FrozenOverlayPrefabPath);
            if (existing != null)
            {
                AssignFrozenOverlay(config, existing.GetComponent<FrozenShredderOverlayView>());
                Selection.activeObject = existing;
                Debug.Log("[ShredderPrefab] Existing FrozenShredderOverlay.prefab was preserved and assigned to ShredderConfig.");
                return;
            }

            GameObject root = new GameObject("FrozenShredderOverlay");
            try
            {
                GameObject ice = new GameObject("Ice");
                ice.transform.SetParent(root.transform, false);
                SpriteRenderer iceRenderer = ice.AddComponent<SpriteRenderer>();
                iceRenderer.sprite = ResolveDefaultIceSprite();
                iceRenderer.color = new Color(.72f, .9f, 1f, .82f);
                iceRenderer.sortingOrder = 30;
                iceRenderer.enabled = false;

                GameObject counter = new GameObject("Counter");
                counter.transform.SetParent(root.transform, false);
                TextMeshPro counterText = counter.AddComponent<TextMeshPro>();
                PieceVisualConfig visualConfig = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>("Assets/PieceVisualConfig.asset");
                if (visualConfig != null && visualConfig.IceCounterFont != null)
                    counterText.font = visualConfig.IceCounterFont;
                counterText.fontSize = .6f;
                counterText.alignment = TextAlignmentOptions.MidlineGeoAligned;
                counterText.enableWordWrapping = false;
                counterText.text = string.Empty;
                counterText.GetComponent<MeshRenderer>().sortingOrder = 31;
                counterText.enabled = false;

                FrozenShredderOverlayView view = root.AddComponent<FrozenShredderOverlayView>();
                SerializedObject serializedView = new SerializedObject(view);
                serializedView.FindProperty("iceRenderer").objectReferenceValue = iceRenderer;
                serializedView.FindProperty("counterText").objectReferenceValue = counterText;
                serializedView.ApplyModifiedPropertiesWithoutUndo();

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, FrozenOverlayPrefabPath);
                AssignFrozenOverlay(config, prefab.GetComponent<FrozenShredderOverlayView>());
                Selection.activeObject = prefab;
                Debug.Log($"[ShredderPrefab] Created and assigned {FrozenOverlayPrefabPath}. Replace its Ice sprite with final art as needed.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void AssignFrozenOverlay(ShredderConfig config, FrozenShredderOverlayView view)
        {
            if (config == null || view == null)
            {
                Debug.LogWarning("[ShredderPrefab] Assets/ShredderConfig.asset was not found; assign Frozen Shredder Overlay Prefab manually.");
                return;
            }

            SerializedObject serializedConfig = new SerializedObject(config);
            serializedConfig.FindProperty("frozenShredderOverlayPrefab").objectReferenceValue = view;
            serializedConfig.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
        }

        private static Sprite ResolveDefaultIceSprite()
        {
            PieceVisualConfig visualConfig = AssetDatabase.LoadAssetAtPath<PieceVisualConfig>("Assets/PieceVisualConfig.asset");
            if (visualConfig != null && visualConfig.IceOverlaySprite != null)
                return visualConfig.IceOverlaySprite;

            return AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/exec-dced8d92-19b9-4407-ba20-eb6bcd4d5bac.png");
        }
    }
}
