using System.Collections.Generic;
using System.IO;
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

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Builds the WinFlow prefab from the project's UI art and places it in Scene1 next
    /// to the previous win panel, which stays untouched for the UiFlowConfig switch.
    /// </summary>
    internal static class WinFlowAuthoring
    {
        private const string PrefabPath = "Assets/MainPrefabs/UI/WinFlow.prefab";
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string FlowConfigPath = "Assets/Config/Presentation/UiFlowConfig.asset";
        private const string MetaConfigPath = "Assets/Config/MetaRewardConfig.asset";
        private const string TweenConfigPath = "Assets/TweenConfig.asset";
        private const string AtlasPath = "Assets/Art/CommonAssets_UI_LionPack (1).png";
        private const string LettersPath = "Assets/Art/UI/WinFlow/GoodJobLetters.png";
        private const string BubblePath = "Assets/Art/UI/WinFlow/SpeechBubble.png";
        private const string ShinePath = "Assets/Art/glow2-sprite.png";
        private const string SheenPath = "Assets/Art/UI/Generated/button_sheen_gradient.png";
        private const string LayerLabPath = "Assets/Layer Lab/GUI Pro-CasualGame/ResourcesData/";
        private const string PiggyBankPath = LayerLabPath + "Sprites/Components/Icon_ItemIcons/512/Icon_Chest_Open.png";
        private const string FontPath = LayerLabPath + "Fonts/LilitaOne-Regular_";

        private const int UiLayer = 5;
        private const int PiggyBankCoins = 5;
        private const float TitleScale = 1.06f;

        private static readonly Color DimColor = new Color(.02f, .025f, .06f, .98f);
        private static readonly Color AmountColor = new Color(1f, .95f, .78f, 1f);
        private static readonly Color HighlightColor = new Color(1f, .78f, .13f, 1f);
        private static readonly Color ShineColor = new Color(1f, .82f, .35f, .6f);
        private static readonly Color BarTrackColor = new Color(.2f, .16f, .3f, 1f);
        private static readonly Color BarSeparatorColor = new Color(.86f, .74f, .66f, 1f);
        private static readonly Color BarDividerColor = new Color(.32f, .27f, .45f, 1f);

        /// <summary>One title letter: its rect in the strip and its place around the title centre.</summary>
        private readonly struct Letter
        {
            public readonly Rect Rect;
            public readonly Vector2 Offset;

            public Letter(int x, int y, int width, int height, float offsetX, float offsetY)
            {
                Rect = new Rect(x, y, width, height);
                Offset = new Vector2(offsetX, offsetY);
            }
        }

        private static readonly Letter[] TitleLetters =
        {
            new Letter(4, 6, 117, 133, -346.5f, -15f),
            new Letter(125, 40, 95, 99, -240.5f, -22f),
            new Letter(224, 39, 95, 100, -143.5f, -9.5f),
            new Letter(323, 8, 104, 131, -42f, 23f),
            new Letter(431, 9, 93, 130, 97.5f, 19.5f),
            new Letter(528, 40, 95, 99, 190.5f, -17f),
            new Letter(627, 4, 98, 135, 288f, -5f),
            new Letter(729, 9, 75, 130, 367.5f, -24.5f)
        };

        private static Dictionary<string, Sprite> atlas;

        [MenuItem("Gravity Puzzle/UI Flow/Build Win Flow")]
        private static void BuildFromMenu()
        {
            if (File.Exists(PrefabPath) && !EditorUtility.DisplayDialog(
                    "Build Win Flow",
                    "This rebuilds WinFlow.prefab and discards manual changes to it. Scene1 will be saved.",
                    "Rebuild", "Cancel"))
            {
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Build();
        }

        /// <summary>Batch-mode entry point.</summary>
        public static void Build()
        {
            atlas = AssetDatabase.LoadAllAssetsAtPath(AtlasPath).OfType<Sprite>()
                .GroupBy(sprite => sprite.name).ToDictionary(group => group.Key, group => group.First());
            ImportLetters();
            ImportSingleSprite(BubblePath);
            UiFlowConfig flowConfig = LoadOrCreate<UiFlowConfig>(FlowConfigPath);

            GameObject root = BuildRoot(flowConfig, LoadOrCreate<MetaRewardConfig>(MetaConfigPath));
            GameObject prefab;
            try
            {
                prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            PlaceInScene(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log("[WinFlow] Built " + PrefabPath + " and wired it in " + ScenePath);
        }

        private static GameObject BuildRoot(UiFlowConfig flowConfig, MetaRewardConfig metaConfig)
        {
            var rootObject = new GameObject("WinFlow", typeof(RectTransform)) { layer = UiLayer };
            var root = (RectTransform)rootObject.transform;
            Stretch(root);
            Image dim = AddImage(Child("Dim", root), null, DimColor);
            Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            RectTransform panel = Child("RewardPanel", root);
            Stretch(panel);
            WinRewardView view = panel.gameObject.AddComponent<WinRewardView>();
            var viewData = new SerializedObject(view);
            BuildTitle(panel, viewData);
            BuildPiggyBank(panel, viewData);
            BuildRewards(panel, viewData);
            BuildButtons(panel, viewData);
            BuildStreakPanel(panel, viewData, metaConfig);
            viewData.ApplyModifiedPropertiesWithoutUndo();

            WinFlowController controller = rootObject.AddComponent<WinFlowController>();
            var controllerData = new SerializedObject(controller);
            Assign(controllerData, "config", flowConfig);
            Assign(controllerData, "rewardView", view);
            controllerData.ApplyModifiedPropertiesWithoutUndo();
            return rootObject;
        }

        private static void BuildTitle(RectTransform panel, SerializedObject view)
        {
            RectTransform title = Child("Title", panel);
            Place(title, Top, 0f, -400f, 812f * TitleScale, 179f * TitleScale);
            Dictionary<string, Sprite> letters = AssetDatabase.LoadAllAssetsAtPath(LettersPath)
                .OfType<Sprite>().ToDictionary(sprite => sprite.name);
            var letterRects = new RectTransform[TitleLetters.Length];
            for (int index = 0; index < TitleLetters.Length; index++)
            {
                Letter letter = TitleLetters[index];
                Image image = AddImage(Child(LetterName(index), title), letters[LetterName(index)], Color.white);
                Place(image.rectTransform, Center, letter.Offset.x * TitleScale, letter.Offset.y * TitleScale,
                    letter.Rect.width * TitleScale, letter.Rect.height * TitleScale);
                letterRects[index] = image.rectTransform;
            }

            AssignAll(view, "titleLetters", letterRects);
            TMP_Text levelText = AddText(Child("LevelText", panel), "Level 1 Completed", "Blue", 52f);
            Place(levelText.rectTransform, Top, 0f, -528f, 800f, 70f);
            Assign(view, "levelText", levelText);
        }

        private static void BuildPiggyBank(RectTransform panel, SerializedObject view)
        {
            RectTransform bank = Child("PiggyBank", panel);
            Place(bank, Top, 0f, -930f, 420f, 420f);
            AddShine(bank, 720f);

            // The slot sits behind the bank picture, so a coin sinks into the opening.
            RectTransform slot = Child("CoinSlot", bank);
            Place(slot, Center, 0f, 30f, 10f, 10f);
            var coins = new RectTransform[PiggyBankCoins];
            for (int index = 0; index < coins.Length; index++)
            {
                Image coin = AddImage(Child("FallingCoin " + index, bank), atlas["Coin"], Color.white);
                Place(coin.rectTransform, Center, 0f, 330f, 104f, 104f);
                coin.gameObject.SetActive(false);
                coins[index] = coin.rectTransform;
            }

            Image icon = AddImage(Child("Icon", bank), AssetDatabase.LoadAssetAtPath<Sprite>(PiggyBankPath), Color.white);
            icon.preserveAspect = true;
            Place(icon.rectTransform, Center, 0f, 0f, 330f, 390f);
            for (int index = 0; index < coins.Length; index++)
                coins[index].SetAsLastSibling();

            Image bubble = AddImage(Child("Balloon", bank), AssetDatabase.LoadAssetAtPath<Sprite>(BubblePath), Color.white);
            Place(bubble.rectTransform, Center, -276f, 134f, 248f, 136f);
            bubble.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 6f);
            TMP_Text amount = AddText(Child("Amount", bubble.rectTransform), "1350", "Orange", 66f);
            Place(amount.rectTransform, Center, -14f, 2f, 200f, 90f);
            amount.color = HighlightColor;

            Assign(view, "piggyBank", bank);
            Assign(view, "piggyBankIcon", icon.rectTransform);
            Assign(view, "piggyBankAmountText", amount);
            AssignAll(view, "piggyBankCoins", coins);
            Assign(view, "piggyBankSlot", slot);
        }

        private static void BuildRewards(RectTransform panel, SerializedObject view)
        {
            RectTransform row = Child("RewardRow", panel);
            Place(row, Top, 0f, -1360f, 800f, 280f);
            Image coin = BuildReward(row, "Coin", atlas["Coin"], -200f, new Vector2(196f, 196f), out TMP_Text coinAmount);
            BuildReward(row, "Blocks", atlas["Rainbow"], 200f, new Vector2(196f, 219f), out TMP_Text blockAmount);
            Assign(view, "rewardRow", row);
            Assign(view, "coinIcon", coin.rectTransform);
            Assign(view, "coinAmountText", coinAmount);
            Assign(view, "blockAmountText", blockAmount);
        }

        private static Image BuildReward(
            RectTransform row, string name, Sprite sprite, float x, Vector2 size, out TMP_Text amount)
        {
            RectTransform reward = Child(name, row);
            Place(reward, Center, x, 0f, 260f, 280f);
            AddShine(reward, 460f);
            Image icon = AddImage(Child("Icon", reward), sprite, Color.white);
            Place(icon.rectTransform, Center, 0f, 24f, size.x, size.y);
            amount = AddText(Child("Amount", reward), "40", "Orange", 92f);
            Place(amount.rectTransform, Center, 0f, -92f, 260f, 110f);
            amount.color = AmountColor;
            return icon;
        }

        private static void BuildButtons(RectTransform panel, SerializedObject view)
        {
            RectTransform claimSlot = BuildButton(
                panel, "Claim", "Button_Green_Large", -232f, out Button claim, out RectTransform claimFace);
            TMP_Text claimText = AddText(Child("Label", claimFace), "Claim", "Green", 84f);
            Stretch(claimText.rectTransform);

            RectTransform doubleSlot = BuildButton(
                panel, "Double", "Button_Blue_Glossy", 232f, out Button twice, out RectTransform doubleFace);
            AddSheen(doubleFace);
            Image coin = AddImage(Child("Coin", doubleFace), atlas["Coin"], Color.white);
            Place(coin.rectTransform, Center, -62f, 6f, 112f, 112f);
            TMP_Text doubleText = AddText(Child("Label", doubleFace), "x2", "Blue", 84f);
            Place(doubleText.rectTransform, Center, 74f, 6f, 160f, 110f);
            Image clapper = AddImage(Child("AdIcon", doubleFace), atlas["Rw"], Color.white);
            Place(clapper.rectTransform, new Vector2(0f, 1f), 34f, -14f, 118f, 130f);

            Assign(view, "claimSlot", claimSlot);
            Assign(view, "claimButton", claim);
            Assign(view, "doubleSlot", doubleSlot);
            Assign(view, "doubleButton", twice);
        }

        private static RectTransform BuildButton(
            RectTransform panel, string name, string sprite, float x, out Button button, out RectTransform face)
        {
            RectTransform slot = Child(name + "Slot", panel);
            Place(slot, Bottom, x, 670f, 430f, 214f);
            Image image = AddImage(Child(name + "Button", slot), atlas[sprite], Color.white);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = .8f;
            image.raycastTarget = true;
            face = image.rectTransform;
            Stretch(face);

            button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            JuicyButton juice = face.gameObject.AddComponent<JuicyButton>();
            var juiceData = new SerializedObject(juice);
            Assign(juiceData, "tweenConfig", AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath));
            juiceData.ApplyModifiedPropertiesWithoutUndo();
            face.gameObject.AddComponent<ButtonClickSound>();
            return slot;
        }

        private static void AddSheen(RectTransform face)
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
        }

        private static void BuildStreakPanel(
            RectTransform panel, SerializedObject view, MetaRewardConfig metaConfig)
        {
            RectTransform streak = Child("WinStreakPanel", panel);
            streak.anchorMin = Vector2.zero;
            streak.anchorMax = new Vector2(1f, 0f);
            streak.pivot = new Vector2(.5f, 0f);
            // The lower gold edge of the band stays below the screen.
            streak.anchoredPosition = new Vector2(0f, -40f);
            streak.sizeDelta = new Vector2(0f, 500f);
            Image band = AddImage(streak, atlas["BGBanner"], Color.white);
            band.type = Image.Type.Sliced;
            band.raycastTarget = true;

            Image header = AddImage(Child("Header", streak), atlas["Header_Yellow"], Color.white);
            header.type = Image.Type.Sliced;
            header.pixelsPerUnitMultiplier = 1.3f;
            Place(header.rectTransform, Top, 0f, -40f, 400f, 124f);
            TMP_Text headerText = AddText(Child("Label", header.rectTransform), "Win Streak", "Orange", 62f);
            Place(headerText.rectTransform, Center, 0f, 6f, 380f, 80f);

            TMP_Text hint = AddText(Child("Hint", streak), "Beat Levels on your First Try!", "Blue", 50f);
            Place(hint.rectTransform, Top, 0f, -148f, 960f, 70f);

            Image frame = AddImage(Child("Bar", streak), atlas["Bg"], Color.white);
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = .8f;
            Place(frame.rectTransform, Top, 0f, -276f, 880f, 158f);
            WinStreakBarView bar = frame.gameObject.AddComponent<WinStreakBarView>();
            var barData = new SerializedObject(bar);
            AssignAll(barData, "stepFills", BuildSteps(frame.rectTransform, metaConfig.StreakLength));
            barData.ApplyModifiedPropertiesWithoutUndo();

            Image reward = AddImage(Child("RewardIcon", frame.rectTransform), atlas["Icon_Timer_Frozen"], Color.white);
            Place(reward.rectTransform, new Vector2(1f, .5f), -112f, 6f, 124f, 132f);
            TMP_Text amount = AddText(
                Child("Amount", reward.rectTransform), "+" + metaConfig.StreakRewardAmount, "Orange", 62f);
            Place(amount.rectTransform, new Vector2(1f, 0f), -4f, 22f, 100f, 70f);
            amount.color = HighlightColor;

            Assign(view, "streakBar", bar);
            Assign(view, "streakRewardIcon", reward.rectTransform);
        }

        private static RectTransform[] BuildSteps(RectTransform frame, int stepCount)
        {
            const float trackWidth = 640f;
            const float trackHeight = 104f;
            const float padding = 8f;
            Image track = AddImage(Child("Track", frame), atlas["Pill_White_Large"], BarTrackColor);
            track.type = Image.Type.Sliced;
            track.pixelsPerUnitMultiplier = 1.2f;
            Place(track.rectTransform, new Vector2(0f, .5f), 34f + trackWidth * .5f, 0f, trackWidth, trackHeight);

            Image separator = AddImage(Child("Separator", frame), null, BarSeparatorColor);
            Place(separator.rectTransform, new Vector2(0f, .5f), 34f + trackWidth + 20f, 0f, 5f, trackHeight);

            float stepWidth = (trackWidth - padding * 2f) / stepCount;
            var fills = new RectTransform[stepCount];
            for (int index = 0; index < stepCount; index++)
            {
                float left = padding + index * stepWidth;
                if (index > 0)
                {
                    Image divider = AddImage(Child("Divider " + index, track.rectTransform), null, BarDividerColor);
                    Place(divider.rectTransform, new Vector2(0f, .5f), left, 0f, 5f, trackHeight - padding * 2f);
                }

                Image fill = AddImage(Child("Step " + (index + 1), track.rectTransform), atlas["Button_Blue_Pill"], Color.white);
                fill.type = Image.Type.Sliced;
                fill.pixelsPerUnitMultiplier = 1.6f;
                RectTransform rect = fill.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0f, .5f);
                rect.pivot = new Vector2(0f, .5f);
                rect.anchoredPosition = new Vector2(left + 5f, 0f);
                rect.sizeDelta = new Vector2(stepWidth - 10f, trackHeight - padding * 2f);
                fills[index] = rect;
            }

            return fills;
        }

        private static void AddShine(RectTransform parent, float size)
        {
            Image shine = AddImage(Child("Shine", parent), AssetDatabase.LoadAssetAtPath<Sprite>(ShinePath), ShineColor);
            Place(shine.rectTransform, Center, 0f, 0f, size, size);
            RotatingShinePresentation rotation = parent.gameObject.AddComponent<RotatingShinePresentation>();
            var data = new SerializedObject(rotation);
            AssignAll(data, "shineTransforms", new[] { shine.rectTransform });
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void PlaceInScene(GameObject prefab)
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            PrototypeBoard board = FindInScene<PrototypeBoard>(scene);
            RuntimePieceFactoryBootstrap bootstrap = FindInScene<RuntimePieceFactoryBootstrap>(scene);
            var boardData = new SerializedObject(board);
            var previousPanel = (GameObject)boardData.FindProperty("winPanel").objectReferenceValue;

            WinFlowController flow = FindInScene<WinFlowController>(scene);
            if (flow == null)
            {
                Transform parent = previousPanel.transform.parent;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                instance.transform.SetSiblingIndex(previousPanel.transform.GetSiblingIndex() + 1);
                instance.SetActive(false);
                flow = instance.GetComponent<WinFlowController>();
            }

            Assign(boardData, "winFlow", flow);
            boardData.ApplyModifiedPropertiesWithoutUndo();
            var bootstrapData = new SerializedObject(bootstrap);
            // Loaded here because opening a scene unloads assets nothing refers to yet.
            Assign(bootstrapData, "metaRewardConfig", LoadOrCreate<MetaRewardConfig>(MetaConfigPath));
            bootstrapData.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            return scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<T>(true))
                .FirstOrDefault(component => component != null);
        }

        private static void ImportLetters()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(LettersPath);
            ConfigureUiTexture(importer, SpriteImportMode.Multiple);
            var sprites = new SpriteMetaData[TitleLetters.Length];
            for (int index = 0; index < sprites.Length; index++)
            {
                sprites[index] = new SpriteMetaData
                {
                    name = LetterName(index),
                    rect = TitleLetters[index].Rect,
                    alignment = (int)SpriteAlignment.Center,
                    pivot = Center
                };
            }

#pragma warning disable 618 // The replacement needs the 2D Sprite package's editor assembly.
            importer.spritesheet = sprites;
#pragma warning restore 618
            importer.SaveAndReimport();
        }

        private static void ImportSingleSprite(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            ConfigureUiTexture(importer, SpriteImportMode.Single);
            importer.SaveAndReimport();
        }

        private static void ConfigureUiTexture(TextureImporter importer, SpriteImportMode mode)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = mode;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
        }

        private static string LetterName(int index)
        {
            return "Letter " + (index + 1);
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static readonly Vector2 Center = new Vector2(.5f, .5f);
        private static readonly Vector2 Top = new Vector2(.5f, 1f);
        private static readonly Vector2 Bottom = new Vector2(.5f, 0f);

        private static RectTransform Child(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform)) { layer = UiLayer };
            gameObject.transform.SetParent(parent, false);
            return (RectTransform)gameObject.transform;
        }

        private static Image AddImage(RectTransform rect, Sprite sprite, Color color)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text AddText(RectTransform rect, string value, string font, float size)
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

        private static void Place(RectTransform rect, Vector2 anchor, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = Center;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Center;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void Assign(SerializedObject target, string property, Object value)
        {
            if (value == null)
                Debug.LogError($"[WinFlow] Nothing to assign to '{property}' on {target.targetObject.name}.");
            target.FindProperty(property).objectReferenceValue = value;
        }

        private static void AssignAll(SerializedObject target, string property, IReadOnlyList<Object> values)
        {
            SerializedProperty array = target.FindProperty(property);
            array.arraySize = values.Count;
            for (int index = 0; index < values.Count; index++)
                array.GetArrayElementAtIndex(index).objectReferenceValue = values[index];
        }
    }
}
