using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityPuzzle.Gameplay.Meta
{
    /// <summary>
    /// Orders the blocks of a picture so that it grows part by part (a wheel, a tower, a door)
    /// instead of row by row. A part is an area of one colour; wide areas are cut into sections
    /// that rise one after the other. The next part is the lowest one that stands on the
    /// ground or touches what is built, and of equally low ones the farthest from the last.
    /// </summary>
    public static class BuildOrder
    {
        /// <summary>Smaller areas are details, such as a door knob, and belong to the area around them.</summary>
        private const int SmallestPart = 4;
        /// <summary>Blocks per row of a section, roughly. Longer rows make the building dull.</summary>
        private const int SectionWidth = 5;
        /// <summary>Areas up to this height, such as grass, spread from their middle instead of rising.</summary>
        private const int BandHeight = 2;
        private const int Empty = -1;

        /// <summary>Returns the index of every visible pixel, in the order they are built.</summary>
        /// <param name="pixels">Rows from the bottom up, each from left to right.</param>
        public static List<int> Resolve(int width, Color32[] pixels)
        {
            var order = new List<int>(pixels.Length);
            List<Part> parts = FindParts(width, pixels);
            int ground = int.MaxValue;
            foreach (Part part in parts)
                ground = Mathf.Min(ground, part.Bottom);
            var isBuilt = new bool[pixels.Length];
            int lastCenter = 0;
            while (parts.Count > 0)
            {
                Part next = TakeNext(
                    parts, isBuilt, width, ground, order.Count > 0 ? lastCenter : (int?)null);
                next.AppendTo(order);
                foreach (int cell in next.Cells)
                    isBuilt[cell] = true;
                lastCenter = next.Center;
            }

            return order;
        }

        private static List<Part> FindParts(int width, Color32[] pixels)
        {
            var keys = new int[pixels.Length];
            for (int cell = 0; cell < pixels.Length; cell++)
            {
                Color32 color = pixels[cell];
                keys[cell] = color.a > 0 ? color.r << 16 | color.g << 8 | color.b : Empty;
            }

            List<List<int>> areas = FindConnected(keys, width);
            MergeDetails(areas, width, pixels);
            for (int index = 0; index < areas.Count; index++)
                MarkSections(new Part(areas[index], width), index * width, keys);

            // A section may fall apart where another area cuts through it.
            var parts = new List<Part>();
            foreach (List<int> cells in FindConnected(keys, width))
                parts.Add(new Part(cells, width));
            return parts;
        }

        /// <summary>Groups neighbouring cells, diagonals included, that share a key.</summary>
        private static List<List<int>> FindConnected(int[] keys, int width)
        {
            var groups = new List<List<int>>();
            var isFound = new bool[keys.Length];
            for (int start = 0; start < keys.Length; start++)
            {
                if (keys[start] == Empty || isFound[start])
                    continue;

                var group = new List<int> { start };
                isFound[start] = true;
                for (int index = 0; index < group.Count; index++)
                {
                    foreach (int neighbor in Neighbors(group[index], width, keys.Length))
                    {
                        if (isFound[neighbor] || keys[neighbor] != keys[start])
                            continue;

                        isFound[neighbor] = true;
                        group.Add(neighbor);
                    }
                }

                groups.Add(group);
            }

            return groups;
        }

        /// <summary>Joins every area that is too small to the neighbour with the closest colour.</summary>
        private static void MergeDetails(List<List<int>> areas, int width, Color32[] pixels)
        {
            var areaOf = new int[pixels.Length];
            Array.Fill(areaOf, Empty);
            var colors = new Color32[areas.Count];
            for (int index = 0; index < areas.Count; index++)
            {
                colors[index] = pixels[areas[index][0]];
                foreach (int cell in areas[index])
                    areaOf[cell] = index;
            }

            while (TryFindMerge(areas, areaOf, colors, width, out int detail, out int target))
            {
                if (areas[target].Count < areas[detail].Count)
                    colors[target] = colors[detail];
                foreach (int cell in areas[detail])
                    areaOf[cell] = target;
                areas[target].AddRange(areas[detail]);
                areas[detail].Clear();
            }

            areas.RemoveAll(area => area.Count == 0);
        }

        private static bool TryFindMerge(
            List<List<int>> areas, int[] areaOf, Color32[] colors, int width, out int detail, out int target)
        {
            detail = Empty;
            target = Empty;
            for (int index = 0; index < areas.Count; index++)
            {
                int size = areas[index].Count;
                if (size == 0 || size >= SmallestPart || detail != Empty && size >= areas[detail].Count)
                    continue;

                int neighbor = FindClosestColor(areas, areaOf, colors, width, index);
                if (neighbor == Empty)
                    continue;

                detail = index;
                target = neighbor;
            }

            return detail != Empty;
        }

        private static int FindClosestColor(
            List<List<int>> areas, int[] areaOf, Color32[] colors, int width, int area)
        {
            int best = Empty;
            int bestDistance = 0;
            foreach (int cell in areas[area])
            {
                foreach (int neighbor in Neighbors(cell, width, areaOf.Length))
                {
                    int other = areaOf[neighbor];
                    if (other == Empty || other == area || other == best)
                        continue;

                    int distance = ColorDistance(colors[area], colors[other]);
                    if (best != Empty && (distance > bestDistance ||
                                          distance == bestDistance && areas[other].Count <= areas[best].Count))
                        continue;

                    best = other;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private static int ColorDistance(Color32 first, Color32 second)
        {
            int red = first.r - second.r;
            int green = first.g - second.g;
            int blue = first.b - second.b;
            return red * red + green * green + blue * blue;
        }

        /// <param name="firstKey">The area may use this key and as many after it as it has columns.</param>
        private static void MarkSections(Part area, int firstKey, int[] keys)
        {
            int sections = area.Height > BandHeight
                ? Mathf.Max(1, Mathf.RoundToInt(area.Width / (float)SectionWidth))
                : 1;
            foreach (int cell in area.Cells)
                keys[cell] = firstKey + (2 * area.ColumnOf(cell) + 1) * sections / (2 * area.Width);
        }

        private static Part TakeNext(
            List<Part> parts, bool[] isBuilt, int width, int ground, int? lastCenter)
        {
            int best = Empty;
            bool bestIsHeld = false;
            for (int index = 0; index < parts.Count; index++)
            {
                bool isHeld = parts[index].Bottom == ground || Touches(parts[index], isBuilt, width);
                if (best != Empty && (bestIsHeld && !isHeld ||
                                      bestIsHeld == isHeld && !IsBefore(parts[index], parts[best], lastCenter)))
                    continue;

                best = index;
                bestIsHeld = isHeld;
            }

            Part next = parts[best];
            parts.RemoveAt(best);
            return next;
        }

        private static bool IsBefore(Part part, Part other, int? lastCenter)
        {
            if (part.Bottom != other.Bottom)
                return part.Bottom < other.Bottom;

            if (lastCenter.HasValue)
            {
                int distance = Mathf.Abs(part.Center - lastCenter.Value);
                int otherDistance = Mathf.Abs(other.Center - lastCenter.Value);
                if (distance != otherDistance)
                    return distance > otherDistance;
            }

            return part.Center < other.Center;
        }

        private static bool Touches(Part part, bool[] isBuilt, int width)
        {
            foreach (int cell in part.Cells)
            {
                foreach (int neighbor in Neighbors(cell, width, isBuilt.Length))
                {
                    if (isBuilt[neighbor])
                        return true;
                }
            }

            return false;
        }

        private static IEnumerable<int> Neighbors(int cell, int width, int cellCount)
        {
            int column = cell % width;
            for (int x = Mathf.Max(0, column - 1); x <= Mathf.Min(width - 1, column + 1); x++)
            {
                for (int neighbor = cell - column + x - width; neighbor <= cell - column + x + width; neighbor += width)
                {
                    if (neighbor != cell && neighbor >= 0 && neighbor < cellCount)
                        yield return neighbor;
                }
            }
        }

        private sealed class Part
        {
            private readonly int pictureWidth;
            private readonly int left;

            public readonly List<int> Cells;
            public readonly int Bottom;
            public readonly int Width;
            public readonly int Height;
            /// <summary>Twice the middle column, so it stays a whole number.</summary>
            public readonly int Center;

            public Part(List<int> cells, int pictureWidth)
            {
                Cells = cells;
                this.pictureWidth = pictureWidth;
                int right = 0;
                int top = 0;
                left = int.MaxValue;
                Bottom = int.MaxValue;
                foreach (int cell in cells)
                {
                    left = Mathf.Min(left, cell % pictureWidth);
                    right = Mathf.Max(right, cell % pictureWidth);
                    Bottom = Mathf.Min(Bottom, cell / pictureWidth);
                    top = Mathf.Max(top, cell / pictureWidth);
                }

                Width = right - left + 1;
                Height = top - Bottom + 1;
                Center = left + right;
            }

            public int ColumnOf(int cell)
            {
                return cell % pictureWidth - left;
            }

            public void AppendTo(List<int> order)
            {
                if (Height <= BandHeight)
                    Cells.Sort(CompareFromTheMiddle);
                else
                    Cells.Sort(CompareBackAndForth);
                order.AddRange(Cells);
            }

            private int CompareFromTheMiddle(int first, int second)
            {
                int firstDistance = Mathf.Abs(2 * (first % pictureWidth) - Center);
                int secondDistance = Mathf.Abs(2 * (second % pictureWidth) - Center);
                return firstDistance != secondDistance
                    ? firstDistance.CompareTo(secondDistance)
                    : first.CompareTo(second);
            }

            private int CompareBackAndForth(int first, int second)
            {
                int row = first / pictureWidth;
                if (row != second / pictureWidth)
                    return first.CompareTo(second);
                return (row - Bottom) % 2 == 0 ? first.CompareTo(second) : second.CompareTo(first);
            }
        }
    }
}
