using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Dark vertical gradient behind the shredder wheels: clear at the top,
    /// dark at the bottom. Drawn above pieces, so a piece darkens as it sinks
    /// into the mouth. The sprite is a unit-agnostic gradient stretched to fit.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class ShredderMouthShadeView : MonoBehaviour
    {
        private SpriteRenderer shadeRenderer;

        private void Awake()
        {
            shadeRenderer = GetComponent<SpriteRenderer>();
            shadeRenderer.enabled = false;
        }

        public void Show(float leftX, float rightX, float topY, float bottomY, Color color, int sortingOrder)
        {
            if (shadeRenderer == null || shadeRenderer.sprite == null)
            {
                Debug.LogWarning($"[ShredderMouthShade] '{name}' needs a SpriteRenderer with the gradient sprite.", this);
                return;
            }

            float width = rightX - leftX;
            float height = topY - bottomY;
            if (width <= 0f || height <= 0f)
            {
                shadeRenderer.enabled = false;
                return;
            }

            Vector2 spriteSize = shadeRenderer.sprite.bounds.size;
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.SetPositionAndRotation(
                new Vector3((leftX + rightX) * .5f, (topY + bottomY) * .5f, transform.position.z),
                Quaternion.identity);
            transform.localScale = new Vector3(
                width / (spriteSize.x * parentScale.x),
                height / (spriteSize.y * parentScale.y),
                1f);
            shadeRenderer.color = color;
            shadeRenderer.sortingOrder = sortingOrder;
            shadeRenderer.enabled = true;
        }
    }
}
