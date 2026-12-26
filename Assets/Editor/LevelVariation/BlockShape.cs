using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>The outline of a piece in whole blocks, with its lower-left corner at zero.</summary>
    public sealed class BlockShape : IEquatable<BlockShape>
    {
        private readonly string key;

        private BlockShape(List<Vector2Int> blocks)
        {
            blocks.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            StringBuilder text = new StringBuilder();
            Vector2Int size = Vector2Int.zero;
            foreach (Vector2Int block in blocks)
            {
                text.Append(block.x).Append(',').Append(block.y).Append(' ');
                size = Vector2Int.Max(size, block + Vector2Int.one);
            }

            Blocks = blocks;
            Size = size;
            key = text.ToString();
        }

        public IReadOnlyList<Vector2Int> Blocks { get; }
        public Vector2Int Size { get; }
        public string Name => $"Block {Size.x}x{Size.y}";

        public static BlockShape FromBlocks(IEnumerable<Vector2Int> blocks, out Vector2Int position)
        {
            List<Vector2Int> list = new List<Vector2Int>(blocks);
            if (list.Count == 0)
                throw new ArgumentException("A shape needs at least one block.", nameof(blocks));

            position = list[0];
            foreach (Vector2Int block in list)
                position = Vector2Int.Min(position, block);
            for (int index = 0; index < list.Count; index++)
                list[index] -= position;
            return new BlockShape(list);
        }

        public BlockShape Mirror()
        {
            List<Vector2Int> blocks = new List<Vector2Int>();
            foreach (Vector2Int block in Blocks)
                blocks.Add(new Vector2Int(Size.x - 1 - block.x, block.y));
            return new BlockShape(blocks);
        }

        public bool Equals(BlockShape other)
        {
            return other != null && key == other.key;
        }

        public override bool Equals(object other)
        {
            return Equals(other as BlockShape);
        }

        public override int GetHashCode()
        {
            return key.GetHashCode();
        }

        public override string ToString()
        {
            return key;
        }
    }
}
