using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Infrastructure.Services;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>Pops the Hard / Very Hard tag in at level start and sweeps one light across it.</summary>
    public sealed class DifficultyTagEntrance
    {
        private static readonly int ShineSweepId = Shader.PropertyToID("_UIShineSweep");
        // Share of the tag width covered by the moving light.
        private const float BandWidthShare = .22f;

        private readonly GameObject root;
        private readonly RectTransform rect;
        private readonly Image image;
        private readonly TweenConfig config;
        private readonly Vector3 restingScale;
        private readonly Vector3[] corners = new Vector3[4];

        public DifficultyTagEntrance(GameObject root, Image image, TweenConfig config)
        {
            this.root = root;
            this.image = image;
            this.config = config;
            rect = root.transform as RectTransform;
            restingScale = root.transform.localScale;
        }

        public void Play()
        {
            root.transform.localScale = Vector3.zero;
            Sequence sequence = DOTween.Sequence()
                .SetLink(root, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true)
                .AppendInterval(config.DifficultyTagDelay)
                .AppendCallback(SoundFeedbackRuntime.DifficultyTagPopped)
                .Append(root.transform
                    .DOScale(restingScale, config.DifficultyTagPopDuration)
                    .SetEase(config.DifficultyTagPopEase));

            // A tag disabled or interrupted midway must not stay shrunk or lit.
            sequence.OnKill(Restore);

            if (image == null || rect == null || config.DifficultyTagShineMaterial == null)
                return;

            sequence.AppendCallback(BeginShine);
            sequence.Append(DOVirtual
                .Float(0f, 1f, config.DifficultyTagShineDuration, SetShine)
                .SetEase(Ease.InOutSine));
        }

        private void BeginShine()
        {
            SetShine(0f);
            image.material = config.DifficultyTagShineMaterial;
        }

        private void SetShine(float progress)
        {
            rect.GetWorldCorners(corners);
            float left = corners[0].x;
            float width = corners[2].x - left;
            float band = width * BandWidthShare;
            // The band leans by the tag height, so it starts and ends fully outside.
            float overshoot = band + corners[1].y - corners[0].y;
            Shader.SetGlobalVector(ShineSweepId, new Vector4(
                Mathf.Lerp(left - overshoot, left + width + overshoot, progress),
                (corners[0].y + corners[1].y) * .5f,
                Mathf.Max(band, .0001f),
                config.DifficultyTagShineStrength));
        }

        private void Restore()
        {
            if (root != null)
                root.transform.localScale = restingScale;
            if (image != null)
                image.material = null;
        }
    }
}
