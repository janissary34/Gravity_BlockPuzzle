using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Presentation tuning for the ice shards thrown when a frozen block's
    /// counter runs out. Counter steps keep their own smaller crack effect.
    /// </summary>
    [CreateAssetMenu(fileName = "IceShatterConfig", menuName = "Gravity Puzzle/Config/Ice Shatter")]
    public sealed class IceShatterConfig : ScriptableObject
    {
        [Header("Art")]
        [Tooltip("Material whose texture is a sheet of ice shards. Each particle shows one random tile.")]
        [SerializeField] private Material shardMaterial;
        [Tooltip("Columns and rows of the shard sheet.")]
        [SerializeField] private Vector2Int shardSheetTiles = new Vector2Int(4, 2);
        [Tooltip("Above the blocks, below the ice counters (PieceVisualConfig Ice Counter Sorting Order).")]
        [SerializeField] private int sortingOrder = 45;

        [Header("Amount")]
        [Min(1)] [SerializeField] private int shardsPerCell = 6;
        [Tooltip("Shards alive at once, shared by every ice block that breaks together.")]
        [Min(1)] [SerializeField] private int maxShards = 240;

        [Header("Shape")]
        [Tooltip("Smallest and largest shard, as a fraction of one block cell.")]
        [SerializeField] private Vector2 shardSizeInCells = new Vector2(.28f, .58f);
        [Tooltip("Size multiplier a shard shrinks to by the end of its life.")]
        [Range(0f, 1f)] [SerializeField] private float endSizeMultiplier = .45f;

        [Header("Motion")]
        [Tooltip("Speed away from the centre of the broken block.")]
        [SerializeField] private Vector2 outwardSpeed = new Vector2(1.2f, 3.6f);
        [Tooltip("Extra upward kick before gravity pulls the shard down.")]
        [SerializeField] private Vector2 upwardSpeed = new Vector2(1f, 3.4f);
        [Min(0f)] [SerializeField] private float gravityModifier = 1.4f;
        [Tooltip("Fastest tumble in degrees per second; each shard picks its own speed and direction.")]
        [Min(0f)] [SerializeField] private float maxTumbleSpeed = 320f;
        [SerializeField] private Vector2 lifetime = new Vector2(.6f, .95f);
        [Tooltip("Share of its life a shard stays fully visible before it fades.")]
        [Range(0f, 1f)] [SerializeField] private float opaqueLifeFraction = .65f;

        public Material ShardMaterial => shardMaterial;
        public Vector2Int ShardSheetTiles => Vector2Int.Max(Vector2Int.one, shardSheetTiles);
        public int SortingOrder => sortingOrder;
        public int ShardsPerCell => Mathf.Max(1, shardsPerCell);
        public int MaxShards => Mathf.Max(1, maxShards);
        public Vector2 ShardSizeInCells => shardSizeInCells;
        public float EndSizeMultiplier => endSizeMultiplier;
        public Vector2 OutwardSpeed => outwardSpeed;
        public Vector2 UpwardSpeed => upwardSpeed;
        public float GravityModifier => gravityModifier;
        public float MaxTumbleSpeed => maxTumbleSpeed;
        public Vector2 Lifetime => lifetime;
        public float OpaqueLifeFraction => opaqueLifeFraction;
    }
}
