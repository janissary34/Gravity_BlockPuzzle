using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>The Home medallion and the screen behind it that builds the structures.</summary>
    internal static partial class HomeFlowAuthoring
    {
        private const string BuildConfigPath = "Assets/Config/Presentation/BuildScreenConfig.asset";
        private const string BuildBlockClipPath = "Assets/Sounds/BuildBlockTok.wav";
        private const string StructureFinishedClipPath = "Assets/Sounds/Level Up Fanfare.mp3";
        private static readonly Color BuildBackdropColor = new Color(.24f, .12f, .62f, 1f);
        private static readonly Color BuildLightColor = new Color(.66f, .42f, 1f, .85f);
        private static readonly Color BuildPatternColor = new Color(.75f, .6f, 1f, .1f);
        private static readonly Color HintColor = new Color(.9f, .86f, 1f, 1f);

        /// <summary>Fills the cues once; clips chosen by hand stay.</summary>
        private static void AddBuildSounds()
        {
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath));
            AddClip(data.FindProperty("buildBlockClips"), BuildBlockClipPath);
            AddClip(data.FindProperty("structureFinishedClips"), StructureFinishedClipPath);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddClip(SerializedProperty clips, string path)
        {
            if (clips.arraySize > 0)
                return;

            clips.arraySize = 1;
            clips.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        /// <summary>The ring is a button; its middle holds the structure, or the next level when building is off.</summary>
        private static RectTransform BuildMedallion(
            RectTransform canvas, SerializedObject viewData,
            out LevelPreviewGraphic preview, out BuildStructureGraphic structure)
        {
            Image ring = AddImage(Child("Medallion", canvas), LoadSprite(MedallionPath), Color.white);
            RectTransform medallion = ring.rectTransform;
            Place(medallion, Center, 0f, 128f, 690f, 690f);
            Assign(viewData, "buildButton", AddButton(ring));

            RectTransform picture = Child("Picture", medallion);
            Place(picture, Center, 0f, 0f, 452f, 452f);
            Sprite brick = LoadSprites(BrickSheetPath)[BrickSpriteName];
            preview = Child("LevelPreview", picture).gameObject.AddComponent<LevelPreviewGraphic>();
            preview.raycastTarget = false;
            Stretch(preview.rectTransform);
            var previewData = new SerializedObject(preview);
            Assign(previewData, "brickSprite", brick);
            previewData.ApplyModifiedPropertiesWithoutUndo();
            structure = AddStructure(picture, brick, 40f, true);
            Stretch(structure.rectTransform);

            Image badge = AddSliced(Child("BlockBadge", medallion), "Button_Green_Large", 1.35f);
            Place(badge.rectTransform, Bottom, 0f, 34f, 268f, 112f);
            Image icon = AddImage(Child("Icon", badge.rectTransform), atlas["Rainbow"], Color.white);
            Place(icon.rectTransform, new Vector2(0f, .5f), 62f, 6f, 78f, 88f);
            TMP_Text count = AddText(Child("Count", badge.rectTransform), "0", "Green", 62f);
            Place(count.rectTransform, Center, 34f, 5f, 150f, 80f);
            Assign(viewData, "blockBadge", badge.gameObject);
            Assign(viewData, "blockCountText", count);
            Assign(viewData, "blockIcon", icon.rectTransform);
            return medallion;
        }

        private static BuildStructureGraphic AddStructure(
            RectTransform parent, Sprite brick, float maxCellSize, bool isFrameRound)
        {
            BuildStructureGraphic structure = Child("Structure", parent).gameObject.AddComponent<BuildStructureGraphic>();
            structure.raycastTarget = false;
            var data = new SerializedObject(structure);
            Assign(data, "brickSprite", brick);
            data.FindProperty("maxCellSize").floatValue = maxCellSize;
            data.FindProperty("isFrameRound").boolValue = isFrameRound;
            data.ApplyModifiedPropertiesWithoutUndo();
            return structure;
        }

        private static BuildScreenView BuildBuildScreen(
            RectTransform canvas, RectTransform medallion, out BuildScreenConfig config)
        {
            config = LoadOrCreate<BuildScreenConfig>(BuildConfigPath);
            RectTransform root = Child("BuildScreen", canvas);
            Stretch(root);
            // A canvas of its own: the blocks in flight change every frame and the rest of Home does not.
            root.gameObject.AddComponent<Canvas>();
            root.gameObject.AddComponent<GraphicRaycaster>();
            BuildScreenView view = root.gameObject.AddComponent<BuildScreenView>();
            var data = new SerializedObject(view);
            Assign(data, "config", config);
            Assign(data, "group", root.gameObject.AddComponent<CanvasGroup>());
            RectMask2D openingMask = root.gameObject.AddComponent<RectMask2D>();
            openingMask.enabled = false;
            Assign(data, "openingMask", openingMask);
            Assign(data, "openOrigin", medallion);
            Assign(data, "outsideButton", AddOutsideButton(BuildBackdrop(root)));

            RectTransform safeArea = Child("SafeArea", root);
            Stretch(safeArea);
            UISafeArea fitter = safeArea.gameObject.AddComponent<UISafeArea>();
            var fitterData = new SerializedObject(fitter);
            fitterData.FindProperty("applyBottom").boolValue = false;
            fitterData.ApplyModifiedPropertiesWithoutUndo();
            Stretch(safeArea);

            BuildStructureArea(safeArea, data, config);
            BuildHeader(safeArea, data);
            BuildControls(safeArea, data);
            BuildFinishedArea(safeArea, data);
            data.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return view;
        }

        /// <summary>A silent button that keeps its size, unlike the ones of the kit.</summary>
        internal static Button AddOutsideButton(Image backdrop)
        {
            Button button = backdrop.gameObject.AddComponent<Button>();
            button.targetGraphic = backdrop;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        private static Image BuildBackdrop(RectTransform root)
        {
            Image backdrop = AddImage(Child("Backdrop", root), null, BuildBackdropColor);
            backdrop.raycastTarget = true;
            Stretch(backdrop.rectTransform);
            Image light = AddImage(Child("Light", root), LoadSprite(ArtPath + "SoftLight.png"), BuildLightColor);
            Place(light.rectTransform, Center, 0f, 150f, 2000f, 2000f);
            Image pattern = AddImage(Child("Pattern", root), LoadSprite(ArtPath + "BrickPattern.png"), BuildPatternColor);
            pattern.type = Image.Type.Tiled;
            Place(pattern.rectTransform, Center, 0f, 0f, 3400f, 3400f);
            pattern.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -16f);
            return backdrop;
        }

        private static void BuildHeader(RectTransform safeArea, SerializedObject data)
        {
            TMP_Text title = AddText(Child("Title", safeArea), "Castle", "Blue", 112f);
            Place(title.rectTransform, Top, 0f, -130f, 700f, 150f);
            Assign(data, "titleText", title);

            Image close = AddImage(Child("CloseButton", safeArea), atlas["Icon_Close_Red"], Color.white);
            Place(close.rectTransform, Top, 436f, -122f, 122f, 122f);
            Assign(data, "closeButton", AddButton(close));

            const float height = 104f;
            const float inset = 13f;
            Image frame = AddSliced(Child("Progress", safeArea), "Slider", 1.7f);
            Place(frame.rectTransform, Top, -56f, -272f, 720f, height);
            RectTransform track = Child("Track", frame.rectTransform);
            Stretch(track);
            track.offsetMin = new Vector2(inset, inset);
            track.offsetMax = new Vector2(-inset, -inset);
            Assign(data, "progressFill", AddFill(track, height - inset * 2f, .78f));
            TMP_Text progress = AddText(Child("Text", frame.rectTransform), "0/0", "Blue", 56f);
            Place(progress.rectTransform, Center, 0f, 2f, 420f, 76f);
            Assign(data, "progressText", progress);

            Image coin = AddImage(Child("Reward", frame.rectTransform), atlas["Coin"], Color.white);
            Place(coin.rectTransform, new Vector2(1f, .5f), 60f, 6f, 138f, 138f);
            TMP_Text reward = AddText(Child("Amount", coin.rectTransform), "100", "Orange", 58f);
            Place(reward.rectTransform, Bottom, 0f, 2f, 200f, 70f);
            Assign(data, "progressRewardText", reward);
        }

        private static void BuildStructureArea(RectTransform safeArea, SerializedObject data, BuildScreenConfig config)
        {
            Sprite brick = LoadSprites(BrickSheetPath)[BrickSpriteName];
            BuildStructureGraphic structure = AddStructure(safeArea, brick, 62f, false);
            Place(structure.rectTransform, Center, 0f, 150f, 940f, 1160f);
            Assign(data, "structure", structure);

            BuildFlightGraphic flight = Child("Flight", structure.transform).gameObject.AddComponent<BuildFlightGraphic>();
            flight.raycastTarget = false;
            Stretch(flight.rectTransform);
            var flightData = new SerializedObject(flight);
            Assign(flightData, "config", config);
            Assign(flightData, "structure", structure);
            flightData.ApplyModifiedPropertiesWithoutUndo();
            Assign(data, "flight", flight);

            SparkBurstGraphic sparks = AddSparks(
                safeArea, "Sparks", LoadSprite(ArtPath + "Spark.png"), 90, 40f, 104f, 330f);
            sparks.color = HighlightColor;
            Place(sparks.rectTransform, Center, 0f, 150f, 620f, 760f);
            Assign(data, "sparks", sparks);
        }

        private static void BuildControls(RectTransform safeArea, SerializedObject data)
        {
            Image pile = AddSliced(Child("BlockPile", safeArea), "Slider", 1.9f);
            Place(pile.rectTransform, Bottom, 0f, 560f, 300f, 104f);
            Image icon = AddImage(Child("Icon", pile.rectTransform), atlas["Rainbow"], Color.white);
            Place(icon.rectTransform, new Vector2(0f, .5f), 50f, 4f, 126f, 140f);
            TMP_Text count = AddText(Child("Count", pile.rectTransform), "0", "Blue", 66f);
            Place(count.rectTransform, Center, 46f, 2f, 170f, 84f);
            Assign(data, "blockPile", pile.rectTransform);
            Assign(data, "blockCountText", count);

            RectTransform buildArea = Child("BuildArea", safeArea);
            Place(buildArea, Bottom, 0f, 350f, 800f, 250f);
            Image face = AddSliced(Child("HoldButton", buildArea), "Button_Green_Large", .72f);
            face.raycastTarget = true;
            Stretch(face.rectTransform);
            HoldButton hold = face.gameObject.AddComponent<HoldButton>();
            JuicyButton juice = face.gameObject.AddComponent<JuicyButton>();
            var juiceData = new SerializedObject(juice);
            Assign(juiceData, "tweenConfig", AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath));
            juiceData.ApplyModifiedPropertiesWithoutUndo();
            TMP_Text label = AddText(Child("Text", face.rectTransform), "Hold to Build", "Green", 104f);
            Place(label.rectTransform, Center, 0f, 8f, 760f, 150f);
            Assign(data, "buildArea", buildArea.gameObject);
            Assign(data, "holdButton", hold);

            BuildEmptyArea(safeArea, data);
        }

        /// <summary>The hint under the empty pile, and the way to the level that fills it again.</summary>
        private static RectTransform BuildEmptyArea(RectTransform safeArea, SerializedObject data)
        {
            RectTransform emptyArea = Child("EmptyArea", safeArea);
            Place(emptyArea, Bottom, 0f, 350f, 1000f, 300f);
            TMP_Text hint = AddText(Child("Text", emptyArea), "", "BlueDark", 58f);
            hint.color = HintColor;
            Place(hint.rectTransform, Center, 0f, 85f, 1000f, 130f);
            Image face = AddSliced(Child("PlayButton", emptyArea), "Button_Green_Large", .72f);
            Place(face.rectTransform, Center, 0f, -95f, 620f, 210f);
            TMP_Text label = AddText(Child("Text", face.rectTransform), "Play", "Green", 104f);
            Place(label.rectTransform, Center, 0f, 8f, 560f, 150f);
            Assign(data, "emptyArea", emptyArea.gameObject);
            Assign(data, "emptyText", hint);
            Assign(data, "playButton", AddButton(face));
            return emptyArea;
        }

        private static void BuildFinishedArea(RectTransform safeArea, SerializedObject data)
        {
            RectTransform area = Child("FinishedArea", safeArea);
            Stretch(area);
            TMP_Text title = AddText(Child("Title", area), "Complete!", "Orange", 168f);
            Place(title.rectTransform, Bottom, 0f, 706f, 1000f, 200f);
            Assign(data, "finishedTitle", title.rectTransform);

            RectTransform reward = Child("Reward", area);
            Place(reward, Bottom, 0f, 556f, 480f, 150f);
            Image coin = AddImage(Child("Coin", reward), atlas["Coin"], Color.white);
            Place(coin.rectTransform, Center, -116f, 0f, 140f, 140f);
            TMP_Text amount = AddText(Child("Amount", reward), "+100", "Orange", 112f);
            amount.color = AmountColor;
            Place(amount.rectTransform, Center, 86f, 0f, 280f, 140f);
            Assign(data, "rewardGroup", reward);
            Assign(data, "rewardText", amount);

            RectTransform slot = Child("ContinueSlot", area);
            Place(slot, Bottom, 0f, 340f, 600f, 230f);
            Image face = AddSliced(Child("ContinueButton", slot), "Button_Green_Large", .72f);
            Stretch(face.rectTransform);
            TMP_Text label = AddText(Child("Text", face.rectTransform), "Continue", "Green", 104f);
            Place(label.rectTransform, Center, 0f, 8f, 540f, 150f);
            Assign(data, "continueSlot", slot);
            Assign(data, "continueButton", AddButton(face));
            Assign(data, "finishedArea", area.gameObject);
        }
    }
}
