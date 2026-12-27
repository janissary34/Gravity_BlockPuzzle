using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Sparks that leave the edge of this rect, drawn as one mesh. An overlay canvas does
    /// not draw particle systems. Nothing is drawn while no burst runs.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SparkBurstGraphic : MaskableGraphic
    {
        [SerializeField] private Sprite sparkSprite;
        [Range(1, 200)] [SerializeField] private int sparkCount = 24;
        [Min(0f)] [SerializeField] private float minSize = 14f;
        [Min(0f)] [SerializeField] private float maxSize = 34f;
        [Tooltip("Longest way a spark flies away from the edge.")]
        [Min(0f)] [SerializeField] private float travel = 110f;
        [Tooltip("The same number always gives the same burst.")]
        [SerializeField] private int seed = 1;

        private float progress;
        private DG.Tweening.Core.DOSetter<float> progressSetter;

        public override Texture mainTexture => sparkSprite != null ? sparkSprite.texture : s_WhiteTexture;

        public Tween CreateBurst(float duration)
        {
            progressSetter ??= SetProgress;
            return DOTween.To(progressSetter, 0f, 1f, duration).SetEase(Ease.Linear);
        }

        public void Clear()
        {
            SetProgress(0f);
        }

        private void SetProgress(float value)
        {
            progress = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            if (progress <= 0f || progress >= 1f || sparkSprite == null)
                return;

            Rect area = GetPixelAdjustedRect();
            Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(sparkSprite);
            // Fast start, long drift.
            float flown = 1f - (1f - progress) * (1f - progress) * (1f - progress);
            for (int index = 0; index < sparkCount; index++)
            {
                Vector2 edge = PointOnEdge(area, (index + Noise(index, 0)) / sparkCount);
                Vector2 outward = (edge - area.center).normalized;
                outward = Rotate(outward, (Noise(index, 1) - .5f) * 1.2f);
                Vector2 position = edge + outward * (travel * flown * Mathf.Lerp(.25f, 1f, Noise(index, 2)));
                float life = Mathf.Lerp(.55f, 1f, Noise(index, 3));
                float left = Mathf.Clamp01(1f - progress / life);
                float half = Mathf.Lerp(minSize, maxSize, Noise(index, 4)) * .5f * Mathf.Sqrt(left);
                Color32 vertexColor = color;
                int first = vertexHelper.currentVertCount;
                vertexHelper.AddVert(position + new Vector2(-half, -half), vertexColor, new Vector4(uv.x, uv.y));
                vertexHelper.AddVert(position + new Vector2(-half, half), vertexColor, new Vector4(uv.x, uv.w));
                vertexHelper.AddVert(position + new Vector2(half, half), vertexColor, new Vector4(uv.z, uv.w));
                vertexHelper.AddVert(position + new Vector2(half, -half), vertexColor, new Vector4(uv.z, uv.y));
                vertexHelper.AddTriangle(first, first + 1, first + 2);
                vertexHelper.AddTriangle(first + 2, first + 3, first);
            }
        }

        /// <summary>Zero to one, always the same for one spark and channel.</summary>
        private float Noise(int index, int channel)
        {
            return Mathf.Repeat(Mathf.Sin((seed * 31 + index) * 12.9898f + channel * 78.233f) * 43758.547f, 1f);
        }

        private static Vector2 PointOnEdge(Rect area, float fraction)
        {
            float distance = Mathf.Repeat(fraction, 1f) * 2f * (area.width + area.height);
            if (distance < area.width)
                return new Vector2(area.xMin + distance, area.yMax);
            distance -= area.width;
            if (distance < area.height)
                return new Vector2(area.xMax, area.yMax - distance);
            distance -= area.height;
            return distance < area.width
                ? new Vector2(area.xMax - distance, area.yMin)
                : new Vector2(area.xMin, area.yMin + distance - area.width);
        }

        private static Vector2 Rotate(Vector2 value, float radians)
        {
            float sin = Mathf.Sin(radians);
            float cos = Mathf.Cos(radians);
            return new Vector2(value.x * cos - value.y * sin, value.x * sin + value.y * cos);
        }
    }
}
