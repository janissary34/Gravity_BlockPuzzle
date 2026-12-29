using System.Linq;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEngine;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>The motion of the Home screen while it waits for the player.</summary>
    internal static partial class HomeFlowAuthoring
    {
        private static readonly Color TwinkleColor = new Color(.93f, .87f, 1f, .75f);

        private static HomeIdleMotionView BuildIdleMotion(
            RectTransform canvas, RectTransform safeArea, RectTransform tabs, RectTransform medallion)
        {
            RectTransform root = Child("IdleMotion", canvas);
            Stretch(root);
            // A canvas of its own: the lights change every frame and the rest of Home does not.
            root.gameObject.AddComponent<Canvas>();
            TwinkleGraphic twinkles = Child("Twinkles", root).gameObject.AddComponent<TwinkleGraphic>();
            twinkles.raycastTarget = false;
            twinkles.color = TwinkleColor;
            // From above the tabs to the top of the screen.
            Stretch(twinkles.rectTransform);
            twinkles.rectTransform.offsetMin = new Vector2(0f, 420f);
            var twinkleData = new SerializedObject(twinkles);
            Assign(twinkleData, "lightSprite", LoadSprite(ArtPath + "Spark.png"));
            twinkleData.ApplyModifiedPropertiesWithoutUndo();

            Transform slot = safeArea.Find("PlaySlot");
            Transform lives = safeArea.Find("TopBar/Lives");
            HomeIdleMotionView motion = root.gameObject.AddComponent<HomeIdleMotionView>();
            var data = new SerializedObject(motion);
            Assign(data, "config", LoadOrCreate<HomeIdleMotionConfig>(IdleMotionConfigPath));
            Assign(data, "playSlot", slot);
            Assign(data, "playSheen", slot.GetComponentInChildren<UiButtonSheenPresentation>(true));
            AssignAll(data, "hearts", new Object[] { lives.Find("Icon"), lives.Find("InfiniteIcon") });
            Assign(data, "middlePicture", medallion.Find("Picture"));
            AssignAll(data, "floating", new[]
            {
                "DailyGift (Soon)", "PiggyBank", "Events (Soon)", "KeyChest (Soon)", "NoAds (Soon)"
            }.Select(name => (Object)canvas.Find(name)).ToArray());
            AssignAll(data, "wiggling", new Object[]
            {
                canvas.Find("PiggyBank/Icon"),
                safeArea.Find("LevelProgress/Gift"),
                tabs.Find(ShopTabSlotName),
                safeArea.Find("TopBar/Coins/Icon"),
                safeArea.Find("WinStreak/RewardIcon")
            });
            Assign(data, "twinkles", twinkles);
            data.ApplyModifiedPropertiesWithoutUndo();
            return motion;
        }
    }
}
