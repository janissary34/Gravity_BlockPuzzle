using System.Collections.Generic;
using System.Linq;
using GravityPuzzle.Bootstrap;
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
    /// Adds the quit button to Settings_Panel, builds the popup that asks once more around the
    /// project's Retry_Panel, and wires both in Scene1.
    /// </summary>
    internal static class QuitLevelAuthoring
    {
        private const string SettingsPath = "Assets/MainPrefabs/UI/Settings_Panel.prefab";
        private const string PanelPath = "Assets/MainPrefabs/UI/Retry_Panel.prefab";
        private const string PopupPath = "Assets/MainPrefabs/UI/QuitLevelPopup.prefab";
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        // Button_Green_Large of the UI atlas with a red face.
        private const string RedButtonPath = "Assets/Art/UI/Generated/button_red_large.png";
        private const string ExitIconPath = LayerLabPath + "Sprites/Components/Icon_PictoIcons/128/Pictoicon_Quit.Png";
        private const string ButtonName = "QuitButton";
        private const float ButtonGap = 40f;

        // Same place as the out of lives popup, which never shows at the same time.
        private const int PopupSortingOrder = 700;

        private static readonly Vector2 RimSize = new Vector2(253f, 298f);
        // The gold disc is not in the middle of its picture.
        private static readonly Vector2 RimCenter = new Vector2(8f, -8f);
        private static readonly Color EdgeColor = new Color(.5f, .12f, .12f, 1f);
        private static readonly Color IconColor = new Color(1f, .97f, .84f, 1f);
        private static readonly Vector2 TitleSize = new Vector2(580f, 200f);

        [MenuItem("Gravity Puzzle/UI Flow/Build Quit Level")]
        private static void BuildFromMenu()
        {
            if (EditorUtility.DisplayDialog(
                    "Build Quit Level",
                    "This rebuilds QuitLevelPopup.prefab and the quit button of Settings_Panel.prefab and discards manual changes to them. Scene1 will be saved.",
                    "Rebuild", "Cancel") &&
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Build();
            }
        }

        /// <summary>Batch-mode entry point.</summary>
        public static void Build()
        {
            ImportSingleSprite(RedButtonPath);
            BuildButton();
            BuildPopup();
            WireLevelScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Quit Level] Built " + PopupPath + " and wired it in " + ScenePath);
        }

        private static void BuildButton()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SettingsPath);
            try
            {
                Transform previous = root.transform.Find(ButtonName);
                if (previous != null)
                    Object.DestroyImmediate(previous.gameObject);

                var toggles = (RectTransform)root.transform.Find("ButtonBG");
                Dictionary<string, Sprite> atlas = LoadSprites(AtlasPath);
                Image rim = AddImage(Child(ButtonName, root.transform), atlas["Icon_Coin_Gold"], Color.white);
                float togglesBottom = toggles.anchoredPosition.y - toggles.sizeDelta.y * toggles.pivot.y;
                Place(rim.rectTransform, toggles.anchorMin, -RimCenter.x,
                    togglesBottom - ButtonGap - RimSize.y * .5f, RimSize.x, RimSize.y);
                Button button = AddButton(rim);
                AddDisc(rim.transform, atlas, "Edge", 206f, EdgeColor);
                AddDisc(rim.transform, atlas, "Face", 178f, Color.white);

                Image exit = AddImage(
                    Child("Icon", rim.transform), AssetDatabase.LoadAssetAtPath<Sprite>(ExitIconPath), IconColor);
                Place(exit.rectTransform, Center, RimCenter.x, RimCenter.y, 128f, 128f);
                // The arrow of the picture points right.
                exit.transform.localScale = new Vector3(-1f, 1f, 1f);

                Image heart = AddImage(Child("LifeCost", rim.transform), atlas["Icon_Heart"], Color.white);
                Place(heart.rectTransform, Center, RimCenter.x + 82f, RimCenter.y + 82f, 134f, 120f);
                TMP_Text cost = AddText(Child("Amount", heart.transform), "-1", "Orange", 58f);
                Place(cost.rectTransform, Center, -4f, 6f, 100f, 70f);

                var data = new SerializedObject(root.GetComponent<SettingsPopupView>());
                Assign(data, "quitButton", button);
                data.ApplyModifiedPropertiesWithoutUndo();
                // Shown by SettingsPopupView.OfferQuit.
                rim.gameObject.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, SettingsPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void AddDisc(
            Transform rim, IReadOnlyDictionary<string, Sprite> atlas, string name, float size, Color color)
        {
            Image disc = AddImage(Child(name, rim), atlas["redButton"], color);
            Place(disc.rectTransform, Center, RimCenter.x, RimCenter.y, size, size);
        }

        private static void BuildPopup()
        {
            var root = new GameObject(
                "QuitLevelPopup", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)) { layer = UiLayer };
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
                panel.SetActive(false);
                // The panel was drawn to the right of its middle.
                var contentRect = (RectTransform)content;
                contentRect.anchoredPosition = new Vector2(
                    -((RectTransform)content.Find("Retry_bg")).anchoredPosition.x, contentRect.anchoredPosition.y);
                AddTitle(content);
                content.Find("Revive_btn").gameObject.SetActive(false);

                Transform quit = content.Find("retry_btn");
                quit.gameObject.SetActive(true);
                quit.GetComponent<Image>().sprite = AssetDatabase.LoadAssetAtPath<Sprite>(RedButtonPath);
                TMP_Text label = quit.Find("Text (TMP)").GetComponent<TMP_Text>();
                label.text = "Quit";
                label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath + "Orange.asset");

                var data = new SerializedObject(root.AddComponent<QuitLevelPopup>());
                Assign(data, "panel", panel.GetComponent<PanelEntrancePresentation>());
                Assign(data, "closeButton", content.Find("Retry_Panel_CloseButton").GetComponent<Button>());
                Assign(data, "quitButton", quit.GetComponent<Button>());
                data.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, PopupPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>The panel's own header is a scene sprite, which a canvas on top of the screen hides.</summary>
        private static void AddTitle(Transform content)
        {
            Transform sceneHeader = content.Find("Header_Yellow");
            sceneHeader.gameObject.SetActive(false);
            Image header = AddImage(Child("Header", content), LoadSprites(AtlasPath)["Header_Yellow"], Color.white);
            Place(header.rectTransform, Center, 0f, 0f, TitleSize.x, TitleSize.y);
            header.transform.localPosition = new Vector3(
                ((RectTransform)content.Find("Retry_bg")).anchoredPosition.x, sceneHeader.localPosition.y, 0f);
            TMP_Text title = AddText(Child("Title", header.transform), "Quit Level?", "Orange", 84f);
            Place(title.rectTransform, Center, 0f, 14f, 520f, 110f);
        }

        private static void WireLevelScene()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            QuitLevelPopup popup = FindInScene<QuitLevelPopup>(scene);
            if (popup == null)
            {
                popup = ((GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(PopupPath),
                    FindInScene<OutOfLivesPopup>(scene).transform.parent)).GetComponent<QuitLevelPopup>();
            }

            var bootstrapData = new SerializedObject(FindInScene<RuntimePieceFactoryBootstrap>(scene));
            Assign(bootstrapData, "settingsPopup", FindOpenedSettings(scene));
            Assign(bootstrapData, "quitLevelPopup", popup);
            bootstrapData.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>The scene holds a second settings panel that no button opens.</summary>
        private static SettingsPopupView FindOpenedSettings(Scene scene)
        {
            return scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<SettingsPanelButton>(true))
                .Select(button => (GameObject)new SerializedObject(button).FindProperty("settingsPanel").objectReferenceValue)
                .Where(panel => panel != null)
                .Select(panel => panel.GetComponent<SettingsPopupView>())
                .FirstOrDefault(view => view != null);
        }
    }
}
