using System;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// The toys the player builds from collected blocks, in their order. Gravity Puzzle/Art/
    /// Refresh Build Structures fills it from the pictures Tools/toys draws.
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
            [Tooltip("The same toy in space: every layer from front to back, side by side.")]
            public Texture2D solidPicture;
            [Tooltip("The finished toy from the front corner, for the shelves of the toy shop.")]
            public Sprite thumbnail;
            public ToyCategory category;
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

        public ToyCategory GetCategory(int index) => structures[index].category;

        public string GetName(int index) => structures[index].displayName;

        public Sprite GetThumbnail(int index) => structures[index].thumbnail;

        public ToyShelves CreateShelves()
        {
            var categories = new List<ToyCategory>(structures.Count);
            foreach (Structure structure in structures)
                categories.Add(structure.category);
            return new ToyShelves(categories);
        }

        /// <summary>The finished structure to look at from every side.</summary>
        public ToyVoxels CreateSolid(int index)
        {
            Structure structure = structures[index];
            return ToyVoxels.FromLayers(
                structure.displayName, structure.picture.width, structure.solidPicture.width,
                structure.solidPicture.GetPixels32());
        }
    }
}
