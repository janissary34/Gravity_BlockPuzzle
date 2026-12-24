using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for the small dust puff along a piece's bottom edge when it lands
    /// after a long grid fall, and for the camera shake of a heavy one. Which dust falls count is set by
    /// PieceLiftPresentationConfig.LandingMinFallDistance.
    /// </summary>
    [CreateAssetMenu(fileName = "LandingDustConfig", menuName = "Gravity Puzzle/Config/Landing Dust")]
    public sealed class LandingDustConfig : ScriptableObject
    {
        [Tooltip("Particles that can be alive at once across every landing.")]
        [Min(8)] [SerializeField] private int capacity = 160;
        [Tooltip("Puffs emitted per world unit of landing edge width.")]
        [Min(0f)] [SerializeField] private float particlesPerUnit = 5f;
        [Tooltip("Puffs always emitted at each end of the landing edge.")]
        [Min(0)] [SerializeField] private int particlesPerCorner = 2;
        [Tooltip("Puffs emitted per world unit along each side of an opening Box or Elevator.")]
        [Min(0f)] [SerializeField] private float openingParticlesPerUnit = 4f;
        [Min(.01f)] [SerializeField] private float lifetime = .38f;
        [Tooltip("Outward horizontal speed at the edge ends (world units/second).")]
        [Min(0f)] [SerializeField] private float outwardSpeed = 1.4f;
        [Tooltip("Upward speed range (world units/second).")]
        [SerializeField] private Vector2 upwardSpeed = new Vector2(.15f, .5f);
        [Tooltip("How fast puffs slow down after leaving the edge.")]
        [Min(0f)] [SerializeField] private float drag = 4f;
        [SerializeField] private Vector2 size = new Vector2(.08f, .16f);
        [SerializeField] private Color color = new Color(1f, 1f, 1f, .55f);
        [Tooltip("Above the board, below pieces' badges.")]
        [SerializeField] private int sortingOrder = 12;

        [Header("Heavy Landing Shake")]
        [Tooltip("Fewest cells of a landing piece, or of a whole combined block, that shake the camera.")]
        [Min(1)] [SerializeField] private int heavyLandingMinCells = 3;
        [Tooltip("Shortest fall that shakes the camera (world units).")]
        [Min(0f)] [SerializeField] private float heavyLandingMinFallDistance = 4f;
        [Tooltip("Vertical shake strength (world units). 0 turns the shake off.")]
        [Min(0f)] [SerializeField] private float heavyLandingShakeStrength = .05f;
        [Min(0f)] [SerializeField] private float heavyLandingShakeDuration = .14f;
        [Min(1)] [SerializeField] private int heavyLandingShakeVibrato = 14;

        public int HeavyLandingMinCells => heavyLandingMinCells;
        public float HeavyLandingMinFallDistance => heavyLandingMinFallDistance;
        public float HeavyLandingShakeStrength => heavyLandingShakeStrength;
        public float HeavyLandingShakeDuration => heavyLandingShakeDuration;
        public int HeavyLandingShakeVibrato => heavyLandingShakeVibrato;
        public int Capacity => capacity;
        public float ParticlesPerUnit => particlesPerUnit;
        public int ParticlesPerCorner => particlesPerCorner;
        public float OpeningParticlesPerUnit => openingParticlesPerUnit;
        public float Lifetime => lifetime;
        public float OutwardSpeed => outwardSpeed;
        public Vector2 UpwardSpeed => upwardSpeed;
        public float Drag => drag;
        public Vector2 Size => size;
        public Color Color => color;
        public int SortingOrder => sortingOrder;
    }
}
