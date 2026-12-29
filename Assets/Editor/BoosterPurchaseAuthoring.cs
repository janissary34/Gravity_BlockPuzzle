using System.Collections.Generic;
using System.Linq;
using GravityPuzzle.Bootstrap;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Builds the popup that sells a booster, puts the plus badge on the booster buttons
    /// and wires both in Scene1.
    /// </summary>
    internal static class BoosterPurchaseAuthoring
    {
        private const string PopupPath = "Assets/MainPrefabs/UI/BoosterPurchasePopup.prefab";
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string BadgeName = "PurchaseBadge";
        private const int PopupSortingOrder = 700;
        private const float WindowWidth = 900f;
        private const float WindowHeight = 1130f;

        private static readonly Color BackdropColor = new Color(.04f, .02f, .12f, .8f);
        private static readonly Color RayColor = new Color(1f, .72f, .3f, .75f);

        private static readonly string[] ButtonPrefabs =
        {
            "Assets/MainPrefabs/UI_Booster/Hammer_Booster_Button.prefab",
            "Assets/MainPrefabs/UI_Booster/Rocket_Booster_Button.prefab",
            "Assets/MainPrefabs/UI_Booster/Time_Booster_Button.prefab"
        };

        [MenuItem("Gravity Puzzle/UI Flow/Build Booster Purchase")]
        private static void BuildFromMenu()
        {
            if (EditorUtility.DisplayDialog(
                    "Build Booster Purchase",
                    "This rebuilds BoosterPurchasePopup.prefab and discards manual changes to it. Scene1 will be saved.",
                    "Rebuild", "Cancel") &&
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Build();
            }
        }

        /// <summary>Batch-mode entry point.</summary>
        public static void Build()
        {
            Dictionary<string, Sprite> atlas = LoadSprites(AtlasPath);
            foreach (string path in ButtonPrefabs)
                AddBadge(path, atlas["Icon_Add_Green"]);
            BuildPopup(atlas);
            WireScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[BoosterPurchase] Built " + PopupPath + " and wired it in " + ScenePath);
        }

        private static void AddBadge(string path, Sprite plus)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform count = root.GetComponentsInChildren<Transform>(true)
                    .First(child => child.name == "Banner_img" && child.parent.name.EndsWith("(Enable)"));
                Transform previous = count.parent.Find(BadgeName);
                if (previous != null)
                    Object.DestroyImmediate(previous.gameObject);

                Image badge = AddImage(Child(BadgeName, count.parent), plus, Color.white);
                badge.preserveAspect = true;
                var countRect = (RectTransform)count;
                badge.rectTransform.anchorMin = countRect.anchorMin;
                badge.rectTransform.anchorMax = countRect.anchorMax;
                badge.rectTransform.pivot = countRect.pivot;
                badge.rectTransform.anchoredPosition = countRect.anchoredPosition;
                badge.rectTransform.sizeDelta = countRect.sizeDelta;
                badge.gameObject.SetActive(false);
                foreach (BoosterButton button in root.GetComponentsInChildren<BoosterButton>(true).Where(b => b.enabled))
                {
                    var data = new SerializedObject(button);
                    Assign(data, "purchaseBadge", badge.gameObject);
                    data.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void BuildPopup(IReadOnlyDictionary<string, Sprite> atlas)
        {
            var root = new GameObject(
                "BoosterPurchasePopup", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)) { layer = UiLayer };
            try
            {
                Stretch((RectTransform)root.transform);
                // The property setters ignore a canvas that is not on screen.
                var canvasData = new SerializedObject(root.GetComponent<Canvas>());
                canvasData.FindProperty("m_OverrideSorting").boolValue = true;
                canvasData.FindProperty("m_SortingOrder").intValue = PopupSortingOrder;
                canvasData.ApplyModifiedPropertiesWithoutUndo();

                RectTransform panel = Child("Panel", root.transform);
                Stretch(panel);
                Image backdrop = AddImage(Child("Dark_bg", panel), null, BackdropColor);
                backdrop.raycastTarget = true;
                // Covers a tablet too.
                Place(backdrop.rectTransform, Center, 0f, 0f, 4000f, 4000f);
                var motion = new SerializedObject(panel.gameObject.AddComponent<PanelEntrancePresentation>());
                Assign(motion, "tweenConfig", AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath));
                Assign(motion, "immediateBackdrop", backdrop.rectTransform);
                motion.ApplyModifiedPropertiesWithoutUndo();

                RectTransform coins = AddPill(panel, atlas, "Coins", 300f, "Coin", new Vector2(104f, 104f), "0", 54f);
                Place(coins, Center, 0f, WindowHeight * .5f + 190f, coins.sizeDelta.x, coins.sizeDelta.y);

                var data = new SerializedObject(root.AddComponent<BoosterPurchasePopup>());
                Assign(data, "panel", panel.GetComponent<PanelEntrancePresentation>());
                Assign(data, "coinText", coins.Find("Value").GetComponent<TMP_Text>());
                BuildWindow(panel, atlas, data);
                FillContent(data.FindProperty("boosters"), atlas);
                data.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, PopupPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void BuildWindow(RectTransform panel, IReadOnlyDictionary<string, Sprite> atlas, SerializedObject data)
        {
            Image window = AddSliced(Child("Window", panel), atlas, "banner2", .8f);
            RectTransform rect = window.rectTransform;
            Place(rect, Center, 0f, 0f, WindowWidth, WindowHeight);

            Image header = AddSliced(Child("Header", rect), atlas, "Header_Yellow", 1f);
            Place(header.rectTransform, Top, 0f, -18f, 640f, 170f);
            TMP_Text title = AddText(Child("Title", header.rectTransform), "Freeze Timer", "Orange", 76f);
            Place(title.rectTransform, Center, 0f, 12f, 580f, 100f);
            FitText(title, 44f);

            Image close = AddImage(Child("CloseButton", rect), atlas["Icon_Close_Red"], Color.white);
            Place(close.rectTransform, Vector2.one, -28f, -28f, 124f, 124f);

            Image picture = AddSliced(Child("Picture", rect), atlas, "Bg", .8f);
            Place(picture.rectTransform, Top, 0f, -400f, 760f, 470f);
            RectTransform mask = Child("RayMask", picture.rectTransform);
            Stretch(mask);
            mask.sizeDelta = new Vector2(-56f, -56f);
            mask.gameObject.AddComponent<RectMask2D>();
            Image rays = AddImage(Child("Rays", mask), AssetDatabase.LoadAssetAtPath<Sprite>(RaysPath), RayColor);
            Place(rays.rectTransform, Center, 0f, 0f, 960f, 960f);
            Image icon = AddImage(Child("Icon", picture.rectTransform), atlas["Icon_Timer_Frozen"], Color.white);
            icon.preserveAspect = true;
            Place(icon.rectTransform, Center, 0f, 6f, 340f, 340f);
            TMP_Text amount = AddText(Child("Amount", picture.rectTransform), "x1", "Orange", 96f);
            Place(amount.rectTransform, new Vector2(1f, 0f), -130f, 74f, 220f, 110f);

            TMP_Text description = AddText(
                Child("Description", rect), "Stops the timer for 10 seconds.", "Blue", 54f);
            Place(description.rectTransform, Top, 0f, -725f, 760f, 140f);
            description.enableWordWrapping = true;

            Image buy = AddSliced(Child("BuyButton", rect), atlas, "Button_Green_Large", .8f);
            Place(buy.rectTransform, Bottom, 0f, 190f, 560f, 190f);
            Image coin = AddImage(Child("Coin", buy.rectTransform), atlas["Coin"], Color.white);
            Place(coin.rectTransform, Center, -120f, 6f, 120f, 120f);
            TMP_Text price = AddText(Child("Price", buy.rectTransform), "500", "Green", 88f);
            Place(price.rectTransform, Center, 60f, 8f, 240f, 110f);

            Assign(data, "titleText", title);
            Assign(data, "descriptionText", description);
            Assign(data, "iconImage", icon);
            Assign(data, "amountText", amount);
            Assign(data, "closeButton", AddButton(close));
            Assign(data, "buyButton", AddButton(buy));
            Assign(data, "priceText", price);
        }

        private static void FitText(TMP_Text text, float minimumSize)
        {
            text.enableAutoSizing = true;
            text.fontSizeMin = minimumSize;
            text.fontSizeMax = text.fontSize;
        }

        private static void FillContent(SerializedProperty list, IReadOnlyDictionary<string, Sprite> atlas)
        {
            list.arraySize = 3;
            Fill(list.GetArrayElementAtIndex(0), BoosterRewardType.FreezeTimer, "Freeze Timer",
                "Stops the timer for 10 seconds.", atlas["Icon_Timer_Frozen"]);
            Fill(list.GetArrayElementAtIndex(1), BoosterRewardType.Hammer, "Hammer",
                "Clears the cell you tap.", atlas["Hammer"]);
            Fill(list.GetArrayElementAtIndex(2), BoosterRewardType.Rocket, "Rocket",
                "Clears the block you tap.", atlas["Rocket"]);
        }

        private static void Fill(
            SerializedProperty entry, BoosterRewardType type, string title, string description, Sprite icon)
        {
            entry.FindPropertyRelative("boosterType").intValue = (int)type;
            entry.FindPropertyRelative("title").stringValue = title;
            entry.FindPropertyRelative("description").stringValue = description;
            entry.FindPropertyRelative("icon").objectReferenceValue = icon;
        }

        private static void WireScene()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BoosterPurchasePopup popup = FindInScene<BoosterPurchasePopup>(scene);
            if (popup == null)
            {
                popup = ((GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(PopupPath),
                    FindInScene<WinFlowController>(scene).transform.parent)).GetComponent<BoosterPurchasePopup>();
            }

            BoosterButton[] buttons = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<BoosterButton>(true))
                .Where(button => button.enabled).ToArray();
            var bootstrap = new SerializedObject(FindInScene<RuntimePieceFactoryBootstrap>(scene));
            Assign(bootstrap, "boosterPurchasePopup", popup);
            AssignAll(bootstrap, "boosterButtons", buttons);
            bootstrap.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[BoosterPurchase] Buttons: " + string.Join(", ", buttons.Select(button => button.name)));
        }
    }
}
