using System;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>How a flat picture becomes a solid toy.</summary>
    public enum ToyForm
    {
        /// <summary>The same picture all the way through, so the back shows it mirrored.</summary>
        Flat,
        /// <summary>The picture turned around its upright middle line, for tops, drums and dolls.</summary>
        Round
    }

    /// <summary>
    /// A structure as solid blocks in space, made from its one picture. The layer in the
    /// middle of a round toy is the picture itself. Building still counts the blocks of the picture only.
    /// </summary>
    public sealed class ToyVoxels
    {
        private readonly Color32[] cells;

        public int Width { get; }
        public int Height { get; }
        public int Depth { get; }

        private ToyVoxels(int width, int height, int depth)
        {
            Width = width;
            Height = height;
            Depth = depth;
            cells = new Color32[width * height * depth];
        }

        /// <param name="thickness">Blocks from front to back of a flat toy; a round one is as deep as it is wide.</param>
        public static ToyVoxels Create(BuildPlan plan, ToyForm form, int thickness)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (form == ToyForm.Flat && thickness < 1)
                throw new ArgumentOutOfRangeException(nameof(thickness), thickness, $"{plan.Name} needs at least one layer.");

            var picture = new ToyVoxels(plan.Width, plan.Height, 1);
            foreach (BuildBlock block in plan.Blocks)
                picture.cells[picture.IndexOf(block.X, block.Y, 0)] = block.Color;

            var toy = new ToyVoxels(plan.Width, plan.Height, form == ToyForm.Round ? plan.Width : thickness);
            for (int z = 0; z < toy.Depth; z++)
            {
                for (int x = 0; x < toy.Width; x++)
                {
                    int column = form == ToyForm.Round ? ResolveRoundColumn(x, z, toy.Width) : x;
                    for (int y = 0; y < toy.Height; y++)
                    {
                        if (picture.TryGet(column, y, 0, out Color32 color))
                            toy.cells[toy.IndexOf(x, y, z)] = color;
                    }
                }
            }

            return toy;
        }

        /// <summary>False for an empty place and for any place outside the toy.</summary>
        public bool TryGet(int x, int y, int z, out Color32 color)
        {
            bool isInside = x >= 0 && x < Width && y >= 0 && y < Height && z >= 0 && z < Depth;
            color = isInside ? cells[IndexOf(x, y, z)] : default;
            return color.a > 0;
        }

        /// <summary>The picture's column as far from the middle as this place, on the same side.</summary>
        private static int ResolveRoundColumn(int x, int z, int width)
        {
            float middle = (width - 1) * .5f;
            float distance = Mathf.Sqrt((x - middle) * (x - middle) + (z - middle) * (z - middle));
            return Mathf.FloorToInt((x < middle ? middle - distance : middle + distance) + .5f);
        }

        private int IndexOf(int x, int y, int z)
        {
            return x + Width * (y + Height * z);
        }
    }
}
