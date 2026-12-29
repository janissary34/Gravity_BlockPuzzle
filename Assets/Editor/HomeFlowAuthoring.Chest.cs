using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>The level chest that opens over Home.</summary>
    internal static partial class HomeFlowAuthoring
    {
        private const string ClosedChestPath =
            LayerLabPath + "Sprites/Components/Icon_ItemIcons/512/Icon_Chest.Png";
        private const string OpenChestPath =
            LayerLabPath + "Sprites/Components/Icon_ItemIcons/512/Icon_Chest_Open.png";
        // Center of the rewards, and the floor the chest stands on.
        private const float ChestRewardsY = 270f;
        private const float ChestFloorY = -540f;
        private const float ChestWidth = 520f;
        private static readonly Color ChestRayColor = new Color(1f, .84f, .36f, .42f);

        private static LevelChestView BuildLevelChest(RectTransform canvas)
        {
            RectTransform root = Child("LevelChest", canvas);
            Stretch(root);
            var data = new SerializedObject(root.gameObject.AddComponent<LevelChestView>());
            Assign(data, "config", LoadOrCreate<HomeRewardCollectConfig>(CollectConfigPath));
            Assign(data, "group", root.gameObject.AddComponent<CanvasGroup>());
            BuildBackdrop(root);
            RectTransform safeArea = AddTopSafeArea(root);

            Image rays = AddImage(Child("Rays", safeArea), LoadSprite(RaysPath), ChestRayColor);
            Place(rays.rectTransform, Center, 0f, ChestRewardsY, 1500f, 1500f);
            Assign(data, "rays", rays.rectTransform);

            TMP_Text title = AddText(Child("Title", safeArea), "Level Chest!", "Green", 146f);
            Place(title.rectTransform, Top, 0f, -380f, 1080f, 190f);
            Assign(data, "title", title.rectTransform);

            SparkBurstGraphic sparks = AddSparks(
                safeArea, "Sparks", LoadSprite(ArtPath + "Spark.png"), 90, 40f, 104f, 420f);
            sparks.color = HighlightColor;
            Place(sparks.rectTransform, Center, 0f, ChestRewardsY, 420f, 420f);
            Assign(data, "sparks", sparks);

            Assign(data, "chest", AddChest(safeArea, "Chest", ClosedChestPath));
            RectTransform openChest = AddChest(safeArea, "OpenChest", OpenChestPath);
            openChest.gameObject.SetActive(false);
            Assign(data, "openChest", openChest);

            RectTransform rewards = Child("Rewards", safeArea);
            Place(rewards, Center, 0f, ChestRewardsY, 1080f, 420f);
            HorizontalLayoutGroup row = rewards.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.spacing = 40f;
            row.childControlWidth = row.childControlHeight = false;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            AddChestReward(rewards, "Coins", "Coin", "200", data, "coinItem", "coinText");
            Image booster = AddChestReward(
                rewards, "Booster", "Icon_Timer_Frozen", "x1", data, "boosterItem", "boosterText");
            Assign(data, "boosterImage", booster);
            AddChestReward(rewards, "Lives", "Icon_Heart_Infinite", "15m", data, "livesItem", "livesText");
            FillBoosterIcons(data.FindProperty("boosterIcons"));

            RectTransform slot = Child("ContinueSlot", safeArea);
            Place(slot, Bottom, 0f, 400f, 600f, 230f);
            Image face = AddSliced(Child("ContinueButton", slot), "Button_Green_Large", .72f);
            Stretch(face.rectTransform);
            TMP_Text label = AddText(Child("Text", face.rectTransform), "Claim", "Green", 104f);
            Place(label.rectTransform, Center, 0f, 8f, 540f, 150f);
            Assign(data, "continueSlot", slot);
            Assign(data, "continueButton", AddButton(face));
            data.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return root.GetComponent<LevelChestView>();
        }

        /// <summary>Both chests stand on the same floor, so the lid opens in place.</summary>
        private static RectTransform AddChest(RectTransform parent, string name, string path)
        {
            Sprite sprite = LoadSprite(path);
            RectTransform rect = AddImage(Child(name, parent), sprite, Color.white).rectTransform;
            Place(rect, Center, 0f, ChestFloorY, ChestWidth, ChestWidth * sprite.rect.height / sprite.rect.width);
            rect.pivot = new Vector2(.5f, 0f);
            return rect;
        }

        private static Image AddChestReward(
            RectTransform row, string name, string sprite, string sample, SerializedObject data,
            string itemProperty, string textProperty)
        {
            RectTransform item = Child(name, row);
            item.sizeDelta = new Vector2(320f, 400f);
            Image icon = AddImage(Child("Icon", item), atlas[sprite], Color.white);
            icon.preserveAspect = true;
            Place(icon.rectTransform, Top, 0f, -140f, 280f, 280f);
            TMP_Text text = AddText(Child("Amount", item), sample, "Orange", 104f);
            Place(text.rectTransform, Bottom, 0f, 60f, 320f, 120f);
            Assign(data, itemProperty, item);
            Assign(data, textProperty, text);
            return icon;
        }

        private static void FillBoosterIcons(SerializedProperty list)
        {
            var entries = new[]
            {
                (Type: BoosterRewardType.FreezeTimer, Icon: "Icon_Timer_Frozen"),
                (Type: BoosterRewardType.Hammer, Icon: "Hammer"),
                (Type: BoosterRewardType.Rocket, Icon: "Rocket")
            };
            list.arraySize = entries.Length;
            for (int index = 0; index < entries.Length; index++)
            {
                SerializedProperty entry = list.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("boosterType").intValue = (int)entries[index].Type;
                entry.FindPropertyRelative("icon").objectReferenceValue = atlas[entries[index].Icon];
            }
        }
    }
}
