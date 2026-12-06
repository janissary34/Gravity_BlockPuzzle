using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for presentation-only feedback on a held piece: the "held in hand"
    /// lift (slight growth plus a soft drop shadow) and the shake of a rejected drop.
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
        [Min(0f)] [SerializeField] private float rejectShakeAmplitude = .12f;
        [Min(.001f)] [SerializeField] private float rejectShakeDuration = .3f;
        [Tooltip("Full side-to-side swings during the shake. The amplitude fades out linearly.")]
        [Min(1)] [SerializeField] private int rejectShakeCycles = 3;
        [Tooltip("World-space gap (1 = one board cell) between where the pointer was taking the piece and where it dropped that counts as blocked by an obstacle and plays the shake.")]
        [Min(0f)] [SerializeField] private float blockedDragMinDistance = 1f;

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
    }
}
