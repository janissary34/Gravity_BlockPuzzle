using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>Texts and art of the fail panel that depend on how the level was lost. Referenced by TweenConfig.</summary>
    [CreateAssetMenu(fileName = "FailPanelConfig", menuName = "Gravity Puzzle/Config/Fail Panel")]
    public sealed class FailPanelConfig : ScriptableObject
    {
        [Header("Bomb")]
        [SerializeField] private string bombTitle = "Boom!";
        [Tooltip("Replaces the broken clock when a bomb ended the level.")]
        [SerializeField] private Sprite bombSprite;

        [Header("How Close")]
        [Tooltip("At most this many blocks left are shown as a count; otherwise the shredded percentage is shown.")]
        [Min(0)] [SerializeField] private int maxBlocksShownAsCount = 3;
        [SerializeField] private string oneBlockLeftText = "Only 1 block left!";
        [SerializeField] private string blocksLeftFormat = "Only {0} blocks left!";
        [SerializeField] private string percentFormat = "{0}% completed";
        [Tooltip("Below this percentage nothing is shown, since it would only discourage.")]
        [Range(0, 100)] [SerializeField] private int minimumPercentShown = 30;
        [SerializeField] private Color progressColor = new Color(1f, .85f, .25f, 1f);

        public string BombTitle => bombTitle;
        public Sprite BombSprite => bombSprite;
        public Color ProgressColor => progressColor;

        /// <summary>The line that tells how close the player was; null when it should stay hidden.</summary>
        public string FormatProgress(int blocksLeft, bool hasHiddenBlocks, float shreddedFraction)
        {
            if (!hasHiddenBlocks && blocksLeft > 0 && blocksLeft <= maxBlocksShownAsCount)
                return blocksLeft == 1 ? oneBlockLeftText : string.Format(blocksLeftFormat, blocksLeft);

            // A lost level is never shown as complete.
            int percent = Mathf.Clamp(Mathf.FloorToInt(shreddedFraction * 100f), 0, 99);
            return percent >= minimumPercentShown ? string.Format(percentFormat, percent) : null;
        }
    }
}
