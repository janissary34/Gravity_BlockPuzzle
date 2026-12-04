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
        [Tooltip("Each fire particle picks a random colour from this gradient.")]
        [SerializeField] private Gradient fireColors = CreateDefaultFireColors();
        [Tooltip("Colour a fire particle cools towards by the end of its life.")]
        [SerializeField] private Color emberCoolColor = new Color(.35f, .12f, .08f);
        [Tooltip("Share of debris tinted with the bomb block's own colour (chunks of the block).")]
        [Range(0f, 1f)] [SerializeField] private float blockChunkFraction = .15f;

        [Header("Flash")]
        [Min(0f)] [SerializeField] private float flashSize = 3.2f;
        [Min(.01f)] [SerializeField] private float flashLifetime = .28f;
        [SerializeField] private Color flashColor = new Color(1f, .93f, .7f);

        [Header("Smoke")]
        [Min(0)] [SerializeField] private int smokeCount = 9;
        [SerializeField] private Vector2 smokeSpeed = new Vector2(.4f, 1.4f);
        [SerializeField] private Vector2 smokeSize = new Vector2(.9f, 1.7f);
        [SerializeField] private Vector2 smokeLifetime = new Vector2(.7f, 1.1f);
        [Tooltip("Size multiplier a smoke puff grows to by the end of its life.")]
        [Min(1f)] [SerializeField] private float smokeGrowth = 1.8f;
        [SerializeField] private Color smokeColor = new Color(.22f, .2f, .2f, .7f);
        [Tooltip("Smoke material, ideally a soft round puff. Empty uses the flash material, then the template material.")]
        [SerializeField] private Material smokeMaterial;

        [Header("Camera Shake")]
        [Min(0f)] [SerializeField] private float cameraShakeDuration = .32f;
        [Min(0f)] [SerializeField] private float cameraShakeStrength = .28f;
        [Min(1)] [SerializeField] private int cameraShakeVibrato = 22;
        [Min(0f)] [SerializeField] private float cameraShakeRandomness = 90f;

        [Header("Result")]
        [Tooltip("Seconds after the burst before the fail result is revealed.")]
        [Min(0f)] [SerializeField] private float failResultDelay = .85f;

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
        public Gradient FireColors => fireColors;
        public Color EmberCoolColor => emberCoolColor;
        public float BlockChunkFraction => blockChunkFraction;
        public float FlashSize => flashSize;
        public float FlashLifetime => flashLifetime;
        public Color FlashColor => flashColor;
        public int SmokeCount => smokeCount;
        public Vector2 SmokeSpeed => smokeSpeed;
        public Vector2 SmokeSize => smokeSize;
        public Vector2 SmokeLifetime => smokeLifetime;
        public float SmokeGrowth => smokeGrowth;
        public Color SmokeColor => smokeColor;
        public Material SmokeMaterial => smokeMaterial != null ? smokeMaterial : flashMaterial;
        public float CameraShakeDuration => cameraShakeDuration;
        public float CameraShakeStrength => cameraShakeStrength;
        public int CameraShakeVibrato => cameraShakeVibrato;
        public float CameraShakeRandomness => cameraShakeRandomness;
        public float FailResultDelay => failResultDelay;

        /// <summary>Seconds from expiry until the fail result may be revealed.</summary>
        public float TotalResultDelay => anticipationDuration + failResultDelay;

        private static Gradient CreateDefaultFireColors()
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, .95f, .55f), 0f),
                    new GradientColorKey(new Color(1f, .65f, .12f), .45f),
                    new GradientColorKey(new Color(.95f, .25f, .08f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 1f)
                });
            return gradient;
        }
    }
}
