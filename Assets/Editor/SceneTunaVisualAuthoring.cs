#if UNITY_EDITOR
using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    public static class SceneTunaVisualAuthoring
    {
        private const string BoxBackingPath = "Assets/Art/BoxReveal/BoxBacking.png";
        private const string ElevatorDoorRimPath = "Assets/Art/Generated/Elevator_DoorRim.png";
        private const string RevealConfigPath = "Assets/Config/RevealPresentationConfig.asset";

        [MenuItem("Gravity Puzzle/Art/Refresh Box Reveal Preview Slots")]
        public static void RefreshBoxRevealPreviewSlots()
        {
            RevealPresentationConfig config = AssetDatabase.LoadAssetAtPath<RevealPresentationConfig>(RevealConfigPath);
            string prefabPath = config != null && config.boxPrefab != null
                ? AssetDatabase.GetAssetPath(config.boxPrefab)
                : null;
            if (string.IsNullOrEmpty(prefabPath))
            {
                Debug.LogError("[SceneTunaVisualAuthoring] Box preview slots need RevealPresentationConfig.boxPrefab.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                BoxRevealAreaView view = root.GetComponent<BoxRevealAreaView>();
                Transform shutter = root.transform.Find("Shutter");
                Sprite backingSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BoxBackingPath);
                if (view == null || shutter == null || backingSprite == null)
                    throw new System.InvalidOperationException("Box preview slots require the authored Box view, Shutter, and opaque mask sprite.");

                CreateBoxPreviewSlots(
                    shutter,
                    backingSprite,
                    Mathf.Max(1, config.boxPreviewSlotCapacity),
                    out SpriteMask previewMask,
                    out SpriteRenderer[] previewShadowRenderers,
                    out SpriteRenderer[] previewRenderers);
                SerializedObject serializedView = new SerializedObject(view);
                serializedView.FindProperty("previewMask").objectReferenceValue = previewMask;
                SerializedProperty previewShadowProp = serializedView.FindProperty("boxPreviewShadowRenderers");
                previewShadowProp.arraySize = previewShadowRenderers.Length;
                for (int index = 0; index < previewShadowRenderers.Length; index++)
                    previewShadowProp.GetArrayElementAtIndex(index).objectReferenceValue = previewShadowRenderers[index];
                SerializedProperty previewProp = serializedView.FindProperty("boxPreviewRenderers");
                previewProp.arraySize = previewRenderers.Length;
                for (int index = 0; index < previewRenderers.Length; index++)
                    previewProp.GetArrayElementAtIndex(index).objectReferenceValue = previewRenderers[index];
                serializedView.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[SceneTunaVisualAuthoring] Refreshed Box reveal preview slots.");
        }

        private static void CreateBoxPreviewSlots(
            Transform shutter,
            Sprite maskSprite,
            int capacity,
            out SpriteMask previewMask,
            out SpriteRenderer[] previewShadowRenderers,
            out SpriteRenderer[] previewRenderers)
        {
            Transform previewRoot = shutter.Find("Preview Content");
            if (previewRoot == null)
            {
                GameObject previewRootObject = new GameObject("Preview Content");
                previewRootObject.transform.SetParent(shutter, false);
                previewRoot = previewRootObject.transform;
            }

            Transform maskTransform = previewRoot.Find("Aperture Mask");
            if (maskTransform == null)
            {
                GameObject maskObject = new GameObject("Aperture Mask");
                maskObject.transform.SetParent(previewRoot, false);
                maskTransform = maskObject.transform;
            }

            previewMask = maskTransform.GetComponent<SpriteMask>();
            if (previewMask == null)
                previewMask = maskTransform.gameObject.AddComponent<SpriteMask>();
            // Preview content is clipped to the rectangular reveal area, not
            // the rounded shutter artwork. The static outer Tunnel is the only
            // visible frame and remains above these renderers.
            previewMask.sprite = maskSprite;
            previewMask.isCustomRangeActive = true;
            previewMask.backSortingOrder = 196;
            previewMask.frontSortingOrder = 199;

            List<SpriteRenderer> shadowRenderers = new List<SpriteRenderer>(capacity);
            List<SpriteRenderer> renderers = new List<SpriteRenderer>(capacity);
            for (int index = 0; index < capacity; index++)
            {
                Transform shadowSlot = previewRoot.Find($"Preview Shadow Slot {index + 1}");
                if (shadowSlot == null)
                {
                    GameObject shadowSlotObject = new GameObject($"Preview Shadow Slot {index + 1}");
                    shadowSlotObject.transform.SetParent(previewRoot, false);
                    shadowSlot = shadowSlotObject.transform;
                }

                SpriteRenderer shadowRenderer = shadowSlot.GetComponent<SpriteRenderer>();
                if (shadowRenderer == null)
                    shadowRenderer = shadowSlot.gameObject.AddComponent<SpriteRenderer>();
                shadowRenderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                shadowRenderer.sortingOrder = 197;
                shadowRenderer.enabled = true;
                shadowSlot.gameObject.SetActive(false);
                shadowRenderers.Add(shadowRenderer);

                Transform slot = previewRoot.Find($"Preview Slot {index + 1}");
                if (slot == null)
                {
                    GameObject slotObject = new GameObject($"Preview Slot {index + 1}");
                    slotObject.transform.SetParent(previewRoot, false);
                    slot = slotObject.transform;
                }

                SpriteRenderer renderer = slot.GetComponent<SpriteRenderer>();
                if (renderer == null)
                    renderer = slot.gameObject.AddComponent<SpriteRenderer>();
                renderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                renderer.sortingOrder = 198;
                renderer.enabled = true;
                slot.gameObject.SetActive(false);
                renderers.Add(renderer);
            }

            for (int index = previewRoot.childCount - 1; index >= 0; index--)
            {
                Transform child = previewRoot.GetChild(index);
                if (child == maskTransform || IsPreviewSlot(child.name, "Preview Slot ", capacity) ||
                    IsPreviewSlot(child.name, "Preview Shadow Slot ", capacity))
                {
                    continue;
                }

                Object.DestroyImmediate(child.gameObject);
            }

            previewShadowRenderers = shadowRenderers.ToArray();
            previewRenderers = renderers.ToArray();
        }

        private static bool IsPreviewSlot(string objectName, string prefix, int capacity)
        {
            return TryGetPreviewSlotIndex(objectName, prefix, out int index) && index <= capacity;
        }

        private static bool TryGetPreviewSlotIndex(string objectName, string prefix, out int index)
        {
            if (!objectName.StartsWith(prefix))
            {
                index = 0;
                return false;
            }

            return int.TryParse(objectName.Substring(prefix.Length), out index);
        }

        [MenuItem("Gravity Puzzle/Art/Author Elevator Doorway")]
        public static void AuthorElevatorDoorway()
        {
            RevealPresentationConfig config = AssetDatabase.LoadAssetAtPath<RevealPresentationConfig>(RevealConfigPath);
            string prefabPath = config != null && config.elevatorPrefab != null
                ? AssetDatabase.GetAssetPath(config.elevatorPrefab)
                : null;
            Sprite opaqueSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BoxBackingPath);
            if (string.IsNullOrEmpty(prefabPath) || opaqueSprite == null)
            {
                Debug.LogError("[SceneTunaVisualAuthoring] Elevator doorway needs RevealPresentationConfig.elevatorPrefab and the opaque Box backing sprite.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                ElevatorRevealAreaView view = root.GetComponent<ElevatorRevealAreaView>();
                if (view == null)
                    throw new System.InvalidOperationException($"'{prefabPath}' has no ElevatorRevealAreaView.");

                // Removes the retired doorway clip mask from earlier authoring.
                Transform staleMask = view.transform.Find("Door Mask");
                if (staleMask != null)
                    Object.DestroyImmediate(staleMask.gameObject);

                EnsureElevatorDoorwayBackdrop(view, opaqueSprite);
                EnsureElevatorDoorRims(view);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            Sprite rimSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ElevatorDoorRimPath);
            if (rimSprite == null)
                Debug.LogError($"[SceneTunaVisualAuthoring] Elevator door rim sprite is missing at '{ElevatorDoorRimPath}'.");
            SerializedObject serializedConfig = new SerializedObject(config);
            serializedConfig.FindProperty("elevatorDoorRimSprite").objectReferenceValue = rimSprite;
            serializedConfig.FindProperty("elevatorDoorPanelSprite").objectReferenceValue = opaqueSprite;
            serializedConfig.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);

            AssetDatabase.SaveAssets();
            Debug.Log($"[SceneTunaVisualAuthoring] Elevator doorway authored on '{prefabPath}'.");
        }

        /// <summary>
        /// Adds the fixed door-rim renderers. They are root children (not door
        /// children) so the collapsing door panels never scale them.
        /// </summary>
        private static void EnsureElevatorDoorRims(ElevatorRevealAreaView view)
        {
            if (view == null)
                return;

            SerializedObject serializedView = new SerializedObject(view);
            SerializedProperty doorRenderers = serializedView.FindProperty("doorRenderers");
            SerializedProperty rimRenderers = serializedView.FindProperty("doorRimRenderers");
            rimRenderers.arraySize = 2;
            string[] rimNames = { "Left Door Rim", "Right Door Rim" };
            for (int index = 0; index < 2; index++)
            {
                Transform rimTransform = view.transform.Find(rimNames[index]);
                if (rimTransform == null)
                {
                    GameObject rimObject = new GameObject(rimNames[index]);
                    rimObject.transform.SetParent(view.transform, false);
                    rimTransform = rimObject.transform;
                }

                SpriteRenderer rimRenderer = rimTransform.GetComponent<SpriteRenderer>();
                if (rimRenderer == null)
                    rimRenderer = rimTransform.gameObject.AddComponent<SpriteRenderer>();
                rimRenderer.drawMode = SpriteDrawMode.Sliced;

                SpriteRenderer doorRenderer = index < doorRenderers.arraySize
                    ? doorRenderers.GetArrayElementAtIndex(index).objectReferenceValue as SpriteRenderer
                    : null;
                if (doorRenderer != null)
                    rimRenderer.sharedMaterial = doorRenderer.sharedMaterial;

                rimRenderers.GetArrayElementAtIndex(index).objectReferenceValue = rimRenderer;
            }

            serializedView.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Gives the doorway backdrop an opaque sprite so the cabinet's baked
        /// door art is hidden while the real doors slide apart.
        /// </summary>
        private static void EnsureElevatorDoorwayBackdrop(ElevatorRevealAreaView view, Sprite opaqueSprite)
        {
            if (view == null || opaqueSprite == null)
                return;

            SerializedObject serializedView = new SerializedObject(view);
            SpriteRenderer openingRenderer =
                serializedView.FindProperty("openingRenderer").objectReferenceValue as SpriteRenderer;
            if (openingRenderer != null && openingRenderer.sprite == null)
                openingRenderer.sprite = opaqueSprite;
        }
    }
}
#endif
