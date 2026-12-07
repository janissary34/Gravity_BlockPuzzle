using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for presentation-only feedback drawn by PieceLiftView: the "held in
    /// hand" lift (slight growth plus a soft drop shadow), the shake of a rejected
    /// drop, the landing squash after a long grid fall, and the short white flash of a piece revealed from a Box or Elevator.
    /// </summary>
    [CreateAssetMenu(fileName = "PieceLiftPresentationConfig", menuName = "Gravity Puzzle/Config/Piece Lift Presentation")]
    public sealed class PieceLiftPresentationConfig : ScriptableObject
    {
        [Header("Scale")]
        [Tooltip("Visual scale of a held piece (1 = no growth).")]
        [Min(1f)] [SerializeField] private float liftedScale = 1.06f;
        [Min(.001f)] [SerializeField] private float liftDuration = .1f;
        [SerializeField] private Ease liftEase = Ease.OutBack;
        [Min(.001f)] [SerializeField] private float dropDuration = .08f;
        [SerializeField] private Ease dropEase = Ease.OutQuad;

        [Header("Shadow")]
        [Tooltip("World-space offset of the drop shadow from the piece.")]
        [SerializeField] private Vector2 shadowOffset = new Vector2(.06f, -.1f);
        [SerializeField] private Color shadowColor = new Color(0f, 0f, 0f, .3f);

        [Header("Rejected Drop Shake")]
        [Tooltip("World-space horizontal amplitude of the shake played when a drop is rejected.")]
        [Min(0f)] [SerializeField] private float rejectShakeAmplitude = .06f;
        [Min(.001f)] [SerializeField] private float rejectShakeDuration = .3f;
        [Tooltip("Full side-to-side swings during the shake. The amplitude fades out linearly.")]
        [Min(1)] [SerializeField] private int rejectShakeCycles = 3;
        [Tooltip("World-space pointer travel (1 = one board cell) that makes a drag ending in its start cell count as a blocked attempt and play the shake.")]
        [Min(0f)] [SerializeField] private float blockedDragMinDistance = .5f;

        [Header("Landing Squash")]
        [Tooltip("World distance (1 = one board cell) a grid fall must cover for the landing squash and dust to play.")]
        [Min(0f)] [SerializeField] private float landingMinFallDistance = 1.9f;
        [Tooltip("Peak vertical squash (0.12 = 12% shorter), about the piece's bottom edge.")]
        [Range(0f, .5f)] [SerializeField] private float landingSquashAmount = .1f;
        [Tooltip("Horizontal widening as a fraction of the vertical squash.")]
        [Range(0f, 1.5f)] [SerializeField] private float landingSquashWiden = .5f;
        [Min(.01f)] [SerializeField] private float landingSquashDuration = .24f;

        [Header("Reveal Flash")]
        [Tooltip("Flat-silhouette sprite material (Sprite Solid Flash) drawn over a piece revealed from a Box or Elevator.")]
        [SerializeField] private Material revealFlashMaterial;
        [Tooltip("Flash colour at its start; alpha is the peak strength.")]
        [SerializeField] private Color revealFlashColor = new Color(1f, 1f, 1f, .85f);
        [Min(.01f)] [SerializeField] private float revealFlashDuration = .35f;

        public float LiftedScale => liftedScale;
        public float LiftDuration => liftDuration;
        public Ease LiftEase => liftEase;
        public float DropDuration => dropDuration;
        public Ease DropEase => dropEase;
        public Vector2 ShadowOffset => shadowOffset;
        public Color ShadowColor => shadowColor;
        public float RejectShakeAmplitude => rejectShakeAmplitude;
        public float RejectShakeDuration => rejectShakeDuration;
        public int RejectShakeCycles => rejectShakeCycles;
        public float BlockedDragMinDistance => blockedDragMinDistance;
        public float LandingMinFallDistance => landingMinFallDistance;
        public float LandingSquashAmount => landingSquashAmount;
        public float LandingSquashWiden => landingSquashWiden;
        public float LandingSquashDuration => landingSquashDuration;
        public Material RevealFlashMaterial => revealFlashMaterial;
        public Color RevealFlashColor => revealFlashColor;
        public float RevealFlashDuration => revealFlashDuration;
    }
}
