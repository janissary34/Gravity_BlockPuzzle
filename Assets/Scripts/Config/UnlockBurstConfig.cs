using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Presentation tuning for the small particle bursts played when a Lock
    /// opens (metal sparks) and when a rope is cut (rope fibers), and for the
    /// trail behind the flying Key or Scissor.
    /// </summary>
    [CreateAssetMenu(fileName = "UnlockBurstConfig", menuName = "Gravity Puzzle/Config/Unlock Burst")]
    public sealed class UnlockBurstConfig : ScriptableObject
    {
        [Header("Shared")]
        [Tooltip("Any childless ParticleSystem prefab. One copy per effect is prewarmed and fully reconfigured from this config.")]
        [SerializeField] private ParticleSystem particleTemplate;
        [SerializeField] private Material material;
        [Tooltip("Above piece icons and counters.")]
        [SerializeField] private int sortingOrder = 60;
        [Tooltip("Particles that can be alive at once, per effect.")]
        [Min(8)] [SerializeField] private int capacity = 96;

        [Header("Lock Sparks")]
        [Min(0)] [SerializeField] private int sparkCount = 14;
        [SerializeField] private Vector2 sparkSpeed = new Vector2(2f, 4.5f);
        [Tooltip("Spark thickness range (world units).")]
        [SerializeField] private Vector2 sparkSize = new Vector2(.035f, .06f);
        [SerializeField] private Vector2 sparkLifetime = new Vector2(.22f, .42f);
        [Tooltip("Streak length as a multiple of the spark thickness.")]
        [Min(1f)] [SerializeField] private float sparkStretch = 3f;
        [Min(0f)] [SerializeField] private float sparkGravityModifier = .8f;
        [Min(0f)] [SerializeField] private float sparkDrag = 2.5f;
        [Tooltip("Each spark picks a random colour between these two.")]
        [SerializeField] private Color sparkColorA = new Color(1f, .97f, .8f, 1f);
        [SerializeField] private Color sparkColorB = new Color(1f, .72f, .2f, 1f);

        [Header("Rope Fibers")]
        [Tooltip("Fibers emitted per world unit of rope width.")]
        [Min(0f)] [SerializeField] private float fibersPerUnit = 7f;
        [SerializeField] private Vector2 fiberSpeed = new Vector2(.6f, 2f);
        [Tooltip("Fiber strand length range (world units).")]
        [SerializeField] private Vector2 fiberLength = new Vector2(.1f, .2f);
        [Min(.001f)] [SerializeField] private float fiberThickness = .03f;
        [SerializeField] private Vector2 fiberLifetime = new Vector2(.4f, .7f);
        [Tooltip("Highest spin of a falling fiber (degrees/second), in either direction.")]
        [Min(0f)] [SerializeField] private float fiberSpin = 360f;
        [Min(0f)] [SerializeField] private float fiberGravityModifier = .5f;
        [Min(0f)] [SerializeField] private float fiberDrag = 2f;
        [Tooltip("Most a fiber may be lightened towards white from its rope's colour.")]
        [Range(0f, 1f)] [SerializeField] private float fiberLightenMax = .45f;

        [Header("Key and Scissor Flight Trail")]
        [Tooltip("Soft round material of the trail.")]
        [SerializeField] private Material trailMaterial;
        [Tooltip("Distance between trail points (world units).")]
        [Min(.02f)] [SerializeField] private float trailSpacing = .07f;
        [Min(.01f)] [SerializeField] private float trailSize = .3f;
        [Min(.01f)] [SerializeField] private float trailLifetime = .28f;
        [Range(0f, 1f)] [SerializeField] private float trailAlpha = .6f;
        [Tooltip("How far the trail is lightened towards white from the icon's colour.")]
        [Range(0f, 1f)] [SerializeField] private float trailLighten = .35f;

        public ParticleSystem ParticleTemplate => particleTemplate;
        public Material Material => material;
        public int SortingOrder => sortingOrder;
        public int Capacity => capacity;
        public int SparkCount => sparkCount;
        public Vector2 SparkSpeed => sparkSpeed;
        public Vector2 SparkSize => sparkSize;
        public Vector2 SparkLifetime => sparkLifetime;
        public float SparkStretch => sparkStretch;
        public float SparkGravityModifier => sparkGravityModifier;
        public float SparkDrag => sparkDrag;
        public Color SparkColorA => sparkColorA;
        public Color SparkColorB => sparkColorB;
        public float FibersPerUnit => fibersPerUnit;
        public Vector2 FiberSpeed => fiberSpeed;
        public Vector2 FiberLength => fiberLength;
        public float FiberThickness => fiberThickness;
        public Vector2 FiberLifetime => fiberLifetime;
        public float FiberSpin => fiberSpin;
        public float FiberGravityModifier => fiberGravityModifier;
        public float FiberDrag => fiberDrag;
        public float FiberLightenMax => fiberLightenMax;
        public Material TrailMaterial => trailMaterial;
        public float TrailSpacing => Mathf.Max(.02f, trailSpacing);
        public float TrailSize => trailSize;
        public float TrailLifetime => trailLifetime;
        public float TrailAlpha => trailAlpha;
        public float TrailLighten => trailLighten;
    }
}
