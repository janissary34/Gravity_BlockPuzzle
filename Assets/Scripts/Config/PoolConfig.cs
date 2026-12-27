using UnityEngine;

namespace GravityPuzzle.Config
{
    [CreateAssetMenu(fileName = "PoolConfig", menuName = "Gravity Puzzle/Config/Pool")]
    public sealed class PoolConfig : ScriptableObject
    {
        [Tooltip("BlockPiece roots prewarmed on top of the level's own pieces. Hammer splits rent these.")]
        [Min(0)] [SerializeField] private int blockPieceSpareCapacity = 10;
        [Min(0)] [SerializeField] private int shredVoxelCapacity = 128;
        [Min(0)] [SerializeField] private int progressVoxelCapacity = 256;
        [Tooltip("Shaders first drawn in the middle of a level. Compiled while the level loads, so their first use does not freeze a frame.")]
        [SerializeField] private ShaderVariantCollection prewarmedShaders;

        [Tooltip("Milliseconds of each frame spent on loading a level behind the loading cover. More loads faster but makes the cover stutter.")]
        [Range(1f, 16f)] [SerializeField] private float loadingMillisecondsPerFrame = 7f;

        [Header("Voxel Presentation Mode")]
        [Tooltip("If true, pieces are composed of subdivided VoxelShards (legacy). If false (default), pieces use clean solid cells with Particle System effects.")]
        [SerializeField] private bool useVoxelShardGrid = true;
        [Range(1, 20)] [SerializeField] private int voxelSubdivisions = 3;

        public int BlockPieceSpareCapacity => blockPieceSpareCapacity;
        public int ShredVoxelCapacity => shredVoxelCapacity;
        public int ProgressVoxelCapacity => progressVoxelCapacity;
        public ShaderVariantCollection PrewarmedShaders => prewarmedShaders;
        public float LoadingSecondsPerFrame => loadingMillisecondsPerFrame * .001f;
        public int VoxelSubdivisions => voxelSubdivisions;
        public bool UseVoxelShardGrid => useVoxelShardGrid;
    }
}
