using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// Tuning for the presentation-only "held in hand" lift of a selected piece:
    /// its visual root grows slightly and a soft drop shadow appears beneath it.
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

        public float LiftedScale => liftedScale;
        public float LiftDuration => liftDuration;
        public Ease LiftEase => liftEase;
        public float DropDuration => dropDuration;
        public Ease DropEase => dropEase;
        public Vector2 ShadowOffset => shadowOffset;
        public Color ShadowColor => shadowColor;
    }
}
