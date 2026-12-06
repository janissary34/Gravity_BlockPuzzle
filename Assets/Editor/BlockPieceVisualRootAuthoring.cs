#if UNITY_EDITOR
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Moves every BlockPiece visual under one "Visual Root" child so
    /// presentation (lift scale, shadow) can transform visuals without touching
    /// the piece root, its body or its collision slots. Safe to run again.
    /// </summary>
    public static class BlockPieceVisualRootAuthoring
    {
        private const string PrefabPath = "Assets/MainPrefabs/BlockPiece.prefab";
        private const string ConfigPath = "Assets/Config/Presentation/PieceHandlingPresentationConfig.asset";
        private const string VisualRootName = "Visual Root";
        private const string PrimaryOutlineName = "Outline Loop 0";
        private const string ShadowRootName = "Lift Shadows";
        private const int ShadowCapacity = 24;

        private static readonly string[] VisualChildNames =
        {
            "Ice Presentation Slots",
            "Ice Counter Presentation",
            "Piece Part Slots",
            "Bomb Counter Presentation",
        };

        [MenuItem("Gravity Puzzle/Refactor/Add BlockPiece Visual Root")]
        private static void AddVisualRoot()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Transform visualRoot = EnsureChild(root.transform, VisualRootName);
                visualRoot.SetSiblingIndex(0);

                for (int index = 0; index < VisualChildNames.Length; index++)
                {
                    Transform child = root.transform.Find(VisualChildNames[index]);
                    if (child != null)
                        child.SetParent(visualRoot, false);
                }

                LineRenderer primaryOutline = MovePrimaryOutline(root, visualRoot);
                MoveOutlineLoops(root.transform, visualRoot);
                SpriteRenderer[] shadows = EnsureShadows(visualRoot);

                PuzzlePiece piece = root.GetComponent<PuzzlePiece>();
                SerializedObject pieceObject = new SerializedObject(piece);
                pieceObject.FindProperty("primaryOutline").objectReferenceValue = primaryOutline;
                pieceObject.ApplyModifiedPropertiesWithoutUndo();

                PieceVisualRootView visualRootView = root.GetComponent<PieceVisualRootView>();
                if (visualRootView == null)
                    visualRootView = root.AddComponent<PieceVisualRootView>();

                SerializedObject visualRootObject = new SerializedObject(visualRootView);
                visualRootObject.FindProperty("config").objectReferenceValue = LoadOrCreateConfig();
                visualRootObject.FindProperty("visualRoot").objectReferenceValue = visualRoot;
                SerializedProperty shadowArray = visualRootObject.FindProperty("shadowRenderers");
                shadowArray.arraySize = shadows.Length;
                for (int index = 0; index < shadows.Length; index++)
                    shadowArray.GetArrayElementAtIndex(index).objectReferenceValue = shadows[index];
                visualRootObject.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[BlockPieceVisualRoot] BlockPiece visuals now live under 'Visual Root'.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Transform EnsureChild(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null)
                return child;

            child = new GameObject(childName).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static LineRenderer MovePrimaryOutline(GameObject root, Transform visualRoot)
        {
            Transform target = EnsureChild(visualRoot, PrimaryOutlineName);
            LineRenderer moved = target.GetComponent<LineRenderer>();
            LineRenderer rootOutline = root.GetComponent<LineRenderer>();
            if (rootOutline != null)
            {
                if (moved == null)
                {
                    ComponentUtility.CopyComponent(rootOutline);
                    ComponentUtility.PasteComponentAsNew(target.gameObject);
                    moved = target.GetComponent<LineRenderer>();
                }

                Object.DestroyImmediate(rootOutline, true);
            }

            return moved;
        }

        private static void MoveOutlineLoops(Transform root, Transform visualRoot)
        {
            for (int index = root.childCount - 1; index >= 0; index--)
            {
                Transform child = root.GetChild(index);
                if (child.name.StartsWith("Outline Loop") && child.GetComponent<LineRenderer>() != null)
                    child.SetParent(visualRoot, false);
            }

            // Loop 0 is the primary contour; the rest follow in numeric order.
            for (int loop = 0; loop < visualRoot.childCount; loop++)
            {
                Transform child = visualRoot.Find("Outline Loop " + loop);
                if (child != null)
                    child.SetAsLastSibling();
            }
        }

        private static SpriteRenderer[] EnsureShadows(Transform visualRoot)
        {
            Transform shadowRoot = EnsureChild(visualRoot, ShadowRootName);
            shadowRoot.SetSiblingIndex(0);
            Material spriteMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
            SpriteRenderer[] shadows = new SpriteRenderer[ShadowCapacity];
            for (int index = 0; index < ShadowCapacity; index++)
            {
                Transform slot = EnsureChild(shadowRoot, "Lift Shadow " + index);
                SpriteRenderer renderer = slot.GetComponent<SpriteRenderer>();
                if (renderer == null)
                    renderer = slot.gameObject.AddComponent<SpriteRenderer>();
                renderer.enabled = false;
                if (spriteMaterial != null)
                    renderer.sharedMaterial = spriteMaterial;
                shadows[index] = renderer;
            }

            return shadows;
        }

        private static PieceHandlingPresentationConfig LoadOrCreateConfig()
        {
            PieceHandlingPresentationConfig config = AssetDatabase.LoadAssetAtPath<PieceHandlingPresentationConfig>(ConfigPath);
            if (config != null)
                return config;

            config = ScriptableObject.CreateInstance<PieceHandlingPresentationConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            AssetDatabase.SaveAssets();
            return config;
        }
    }
}
#endif
