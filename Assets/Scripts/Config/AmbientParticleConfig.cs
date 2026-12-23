using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for the faint motes drifting up behind the board. They sort above
    /// the environment backdrop and below the board, so they never cover play.
    /// </summary>
    [CreateAssetMenu(fileName = "AmbientParticleConfig", menuName = "Gravity Puzzle/Config/Ambient Particles")]
    public sealed class AmbientParticleConfig : ScriptableObject
    {
        [Tooltip("Any childless ParticleSystem prefab; its copy is fully reconfigured from this config.")]
        [SerializeField] private ParticleSystem particleTemplate;
        [Tooltip("Soft round material.")]
        [SerializeField] private Material material;
        [Tooltip("Above the environment backdrop (-20..-19), below the board glow and interior (-12..-10).")]
        [SerializeField] private int sortingOrder = -18;
        [Tooltip("Motes alive at the same time.")]
        [Min(1)] [SerializeField] private int count = 28;
        [SerializeField] private Vector2 size = new Vector2(.08f, .26f);
        [SerializeField] private Vector2 lifetime = new Vector2(7f, 11f);
        [Tooltip("Upward drift range (world units/second).")]
        [SerializeField] private Vector2 riseSpeed = new Vector2(.08f, .28f);
        [Tooltip("Highest sideways drift, in either direction (world units/second).")]
        [Min(0f)] [SerializeField] private float sideSpeed = .08f;
        [Tooltip("Alpha is the mote's strongest opacity.")]
        [SerializeField] private Color color = new Color(.72f, .7f, 1f, .22f);

        public ParticleSystem ParticleTemplate => particleTemplate;
        public Material Material => material;
        public int SortingOrder => sortingOrder;
        public int Count => count;
        public Vector2 Size => size;
        public Vector2 Lifetime => lifetime;
        public Vector2 RiseSpeed => riseSpeed;
        public float SideSpeed => sideSpeed;
        public Color Color => color;
    }
}
