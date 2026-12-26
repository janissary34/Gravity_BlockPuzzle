using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for the Hammer's and Rocket's block shards and the Rocket's smoke. Referenced
    /// by TweenConfig, which both boosters already receive.
    /// </summary>
    [CreateAssetMenu(fileName = "BoosterVfxConfig", menuName = "Gravity Puzzle/Config/Booster VFX")]
    public sealed class BoosterVfxConfig : ScriptableObject
    {
        [Tooltip("Any childless ParticleSystem prefab; its copies are fully reconfigured from this config.")]
        [SerializeField] private ParticleSystem particleTemplate;

        [Header("Hammer Shards")]
        [SerializeField] private Material shardMaterial;
        [Tooltip("Above pieces and their badges, below the Hammer itself.")]
        [SerializeField] private int shardSortingOrder = 45;
        [Min(0)] [SerializeField] private int shardCount = 16;
        [Tooltip("Shard size as a fraction of the broken cell.")]
        [SerializeField] private Vector2 shardSizeInCells = new Vector2(.1f, .26f);
        [Tooltip("Speed away from the centre of the cell (world units/second).")]
        [SerializeField] private Vector2 shardSpeed = new Vector2(1.6f, 4.6f);
        [Tooltip("Extra upward kick before gravity pulls the shards down.")]
        [Min(0f)] [SerializeField] private float shardUpwardKick = 1.8f;
        [Min(0f)] [SerializeField] private float shardGravity = 1.5f;
        [SerializeField] private Vector2 shardLifetime = new Vector2(.4f, .75f);
        [Tooltip("Random lightening towards white, so the shards do not read as one flat colour.")]
        [Range(0f, 1f)] [SerializeField] private float shardLightenMax = .35f;

        [Header("Rocket Shards (same look as the Hammer's)")]
        [Tooltip("Above the Rocket's smoke, below the Rocket.")]
        [SerializeField] private int rocketShardSortingOrder = 29995;
        [Tooltip("Shards thrown by each cell of the shattered piece.")]
        [Min(0)] [SerializeField] private int rocketShardsPerCell = 10;
        [Tooltip("Most shards alive at once; a very large piece throws fewer per cell.")]
        [Min(1)] [SerializeField] private int rocketShardCapacity = 320;
        [Tooltip("Extra speed away from the point the Rocket hits (world units/second).")]
        [Min(0f)] [SerializeField] private float rocketShardPush = 2.5f;

        [Header("Rocket Smoke")]
        [SerializeField] private Material smokeMaterial;
        [Tooltip("Behind the Rocket and the piece it carries (Rocket sorting order 30000), above the board.")]
        [SerializeField] private int smokeSortingOrder = 29990;
        [Min(1)] [SerializeField] private int smokeCapacity = 240;
        [Tooltip("Distance flown between two puffs (world units).")]
        [Min(.05f)] [SerializeField] private float smokeSpacing = .2f;
        [Tooltip("Puffs thrown at take-off.")]
        [Min(0)] [SerializeField] private int smokeLaunchBurst = 14;
        [SerializeField] private Vector2 smokeSize = new Vector2(.35f, .6f);
        [Tooltip("Size multiplier a puff grows to by the end of its life.")]
        [Min(.1f)] [SerializeField] private float smokeEndScale = 1.8f;
        [SerializeField] private Vector2 smokeLifetime = new Vector2(.45f, .8f);
        [Tooltip("Fastest random drift of a puff (world units/second).")]
        [Min(0f)] [SerializeField] private float smokeDrift = .5f;
        [SerializeField] private Color smokeColor = new Color(.93f, .93f, .97f, .5f);

        public ParticleSystem ParticleTemplate => particleTemplate;
        public Material ShardMaterial => shardMaterial;
        public int ShardSortingOrder => shardSortingOrder;
        public int ShardCount => shardCount;
        public Vector2 ShardSizeInCells => shardSizeInCells;
        public Vector2 ShardSpeed => shardSpeed;
        public float ShardUpwardKick => shardUpwardKick;
        public float ShardGravity => shardGravity;
        public Vector2 ShardLifetime => shardLifetime;
        public float ShardLightenMax => shardLightenMax;
        public int RocketShardSortingOrder => rocketShardSortingOrder;
        public int RocketShardsPerCell => rocketShardsPerCell;
        public int RocketShardCapacity => rocketShardCapacity;
        public float RocketShardPush => rocketShardPush;
        public Material SmokeMaterial => smokeMaterial;
        public int SmokeSortingOrder => smokeSortingOrder;
        public int SmokeCapacity => smokeCapacity;
        public float SmokeSpacing => Mathf.Max(.05f, smokeSpacing);
        public int SmokeLaunchBurst => smokeLaunchBurst;
        public Vector2 SmokeSize => smokeSize;
        public float SmokeEndScale => smokeEndScale;
        public Vector2 SmokeLifetime => smokeLifetime;
        public float SmokeDrift => smokeDrift;
        public Color SmokeColor => smokeColor;
    }
}
