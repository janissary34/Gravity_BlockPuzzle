using System.Collections.Generic;
using GravityPuzzle.Config;
using Solo.MOST_IN_ONE;
using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>
    /// Process-wide presentation adapter. It owns no gameplay state.
    /// Decides which cue plays and when (preference, cooldowns, priority, shredder ticks);
    /// MOST_HapticFeedback is the only device backend.
    /// </summary>
    public static class HapticFeedbackRuntime
    {
        public const string PreferenceKey = "GravityPuzzle.VibrationEnabled";
        public static bool IsVibrationEnabled => PlayerPrefs.GetInt(PreferenceKey, 1) != 0;
        private const int CurveSamples = 8;
        private const float CurveTailIntensityRatio = 0.3f;
        private static readonly HashSet<int> activeShredderFeeds = new HashSet<int>();
        private static readonly Dictionary<(HapticFeedbackConfig.Cue cue, int comboLevel), MOST_HapticFeedback.HapticCurve> curveCache =
            new Dictionary<(HapticFeedbackConfig.Cue, int), MOST_HapticFeedback.HapticCurve>();
        private static int shredderComboCount;
        private static float lastShredderComboTime = float.NegativeInfinity;
        private static HapticFeedbackConfig config;
        private static float lastHapticTime = float.NegativeInfinity;
        private static int lastHapticPriority = int.MinValue;
        private static float lastUiTime = float.NegativeInfinity;
        private static float lastImpactTime = float.NegativeInfinity;
        private static float lastShredderTickTime = float.NegativeInfinity;
        private static float lastShredderCompletionTime = float.NegativeInfinity;
        private static float lastResultTime = float.NegativeInfinity;

        public static void Configure(HapticFeedbackConfig value)
        {
            StopAll();
            curveCache.Clear();
            config = value;
            if (config == null)
                Debug.LogWarning("[Haptics] HapticFeedbackConfig is not assigned on the bootstrap; haptics are disabled.");
        }

        public static void NotifyApplicationPaused(bool paused)
        {
            if (paused)
                StopAll();
        }

        public static void SetPreference(bool enabled)
        {
            PlayerPrefs.SetInt(PreferenceKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            NotifyPreferenceChanged(enabled);
        }

        public static void NotifyPreferenceChanged(bool enabled)
        {
            if (!enabled)
                StopAll();
        }

        public static void PieceSelected() { if (config != null) TryPlay(config.PieceSelected, config.UiPriority, config.UiCooldownMilliseconds, ref lastUiTime); }
        public static void InvalidDrop() { if (config != null) TryPlay(config.InvalidDrop, config.UiPriority, config.InvalidDropCooldownMilliseconds, ref lastUiTime); }
        public static void ValidDrop() { if (config != null) TryPlay(config.ValidDrop, config.UiPriority, config.UiCooldownMilliseconds, ref lastUiTime); }
        public static void HammerImpact(bool bombDefused)
        {
            if (config == null) return;
            TryPlay(bombDefused ? config.BombDefused : config.HammerImpact, config.ImpactPriority, config.ImpactCooldownMilliseconds, ref lastImpactTime);
        }
        public static void RocketImpact() { if (config != null) TryPlay(config.RocketImpact, config.ImpactPriority, config.ImpactCooldownMilliseconds, ref lastImpactTime); }
        public static void FreezeActivated() { if (config != null) TryPlay(config.FreezeActivated, config.ImpactPriority, config.ImpactCooldownMilliseconds, ref lastImpactTime); }
        public static void BombExploded() { if (config != null) TryPlay(config.BombExploded, config.ImpactPriority, config.ImpactCooldownMilliseconds, ref lastImpactTime); }
        public static void LevelCompleted() { if (config != null) TryPlay(config.LevelCompleted, config.ResultPriority, config.ResultCooldownMilliseconds, ref lastResultTime); }
        public static void LevelFailed() { if (config != null) TryPlay(config.LevelFailed, config.ResultPriority, config.ResultCooldownMilliseconds, ref lastResultTime); }

        public static void BeginShredder(int pieceId)
        {
            if (config == null || !config.ShredderTick.Enabled) return;
            activeShredderFeeds.Add(pieceId);
        }

        /// <summary>Called from the shredder's owned feed tick; plays a repeating tick at the configured interval.</summary>
        public static void TickShredder()
        {
            if (activeShredderFeeds.Count == 0 || config == null) return;
            TryPlay(config.ShredderTick, config.ShredderTickPriority, config.ShredderTickIntervalMilliseconds, ref lastShredderTickTime, CurrentShredderComboLevel());
        }

        public static void EndShredder(int pieceId, bool completed)
        {
            activeShredderFeeds.Remove(pieceId);
            if (!completed || config == null) return;

            float now = Time.unscaledTime;
            bool chained = now - lastShredderComboTime <= config.ShredderComboResetMilliseconds / 1000f;
            int level = chained ? shredderComboCount : 0;
            shredderComboCount = level + 1;
            lastShredderComboTime = now;
            TryPlay(config.ShredderPieceCompleted, config.ShredderCompletionPriority, config.ShredderCompletionCooldownMilliseconds, ref lastShredderCompletionTime, Mathf.Min(level, config.ShredderComboMaxLevel));
        }

        // Combo level for the pieces already completed in the current chain; 0 once the chain has gone quiet.
        private static int CurrentShredderComboLevel()
        {
            bool chained = Time.unscaledTime - lastShredderComboTime <= config.ShredderComboResetMilliseconds / 1000f;
            return chained ? Mathf.Min(shredderComboCount, config.ShredderComboMaxLevel) : 0;
        }

        public static void StopAll()
        {
            shredderComboCount = 0;
            lastShredderComboTime = float.NegativeInfinity;
            activeShredderFeeds.Clear();
            MOST_HapticFeedback.Stop();
        }

        private static bool IsEnabled() => config != null && IsVibrationEnabled && !Application.isEditor;

        private static void TryPlay(HapticFeedbackConfig.Cue cue, int priority, int cooldownMilliseconds, ref float lastCueTime, int comboLevel = 0)
        {
            if (!IsEnabled() || !cue.Enabled) return;

            float now = Time.unscaledTime;
            if (now - lastCueTime < cooldownMilliseconds / 1000f) return;

            // Global anti-spam gate: rapid cues collapse into one, but a more important cue
            // (e.g. level result after a drop tick) is never swallowed by a less important one.
            bool withinGlobalInterval = now - lastHapticTime < config.GlobalMinIntervalMilliseconds / 1000f;
            if (withinGlobalInterval && priority <= lastHapticPriority) return;

            lastCueTime = now;
            lastHapticTime = now;
            lastHapticPriority = priority;
            if (cue.UseCurve)
                MOST_HapticFeedback.Generate(GetCurve(cue, comboLevel));
            else
                MOST_HapticFeedback.Generate(cue.Type);
        }

        // Built once per cue and combo level: a hard hit that decays, scaled by the peak intensity.
        private static MOST_HapticFeedback.HapticCurve GetCurve(HapticFeedbackConfig.Cue cue, int comboLevel)
        {
            if (curveCache.TryGetValue((cue, comboLevel), out MOST_HapticFeedback.HapticCurve curve))
                return curve;

            float peak = comboLevel > 0
                ? Mathf.Lerp(cue.CurveIntensity, Mathf.Max(cue.CurveIntensity, config.ShredderComboMaxIntensity), comboLevel / (float)config.ShredderComboMaxLevel)
                : cue.CurveIntensity;
            var intensity = new AnimationCurve(
                new Keyframe(0f, peak),
                new Keyframe(0.35f, peak),
                new Keyframe(1f, peak * CurveTailIntensityRatio));

            curve = new MOST_HapticFeedback.HapticCurve(
                intensity,
                cue.CurveDurationMilliseconds,
                cue.CurveSharpness,
                CurveSamples,
                cue.Type);
            curveCache.Add((cue, comboLevel), curve);
            return curve;
        }
    }
}
