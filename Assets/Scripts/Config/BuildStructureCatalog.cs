using System;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// The structures the player builds from collected blocks, in their order. To add one,
    /// draw a small picture where each pixel is a block, import it readable and
    /// uncompressed, and add it to the end of the list.
    /// </summary>
    [CreateAssetMenu(fileName = "BuildStructureCatalog", menuName = "Gravity Puzzle/Config/Build Structures")]
    public sealed class BuildStructureCatalog : ScriptableObject
    {
        [Serializable]
        private sealed class Structure
        {
            public string displayName = string.Empty;
            [Tooltip("One pixel is one block; transparent pixels stay empty.")]
            public Texture2D picture;
            [Min(0)] public int coinReward = 100;
        }

        [Tooltip("The saved progress points at a place in this list, so add new structures at the end.")]
        [SerializeField] private List<Structure> structures = new List<Structure>();

        public int Count => structures.Count;

        public BuildPlan CreatePlan(int index)
        {
            Structure structure = structures[index];
            return BuildPlan.FromPixels(
                structure.displayName, structure.coinReward, structure.picture.width, structure.picture.GetPixels32());
        }
    }
}
