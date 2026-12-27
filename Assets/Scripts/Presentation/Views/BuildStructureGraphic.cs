using System.Collections.Generic;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// A structure drawn as one mesh: finished blocks in their colours, the missing ones as
    /// a faint blueprint.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BuildStructureGraphic : MaskableGraphic
    {
        [Tooltip("One grey brick; every block tints it with its own colour.")]
        [SerializeField] private Sprite brickSprite;
        [SerializeField] private Color blueprintColor = new Color(1f, 1f, 1f, .16f);
        [Tooltip("Keeps small structures from filling the whole picture.")]
        [Min(1f)] [SerializeField] private float maxCellSize = 62f;
        [Tooltip("On fits the picture's diagonal, for a round frame.")]
        [SerializeField] private bool isFrameRound;
        [Tooltip("Width of the light that runs over the structure, as a part of the picture.")]
        [Range(.01f, 1f)] [SerializeField] private float shineWidth = .22f;

        private BuildPlan plan;
        private int builtBlocks;
        private float shine;

        public override Texture mainTexture => brickSprite != null ? brickSprite.texture : s_WhiteTexture;

        public Sprite BrickSprite => brickSprite;
        public BuildPlan Plan => plan;
        public int BuiltBlocks => builtBlocks;

        /// <summary>Side of one block in local units.</summary>
        public float CellSize { get; private set; }

        public void Show(BuildPlan structure, int built)
        {
            plan = structure;
            shine = 0f;
            CellSize = ResolveCellSize();
            ShowBuilt(built);
        }

        public void ShowBuilt(int built)
        {
            builtBlocks = Mathf.Clamp(built, 0, plan != null ? plan.Blocks.Count : 0);
            SetVerticesDirty();
        }

        /// <summary>Runs a light over the structure: zero before it enters, one after it left.</summary>
        public void ShowShine(float progress)
        {
            shine = progress;
            SetVerticesDirty();
        }

        /// <summary>Centre of a block in this rect's local space.</summary>
        public Vector2 GetBlockCenter(int blockIndex)
        {
            BuildBlock block = plan.Blocks[blockIndex];
            return rectTransform.rect.center + new Vector2(
                block.X + .5f - plan.Width * .5f, block.Y + .5f - plan.Height * .5f) * CellSize;
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            if (plan != null)
                CellSize = ResolveCellSize();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            if (plan == null || brickSprite == null)
                return;

            Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(brickSprite);
            IReadOnlyList<BuildBlock> blocks = plan.Blocks;
            float half = CellSize * .5f;
            bool shines = shine > 0f && shine < 1f;
            for (int index = 0; index < blocks.Count; index++)
            {
                Color tint = index < builtBlocks ? (Color)blocks[index].Color : blueprintColor;
                if (shines)
                    tint = Color.Lerp(tint, Color.white, ResolveShine(blocks[index]));
                UiQuadMesh.Add(vertexHelper, GetBlockCenter(index), half, tint * color, uv);
            }
        }

        private float ResolveShine(in BuildBlock block)
        {
            float place = (block.X + block.Y) / (float)(plan.Width + plan.Height);
            float light = Mathf.Lerp(-shineWidth, 1f + shineWidth, shine);
            return Mathf.Clamp01(1f - Mathf.Abs(place - light) / shineWidth);
        }

        private float ResolveCellSize()
        {
            Rect area = rectTransform.rect;
            var size = new Vector2(plan.Width, plan.Height);
            float fitting = isFrameRound
                ? Mathf.Min(area.width, area.height) / size.magnitude
                : Mathf.Min(area.width / size.x, area.height / size.y);
            return Mathf.Min(maxCellSize, fitting);
        }
    }
}
