using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>Look and timing of the tutorial that explains building and lives on Home.</summary>
    [CreateAssetMenu(fileName = "HomeTutorialConfig", menuName = "Gravity Puzzle/Config/Home Tutorial")]
    public sealed class HomeTutorialConfig : ScriptableObject
    {
        [Header("Screen")]
        [Min(.01f)] [SerializeField] private float fadeDuration = .25f;
        [Tooltip("A step that ends on a tap ignores taps this long, so an earlier one cannot skip it.")]
        [Min(0f)] [SerializeField] private float tapDelay = .6f;

        [Header("Spotlight")]
        [Tooltip("Space between the shown object and the dark, in canvas units.")]
        [Min(0f)] [SerializeField] private float spotlightPadding = 20f;
        [Tooltip("Width of the soft edge, in canvas units.")]
        [Min(0f)] [SerializeField] private float spotlightSoftness = 24f;
        [Tooltip("How much wider the opening starts, in canvas units.")]
        [Min(0f)] [SerializeField] private float spotlightSpread = 700f;
        [Min(.01f)] [SerializeField] private float spotlightDuration = .5f;
        [SerializeField] private Ease spotlightEase = Ease.OutCubic;

        [Header("Text")]
        [Min(0f)] [SerializeField] private float textDelay = .15f;
        [Min(.01f)] [SerializeField] private float textPopDuration = .3f;
        [SerializeField] private Ease textPopEase = Ease.OutBack;

        public float FadeDuration => fadeDuration;
        public float TapDelay => tapDelay;
        public float SpotlightPadding => spotlightPadding;
        public float SpotlightSoftness => spotlightSoftness;
        public float SpotlightSpread => spotlightSpread;
        public float SpotlightDuration => spotlightDuration;
        public Ease SpotlightEase => spotlightEase;
        public float TextDelay => textDelay;
        public float TextPopDuration => textPopDuration;
        public Ease TextPopEase => textPopEase;
    }
}
