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
    /// The reward screen must end up showing exactly what the receipt says, and one
    /// win must be claimable once, however fast the player taps.
    /// </summary>
    public sealed class WinFlowPlayModeTests
    {
        private const string PrefabPath = "Assets/MainPrefabs/UI/WinFlow.prefab";
        private const float EntranceSeconds = 2f;
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly Type ReceiptType =
            Type.GetType("GravityPuzzle.Gameplay.Meta.LevelRewardReceipt, Assembly-CSharp", true);
        private static readonly Type StreakType =
            Type.GetType("GravityPuzzle.Gameplay.Meta.WinStreakResult, Assembly-CSharp", true);

        private GameObject canvas;
        private MonoBehaviour flow;
        private MonoBehaviour rewardView;
        private int claims;

        [SetUp]
        public void SetUp()
        {
            canvas = new GameObject("Canvas", typeof(Canvas));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject instance = Object.Instantiate(prefab, canvas.transform);
            flow = (MonoBehaviour)instance.GetComponent("WinFlowController");
            rewardView = (MonoBehaviour)instance.GetComponentInChildren(
                Type.GetType("GravityPuzzle.Presentation.Views.WinRewardView, Assembly-CSharp", true));
            claims = 0;
            flow.GetType().GetEvent("ClaimRequested").AddEventHandler(flow, (Action)(() => claims++));
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(canvas);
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
            object streak = Activator.CreateInstance(StreakType, streakBefore, streakAfter, streakAfter, false);
            object receipt = Activator.CreateInstance(ReceiptType, 16, 40, 78, streak, 1300, 1350);
            flow.GetType().GetMethod("Open").Invoke(flow, new[] { receipt, offersDouble });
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
