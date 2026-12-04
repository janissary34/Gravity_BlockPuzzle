using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Presentation tuning for a Bomb block whose countdown expired. The board
    /// fails immediately; these values only shape the explosion and how long
    /// the fail result waits before it is revealed.
    /// </summary>
    [CreateAssetMenu(fileName = "BombExplosionConfig", menuName = "Gravity Puzzle/Config/Bomb Explosion")]
    public sealed class BombExplosionConfig : ScriptableObject
    {
        [Header("Particles")]
        [Tooltip("Any ParticleSystem prefab. Two instances are prewarmed (debris + flash) and fully reconfigured from these values.")]
        [SerializeField] private ParticleSystem particleTemplate;
        [Tooltip("Debris material. Empty keeps the template material.")]
        [SerializeField] private Material debrisMaterial;
        [Tooltip("Flash material, ideally a soft round glow. Empty keeps the template material.")]
        [SerializeField] private Material flashMaterial;
        [SerializeField] private int sortingOrder = 60;

        [Header("Anticipation")]
        [Tooltip("Uniform scale multiplier the bomb swells to before it bursts.")]
        [Min(1f)] [SerializeField] private float anticipationScale = 1.18f;
        [Min(0f)] [SerializeField] private float anticipationDuration = .14f;
        [SerializeField] private Ease anticipationEase = Ease.OutQuad;

        [Header("Debris")]
        [Min(1)] [SerializeField] private int debrisCount = 40;
        [SerializeField] private Vector2 debrisSpeed = new Vector2(3f, 8f);
        [SerializeField] private Vector2 debrisSize = new Vector2(.08f, .22f);
        [SerializeField] private Vector2 debrisLifetime = new Vector2(.45f, .8f);
        [Min(0f)] [SerializeField] private float debrisGravityModifier = 1.4f;
        [Tooltip("Air drag that slows debris after the initial burst.")]
        [Min(0f)] [SerializeField] private float debrisDrag = 2.5f;
        [Tooltip("Share of debris tinted with the spark colour instead of the block colour.")]
        [Range(0f, 1f)] [SerializeField] private float sparkFraction = .4f;
        [SerializeField] private Color sparkColor = new Color(1f, .72f, .2f);

        [Header("Flash")]
        [Min(0f)] [SerializeField] private float flashSize = 3.2f;
        [Min(.01f)] [SerializeField] private float flashLifetime = .28f;
        [SerializeField] private Color flashColor = new Color(1f, .93f, .7f);

        [Header("Camera Shake")]
        [Min(0f)] [SerializeField] private float cameraShakeDuration = .32f;
        [Min(0f)] [SerializeField] private float cameraShakeStrength = .28f;
        [Min(1)] [SerializeField] private int cameraShakeVibrato = 22;
        [Min(0f)] [SerializeField] private float cameraShakeRandomness = 90f;

        [Header("Result")]
        [Tooltip("Seconds after the burst before the fail result is revealed.")]
        [Min(0f)] [SerializeField] private float failResultDelay = .85f;

        public ParticleSystem ParticleTemplate => particleTemplate;
        public Material DebrisMaterial => debrisMaterial;
        public Material FlashMaterial => flashMaterial;
        public int SortingOrder => sortingOrder;
        public float AnticipationScale => anticipationScale;
        public float AnticipationDuration => anticipationDuration;
        public Ease AnticipationEase => anticipationEase;
        public int DebrisCount => debrisCount;
        public Vector2 DebrisSpeed => debrisSpeed;
        public Vector2 DebrisSize => debrisSize;
        public Vector2 DebrisLifetime => debrisLifetime;
        public float DebrisGravityModifier => debrisGravityModifier;
        public float DebrisDrag => debrisDrag;
        public float SparkFraction => sparkFraction;
        public Color SparkColor => sparkColor;
        public float FlashSize => flashSize;
        public float FlashLifetime => flashLifetime;
        public Color FlashColor => flashColor;
        public float CameraShakeDuration => cameraShakeDuration;
        public float CameraShakeStrength => cameraShakeStrength;
        public int CameraShakeVibrato => cameraShakeVibrato;
        public float CameraShakeRandomness => cameraShakeRandomness;
        public float FailResultDelay => failResultDelay;

        /// <summary>Seconds from expiry until the fail result may be revealed.</summary>
        public float TotalResultDelay => anticipationDuration + failResultDelay;
    }
}
