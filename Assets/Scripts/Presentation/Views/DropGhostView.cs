using System.Collections.Generic;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only landing preview for a held piece: faint copies of the
    /// held group's visible sprites at the rest positions the drag controller
    /// projected. It never reads or writes board state. Renderers are cloned
    /// from one template child at scene load and only enabled or disabled after.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DropGhostView : MonoBehaviour
    {
        [SerializeField] private DropGhostPresentationConfig config;
        [Tooltip("Disabled SpriteRenderer child cloned at prewarm.")]
        [SerializeField] private SpriteRenderer template;

        private SpriteRenderer[] renderers = new SpriteRenderer[0];
        private int activeCount;
        private bool warnedCapacity;

        private void Awake()
        {
            Prewarm();
        }

        private void OnDisable()
        {
            Hide();
        }

        /// <summary>
        /// Draws the ghost. <paramref name="pieces"/>[i] is drawn as if its root
        /// stood at <paramref name="rootPositions"/>[i], at its resting pose.
        /// </summary>
        public void Show(IReadOnlyList<PieceLiftView> pieces, IReadOnlyList<Vector2> rootPositions)
        {
            Hide();
            if (config == null || pieces == null || rootPositions == null)
                return;

            int lowestSourceOrder = FindLowestSourceOrder(pieces);
            if (lowestSourceOrder == int.MaxValue)
                return;

            Color tint = config.Tint;
            for (int pieceIndex = 0; pieceIndex < pieces.Count && pieceIndex < rootPositions.Count; pieceIndex++)
            {
                PieceLiftView piece = pieces[pieceIndex];
                if (piece == null)
                    continue;

                IReadOnlyList<SpriteRenderer> sources = piece.SpriteSources;
                float restScale = piece.CurrentScale != 0f ? 1f / piece.CurrentScale : 1f;
                Vector3 root = rootPositions[pieceIndex];
                for (int sourceIndex = 0; sourceIndex < sources.Count; sourceIndex++)
                {
                    SpriteRenderer source = sources[sourceIndex];
                    if (!PieceLiftView.IsVisibleSprite(source))
                        continue;

                    if (activeCount >= renderers.Length)
                    {
                        WarnCapacity();
                        return;
                    }

                    SpriteRenderer ghost = renderers[activeCount++];
                    Transform sourceTransform = source.transform;
                    Transform ghostTransform = ghost.transform;
                    ghostTransform.SetPositionAndRotation(
                        root + piece.RestingOffsetFromRoot(sourceTransform.position),
                        sourceTransform.rotation);
                    ghostTransform.localScale = sourceTransform.lossyScale * restScale;
                    ghost.sprite = source.sprite;
                    ghost.drawMode = source.drawMode;
                    if (source.drawMode != SpriteDrawMode.Simple)
                        ghost.size = source.size;
                    ghost.flipX = source.flipX;
                    ghost.flipY = source.flipY;
                    ghost.color = source.color * tint;
                    ghost.sortingLayerID = source.sortingLayerID;
                    ghost.sortingOrder = Mathf.Min(
                        config.SortingOrder + (source.sortingOrder - lowestSourceOrder),
                        config.MaxSortingOrder);
                    ghost.enabled = true;
                }
            }
        }

        public void Hide()
        {
            for (int index = 0; index < activeCount; index++)
                renderers[index].enabled = false;

            activeCount = 0;
        }

        private static int FindLowestSourceOrder(IReadOnlyList<PieceLiftView> pieces)
        {
            int lowest = int.MaxValue;
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                if (pieces[pieceIndex] == null)
                    continue;

                IReadOnlyList<SpriteRenderer> sources = pieces[pieceIndex].SpriteSources;
                for (int index = 0; index < sources.Count; index++)
                {
                    if (PieceLiftView.IsVisibleSprite(sources[index]))
                        lowest = Mathf.Min(lowest, sources[index].sortingOrder);
                }
            }

            return lowest;
        }

        private void WarnCapacity()
        {
            if (warnedCapacity)
                return;

            warnedCapacity = true;
            Debug.LogWarning(
                $"[DropGhost] '{name}' has {renderers.Length} renderers, fewer than the held group's visible sprites; the ghost is partial. Raise the config capacity.",
                this);
        }

        private void Prewarm()
        {
            if (config == null || template == null)
            {
                Debug.LogWarning($"[DropGhost] '{name}' needs a config and a template SpriteRenderer.", this);
                return;
            }

            int count = config.Capacity;
            renderers = new SpriteRenderer[count];
            template.enabled = false;
            renderers[0] = template;
            for (int index = 1; index < count; index++)
            {
                SpriteRenderer clone = Instantiate(template, transform);
                clone.name = template.name + " " + index;
                renderers[index] = clone;
            }
        }
    }
}
