using System.Collections.Generic;
using System.Linq;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityPuzzle.Editor
{
    /// <summary>Building blocks and shared art paths of the UI flow authoring tools.</summary>
    internal static class UiAuthoringKit
    {
        internal const string FlowConfigPath = "Assets/Config/Presentation/UiFlowConfig.asset";
        internal const string MetaConfigPath = "Assets/Config/MetaRewardConfig.asset";
        internal const string TweenConfigPath = "Assets/TweenConfig.asset";
        internal const string AtlasPath = "Assets/Art/CommonAssets_UI_LionPack (1).png";
        internal const string SheenPath = "Assets/Art/UI/Generated/button_sheen_gradient.png";
        internal const string RaysPath =
            "Assets/UltimateCleanGUIPack/Common/Sprites/Demo/Popups/Inventory/Icons UI/Radial Shine.png";
        internal const string LayerLabPath = "Assets/Layer Lab/GUI Pro-CasualGame/ResourcesData/";
        internal const string FontPath = LayerLabPath + "Fonts/LilitaOne-Regular_";
        internal const int UiLayer = 5;
        internal static readonly Color HighlightColor = new Color(1f, .78f, .13f, 1f);
        internal static readonly Color BarTrackColor = new Color(.2f, .16f, .3f, 1f);
        internal static readonly Color BarSeparatorColor = new Color(.86f, .74f, .66f, 1f);
        internal static readonly Color BarDividerColor = new Color(.32f, .27f, .45f, 1f);
        internal const float StreakBarWidth = 880f;
        internal const float StreakBarHeight = 158f;
        private const float StepTrackLeft = 34f;
        private const float StepTrackWidth = 640f;
        private const float StepTrackPadding = 8f;

        internal static readonly Vector2 Center = new Vector2(.5f, .5f);
        internal static readonly Vector2 Top = new Vector2(.5f, 1f);
        internal static readonly Vector2 Bottom = new Vector2(.5f, 0f);

        /// <summary>One cut-out: its rect in the sheet and its place around the centre of the whole picture.</summary>
        internal readonly struct SpritePiece
        {
            /// <summary>Null numbers the piece by its place in the list.</summary>
            public readonly string Name;
            public readonly Rect Rect;
            public readonly Vector2 Offset;

            public SpritePiece(int x, int y, int width, int height, float offsetX, float offsetY)
            {
                Name = null;
                Rect = new Rect(x, y, width, height);
                Offset = new Vector2(offsetX, offsetY);
            }

            public SpritePiece(string name, int x, int y, int width, int height)
            {
                Name = name;
                Rect = new Rect(x, y, width, height);
                Offset = Vector2.zero;
            }
        }

        internal static Dictionary<string, Sprite> LoadSprites(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
                .GroupBy(sprite => sprite.name).ToDictionary(group => group.Key, group => group.First());
        }

        internal static T FindInScene<T>(Scene scene) where T : Component
        {
            return scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<T>(true))
                .FirstOrDefault(component => component != null);
        }

        internal static void ImportPieces(string path, IReadOnlyList<SpritePiece> pieces)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            ConfigureUiTexture(importer, SpriteImportMode.Multiple);
            var sprites = new SpriteMetaData[pieces.Count];
            for (int index = 0; index < sprites.Length; index++)
            {
                sprites[index] = new SpriteMetaData
                {
                    name = pieces[index].Name ?? PieceName(index),
                    rect = pieces[index].Rect,
                    alignment = (int)SpriteAlignment.Center,
                    pivot = Center
                };
            }

#pragma warning disable 618 // The replacement needs the 2D Sprite package's editor assembly.
            importer.spritesheet = sprites;
#pragma warning restore 618
            // A changed sprite list alone does not mark the importer as changed.
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        internal static void ImportSingleSprite(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            ConfigureUiTexture(importer, SpriteImportMode.Single);
            importer.SaveAndReimport();
        }

        /// <summary>A picture whose edge of the given width keeps its size when it is stretched.</summary>
        internal static void ImportSlicedSprite(string path, int border)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            ConfigureUiTexture(importer, SpriteImportMode.Single);
            importer.spriteBorder = Vector4.one * border;
            importer.SaveAndReimport();
        }

        /// <summary>A picture that repeats without seams when a tiled Image shows it.</summary>
        internal static void ImportTiledSprite(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            ConfigureUiTexture(importer, SpriteImportMode.Single);
            importer.wrapMode = TextureWrapMode.Repeat;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static void ConfigureUiTexture(TextureImporter importer, SpriteImportMode mode)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = mode;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
        }

        internal static string PieceName(int index)
        {
            return "Letter " + (index + 1);
        }

        /// <param name="tune">Sets the starting values of a new asset; an existing one keeps its own.</param>
        internal static T LoadOrCreate<T>(string path, System.Action<T> tune = null) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            tune?.Invoke(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        internal static RectTransform Child(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform)) { layer = UiLayer };
            gameObject.transform.SetParent(parent, false);
            return (RectTransform)gameObject.transform;
        }

        internal static Image AddImage(RectTransform rect, Sprite sprite, Color color)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal static TMP_Text AddText(RectTransform rect, string value, string font, float size)
        {
            TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath + font + ".asset");
            text.text = value;
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Midline;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            return text;
        }

        internal static void Place(RectTransform rect, Vector2 anchor, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = Center;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Center;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static void Assign(SerializedObject target, string property, Object value)
        {
            if (value == null)
                Debug.LogError($"[UI Flow] Nothing to assign to '{property}' on {target.targetObject.name}.");
            target.FindProperty(property).objectReferenceValue = value;
        }

        internal static void AssignAll(SerializedObject target, string property, IReadOnlyList<Object> values)
        {
            SerializedProperty array = target.FindProperty(property);
            array.arraySize = values.Count;
            for (int index = 0; index < values.Count; index++)
                array.GetArrayElementAtIndex(index).objectReferenceValue = values[index];
        }

        /// <summary>Turns a picture into a button with the game's press motion and click sound.</summary>
        internal static Button AddButton(Image image)
        {
            image.raycastTarget = true;
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            JuicyButton juice = image.gameObject.AddComponent<JuicyButton>();
            var juiceData = new SerializedObject(juice);
            Assign(juiceData, "tweenConfig", AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath));
            juiceData.ApplyModifiedPropertiesWithoutUndo();
            image.gameObject.AddComponent<ButtonClickSound>();
            return button;
        }

        /// <summary>A light that crosses the button again and again.</summary>
        internal static UiButtonSheenPresentation AddSheen(RectTransform face)
        {
            RectTransform mask = Child("SheenMask", face);
            Stretch(mask);
            mask.sizeDelta = new Vector2(-40f, -48f);
            mask.gameObject.AddComponent<RectMask2D>();
            Image sheen = AddImage(Child("Sheen", mask), AssetDatabase.LoadAssetAtPath<Sprite>(SheenPath),
                new Color(1f, 1f, 1f, .28f));
            Place(sheen.rectTransform, Center, -320f, 0f, 120f, 170f);
            UiButtonSheenPresentation presentation = face.gameObject.AddComponent<UiButtonSheenPresentation>();
            var data = new SerializedObject(presentation);
            Assign(data, "maskRect", mask);
            Assign(data, "sheenRect", sheen.rectTransform);
            Assign(data, "sheenImage", sheen);
            data.ApplyModifiedPropertiesWithoutUndo();
            return presentation;
        }

        internal static Image AddSliced(
            RectTransform rect, IReadOnlyDictionary<string, Sprite> sprites, string sprite, float pixelsPerUnitMultiplier)
        {
            Image image = AddImage(rect, sprites[sprite], Color.white);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
            return image;
        }

        /// <summary>A dark pill with an icon at its left end. Its "Icon" and "Value" children are named so.</summary>
        internal static RectTransform AddPill(
            Transform parent, IReadOnlyDictionary<string, Sprite> sprites, string name, float width,
            string icon, Vector2 iconSize, string value, float fontSize)
        {
            Image frame = AddSliced(Child(name, parent), sprites, "Slider", 2.1f);
            frame.rectTransform.sizeDelta = new Vector2(width, 92f);
            TMP_Text text = AddText(Child("Value", frame.rectTransform), value, "Blue", fontSize);
            Place(text.rectTransform, Center, 26f, 2f, width - 110f, 74f);
            Image image = AddImage(Child("Icon", frame.rectTransform), sprites[icon], Color.white);
            Place(image.rectTransform, new Vector2(0f, .5f), 22f, 0f, iconSize.x, iconSize.y);
            return frame.rectTransform;
        }

        /// <summary>The win streak bar with its reward, StreakBarWidth by StreakBarHeight.</summary>
        internal static WinStreakBarView BuildStreakBar(
            Transform parent,
            IReadOnlyDictionary<string, Sprite> sprites,
            MetaRewardConfig metaConfig,
            out RectTransform rewardIcon)
        {
            Image frame = AddImage(Child("Bar", parent), sprites["Bg"], Color.white);
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = .8f;
            frame.rectTransform.sizeDelta = new Vector2(StreakBarWidth, StreakBarHeight);
            WinStreakBarView bar = frame.gameObject.AddComponent<WinStreakBarView>();
            var barData = new SerializedObject(bar);
            AssignAll(barData, "stepFills", BuildSteps(frame.rectTransform, sprites, metaConfig.StreakLength));
            AddLivesMarker(frame.rectTransform, sprites, barData, metaConfig.StreakLength);
            barData.ApplyModifiedPropertiesWithoutUndo();

            Image reward = AddImage(Child("RewardIcon", frame.rectTransform), sprites["Icon_Timer_Frozen"], Color.white);
            Place(reward.rectTransform, new Vector2(1f, .5f), -112f, 6f, 124f, 132f);
            TMP_Text amount = AddText(
                Child("Amount", reward.rectTransform), "+" + metaConfig.StreakRewardAmount, "Orange", 62f);
            Place(amount.rectTransform, new Vector2(1f, 0f), -4f, 22f, 100f, 70f);
            amount.color = HighlightColor;
            rewardIcon = reward.rectTransform;
            return bar;
        }

        /// <summary>An infinite heart at the end of the step that gives unlimited lives.</summary>
        private static void AddLivesMarker(
            RectTransform frame, IReadOnlyDictionary<string, Sprite> sprites, SerializedObject barData, int stepCount)
        {
            LivesConfig config = LivesAuthoring.LoadConfig();
            float stepWidth = (StepTrackWidth - StepTrackPadding * 2f) / stepCount;
            Image marker = AddImage(Child("UnlimitedLives", frame), sprites["Icon_Heart_Infinite"], Color.white);
            Place(marker.rectTransform, new Vector2(0f, .5f),
                StepTrackLeft + StepTrackPadding + stepWidth * config.StreakStep, 14f, 119f, 100f);
            TMP_Text time = AddText(Child("Time", marker.rectTransform), config.StreakMinutes + "m", "Orange", 46f);
            Place(time.rectTransform, Bottom, 0f, -8f, 130f, 56f);
            Assign(barData, "livesMarker", marker.rectTransform);
            barData.FindProperty("livesStep").intValue = config.StreakStep;
            barData.FindProperty("livesMinutes").intValue = config.StreakMinutes;
        }

        private static RectTransform[] BuildSteps(
            RectTransform frame, IReadOnlyDictionary<string, Sprite> sprites, int stepCount)
        {
            const float trackHeight = 104f;
            Image track = AddImage(Child("Track", frame), sprites["Pill_White_Large"], BarTrackColor);
            track.type = Image.Type.Sliced;
            track.pixelsPerUnitMultiplier = 1.2f;
            Place(track.rectTransform, new Vector2(0f, .5f), StepTrackLeft + StepTrackWidth * .5f, 0f, StepTrackWidth, trackHeight);

            Image separator = AddImage(Child("Separator", frame), null, BarSeparatorColor);
            Place(separator.rectTransform, new Vector2(0f, .5f), StepTrackLeft + StepTrackWidth + 20f, 0f, 5f, trackHeight);

            float stepWidth = (StepTrackWidth - StepTrackPadding * 2f) / stepCount;
            var fills = new RectTransform[stepCount];
            for (int index = 0; index < stepCount; index++)
            {
                float left = StepTrackPadding + index * stepWidth;
                if (index > 0)
                {
                    Image divider = AddImage(Child("Divider " + index, track.rectTransform), null, BarDividerColor);
                    Place(divider.rectTransform, new Vector2(0f, .5f), left, 0f, 5f, trackHeight - StepTrackPadding * 2f);
                }

                Image fill = AddImage(Child("Step " + (index + 1), track.rectTransform), sprites["Button_Blue_Pill"], Color.white);
                fill.type = Image.Type.Sliced;
                fill.pixelsPerUnitMultiplier = 1.6f;
                RectTransform rect = fill.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0f, .5f);
                rect.pivot = new Vector2(0f, .5f);
                rect.anchoredPosition = new Vector2(left + 5f, 0f);
                rect.sizeDelta = new Vector2(stepWidth - 10f, trackHeight - StepTrackPadding * 2f);
                fills[index] = rect;
            }

            return fills;
        }
    }
}
