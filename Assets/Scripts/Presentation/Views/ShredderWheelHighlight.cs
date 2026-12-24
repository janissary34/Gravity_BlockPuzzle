using System.Collections.Generic;
using DG.Tweening;
using DG.Tweening.Core;
using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Lights up the shredder wheels themselves with a slow breathing glow.
    /// The wheels share one highlight material and one global strength, so a
    /// single tween drives the whole row.
    /// </summary>
    public sealed class ShredderWheelHighlight
    {
        private static readonly int HighlightId = Shader.PropertyToID("_ShredderWheelHighlight");

        private readonly GameObject owner;
        private readonly ShredderConfig config;
        private readonly DOGetter<float> strengthGetter;
        private readonly DOSetter<float> strengthSetter;
        private readonly TweenCallback fadeOutCompleted;
        private Tween tween;
        private float strength;

        public bool IsActive { get; private set; }

        public ShredderWheelHighlight(GameObject owner, ShredderConfig config)
        {
            this.owner = owner;
            this.config = config;
            strengthGetter = () => strength;
            strengthSetter = SetStrength;
            fadeOutCompleted = () => ApplyMaterial(null);
        }

        public void SetActive(bool active)
        {
            if (active == IsActive)
                return;

            IsActive = active;
            tween?.Kill();
            if (!active)
            {
                tween = DOTween.To(strengthGetter, strengthSetter, 0f, config.FinalPieceInviteFadeOutDuration)
                    .SetLink(owner, LinkBehaviour.KillOnDisable)
                    .OnComplete(fadeOutCompleted);
                return;
            }

            SetStrength(0f);
            ApplyMaterial(config.FinalPieceInviteWheelMaterial);
            tween = DOTween.To(strengthGetter, strengthSetter, config.FinalPieceInviteColor.a, config.FinalPieceInvitePulseHalfDuration)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetLink(owner, LinkBehaviour.KillOnDisable);
        }

        private void SetStrength(float value)
        {
            strength = value;
            // Linear because the shader blends in the project's linear colour space.
            Color light = config.FinalPieceInviteColor.linear;
            Shader.SetGlobalVector(HighlightId, new Vector4(light.r, light.g, light.b, value));
        }

        private static void ApplyMaterial(Material material)
        {
            IReadOnlyList<ShredderWheel> wheels = ShredderWheel.ActiveWheels;
            for (int index = 0; index < wheels.Count; index++)
                wheels[index].SetHighlightMaterial(material);
        }
    }
}
