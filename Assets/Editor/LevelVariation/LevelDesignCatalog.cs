using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// The design patterns of the hand-made campaign: which board sizes, wall
    /// bands, piece shapes, blocker amounts and reveal areas it uses. A new
    /// level takes every one of them from a different campaign level, so it
    /// follows the house style without following any single level.
    /// Built on the main thread, then read-only.
    /// </summary>
    public sealed class LevelDesignCatalog
    {
        /// <summary>Rarer shapes are one-off experiments, and some have no artwork.</summary>
        private const int MinShapeUses = 5;
        private const int MinPeers = 12;
        private const float SmallestPeer = .6f;
        private const float LargestPeer = 1.6f;

        private readonly List<LevelBlueprint> levels = new List<LevelBlueprint>();
        private readonly List<LevelFingerprint> fingerprints = new List<LevelFingerprint>();
        private readonly Dictionary<string, Color> colorByPalette = new Dictionary<string, Color>();
        private readonly Dictionary<PieceSpecialBlockType, Dictionary<BlockShape, int>> shapeUses =
            new Dictionary<PieceSpecialBlockType, Dictionary<BlockShape, int>>();
        private readonly List<string> palettes = new List<string>();

        public LevelDesignCatalog(IEnumerable<GravityLevelDefinition> campaign)
        {
            if (campaign == null)
                throw new ArgumentNullException(nameof(campaign));

            Dictionary<string, int> paletteUses = new Dictionary<string, int>();
            foreach (GravityLevelDefinition level in campaign)
            {
                if (level == null)
                    continue;

                LevelBlueprint blueprint = LevelBlueprint.FromDefinition(level);
                levels.Add(blueprint);
                fingerprints.Add(new LevelFingerprint(blueprint));
                foreach (BlueprintPiece piece in blueprint.Pieces)
                    CountShape(piece);
                foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
                    CountPalette(piece, paletteUses);
            }

            if (levels.Count == 0)
                throw new ArgumentException("The campaign has no levels to learn from.", nameof(campaign));

            // Colours used on a few pieces only are special effects, not part of the normal palette.
            int total = paletteUses.Values.Sum();
            palettes.AddRange(paletteUses.Where(entry => entry.Value * 50 >= total).Select(entry => entry.Key));
            palettes.Sort(StringComparer.Ordinal);
        }

        public IReadOnlyList<LevelBlueprint> Levels => levels;
        public IReadOnlyList<LevelFingerprint> Fingerprints => fingerprints;
        public IReadOnlyList<string> Palettes => palettes;

        public Color GetColor(string paletteId)
        {
            return colorByPalette.TryGetValue(paletteId, out Color color) ? color : Color.white;
        }

        /// <summary>
        /// Levels that say how big and how full a variation of this source may
        /// be: the same difficulty label and a comparable number of pieces.
        /// </summary>
        public List<LevelBlueprint> GetPeers(LevelBlueprint source)
        {
            List<LevelBlueprint> peers = levels.FindAll(level =>
                level.Name != source.Name && level.Difficulty == source.Difficulty && IsComparable(level, source));
            if (peers.Count < MinPeers)
                peers = levels.FindAll(level => level.Name != source.Name && IsComparable(level, source));
            return peers.Count > 0 ? peers : levels;
        }

        /// <summary>Every campaign level that uses the blocker, the same difficulty label first.</summary>
        public List<LevelBlueprint> GetUsers(LevelBlockers blocker, LevelBlueprint source)
        {
            List<LevelBlueprint> users = levels.FindAll(level => (level.Blockers & blocker) != 0);
            List<LevelBlueprint> sameLabel = users.FindAll(level => level.Difficulty == source.Difficulty);
            if (sameLabel.Count >= 3)
                return sameLabel;
            return users.Count > 0 ? users : new List<LevelBlueprint> { source };
        }

        /// <summary>A shape drawn as often as the campaign uses it for this kind of piece.</summary>
        public BlockShape PickShape(PieceSpecialBlockType type, System.Random random)
        {
            Dictionary<BlockShape, int> uses = shapeUses.TryGetValue(type, out Dictionary<BlockShape, int> known)
                ? known
                : shapeUses[PieceSpecialBlockType.Normal];
            int total = 0;
            foreach (KeyValuePair<BlockShape, int> entry in uses)
                total += IsHouseShape(entry.Key) ? entry.Value : 0;

            int choice = random.Next(Math.Max(1, total));
            foreach (KeyValuePair<BlockShape, int> entry in uses)
            {
                if (!IsHouseShape(entry.Key))
                    continue;
                if (choice < entry.Value)
                    return entry.Key;
                choice -= entry.Value;
            }

            throw new InvalidOperationException($"The campaign has no usable shape for {type}.");
        }

        /// <summary>True when the campaign gives this kind of piece this shape.</summary>
        public bool IsUsedFor(PieceSpecialBlockType type, BlockShape shape)
        {
            return shapeUses.TryGetValue(type, out Dictionary<BlockShape, int> uses) && uses.ContainsKey(shape);
        }

        private bool IsHouseShape(BlockShape shape)
        {
            int uses = 0;
            foreach (Dictionary<BlockShape, int> byShape in shapeUses.Values)
                uses += byShape.TryGetValue(shape, out int count) ? count : 0;
            return uses >= MinShapeUses;
        }

        private static bool IsComparable(LevelBlueprint level, LevelBlueprint source)
        {
            return level.Pieces.Count >= source.Pieces.Count * SmallestPeer &&
                   level.Pieces.Count <= source.Pieces.Count * LargestPeer;
        }

        private void CountShape(BlueprintPiece piece)
        {
            if (!shapeUses.TryGetValue(piece.Type, out Dictionary<BlockShape, int> uses))
                shapeUses.Add(piece.Type, uses = new Dictionary<BlockShape, int>());
            uses.TryGetValue(piece.Shape, out int count);
            uses[piece.Shape] = count + 1;
        }

        private void CountPalette(PieceDefinition piece, Dictionary<string, int> uses)
        {
            if (string.IsNullOrEmpty(piece.paletteId))
                return;

            uses.TryGetValue(piece.paletteId, out int count);
            uses[piece.paletteId] = count + 1;
            if (count == 0)
                colorByPalette.Add(piece.paletteId, piece.color);
        }
    }
}
