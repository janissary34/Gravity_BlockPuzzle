using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Adds the Sound / Music volume sliders under the toggle panel of the authored
    /// Settings_Panel prefab, styled with the LionPack sprites and wired to SettingsPopupView.
    /// </summary>
    internal static class SettingsVolumeSlidersAuthoring
    {
        private const string PrefabPath = "Assets/MainPrefabs/UI/Settings_Panel.prefab";
        private const string SpriteSheetPath = "Assets/Art/CommonAssets_UI_LionPack (1).png";
        private const string PanelName = "VolumeBG";
        private const string TogglePanelName = "ButtonBG";
        private const float PanelGap = 30f;
        private const float RowSpacing = 130f;
        private const float IconSize = 110f;
        private const float HandleSize = 76f;
        private const float TrackThickness = 40f;

        private static readonly Color TrackColor = new Color(0.13f, 0.17f, 0.36f, 1f);

        [MenuItem("Gravity Puzzle/UI/Add Volume Sliders To Settings Panel")]
        private static void AddVolumeSliders()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Build(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[Settings Popup] Volume sliders added to " + PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void Build(GameObject root)
        {
            SettingsPopupView view = root.GetComponent<SettingsPopupView>();
            Transform togglePanel = FindDescendant(root.transform, TogglePanelName);
            Image togglePanelImage = togglePanel != null ? togglePanel.GetComponent<Image>() : null;
            Sprite trackSprite = GetSprite("Pill_White_Large");
            Sprite fillSprite = GetSprite("Button_Lime_Pill");
            Sprite handleSprite = GetSprite("Button_Circle_Lavender");
            Sprite soundIcon = FindSprite(root.transform, "SoundOn");
            Sprite musicIcon = FindSprite(root.transform, "MusicOn");

            if (view == null || togglePanel == null || togglePanelImage == null ||
                trackSprite == null || fillSprite == null || handleSprite == null ||
                soundIcon == null || musicIcon == null)
            {
                Debug.LogError("[Settings Popup] Settings_Panel is missing SettingsPopupView, ButtonBG, or a required sprite.");
                return;
            }

            Transform existing = FindDescendant(root.transform, PanelName);
            if (existing != null)
                Object.DestroyImmediate(existing.gameObject);

            RectTransform toggleRect = (RectTransform)togglePanel;
            RectTransform panel = CreateRect(PanelName, togglePanel.parent);
            panel.anchorMin = panel.anchorMax = toggleRect.anchorMin;
            panel.pivot = toggleRect.pivot;
            panel.sizeDelta = new Vector2(toggleRect.sizeDelta.x, RowSpacing * 2f + 70f);
            panel.anchoredPosition = new Vector2(
                toggleRect.anchoredPosition.x,
                toggleRect.anchoredPosition.y - toggleRect.sizeDelta.y - PanelGap);
            panel.SetSiblingIndex(togglePanel.GetSiblingIndex() + 1);

            Image panelImage = panel.gameObject.AddComponent<Image>();
            panelImage.sprite = togglePanelImage.sprite;
            panelImage.type = togglePanelImage.type;
            panelImage.color = togglePanelImage.color;
            panelImage.pixelsPerUnitMultiplier = togglePanelImage.pixelsPerUnitMultiplier;
            panelImage.raycastTarget = true;

            float rowWidth = panel.sizeDelta.x;
            Slider sound = CreateRow(panel, "SoundVolume", soundIcon, RowSpacing * 0.5f, rowWidth,
                trackSprite, fillSprite, handleSprite);
            Slider music = CreateRow(panel, "MusicVolume", musicIcon, -RowSpacing * 0.5f, rowWidth,
                trackSprite, fillSprite, handleSprite);

            SerializedObject serializedView = new SerializedObject(view);
            serializedView.FindProperty("soundVolumeSlider").objectReferenceValue = sound;
            serializedView.FindProperty("musicVolumeSlider").objectReferenceValue = music;
            serializedView.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Slider CreateRow(
            RectTransform parent, string name, Sprite icon, float y, float rowWidth,
            Sprite trackSprite, Sprite fillSprite, Sprite handleSprite)
        {
            RectTransform row = CreateRect(name, parent);
            Anchor(row, new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(rowWidth - 80f, HandleSize + 20f));

            RectTransform iconRect = CreateRect("Icon", row);
            Image iconImage = iconRect.gameObject.AddComponent<Image>();
            iconImage.sprite = icon;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            Anchor(iconRect, new Vector2(0f, 0.5f), new Vector2(IconSize * 0.5f, 0f), new Vector2(IconSize, IconSize));

            float sliderLeft = IconSize + 30f;
            RectTransform sliderRect = CreateRect("Slider", row);
            sliderRect.anchorMin = new Vector2(0f, 0.5f);
            sliderRect.anchorMax = new Vector2(1f, 0.5f);
            sliderRect.pivot = new Vector2(0.5f, 0.5f);
            sliderRect.offsetMin = new Vector2(sliderLeft, -HandleSize * 0.5f);
            sliderRect.offsetMax = new Vector2(0f, HandleSize * 0.5f);

            RectTransform background = CreateRect("Background", sliderRect);
            background.anchorMin = new Vector2(0f, 0.5f);
            background.anchorMax = new Vector2(1f, 0.5f);
            background.sizeDelta = new Vector2(0f, TrackThickness);
            Image backgroundImage = background.gameObject.AddComponent<Image>();
            backgroundImage.sprite = trackSprite;
            backgroundImage.type = Image.Type.Sliced;
            backgroundImage.color = TrackColor;

            RectTransform fillArea = CreateRect("Fill Area", sliderRect);
            fillArea.anchorMin = new Vector2(0f, 0.5f);
            fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.sizeDelta = new Vector2(-HandleSize, TrackThickness);
            fillArea.anchoredPosition = Vector2.zero;

            RectTransform fill = CreateRect("Fill", fillArea);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.sizeDelta = new Vector2(HandleSize, 0f);
            fill.anchoredPosition = Vector2.zero;
            Image fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.sprite = fillSprite;
            fillImage.type = Image.Type.Sliced;
            fillImage.raycastTarget = false;

            RectTransform slideArea = CreateRect("Handle Slide Area", sliderRect);
            slideArea.anchorMin = Vector2.zero;
            slideArea.anchorMax = Vector2.one;
            slideArea.offsetMin = new Vector2(HandleSize * 0.5f, 0f);
            slideArea.offsetMax = new Vector2(-HandleSize * 0.5f, 0f);

            RectTransform handle = CreateRect("Handle", slideArea);
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = new Vector2(0f, 1f);
            handle.sizeDelta = new Vector2(HandleSize, 0f);
            handle.anchoredPosition = Vector2.zero;
            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.sprite = handleSprite;
            handleImage.preserveAspect = true;

            Slider slider = sliderRect.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.transition = Selectable.Transition.None;
            Navigation navigation = slider.navigation;
            navigation.mode = Navigation.Mode.None;
            slider.navigation = navigation;
            slider.SetValueWithoutNotify(1f);
            return slider;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.layer = 5;
            gameObject.transform.SetParent(parent, false);
            return (RectTransform)gameObject.transform;
        }

        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(anchor.x == 0f ? 0.5f : 0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static Transform FindDescendant(Transform parent, string name)
        {
            if (parent.name == name)
                return parent;

            for (int index = 0; index < parent.childCount; index++)
            {
                Transform found = FindDescendant(parent.GetChild(index), name);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static Sprite FindSprite(Transform root, string objectName)
        {
            Transform found = FindDescendant(root, objectName);
            Image image = found != null ? found.GetComponent<Image>() : null;
            return image != null ? image.sprite : null;
        }

        private static Sprite GetSprite(string spriteName)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(SpriteSheetPath);
            for (int index = 0; index < assets.Length; index++)
            {
                if (assets[index] is Sprite sprite && sprite.name == spriteName)
                    return sprite;
            }

            return null;
        }
    }
}
