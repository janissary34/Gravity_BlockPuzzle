using UnityEngine;

namespace GravityPuzzle.Config
{
    /// <summary>
    /// How the Home screen moves while it waits for the player. UiFlowConfig switches it on and off.
    /// </summary>
    [CreateAssetMenu(fileName = "HomeIdleMotionConfig", menuName = "Gravity Puzzle/Config/Home Idle Motion")]
    public sealed class HomeIdleMotionConfig : ScriptableObject
    {
        [Tooltip("The screen stands still this long before anything moves.")]
        [Min(.01f)] [SerializeField] private float startDelay = .5f;

        [Header("Heartbeat")]
        [Tooltip("Extra scale of the play button on the strong beat. The heart has its own.")]
        [Min(0f)] [SerializeField] private float playBeatScale = .045f;
        [Min(0f)] [SerializeField] private float heartBeatScale = .14f;
        [Tooltip("The second beat as a part of the first.")]
        [Range(0f, 1f)] [SerializeField] private float secondBeatStrength = .6f;
        [Tooltip("Time of one beat, up and down.")]
        [Min(.02f)] [SerializeField] private float beatDuration = .3f;
        [Tooltip("Rest between two pairs of beats.")]
        [Min(0f)] [SerializeField] private float beatPause = 1.3f;

        [Header("Breathing Picture")]
        [Min(0f)] [SerializeField] private float breathScale = .035f;
        [Tooltip("Time from small to large.")]
        [Min(.01f)] [SerializeField] private float breathDuration = 1.7f;

        [Header("Floating Side Pictures")]
        [Min(0f)] [SerializeField] private float floatDistance = 9f;
        [Tooltip("Time from the lowest to the highest point.")]
        [Min(.01f)] [SerializeField] private float floatDuration = 1.6f;
        [Tooltip("Each picture starts this much after the one before, so they never move as one.")]
        [Min(0f)] [SerializeField] private float floatStagger = .35f;

        [Header("Wiggle")]
        [Tooltip("The pictures wiggle one after the other with this pause between them.")]
        [Min(0f)] [SerializeField] private float wigglePause = 1.1f;
        [Min(.01f)] [SerializeField] private float wiggleDuration = .8f;
        [Min(0f)] [SerializeField] private float wiggleAngle = 9f;
        [Min(0f)] [SerializeField] private float wiggleScale = .12f;
        [Min(1)] [SerializeField] private int wiggleVibrato = 5;

        [Header("Twinkles")]
        [Tooltip("Time after which the pattern of the twinkling lights repeats.")]
        [Min(.1f)] [SerializeField] private float twinkleCycle = 9f;

        public float StartDelay => startDelay;
        public float PlayBeatScale => playBeatScale;
        public float HeartBeatScale => heartBeatScale;
        public float SecondBeatStrength => secondBeatStrength;
        public float BeatDuration => beatDuration;
        public float BeatPause => beatPause;
        public float BreathScale => breathScale;
        public float BreathDuration => breathDuration;
        public float FloatDistance => floatDistance;
        public float FloatDuration => floatDuration;
        public float FloatStagger => floatStagger;
        public float WigglePause => wigglePause;
        public float WiggleDuration => wiggleDuration;
        public float WiggleAngle => wiggleAngle;
        public float WiggleScale => wiggleScale;
        public int WiggleVibrato => wiggleVibrato;
        public float TwinkleCycle => twinkleCycle;
    }
}
