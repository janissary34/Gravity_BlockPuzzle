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
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Builds the Home scene with its reward collection and the look the loading cover shows
    /// between screens. The
    /// cover's start-up picture stays untouched for the UiFlowConfig switch.
    /// </summary>
    internal static partial class HomeFlowAuthoring
    {
        private const string ScenePath = "Assets/Scenes/Home.unity";
        private const string LoadingPrefabPath = "Assets/MainPrefabs/LoadingScreen.prefab";
        private const string SettingsPanelPath = "Assets/MainPrefabs/UI/Settings_Panel.prefab";
        private const string ArtPath = "Assets/Art/UI/Home/";
        private const string MedallionPath = "Assets/Art/UI/WinFlow/Medallion.png";
        private const string GearPath = "Assets/Art/Shredder/shredder-disc-v1.png";
        private const string BrickSheetPath = "Assets/Art/BrickBlocks.png";
        private const string BrickSpriteName = "BB_1X1";
        private const string SequencePath = "Assets/Resources/LevelSequence.asset";
        private const string PieceVisualsPath = "Assets/PieceVisualConfig.asset";
        private const string SoundConfigPath = "Assets/Config/Presentation/SoundFeedbackConfig.asset";
        private const string HapticConfigPath = "Assets/HapticFeedbackConfig.asset";
        private const string CollectConfigPath = "Assets/Config/Presentation/HomeRewardCollectConfig.asset";
        private const string IdleMotionConfigPath = "Assets/Config/Presentation/HomeIdleMotionConfig.asset";
        private const string CoinFlightConfigPath = "Assets/Config/Presentation/HomeCoinRewardConfig.asset";
        private const string SparklePath = "Assets/Art/glow2-sprite.png";

        private const string ShopTabName = "ToyShop";
        private const string ShopTabSlotName = ShopTabName + "Slot";
        private const string LoadingLookName = "TransitionLook";
        private const string LockedTabSuffix = " (Soon)";
        private const string LockedShopTabName = "Trophy" + LockedTabSuffix;
        private const int IconCellSize = 200;

        private static readonly Vector2 ReferenceResolution = new Vector2(1125f, 2436f);
        private static readonly Color BackdropColor = new Color(.165f, .11f, .47f, 1f);
        private static readonly Color LoadingEdgeColor = new Color(.2f, .075f, .56f, 1f);
        private static readonly Color LoadingLightColor = new Color(.56f, .3f, 1f, .9f);
        private static readonly Color LoadingPatternColor = new Color(.75f, .6f, 1f, .16f);
        private static readonly Color LoadingGearColor = new Color(.76f, .69f, 1f, 1f);
        private static readonly Color TrackColor = new Color(.12f, .07f, .32f, 1f);
        private static readonly Color LockedTint = new Color(.82f, .8f, .95f, .85f);
        private static readonly Color AmountColor = new Color(1f, .95f, .78f, 1f);
        private static readonly Color SparkleColor = new Color(1f, .83f, .46f, .8f);
        private static readonly Color LockedTextColor = new Color(.78f, .74f, .95f, 1f);

        /// <summary>Cells of HomeIcons.png; the grey ones stand for features that do not exist yet.</summary>
        private static readonly SpritePiece[] Icons =
        {
            Icon("Gift", 0, 0), Icon("NoAds", 1, 0), Icon("Key", 2, 0), Icon("Crown", 3, 0),
            Icon("Shop", 0, 1), Icon("Quest", 1, 1), Icon("Trophy", 2, 1), Icon("Friends", 3, 1),
            Icon("House", 0, 2), Icon("Avatar", 1, 2), Icon("Lock", 2, 2), Icon("LevelGift", 3, 2),
            Icon("PiggyBank", 0, 3)
        };

        private static Dictionary<string, Sprite> atlas;
        private static Dictionary<string, Sprite> icons;

        [MenuItem("Gravity Puzzle/UI Flow/Build Home And Loading Look")]
        private static void BuildFromMenu()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog(
                    "Build Home And Loading Look",
                    "This rebuilds Home.unity and the loading cover's transition look and discards manual changes to them.",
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
            ImportPieces(ArtPath + "HomeIcons.png", Icons);
            ImportSingleSprite(ArtPath + "HomeBackground.png");
            ImportSingleSprite(ArtPath + "SoftLight.png");
            ImportSingleSprite(ArtPath + "Spark.png");
            ImportSlicedSprite(ArtPath + "ButtonFlash.png", 100);
            ImportTiledSprite(ArtPath + "BrickPattern.png");
            AddBuildSounds();
            // Uses a scene of its own, so it comes before the one built here.
            ToyThumbnailAuthoring.Refresh();

            BuildLoadingLook();
            BuildScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[UI Flow] Built " + ScenePath + " and the transition look of " + LoadingPrefabPath);
        }

        private static SpritePiece Icon(string name, int column, int rowFromTop)
        {
            const int rows = 4;
            return new SpritePiece(
                name, column * IconCellSize, (rows - 1 - rowFromTop) * IconCellSize, IconCellSize, IconCellSize);
        }

        private static void LoadSharedSprites()
        {
            atlas = LoadSprites(AtlasPath);
            icons = LoadSprites(ArtPath + "HomeIcons.png");
        }

        // ---------------------------------------------------------------- loading cover

        private static void BuildLoadingLook()
        {
            LoadSharedSprites();
            GameObject root = PrefabUtility.LoadPrefabContents(LoadingPrefabPath);
            try
            {
                Transform previous = root.transform.Find(LoadingLookName);
                if (previous != null)
                    Object.DestroyImmediate(previous.gameObject);
                Object[] startupLook = root.transform.Cast<Transform>()
                    .Select(child => (Object)child.gameObject).ToArray();

                RectTransform look = Child(LoadingLookName, root.transform);
                Stretch(look);
                Stretch(AddImage(Child("Backdrop", look), null, LoadingEdgeColor).rectTransform);
                Image light = AddImage(Child("Light", look), LoadSprite(ArtPath + "SoftLight.png"), LoadingLightColor);
                Place(light.rectTransform, Center, 0f, 100f, 2300f, 2300f);

                // Larger than any screen, so its tilted edges never show.
                Image pattern = AddImage(
                    Child("Pattern", look), LoadSprite(ArtPath + "BrickPattern.png"), LoadingPatternColor);
                pattern.type = Image.Type.Tiled;
                Place(pattern.rectTransform, Center, 0f, 0f, 3400f, 3400f);
                pattern.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -16f);

                AddGears(look);
                Image block = AddImage(Child("Block", look), atlas["Rainbow"], Color.white);
                // High enough that the turning teeth never reach it.
                Place(block.rectTransform, Center, 0f, 445f, 440f, 492f);

                TMP_Text text = AddText(Child("Text", look), "Loading...", "Blue", 110f);
                Place(text.rectTransform, Center, 0f, -390f, 900f, 160f);
                look.gameObject.SetActive(false);

                var data = new SerializedObject(root.GetComponent<SplashScreenController>());
                Assign(data, "flowConfig", LoadOrCreate<UiFlowConfig>(FlowConfigPath));
                AssignAll(data, "startupLook", startupLook);
                Assign(data, "transitionLook", look.gameObject);
                data.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, LoadingPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Two meshing shredder gears. The right one is mirrored, so one rotation turns them both ways.</summary>
        private static void AddGears(RectTransform look)
        {
            const float size = 500f;
            const float halfDistance = 208f;
            RectTransform holder = Child("Gears", look);
            Place(holder, Center, 0f, -70f, size, size);
            Sprite gearSprite = LoadSprite(GearPath);
            var gears = new Object[2];
            for (int index = 0; index < gears.Length; index++)
            {
                bool mirrored = index == 1;
                RectTransform side = Child(mirrored ? "Right" : "Left", holder);
                Place(side, Center, mirrored ? halfDistance : -halfDistance, 0f, size, size);
                side.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
                Image gear = AddImage(Child("Gear", side), gearSprite, LoadingGearColor);
                Place(gear.rectTransform, Center, 0f, 0f, size, size);
                // Half a tooth, so the teeth meet in the gaps.
                gear.rectTransform.localRotation = Quaternion.Euler(0f, 0f, mirrored ? 22.5f : 0f);
                gears[index] = gear.rectTransform;
            }

            RotatingShinePresentation rotation = holder.gameObject.AddComponent<RotatingShinePresentation>();
            var data = new SerializedObject(rotation);
            AssignAll(data, "shineTransforms", gears);
            data.FindProperty("rotationDuration").floatValue = 5f;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- home scene

        private static void BuildScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Opening a scene unloads assets nothing refers to yet.
            LoadSharedSprites();
            LivesAuthoring.BuildPopup();
            MetaRewardConfig metaConfig = LoadOrCreate<MetaRewardConfig>(MetaConfigPath);
            var catalog = AssetDatabase.LoadAssetAtPath<BuildStructureCatalog>(BuildStructureAuthoring.CatalogPath);

            BuildCamera();
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            eventSystem.transform.SetAsLastSibling();

            RectTransform canvas = BuildCanvas();
            Image background = AddImage(
                Child("Background", canvas), LoadSprite(ArtPath + "HomeBackground.png"), Color.white);
            // As wide as a 4:3 tablet at this height; phones show the middle.
            Place(background.rectTransform, Center, 0f, 0f, 1827f, 2436f);

            RectTransform tabs = BuildTabs(canvas, catalog);
            RectTransform safeArea = Child("SafeArea", canvas);
            Stretch(safeArea);
            UISafeArea safeAreaFitter = safeArea.gameObject.AddComponent<UISafeArea>();
            var safeAreaData = new SerializedObject(safeAreaFitter);
            // The tab band runs to the screen edge, and everything above is measured from it.
            safeAreaData.FindProperty("applyBottom").boolValue = false;
            safeAreaData.ApplyModifiedPropertiesWithoutUndo();
            Stretch(safeArea);
            tabs.SetAsLastSibling();

            HomeScreenView view = safeArea.gameObject.AddComponent<HomeScreenView>();
            var viewData = new SerializedObject(view);
            RectTransform medallion = BuildMedallion(
                canvas, viewData, out LevelPreviewGraphic preview, out BuildStructureGraphic structure);
            medallion.SetSiblingIndex(background.transform.GetSiblingIndex() + 1);
            HomeRewardCollectView collect = BuildCollectView(canvas, view);
            collect.transform.SetSiblingIndex(background.transform.GetSiblingIndex() + 1);
            var collectData = new SerializedObject(collect);
            Assign(collectData, "middlePicture", preview.transform.parent);
            Assign(collectData, "buildBlockTarget", medallion.Find("BlockBadge"));
            BuildSideItems(canvas, viewData, collectData);
            BuildTopBar(safeArea, viewData, out SettingsPanelButton settings);
            Assign(collectData, "livesPill", safeArea.Find("TopBar/Lives"));
            BuildLevelProgress(safeArea, viewData);
            BuildPlayArea(safeArea, viewData, collectData, metaConfig);
            Assign(viewData, "shopButton", tabs.Find(ShopTabSlotName + "/" + ShopTabName).GetComponent<Button>());
            Assign(viewData, "lockedShop", tabs.Find(LockedShopTabName).gameObject);
            viewData.ApplyModifiedPropertiesWithoutUndo();
            BuildCollectEffects(canvas, safeArea, tabs, collectData);
            collectData.ApplyModifiedPropertiesWithoutUndo();
            HomeIdleMotionView idleMotion = BuildIdleMotion(canvas, safeArea, tabs, medallion);
            idleMotion.transform.SetSiblingIndex(background.transform.GetSiblingIndex() + 1);
            BuildSettingsPanel(canvas, settings);
            BuildScreenView buildScreen = BuildBuildScreen(canvas, medallion, out BuildScreenConfig buildConfig);
            ToyShelfCelebrationView shelfCelebration =
                BuildShelfCelebration((RectTransform)buildScreen.transform, catalog);
            ToyShopView toyShop = BuildToyShop(canvas, catalog);
            LevelChestView levelChest = BuildLevelChest(canvas);
            HomeTutorialView tutorial = BuildTutorial(
                canvas, medallion, safeArea.Find("TopBar/Lives"), buildScreen, catalog);
            OutOfLivesPopup outOfLives = LivesAuthoring.AddPopup(canvas);
            BuildBootstrap(
                view, collect, preview, structure, buildScreen, buildConfig, metaConfig, outOfLives, tutorial,
                catalog, toyShop, shelfCelebration, idleMotion, levelChest);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
        }

        private static void BuildCamera()
        {
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            cameraObject.AddComponent<UniversalAdditionalCameraData>();
            Camera camera = cameraObject.GetComponent<Camera>();
            // The overlay canvas draws the whole screen; the camera only clears it.
            camera.orthographic = true;
            camera.cullingMask = 0;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = BackdropColor;
        }

        private static RectTransform BuildCanvas()
        {
            var canvasObject = new GameObject(
                "HomeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = UiLayer };
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 1f;
            return (RectTransform)canvasObject.transform;
        }

        private static void BuildTopBar(
            RectTransform safeArea, SerializedObject viewData, out SettingsPanelButton settings)
        {
            RectTransform bar = Child("TopBar", safeArea);
            Place(bar, Top, 0f, -118f, 1044f, 190f);
            Image avatar = AddImage(Child("Avatar", bar), icons["Avatar"], Color.white);
            Place(avatar.rectTransform, Center, -418f, 0f, 188f, 188f);

            RectTransform lives = LivesAuthoring.AddLivesPill(bar, atlas);
            Place(lives, Center, -152f, 0f, lives.sizeDelta.x, lives.sizeDelta.y);
            RectTransform coinPill = AddPill(bar, atlas, "Coins", 300f, "Coin", new Vector2(104f, 104f), "0", 54f);
            Place(coinPill, Center, 178f, 0f, coinPill.sizeDelta.x, coinPill.sizeDelta.y);
            Assign(viewData, "coinText", coinPill.Find("Value").GetComponent<TMP_Text>());

            Image frame = AddImage(Child("SettingsButton", bar), atlas["settingsBG"], Color.white);
            Place(frame.rectTransform, Center, 448f, 0f, 134f, 134f);
            Image face = AddImage(Child("Face", frame.rectTransform), atlas["SettingsButon"], Color.white);
            Place(face.rectTransform, Center, 0f, 0f, 118f, 118f);
            Image gear = AddImage(Child("Icon", face.rectTransform), atlas["SettingsIcon"], Color.white);
            Place(gear.rectTransform, Center, 0f, 2f, 66f, 65f);
            Button button = AddButton(face);
            settings = face.gameObject.AddComponent<SettingsPanelButton>();
            var settingsData = new SerializedObject(settings);
            Assign(settingsData, "settingsButton", button);
            settingsData.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildLevelProgress(RectTransform safeArea, SerializedObject viewData)
        {
            const float width = 900f;
            const float height = 112f;
            const float inset = 14f;
            Image frame = AddSliced(Child("LevelProgress", safeArea), "Slider", 1.6f);
            Place(frame.rectTransform, Top, -50f, -304f, width, height);
            RectTransform track = Child("Track", frame.rectTransform);
            Stretch(track);
            track.offsetMin = new Vector2(inset, inset);
            track.offsetMax = new Vector2(-inset, -inset);
            Assign(viewData, "chestFill", AddFill(track, height - inset * 2f, .72f));

            // Kept inside the bar's round ends at both extremes.
            RectTransform tagTrack = Child("TagTrack", frame.rectTransform);
            Stretch(tagTrack);
            tagTrack.offsetMin = new Vector2(100f, 0f);
            tagTrack.offsetMax = new Vector2(-150f, 0f);
            Image tag = AddSliced(Child("LevelTag", tagTrack), "ButtonHeader3", 1.9f);
            Place(tag.rectTransform, new Vector2(.5f, 0f), 0f, -30f, 190f, 78f);
            TMP_Text tagText = AddText(Child("Text", tag.rectTransform), "Lv. 1", "Blue", 46f);
            Place(tagText.rectTransform, Center, 0f, 3f, 180f, 64f);
            Assign(viewData, "levelTag", tag.rectTransform);
            Assign(viewData, "levelTagText", tagText);

            Image gift = AddImage(Child("Gift", frame.rectTransform), LoadSprite(ClosedChestPath), Color.white);
            Place(gift.rectTransform, new Vector2(1f, .5f), 18f, 16f, 176f, 176f);
            TMP_Text target = AddText(Child("TargetLevel", gift.rectTransform), "Lv. 20", "Orange", 50f);
            Place(target.rectTransform, new Vector2(.5f, 0f), 0f, 8f, 180f, 74f);
            Assign(viewData, "chestLevelText", target);
        }

        private static void BuildSideItems(
            RectTransform canvas, SerializedObject viewData, SerializedObject collectData)
        {
            const float x = 428f;
            const float top = 470f;
            const float step = 250f;
            BuildLockedItem(canvas, "DailyGift", "Gift", -x, top);
            BuildLockedItem(canvas, "Events", "Crown", -x, top - step);
            BuildLockedItem(canvas, "KeyChest", "Key", x, top - step);
            BuildLockedItem(canvas, "NoAds", "NoAds", x, top - step * 2f);

            RectTransform piggy = Child("PiggyBank", canvas);
            Place(piggy, Center, x, top, 170f, 200f);
            Image chest = AddImage(Child("Icon", piggy), icons["PiggyBank"], Color.white);
            Place(chest.rectTransform, Center, 0f, 28f, 158f, 158f);
            Assign(collectData, "piggyBankIcon", chest.rectTransform);
            Image frame = AddSliced(Child("Bar", piggy), "Slider", 3.4f);
            Place(frame.rectTransform, Bottom, 0f, 26f, 184f, 58f);
            RectTransform track = Child("Track", frame.rectTransform);
            Stretch(track);
            track.offsetMin = new Vector2(7f, 7f);
            track.offsetMax = new Vector2(-7f, -7f);
            Assign(viewData, "piggyBankFill", AddFill(track, 44f, 1.45f));
            TMP_Text amount = AddText(Child("Amount", frame.rectTransform), "0/3000", "Blue", 34f);
            Place(amount.rectTransform, Center, 0f, 2f, 190f, 48f);
            Assign(viewData, "piggyBankText", amount);
        }

        /// <summary>A bar fill that keeps its round ends however short it gets.</summary>
        private static RectTransform AddFill(RectTransform track, float height, float pixelsPerUnitMultiplier)
        {
            track.offsetMax -= new Vector2(height, 0f);
            RectTransform fill = AddSliced(Child("Fill", track), "Button_Blue_Pill", pixelsPerUnitMultiplier).rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(.5f, 1f);
            fill.pivot = new Vector2(0f, .5f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = new Vector2(height, 0f);
            return fill;
        }

        /// <summary>A place for a feature that does not exist yet. It takes no input.</summary>
        private static void BuildLockedItem(RectTransform canvas, string name, string icon, float x, float y)
        {
            RectTransform item = Child(name + " (Soon)", canvas);
            Place(item, Center, x, y, 170f, 200f);
            Image image = AddImage(Child("Icon", item), icons[icon], LockedTint);
            Place(image.rectTransform, Center, 0f, 28f, 146f, 146f);
            AddLock(image.rectTransform, 58f);
            Image pill = AddSliced(Child("Pill", item), "Pill_White_Small", 1.1f);
            pill.color = TrackColor;
            // The sprite's cut-out is wider than its picture on the right.
            const float pictureOffset = 13f;
            Place(pill.rectTransform, Bottom, pictureOffset, 26f, 156f, 50f);
            TMP_Text text = AddText(Child("Text", pill.rectTransform), "Soon", "BlueDark", 34f);
            text.color = LockedTextColor;
            Place(text.rectTransform, Center, -pictureOffset, 1f, 140f, 46f);
        }

        private static void BuildPlayArea(
            RectTransform safeArea, SerializedObject viewData, SerializedObject collectData, MetaRewardConfig metaConfig)
        {
            const float streakScale = .68f;
            WinStreakBarView streak = BuildStreakBar(safeArea, atlas, metaConfig, out RectTransform rewardIcon);
            streak.name = "WinStreak";
            Place((RectTransform)streak.transform, Bottom, 0f, 738f, StreakBarWidth, StreakBarHeight);
            streak.transform.localScale = new Vector3(streakScale, streakScale, 1f);
            Assign(viewData, "streakBar", streak);
            Assign(collectData, "streakBar", streak);
            Assign(collectData, "streakRewardIcon", rewardIcon);

            RectTransform slot = Child("PlaySlot", safeArea);
            Place(slot, Bottom, 0f, 528f, 580f, 236f);
            Image face = AddSliced(Child("PlayButton", slot), "Button_Green_Large", .72f);
            Stretch(face.rectTransform);
            TMP_Text text = AddText(Child("Text", face.rectTransform), "Level 1", "Green", 104f);
            Place(text.rectTransform, Center, 0f, 8f, 520f, 150f);
            Assign(viewData, "playButton", AddButton(face));
            Assign(viewData, "playButtonText", text);
            AddSheen(face.rectTransform);

            Image flash = AddImage(Child("Flash", slot), LoadSprite(ArtPath + "ButtonFlash.png"), Color.white);
            flash.type = Image.Type.Sliced;
            flash.pixelsPerUnitMultiplier = .9f;
            Stretch(flash.rectTransform);
            // The sprite's soft edge lies outside the button.
            flash.rectTransform.offsetMin = new Vector2(-34f, -30f);
            flash.rectTransform.offsetMax = new Vector2(34f, 38f);
            flash.gameObject.SetActive(false);
            Assign(collectData, "playSlot", slot);
            Assign(collectData, "buttonFlash", flash);
        }

        /// <summary>The tap area lies right above the background, so every button stays in front of it.</summary>
        private static HomeRewardCollectView BuildCollectView(RectTransform canvas, HomeScreenView screen)
        {
            Image tapArea = AddImage(Child("RewardCollect", canvas), null, Color.clear);
            Stretch(tapArea.rectTransform);
            HomeRewardCollectView collect = tapArea.gameObject.AddComponent<HomeRewardCollectView>();
            var data = new SerializedObject(collect);
            Assign(data, "config", LoadOrCreate<HomeRewardCollectConfig>(CollectConfigPath));
            Assign(data, "screen", screen);
            Assign(data, "tapArea", tapArea);
            data.ApplyModifiedPropertiesWithoutUndo();
            return collect;
        }

        /// <summary>Everything that flies, on a canvas of its own so the screen below is not rebuilt.</summary>
        private static void BuildCollectEffects(
            RectTransform canvas, RectTransform safeArea, RectTransform tabs, SerializedObject collectData)
        {
            RectTransform effects = Child("CollectEffects", canvas);
            Stretch(effects);
            effects.gameObject.AddComponent<Canvas>();
            Sprite spark = LoadSprite(ArtPath + "Spark.png");
            Transform slot = safeArea.Find("PlaySlot");
            Transform piggy = canvas.Find("PiggyBank");
            Transform coinPill = safeArea.Find("TopBar/Coins");

            // Follows the button's place, which hangs from the bottom of the screen.
            SparkBurstGraphic buttonSparks = AddSparks(effects, "ButtonSparks", spark, 64, 30f, 66f, 140f);
            Place(buttonSparks.rectTransform, Bottom, 0f, ((RectTransform)slot).anchoredPosition.y, 590f, 240f);
            Assign(collectData, "buttonSparks", buttonSparks);

            Vector2 piggyPosition = ((RectTransform)piggy).anchoredPosition + new Vector2(0f, 28f);
            SparkBurstGraphic piggySparks = AddSparks(effects, "PiggySparks", spark, 14, 36f, 72f, 100f);
            piggySparks.color = HighlightColor;
            Place(piggySparks.rectTransform, Center, piggyPosition.x, piggyPosition.y, 90f, 90f);
            Assign(collectData, "piggySparks", piggySparks);

            Transform target = tabs.Find("Quest (Soon)");
            Vector2 targetPosition = ((RectTransform)target).anchoredPosition;
            SparkBurstGraphic blockSparks = AddSparks(effects, "BlockSparks", spark, 16, 38f, 78f, 110f);
            blockSparks.color = HighlightColor;
            Place(blockSparks.rectTransform, Bottom, targetPosition.x, targetPosition.y, 90f, 90f);
            Assign(collectData, "blockSparks", blockSparks);
            Assign(collectData, "tabBlockTarget", target);

            // Below the amounts, so the coins never hide a number.
            BuildCoinFlight(effects, coinPill, collectData);
            TMP_Text coinAmount = AddAmount(effects, "CoinAmount", 0f, 215f);
            Assign(collectData, "coinAmountText", coinAmount);
            TMP_Text blockAmount = AddAmount(effects, "BlockAmount", 0f, 40f);
            Assign(collectData, "blockAmountText", blockAmount);
            Image block = AddImage(Child("Block", effects), atlas["Rainbow"], Color.white);
            Place(block.rectTransform, Center, 0f, -80f, 152f, 170f);
            block.gameObject.SetActive(false);
            Assign(collectData, "block", block.rectTransform);

            Image piggyCoin = AddImage(Child("PiggyCoin", effects), atlas["Coin"], Color.white);
            Place(piggyCoin.rectTransform, Center, piggyPosition.x - 140f, piggyPosition.y + 6f, 116f, 116f);
            TMP_Text piggyText = AddText(Child("Amount", piggyCoin.rectTransform), "+50", "BlueDark", 58f);
            Place(piggyText.rectTransform, Bottom, 0f, -10f, 170f, 66f);
            piggyCoin.gameObject.SetActive(false);
            Assign(collectData, "piggyCoin", piggyCoin.rectTransform);
            Assign(collectData, "piggyCoinText", piggyText);

        }

        private static void BuildCoinFlight(RectTransform effects, Transform coinPill, SerializedObject collectData)
        {
            CoinRewardPresentationConfig config = LoadOrCreate<CoinRewardPresentationConfig>(CoinFlightConfigPath, asset =>
            {
                var tuning = new SerializedObject(asset);
                tuning.FindProperty("coinCount").intValue = 8;
                tuning.FindProperty("burstRadius").floatValue = 100f;
                tuning.FindProperty("burstDuration").floatValue = .28f;
                tuning.FindProperty("flightStagger").floatValue = .09f;
                tuning.ApplyModifiedPropertiesWithoutUndo();
            });
            RectTransform layer = Child("CoinFlight", effects);
            Stretch(layer);
            RectTransform source = Child("CoinSource", effects);
            Place(source, Center, 0f, 130f, 10f, 10f);
            Image coin = AddImage(Child("Coin", layer), atlas["Coin"], Color.white);
            Place(coin.rectTransform, Center, 0f, 0f, 104f, 104f);
            coin.gameObject.SetActive(false);
            Image sparkle = AddImage(Child("Sparkle", layer), LoadSprite(SparklePath), SparkleColor);
            Place(sparkle.rectTransform, Center, 0f, 0f, 190f, 190f);
            sparkle.gameObject.SetActive(false);

            WinCoinRewardPresentation flight = layer.gameObject.AddComponent<WinCoinRewardPresentation>();
            var data = new SerializedObject(flight);
            Assign(data, "config", config);
            Assign(data, "flightSource", source);
            Assign(data, "hudTarget", coinPill.Find("Icon"));
            Assign(data, "hudAmountText", coinPill.Find("Value").GetComponent<TMP_Text>());
            Assign(data, "coinTemplate", coin);
            Assign(data, "sparkleTemplate", sparkle);
            data.ApplyModifiedPropertiesWithoutUndo();
            Assign(collectData, "coinFlight", flight);
            Assign(collectData, "coinFlightConfig", config);
            Assign(collectData, "coinSource", source);
        }

        private static TMP_Text AddAmount(RectTransform effects, string name, float x, float y)
        {
            TMP_Text text = AddText(Child(name, effects), "+0", "Orange", 112f);
            text.color = AmountColor;
            Place(text.rectTransform, Center, x, y, 420f, 140f);
            text.gameObject.SetActive(false);
            return text;
        }

        private static SparkBurstGraphic AddSparks(
            RectTransform effects, string name, Sprite spark, int count, float minSize, float maxSize, float travel)
        {
            SparkBurstGraphic sparks = Child(name, effects).gameObject.AddComponent<SparkBurstGraphic>();
            sparks.raycastTarget = false;
            var data = new SerializedObject(sparks);
            Assign(data, "sparkSprite", spark);
            data.FindProperty("sparkCount").intValue = count;
            data.FindProperty("minSize").floatValue = minSize;
            data.FindProperty("maxSize").floatValue = maxSize;
            data.FindProperty("travel").floatValue = travel;
            data.ApplyModifiedPropertiesWithoutUndo();
            return sparks;
        }

        private static RectTransform BuildTabs(RectTransform canvas, BuildStructureCatalog catalog)
        {
            const float height = 262f;
            RectTransform tabs = Child("Tabs", canvas);
            tabs.anchorMin = Vector2.zero;
            tabs.anchorMax = new Vector2(1f, 0f);
            tabs.pivot = new Vector2(.5f, 0f);
            tabs.anchoredPosition = Vector2.zero;
            tabs.sizeDelta = new Vector2(0f, height);

            Image band = AddSliced(Child("Band", tabs), "BGBanner", 1f);
            band.raycastTarget = true;
            Stretch(band.rectTransform);
            // Its lower edge line stays below the screen.
            band.rectTransform.offsetMin = new Vector2(-30f, -40f);
            band.rectTransform.offsetMax = new Vector2(30f, 0f);

            BuildLockedTab(tabs, "Shop", -424f);
            BuildLockedTab(tabs, "Quest", -238f);
            BuildLockedTab(tabs, "Trophy", 238f);
            BuildShopTab(tabs, 238f, catalog);
            BuildLockedTab(tabs, "Friends", 424f);

            Image home = AddSliced(Child("Home", tabs), "banner2", 1.1f);
            Place(home.rectTransform, Bottom, 0f, 142f, 270f, 350f);
            Image house = AddImage(Child("Icon", home.rectTransform), icons["House"], Color.white);
            Place(house.rectTransform, Center, 0f, 52f, 176f, 176f);
            TMP_Text label = AddText(Child("Text", home.rectTransform), "Home", "BlueDark", 56f);
            Place(label.rectTransform, Center, 0f, -72f, 240f, 70f);
            return tabs;
        }

        private static void BuildLockedTab(RectTransform tabs, string icon, float x)
        {
            Image image = AddImage(Child(icon + LockedTabSuffix, tabs), icons[icon], LockedTint);
            Place(image.rectTransform, Bottom, x, 152f, 132f, 132f);
            AddLock(image.rectTransform, 54f);
        }

        private static void AddLock(RectTransform icon, float size)
        {
            Image lockImage = AddImage(Child("Lock", icon), icons["Lock"], Color.white);
            Place(lockImage.rectTransform, new Vector2(1f, 0f), -22f, 26f, size, size);
        }

        private static void BuildSettingsPanel(RectTransform canvas, SettingsPanelButton settings)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SettingsPanelPath);
            var panel = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvas);
            panel.SetActive(false);
            var data = new SerializedObject(settings);
            Assign(data, "settingsPanel", panel);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildBootstrap(
            HomeScreenView view, HomeRewardCollectView collect, LevelPreviewGraphic preview,
            BuildStructureGraphic structure, BuildScreenView buildScreen, BuildScreenConfig buildConfig,
            MetaRewardConfig metaConfig, OutOfLivesPopup outOfLives, HomeTutorialView tutorial,
            BuildStructureCatalog catalog, ToyShopView toyShop, ToyShelfCelebrationView shelfCelebration,
            HomeIdleMotionView idleMotion, LevelChestView levelChest)
        {
            var root = new GameObject("HomeBootstrap");
            AudioSource audioSource = AddAudioSource(root);
            AudioSource buildBlockSource = AddAudioSource(root);
            var tweenData = new SerializedObject(root.AddComponent<TweenBootstrap>());
            Assign(tweenData, "tweenConfig", AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath));
            tweenData.ApplyModifiedPropertiesWithoutUndo();

            var data = new SerializedObject(root.AddComponent<HomeBootstrap>());
            Assign(data, "uiFlowConfig", LoadOrCreate<UiFlowConfig>(FlowConfigPath));
            Assign(data, "metaRewardConfig", metaConfig);
            Assign(data, "levelSequence", AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(SequencePath));
            Assign(data, "pieceVisualConfig", AssetDatabase.LoadAssetAtPath<PieceVisualConfig>(PieceVisualsPath));
            Assign(data, "soundFeedbackConfig", AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(SoundConfigPath));
            Assign(data, "hapticFeedbackConfig", AssetDatabase.LoadAssetAtPath<HapticFeedbackConfig>(HapticConfigPath));
            Assign(data, "screenView", view);
            Assign(data, "rewardCollectView", collect);
            Assign(data, "levelPreview", preview);
            Assign(data, "idleMotion", idleMotion);
            Assign(data, "soundFeedbackAudioSource", audioSource);
            Assign(data, "buildStructureCatalog", catalog);
            Assign(data, "buildScreenConfig", buildConfig);
            Assign(data, "buildPreview", structure);
            Assign(data, "buildScreenView", buildScreen);
            Assign(data, "buildBlockAudioSource", buildBlockSource);
            Assign(data, "livesConfig", LivesAuthoring.LoadConfig());
            Assign(data, "livesPill", view.GetComponentInChildren<LivesPillView>(true));
            Assign(data, "outOfLivesPopup", outOfLives);
            Assign(data, "tutorialView", tutorial);
            Assign(data, "toyShopView", toyShop);
            Assign(data, "shelfCelebrationView", shelfCelebration);
            Assign(data, "levelChestView", levelChest);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static AudioSource AddAudioSource(GameObject root)
        {
            AudioSource audioSource = root.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            return audioSource;
        }

        private static void AddToBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(entry => entry.path == ScenePath && entry.enabled))
                return;

            scenes.RemoveAll(entry => entry.path == ScenePath);
            // After the enabled scenes: Splash stays the start scene.
            int position = scenes.FindLastIndex(entry => entry.enabled) + 1;
            scenes.Insert(position, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static Image AddSliced(RectTransform rect, string sprite, float pixelsPerUnitMultiplier)
        {
            return UiAuthoringKit.AddSliced(rect, atlas, sprite, pixelsPerUnitMultiplier);
        }

        private static Sprite LoadSprite(string path)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
