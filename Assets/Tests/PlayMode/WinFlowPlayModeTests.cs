#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// The celebration must always lead to the reward screen exactly once, the reward
    /// screen must end up showing what the receipt says, and one win must be claimable
    /// once, however fast the player taps.
    /// </summary>
    public sealed class WinFlowPlayModeTests
    {
        private const string PrefabPath = "Assets/MainPrefabs/UI/WinFlow.prefab";
        private const string ConfigPath = "Assets/Config/Presentation/UiFlowConfig.asset";
        private const string SoundConfigPath = "Assets/Config/Presentation/SoundFeedbackConfig.asset";
        private const float EntranceSeconds = 2f;
        // Shorter than the time all fireworks would need without the skip.
        private const float LongestBurstSeconds = 1.2f;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly string[] LogoCues = { "logoPartClips", "logoLetterClips" };
        private static readonly Type ReceiptType =
            Type.GetType("GravityPuzzle.Gameplay.Meta.LevelRewardReceipt, Assembly-CSharp", true);
        private static readonly Type ChestType =
            Type.GetType("GravityPuzzle.Gameplay.Meta.LevelChestReward, Assembly-CSharp", true);
        private static readonly Type StreakType =
            Type.GetType("GravityPuzzle.Gameplay.Meta.WinStreakResult, Assembly-CSharp", true);

        private GameObject canvas;
        private MonoBehaviour flow;
        private MonoBehaviour rewardView;
        private MonoBehaviour celebrationView;
        private bool savedShowCelebration;
        private int claims;
        private int rewardsOpened;

        [SetUp]
        public void SetUp()
        {
            canvas = new GameObject("Canvas", typeof(Canvas));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject instance = Object.Instantiate(prefab, canvas.transform);
            flow = (MonoBehaviour)instance.GetComponent("WinFlowController");
            rewardView = (MonoBehaviour)instance.GetComponentInChildren(
                Type.GetType("GravityPuzzle.Presentation.Views.WinRewardView, Assembly-CSharp", true));
            celebrationView = (MonoBehaviour)instance.GetComponentInChildren(
                Type.GetType("GravityPuzzle.Presentation.Views.WinCelebrationView, Assembly-CSharp", true));
            // Changed in memory only; the asset on disk keeps its value.
            savedShowCelebration = Config<bool>("showCelebration");
            ShowCelebration(false);
            claims = 0;
            rewardsOpened = 0;
            flow.GetType().GetEvent("RewardOpened").AddEventHandler(flow, (Action)(() => rewardsOpened++));
            flow.GetType().GetEvent("ClaimRequested").AddEventHandler(flow, (Action)(() => claims++));
        }

        [TearDown]
        public void TearDown()
        {
            ShowCelebration(savedShowCelebration);
            Object.Destroy(canvas);
        }

        [UnityTest]
        public IEnumerator Celebration_PlaysAlone_ThenOpensTheRewardOnTime()
        {
            ShowCelebration(true);
            Open(streakBefore: 2, streakAfter: 3, offersDouble: true);
            yield return new WaitForSecondsRealtime(Config<float>("fireworksDelay") + .5f);

            Assert.That(rewardView.gameObject.activeSelf, Is.False, "The rewards opened during the celebration.");
            Assert.That(Celebration<GameObject>("finishedLogo").activeInHierarchy, Is.True, "The logo did not come together.");
            Assert.That(Celebration<ParticleSystem[]>("fireworks")[0].particleCount, Is.GreaterThan(0), "No fireworks.");
            Assert.That(rewardsOpened, Is.Zero);

            yield return new WaitForSecondsRealtime(Config<float>("celebrationDuration"));
            Assert.That(rewardsOpened, Is.EqualTo(1));
            Assert.That(rewardView.gameObject.activeInHierarchy, Is.True);
            Assert.That(Celebration<RectTransform>("emblem").gameObject.activeSelf, Is.False, "The logo stayed over the rewards.");
        }

        [UnityTest]
        public IEnumerator Fireworks_AreHeardFromTheFirstBurst_UntilTheCelebrationIsSkipped()
        {
            AudioSource source = ListenOnlyTo("fireworkBurstClips");
            try
            {
                ShowCelebration(true);
                Open(streakBefore: 0, streakAfter: 1, offersDouble: false);
                ParticleSystem first = Celebration<ParticleSystem[]>("fireworks")[0];
                float deadline = Time.realtimeSinceStartup + Config<float>("celebrationDuration");
                while (!first.isPlaying && Time.realtimeSinceStartup < deadline)
                {
                    Assert.That(source.isPlaying, Is.False, "A burst was heard before the first firework.");
                    yield return null;
                }

                Assert.That(first.isPlaying, Is.True, "No fireworks.");
                Assert.That(source.isPlaying, Is.True, "The first firework is silent.");

                Tap();
                yield return new WaitForSecondsRealtime(LongestBurstSeconds);
                Assert.That(source.isPlaying, Is.False, "Bursts went on after the celebration was skipped.");
            }
            finally
            {
                CallSound("Release", source);
            }
        }

        [UnityTest]
        public IEnumerator LogoPops_AreHeardBeforeTheFireworks(
            [ValueSource(nameof(LogoCues))] string clipsField)
        {
            AudioSource source = ListenOnlyTo(clipsField);
            try
            {
                ShowCelebration(true);
                Open(streakBefore: 0, streakAfter: 1, offersDouble: false);
                Assert.That(source.isPlaying, Is.False, "The cue came before its pop.");

                float deadline = Time.realtimeSinceStartup + Config<float>("fireworksDelay");
                while (!source.isPlaying && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(source.isPlaying, Is.True, "The logo pops in silently.");
            }
            finally
            {
                CallSound("Release", source);
            }
        }

        [UnityTest]
        public IEnumerator DoubledCoins_AreHeard()
        {
            AudioSource source = ListenOnlyTo("coinsDoubledClips");
            try
            {
                Open(streakBefore: 0, streakAfter: 1, offersDouble: true);
                yield return null;
                Assert.That(source.isPlaying, Is.False);

                flow.GetType().GetMethod("ShowDoubledCoins").Invoke(flow, new object[] { 80 });
                Assert.That(source.isPlaying, Is.True);
            }
            finally
            {
                CallSound("Release", source);
            }
        }

        [UnityTest]
        public IEnumerator Tap_SkipsTheCelebrationOnce_ButNotInItsFirstMoment()
        {
            ShowCelebration(true);
            Open(streakBefore: 0, streakAfter: 1, offersDouble: false);
            Tap();
            Assert.That(rewardsOpened, Is.Zero, "The last move of the level must not skip the celebration.");

            yield return new WaitForSecondsRealtime(Config<float>("celebrationSkipDelay") + .1f);
            Tap();
            Tap();
            Assert.That(rewardsOpened, Is.EqualTo(1));
            Assert.That(rewardView.gameObject.activeInHierarchy, Is.True);

            yield return new WaitForSecondsRealtime(Config<float>("celebrationDuration"));
            Assert.That(rewardsOpened, Is.EqualTo(1), "The timer opened the rewards again.");
        }

        [UnityTest]
        public IEnumerator RewardScreen_EndsUpShowingTheReceipt()
        {
            Open(streakBefore: 2, streakAfter: 3, offersDouble: true);
            yield return new WaitForSecondsRealtime(EntranceSeconds);

            Assert.That(Text("levelText"), Is.EqualTo("Level 16 Completed"));
            Assert.That(Text("coinAmountText"), Is.EqualTo("40"));
            Assert.That(Text("blockAmountText"), Is.EqualTo("78"));
            Assert.That(Text("piggyBankAmountText"), Is.EqualTo("1350"));
            Assert.That(FilledSteps(), Is.EqualTo(3));
            foreach (RectTransform letter in View<RectTransform[]>("titleLetters"))
                Assert.That(letter.localScale.x, Is.EqualTo(1f).Within(.001f), $"{letter.name} did not appear.");
            Assert.That(View<RectTransform>("claimSlot").localScale.x, Is.EqualTo(1f).Within(.001f));
            Assert.That(View<RectTransform>("doubleSlot").gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator OnlyTheWinThatReachesTheMarkedStep_AnnouncesUnlimitedLives()
        {
            object bar = View<object>("streakBar");
            object livesConfig = AssetDatabase.LoadMainAssetAtPath("Assets/Config/LivesConfig.asset");
            Assert.That(Value(bar, "livesStep"), Is.EqualTo(Value(livesConfig, "streakStep")), "Rebuild the win flow.");
            Assert.That(Value(bar, "livesMinutes"), Is.EqualTo(Value(livesConfig, "streakMinutes")), "Rebuild the win flow.");

            Open(streakBefore: 1, streakAfter: 2, offersDouble: false);
            yield return new WaitForSecondsRealtime(EntranceSeconds);
            Assert.That(Text("streakHintText"), Does.Contain("First Try"));

            rewardView.GetType().GetMethod("Show").Invoke(rewardView, new[] { Receipt(2, 3), false, true, FlowConfig() });
            yield return new WaitForSecondsRealtime(EntranceSeconds);
            Assert.That(Text("streakHintText"), Is.EqualTo("Unlimited Lives for 15 min!"));
        }

        [UnityTest]
        public IEnumerator BrokenStreak_ShowsAnEmptyBar_AndClaimIsCentredWithoutAnAd()
        {
            Open(streakBefore: 0, streakAfter: 0, offersDouble: false);
            yield return new WaitForSecondsRealtime(EntranceSeconds);

            Assert.That(FilledSteps(), Is.EqualTo(0));
            Assert.That(View<RectTransform>("doubleSlot").gameObject.activeSelf, Is.False);
            Assert.That(View<RectTransform>("claimSlot").anchoredPosition.x, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator Claim_IsAcceptedOnce_UntilTheFlowReturnsToTheReward()
        {
            Open(streakBefore: 0, streakAfter: 1, offersDouble: true);
            yield return null;

            Press("claimButton");
            Press("claimButton");
            Assert.That(claims, Is.EqualTo(1));
            Assert.That(IsInteractable("claimButton"), Is.False);

            flow.GetType().GetMethod("ReturnToReward").Invoke(flow, new object[] { false });
            Assert.That(View<RectTransform>("doubleSlot").gameObject.activeSelf, Is.False, "Claimed coins must not be doubled.");
            Assert.That(IsInteractable("claimButton"), Is.True);
            Press("claimButton");
            Assert.That(claims, Is.EqualTo(2));
        }

        private void Open(int streakBefore, int streakAfter, bool offersDouble)
        {
            flow.GetType().GetMethod("Open").Invoke(flow, new[] { Receipt(streakBefore, streakAfter), offersDouble, true });
        }

        private static object Receipt(int streakBefore, int streakAfter)
        {
            object streak = Activator.CreateInstance(StreakType, streakBefore, streakAfter, streakAfter, false);
            return Activator.CreateInstance(
                ReceiptType, 16, 40, 78, streak, 1300, 1350, Activator.CreateInstance(ChestType));
        }

        private static object FlowConfig()
        {
            return AssetDatabase.LoadMainAssetAtPath(ConfigPath);
        }

        private static object Value(object owner, string field)
        {
            return owner.GetType().GetField(field, Any).GetValue(owner);
        }

        private void Tap()
        {
            celebrationView.GetType().GetMethod("OnPointerDown").Invoke(celebrationView, new object[] { null });
        }

        private static ScriptableObject ConfigAsset => AssetDatabase.LoadAssetAtPath<ScriptableObject>(ConfigPath);

        private static T Config<T>(string field)
        {
            return (T)ConfigAsset.GetType().GetField(field, Any).GetValue(ConfigAsset);
        }

        private static void ShowCelebration(bool isShown)
        {
            ConfigAsset.GetType().GetField("showCelebration", Any).SetValue(ConfigAsset, isShown);
        }

        private T Celebration<T>(string field) where T : class
        {
            var value = celebrationView.GetType().GetField(field, Any).GetValue(celebrationView) as T;
            Assert.That(value, Is.Not.Null, $"WinCelebrationView.{field} is not assigned in the prefab.");
            return value;
        }

        /// <summary>Configures the sounds so that nothing but the given clips can be heard.</summary>
        private AudioSource ListenOnlyTo(string clipsField)
        {
            Object config = Object.Instantiate(AssetDatabase.LoadMainAssetAtPath(SoundConfigPath));
            foreach (FieldInfo field in config.GetType().GetFields(Any))
            {
                if (field.FieldType == typeof(AudioClip[]) && field.Name != clipsField)
                    field.SetValue(config, Array.Empty<AudioClip>());
            }

            var source = canvas.AddComponent<AudioSource>();
            // A new source counts as playing, even without a clip.
            source.Stop();
            CallSound("Configure", config, source);
            return source;
        }

        private static void CallSound(string method, params object[] arguments)
        {
            MethodInfo call = Type.GetType(
                "GravityPuzzle.Infrastructure.Services.SoundFeedbackRuntime, Assembly-CSharp", true).GetMethod(method);
            // The remaining sources are optional.
            Array.Resize(ref arguments, call.GetParameters().Length);
            call.Invoke(null, arguments);
        }

        private int FilledSteps()
        {
            var bar = View<MonoBehaviour>("streakBar");
            var fills = (RectTransform[])bar.GetType().GetField("stepFills", Any).GetValue(bar);
            int filled = 0;
            foreach (RectTransform fill in fills)
            {
                if (fill.localScale.x > .999f)
                    filled++;
            }

            return filled;
        }

        private string Text(string field)
        {
            // SetText fills only the character buffer, so read what is really drawn.
            var text = View<Component>(field);
            text.GetType().GetMethod("ForceMeshUpdate", new[] { typeof(bool), typeof(bool) })
                .Invoke(text, new object[] { true, false });
            return (string)text.GetType().GetMethod("GetParsedText", Type.EmptyTypes).Invoke(text, null);
        }

        // This assembly has no reference to the UI packages.
        private void Press(string field)
        {
            var button = View<Component>(field);
            ((UnityEvent)button.GetType().GetProperty("onClick").GetValue(button)).Invoke();
        }

        private bool IsInteractable(string field)
        {
            var button = View<Component>(field);
            return (bool)button.GetType().GetProperty("interactable").GetValue(button);
        }

        private T View<T>(string field) where T : class
        {
            var value = rewardView.GetType().GetField(field, Any).GetValue(rewardView) as T;
            Assert.That(value, Is.Not.Null, $"WinRewardView.{field} is not assigned in the prefab.");
            return value;
        }
    }
}
#endif
