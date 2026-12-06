using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for presentation-only piece handling feedback on the piece's
    /// visual root: the "held in hand" lift with its drop shadow, and the
    /// squash a piece plays when it comes to rest on the board.
    /// </summary>
    [CreateAssetMenu(fileName = "PieceHandlingPresentationConfig", menuName = "Gravity Puzzle/Config/Piece Handling Presentation")]
    public sealed class PieceHandlingPresentationConfig : ScriptableObject
    {
        [Header("Lift Scale")]
        [Tooltip("Visual scale of a held piece (1 = no growth).")]
        [Min(1f)] [SerializeField] private float liftedScale = 1.06f;
        [Min(.001f)] [SerializeField] private float liftDuration = .1f;
        [SerializeField] private Ease liftEase = Ease.OutBack;
        [Min(.001f)] [SerializeField] private float dropDuration = .08f;
        [SerializeField] private Ease dropEase = Ease.OutQuad;

        [Header("Lift Shadow")]
        [Tooltip("World-space offset of the drop shadow from the piece.")]
        [SerializeField] private Vector2 shadowOffset = new Vector2(.06f, -.1f);
        [SerializeField] private Color shadowColor = new Color(0f, 0f, 0f, .3f);

        [Header("Landing Squash")]
        [Tooltip("Vertical squash (fraction of height) when a piece settles with no fall speed, e.g. dropped in place.")]
        [Range(0f, .5f)] [SerializeField] private float landingSquashMin = .02f;
        [Tooltip("Vertical squash (fraction of height) at or above Landing Speed For Max Squash.")]
        [Range(0f, .5f)] [SerializeField] private float landingSquashMax = .03f;
        [Tooltip("Arrival speed (world units/second) that produces the maximum squash.")]
        [Min(.001f)] [SerializeField] private float landingSpeedForMaxSquash = 20f;
        [Tooltip("Horizontal widening per unit of vertical squash (0 = none, 1 = equal).")]
        [Range(0f, 1.5f)] [SerializeField] private float landingWidenRatio = .3f;
        [Min(.001f)] [SerializeField] private float landingRecoverDuration = .08f;
        [Tooltip("Ease from full squash back to rest. Keep it non-overshooting (no Elastic/Back) so blocks read as rigid wood.")]
        [SerializeField] private Ease landingRecoverEase = Ease.OutQuad;

        public float LiftedScale => liftedScale;
        public float LiftDuration => liftDuration;
        public Ease LiftEase => liftEase;
        public float DropDuration => dropDuration;
        public Ease DropEase => dropEase;
        public Vector2 ShadowOffset => shadowOffset;
        public Color ShadowColor => shadowColor;
        public float LandingWidenRatio => landingWidenRatio;
        public float LandingRecoverDuration => landingRecoverDuration;
        public Ease LandingRecoverEase => landingRecoverEase;

        /// <summary>Squash amount for a piece that arrived at <paramref name="arrivalSpeed"/>.</summary>
        public float GetLandingSquash(float arrivalSpeed)
        {
            return Mathf.Lerp(
                landingSquashMin,
                landingSquashMax,
                Mathf.Clamp01(arrivalSpeed / landingSpeedForMaxSquash));
        }
    }
}
