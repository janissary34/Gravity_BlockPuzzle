using System;
using DG.Tweening;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>Names, camera feel and timing of the toy shop and of the celebration of a full shelf.</summary>
    [CreateAssetMenu(fileName = "ToyShopConfig", menuName = "Gravity Puzzle/Config/Toy Shop")]
    public sealed class ToyShopConfig : ScriptableObject
    {
        [Header("Shelves")]
        [Tooltip("In the order of ToyCategory.")]
        [SerializeField] private string[] categoryNames = { "Classic Toys", "Vehicles", "Music", "Space" };
        [Tooltip("Tint of a toy that is not built yet. Its picture is multiplied, so black leaves only the outline.")]
        [SerializeField] private Color silhouetteColor = new Color(0f, 0f, 0f, .55f);
        [Tooltip("Degrees a silhouette rocks when it is tapped.")]
        [Min(0f)] [SerializeField] private float refuseAngle = 9f;
        [Min(.01f)] [SerializeField] private float refuseDuration = .35f;

        [Header("Look At A Toy")]
        [Tooltip("Degrees the toy turns when the finger crosses the whole screen width.")]
        [Min(1f)] [SerializeField] private float degreesPerScreenWidth = 300f;
        [SerializeField] private float startYaw = 28f;
        [Tooltip("How far the toy is seen from above at first.")]
        [SerializeField] private float startPitch = 14f;
        [SerializeField] private float lowestPitch = -35f;
        [SerializeField] private float highestPitch = 80f;
        [Tooltip("Degrees per second the toy turns by itself.")]
        [SerializeField] private float idleSpin = 24f;
        [Tooltip("The toy turns by itself again this long after it was let go.")]
        [Min(0f)] [SerializeField] private float idleSpinDelay = 2.5f;
        [Tooltip("Seconds until a flicked toy has lost about two thirds of its speed.")]
        [Min(.01f)] [SerializeField] private float flickFade = .35f;
        [Min(.1f)] [SerializeField] private float smallestZoom = .8f;
        [Min(.1f)] [SerializeField] private float largestZoom = 2.6f;
        [Tooltip("Zoom of one step of a mouse wheel.")]
        [Min(0f)] [SerializeField] private float wheelZoom = .12f;
        [Tooltip("Part of the screen height the toy may fill at normal zoom, however it is turned.")]
        [Range(.1f, 1f)] [SerializeField] private float heightFill = .43f;

        [Header("Motion")]
        [Min(.01f)] [SerializeField] private float popDuration = .3f;
        [SerializeField] private Ease popEase = Ease.OutBack;
        [Min(.01f)] [SerializeField] private float fadeDuration = .2f;

        [Header("Full Shelf")]
        [Tooltip("Delay between the title, the toys, the next shelf and the button.")]
        [Min(0f)] [SerializeField] private float celebrationStagger = .3f;
        [Tooltip("Delay between two toys of the full shelf.")]
        [Min(0f)] [SerializeField] private float toyStagger = .07f;
        [Min(.01f)] [SerializeField] private float sparkDuration = 1.1f;

        public Color SilhouetteColor => silhouetteColor;
        public float RefuseAngle => refuseAngle;
        public float RefuseDuration => refuseDuration;
        public float DegreesPerScreenWidth => degreesPerScreenWidth;
        public float StartYaw => startYaw;
        public float StartPitch => startPitch;
        public float LowestPitch => lowestPitch;
        public float HighestPitch => Mathf.Max(lowestPitch, highestPitch);
        public float IdleSpin => idleSpin;
        public float IdleSpinDelay => idleSpinDelay;
        public float FlickFade => flickFade;
        public float SmallestZoom => smallestZoom;
        public float LargestZoom => Mathf.Max(smallestZoom, largestZoom);
        public float WheelZoom => wheelZoom;
        public float HeightFill => heightFill;
        public float PopDuration => popDuration;
        public Ease PopEase => popEase;
        public float FadeDuration => fadeDuration;
        public float CelebrationStagger => celebrationStagger;
        public float ToyStagger => toyStagger;
        public float SparkDuration => sparkDuration;

        public string GetName(ToyCategory category)
        {
            int index = (int)category;
            if (index >= 0 && index < categoryNames.Length)
                return categoryNames[index];

            Debug.LogWarning($"[ToyShop] The category {category} has no name in {name}.", this);
            return Enum.GetName(typeof(ToyCategory), category);
        }
    }
}
