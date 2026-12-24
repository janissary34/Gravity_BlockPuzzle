using DG.Tweening;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// Every gameplay camera shake goes through here. A shake returns to the
    /// position it started from, so one that starts during another would leave
    /// the camera displaced for good; the running shake is finished first.
    /// </summary>
    public static class CameraShake
    {
        public static void Play(Camera camera, float duration, Vector3 strength, int vibrato, float randomness)
        {
            if (camera == null || duration <= 0f || strength == Vector3.zero)
                return;

            Transform cameraTransform = camera.transform;
            cameraTransform.DOComplete();
            cameraTransform.DOShakePosition(duration, strength, vibrato, randomness, false, true)
                .SetUpdate(true)
                .SetLink(camera.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        public static bool IsPlaying(Camera camera)
        {
            return camera != null && DOTween.IsTweening(camera.transform);
        }
    }
}
