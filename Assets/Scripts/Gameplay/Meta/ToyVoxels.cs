using System;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>
    /// A finished toy as solid blocks in space. Only for looking at: building counts the
    /// blocks of the front view, which is the picture of its <see cref="BuildPlan"/>.
    /// </summary>
    public sealed class ToyVoxels
    {
        private readonly Color32[] pixels;

        public int Width { get; }
        public int Height { get; }
        public int Depth { get; }

        private ToyVoxels(int width, int height, int depth, Color32[] pixels)
        {
            Width = width;
            Height = height;
            Depth = depth;
            this.pixels = pixels;
        }

        /// <param name="width">Width of one layer.</param>
        /// <param name="rowLength">Width of the picture that holds every layer from front to back, side by side.</param>
        /// <param name="pixels">Rows from the bottom up, each from left to right.</param>
        public static ToyVoxels FromLayers(string name, int width, int rowLength, Color32[] pixels)
        {
            if (pixels == null)
                throw new ArgumentNullException(nameof(pixels));
            if (width <= 0 || rowLength < width || rowLength % width != 0)
                throw new ArgumentException($"{name}: rows of {rowLength} do not hold layers of {width}.", nameof(rowLength));
            if (pixels.Length == 0 || pixels.Length % rowLength != 0)
                throw new ArgumentException($"{name}: {pixels.Length} pixels do not fill rows of {rowLength}.", nameof(pixels));

            return new ToyVoxels(width, pixels.Length / rowLength, rowLength / width, pixels);
        }

        /// <summary>False for an empty place and for any place outside the toy. The front is z zero.</summary>
        public bool TryGet(int x, int y, int z, out Color32 color)
        {
            bool isInside = x >= 0 && x < Width && y >= 0 && y < Height && z >= 0 && z < Depth;
            color = isInside ? pixels[x + Width * (z + Depth * y)] : default;
            return color.a > 0;
        }
    }
}
