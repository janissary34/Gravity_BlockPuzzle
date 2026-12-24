#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.EditorTools
{
    /// <summary>
    /// Removes surplus slots from BlockPiece.prefab. Every slot is instantiated
    /// once per pooled piece on every level load, so unused ones are paid for in
    /// load time. Safe to run again: it only removes slots above the limits.
    /// </summary>
    public static class BlockPieceSlotTrimAuthoring
    {
        private const string PrefabPath = "Assets/MainPrefabs/BlockPiece.prefab";

        // The largest campaign piece needs 4 part slots (one per whole block).
        // RuntimePieceFactoryBootstrap reports a level that needs more.
        private const int PartSlotCount = 32;

        // Worst single piece: 64 Bomb shred fragments plus its brick, ice, badge
        // and split slots, about 80.
        private const int PresentationSlotCount = 96;

        [MenuItem("Gravity Puzzle/Refactor/Trim BlockPiece Slots")]
        public static void Trim()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                int removed =
                    TrimChildren(root.transform, "Visual Root/Piece Part Slots", PartSlotCount) +
                    TrimChildren(root.transform, "Piece Part Collision Slots", PartSlotCount) +
                    TrimChildren(root.transform, "Visual Root/Ice Presentation Slots", PresentationSlotCount);
                if (removed > 0)
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);

                Debug.Log($"[BlockPieceSlots] Removed {removed} surplus slots from BlockPiece.prefab.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static int TrimChildren(Transform root, string path, int limit)
        {
            Transform slots = root.Find(path);
            if (slots == null)
            {
                Debug.LogError($"[BlockPieceSlots] BlockPiece.prefab has no '{path}'.");
                return 0;
            }

            int removed = 0;
            for (int index = slots.childCount - 1; index >= limit; index--)
            {
                Object.DestroyImmediate(slots.GetChild(index).gameObject);
                removed++;
            }

            return removed;
        }
    }
}
#endif
