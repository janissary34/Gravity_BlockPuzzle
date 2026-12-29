using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Small lights that glow up, drift and fade inside this rect, drawn as one mesh. Nothing
    /// is drawn while no cycle runs.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TwinkleGraphic : MaskableGraphic
    {
        [SerializeField] private Sprite lightSprite;
        [Range(1, 100)] [SerializeField] private int lightCount = 34;
        [Min(0f)] [SerializeField] private float minSize = 34f;
        [Min(0f)] [SerializeField] private float maxSize = 92f;
        [Tooltip("How far a light rises while it is visible.")]
        [Min(0f)] [SerializeField] private float rise = 60f;
        [Tooltip("Part of the cycle one light is visible.")]
        [Range(.05f, 1f)] [SerializeField] private float visiblePart = .3f;

        private float progress;
        private bool isRunning;
        private DG.Tweening.Core.DOSetter<float> progressSetter;

        public override Texture mainTexture => lightSprite != null ? lightSprite.texture : s_WhiteTexture;

        /// <summary>One pass of the pattern. Its end meets its start, so it can loop.</summary>
        public Tween CreateCycle(float duration)
        {
            progressSetter ??= SetProgress;
            return DOTween.To(progressSetter, 0f, 1f, duration).SetEase(Ease.Linear);
        }

        public void Clear()
        {
            isRunning = false;
            SetVerticesDirty();
        }

        private void SetProgress(float value)
        {
            isRunning = true;
            progress = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            if (!isRunning || lightSprite == null)
                return;

            Rect area = GetPixelAdjustedRect();
            Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(lightSprite);
            for (int index = 0; index < lightCount; index++)
            {
                float age = Mathf.Repeat(progress - (float)index / lightCount, 1f) / visiblePart;
                if (age >= 1f)
                    continue;

                float glow = Mathf.Sin(age * Mathf.PI);
                var position = new Vector2(
                    Mathf.Lerp(area.xMin, area.xMax, Noise(index, 0)),
                    Mathf.Lerp(area.yMin, area.yMax, Noise(index, 1)) + rise * age);
                float half = Mathf.Lerp(minSize, maxSize, Noise(index, 2)) * .5f * glow;
                Color light = color;
                light.a *= glow;
                UiQuadMesh.Add(vertexHelper, position, half, light, uv);
            }
        }

        /// <summary>Zero to one, always the same for one light and channel.</summary>
        private static float Noise(int index, int channel)
        {
            return Mathf.Repeat(Mathf.Sin((index + 1) * 12.9898f + channel * 78.233f) * 43758.547f, 1f);
        }
    }
}
