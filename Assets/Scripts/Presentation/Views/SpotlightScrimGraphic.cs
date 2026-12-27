using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Darkens its rect except for a round-ended opening, drawn as one mesh. It takes every
    /// tap, but can let those inside the opening through to what is shown there.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SpotlightScrimGraphic : MaskableGraphic, ICanvasRaycastFilter
    {
        private const int Segments = 72;

        private Rect opening;
        private float softness;
        private float spread;
        private bool letsTapsThrough;

        /// <param name="area">In this rect's own space.</param>
        public void Open(Rect area, float edgeSoftness, bool passesTaps)
        {
            opening = area;
            softness = edgeSoftness;
            letsTapsThrough = passesTaps;
            SetVerticesDirty();
        }

        /// <summary>Widens the drawn opening on every side; taps keep to its real size.</summary>
        public void SetSpread(float value)
        {
            spread = value;
            SetVerticesDirty();
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!letsTapsThrough)
                return true;

            return !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                       rectTransform, screenPoint, eventCamera, out Vector2 point) ||
                   !IsInsideOpening(point);
        }

        private bool IsInsideOpening(Vector2 point)
        {
            float radius = Mathf.Min(opening.width, opening.height) * .5f;
            Vector2 fromCenter = point - opening.center;
            var pastStraightPart = new Vector2(
                Mathf.Max(0f, Mathf.Abs(fromCenter.x) - (opening.width * .5f - radius)),
                Mathf.Max(0f, Mathf.Abs(fromCenter.y) - (opening.height * .5f - radius)));
            return pastStraightPart.sqrMagnitude <= radius * radius;
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            Rect screen = rectTransform.rect;
            float radius = Mathf.Min(opening.width, opening.height) * .5f + spread;
            var straightPart = new Vector2(
                opening.width * .5f + spread - radius, opening.height * .5f + spread - radius);
            // Longer than any way from the opening to a corner.
            float farAway = radius + softness + screen.width + screen.height;
            Color32 dark = color;
            var clear = new Color32(dark.r, dark.g, dark.b, 0);
            for (int index = 0; index < Segments; index++)
            {
                float angle = index * 2f * Mathf.PI / Segments;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 arcCenter = opening.center + new Vector2(
                    Mathf.Sign(direction.x) * straightPart.x, Mathf.Sign(direction.y) * straightPart.y);
                vertexHelper.AddVert(arcCenter + direction * radius, clear, Vector2.zero);
                vertexHelper.AddVert(arcCenter + direction * (radius + softness), dark, Vector2.zero);
                vertexHelper.AddVert(arcCenter + direction * farAway, dark, Vector2.zero);

                int current = index * 3;
                int next = (index + 1) % Segments * 3;
                AddBand(vertexHelper, current, next);
                AddBand(vertexHelper, current + 1, next + 1);
            }
        }

        private static void AddBand(VertexHelper vertexHelper, int current, int next)
        {
            vertexHelper.AddTriangle(current, current + 1, next + 1);
            vertexHelper.AddTriangle(current, next + 1, next);
        }
    }
}
