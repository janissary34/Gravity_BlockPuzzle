using System.Collections.Generic;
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
    /// Builds the out of lives popup around the project's OutOfLives_Panel and wires the
    /// lives in Scene1. HomeFlowAuthoring does the same for Home.
    /// </summary>
    internal static class LivesAuthoring
    {
        private const string PopupPath = "Assets/MainPrefabs/UI/OutOfLivesPopup.prefab";
        private const string PanelPath = "Assets/MainPrefabs/Arda_UI/OutOfLives_Panel.prefab";
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string LivesConfigPath = "Assets/Config/LivesConfig.asset";
        private const string LifeWarningName = "Retry_title";
        private const string FailPanelPillName = "Lives";

        // Above everything on both screens, the win flow's 610 included, and below the loading cover's 999.
        private const int PopupSortingOrder = 700;

        [MenuItem("Gravity Puzzle/UI Flow/Build Lives")]
        private static void BuildFromMenu()
        {
            if (EditorUtility.DisplayDialog(
                    "Build Lives",
                    "This rebuilds OutOfLivesPopup.prefab and discards manual changes to it. Scene1 will be saved.",
                    "Rebuild", "Cancel") &&
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Build();
            }
        }

        /// <summary>Batch-mode entry point.</summary>
        public static void Build()
        {
            BuildPopup();
            WireLevelScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Lives] Built " + PopupPath + " and wired it in " + ScenePath);
        }

        internal static LivesConfig LoadConfig()
        {
            return LoadOrCreate<LivesConfig>(LivesConfigPath);
        }

        internal static void BuildPopup()
        {
            var root = new GameObject(
                "OutOfLivesPopup", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)) { layer = UiLayer };
            try
            {
                Stretch((RectTransform)root.transform);
                // The property setters ignore a canvas that is not on screen.
                var canvasData = new SerializedObject(root.GetComponent<Canvas>());
                canvasData.FindProperty("m_OverrideSorting").boolValue = true;
                canvasData.FindProperty("m_SortingOrder").intValue = PopupSortingOrder;
                canvasData.ApplyModifiedPropertiesWithoutUndo();

                var panel = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath), root.transform);
                Transform content = panel.transform;
                // Covers a tablet too.
                ((RectTransform)content.Find("Dark_bg")).sizeDelta = new Vector2(4000f, 4000f);
                Dictionary<string, Sprite> atlas = LoadSprites(AtlasPath);
                // The panel was drawn a little to the right of its middle.
                var contentRect = (RectTransform)content;
                contentRect.anchoredPosition = new Vector2(
                    -((RectTransform)content.Find("Retry_bg")).anchoredPosition.x, contentRect.anchoredPosition.y);
                RectTransform coins = AddPill(
                    content, atlas, "Coins", 300f, "Coin", new Vector2(104f, 104f), "0", 54f);
                Vector2 middle = -contentRect.anchoredPosition;
                Place(coins, Center, middle.x, middle.y + 800f, coins.sizeDelta.x, coins.sizeDelta.y);

                Transform refill = content.Find("Buttons/Buy_live_btn");
                Transform ad = content.Find("Buttons/Live_adds__btn");
                Image clapper = AddImage(Child("AdIcon", ad), atlas["Rw"], Color.white);
                Place(clapper.rectTransform, new Vector2(0f, 1f), 12f, -8f, 84f, 93f);
                TMP_Text time = content.Find("Time/Timer_txt (1)").GetComponent<TMP_Text>();
                time.enableWordWrapping = false;
                var data = new SerializedObject(root.AddComponent<OutOfLivesPopup>());
                Assign(data, "panel", panel.GetComponent<PanelEntrancePresentation>());
                Assign(data, "livesText", content.Find("amount_of_hearts_txt").GetComponent<TMP_Text>());
                Assign(data, "timeText", time);
                Assign(data, "coinText", coins.Find("Value").GetComponent<TMP_Text>());
                Assign(data, "closeButton", content.Find("Buttons/Retry_Panel_CloseButton").GetComponent<Button>());
                Assign(data, "refillButton", refill.GetComponent<Button>());
                Assign(data, "refillPriceText", refill.Find("Text (TMP) (1)").GetComponent<TMP_Text>());
                Assign(data, "adButton", ad.GetComponent<Button>());
                data.FindProperty("middleX").floatValue = ((RectTransform)content.Find("Heart_big")).anchoredPosition.x;
                data.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, PopupPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        internal static OutOfLivesPopup AddPopup(Transform canvas)
        {
            var popup = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(PopupPath), canvas);
            return popup.GetComponent<OutOfLivesPopup>();
        }

        internal static RectTransform AddLivesPill(Transform parent, IReadOnlyDictionary<string, Sprite> sprites)
        {
            RectTransform pill = AddPill(
                parent, sprites, "Lives", 270f, "Icon_Heart", new Vector2(104f, 93f), "MAX", 50f);
            Transform heart = pill.Find("Icon");
            TMP_Text count = AddText(Child("Count", heart), "5", "Orange", 58f);
            Place(count.rectTransform, Center, 0f, 5f, 80f, 70f);
            Image infinite = AddImage(Child("InfiniteIcon", pill), sprites["Icon_Heart_Infinite"], Color.white);
            Place(infinite.rectTransform, new Vector2(0f, .5f), 22f, 0f, 104f, 93f);
            infinite.gameObject.SetActive(false);

            var data = new SerializedObject(pill.gameObject.AddComponent<LivesPillView>());
            Assign(data, "heart", heart.gameObject);
            Assign(data, "infiniteHeart", infinite.gameObject);
            Assign(data, "countText", count);
            Assign(data, "timeText", pill.Find("Value").GetComponent<TMP_Text>());
            data.ApplyModifiedPropertiesWithoutUndo();
            return pill;
        }

        private static void WireLevelScene()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            LevelTimerUI timer = FindInScene<LevelTimerUI>(scene);
            var timerData = new SerializedObject(timer);
            Transform failPanel = Panel(timerData, "failPopupPanel");

            Transform previousPill = failPanel.Find(FailPanelPillName);
            if (previousPill != null)
                Object.DestroyImmediate(previousPill.gameObject);
            RectTransform pill = AddLivesPill(failPanel, LoadSprites(AtlasPath));
            Place(pill, Bottom, 0f, 640f, pill.sizeDelta.x, pill.sizeDelta.y);
            pill.gameObject.SetActive(false);
            Assign(timerData, "failPanelLives", pill.GetComponent<LivesPillView>());
            AssignAll(timerData, "lifeWarningTexts", new[]
            {
                Panel(timerData, "retryConfirmationPanel").Find(LifeWarningName).GetComponent<TMP_Text>(),
                Panel(timerData, "timerExpiryConfirmationPanel").Find(LifeWarningName).GetComponent<TMP_Text>()
            });
            timerData.ApplyModifiedPropertiesWithoutUndo();

            OutOfLivesPopup popup = FindInScene<OutOfLivesPopup>(scene);
            if (popup == null)
                popup = AddPopup(FindInScene<WinFlowController>(scene).transform.parent);

            var bootstrapData = new SerializedObject(FindInScene<RuntimePieceFactoryBootstrap>(scene));
            // Loaded here because opening a scene unloads assets nothing refers to yet.
            Assign(bootstrapData, "uiFlowConfig", LoadOrCreate<UiFlowConfig>(FlowConfigPath));
            Assign(bootstrapData, "livesConfig", LoadConfig());
            Assign(bootstrapData, "levelTimerUI", timer);
            Assign(bootstrapData, "outOfLivesPopup", popup);
            bootstrapData.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static Transform Panel(SerializedObject timerData, string property)
        {
            return ((GameObject)timerData.FindProperty(property).objectReferenceValue).transform;
        }
    }
}
