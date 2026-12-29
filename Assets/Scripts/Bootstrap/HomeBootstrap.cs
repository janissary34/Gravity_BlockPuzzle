using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.Views;
using UnityEngine;

namespace GravityPuzzle.Bootstrap
{
    /// <summary>Composition root of the Home scene. It builds no board and no gameplay pools.</summary>
    [DisallowMultipleComponent]
    public sealed class HomeBootstrap : MonoBehaviour
    {
        [Header("Configs")]
        [SerializeField] private UiFlowConfig uiFlowConfig;
        [SerializeField] private MetaRewardConfig metaRewardConfig;
        [Tooltip("The same campaign sequence Scene1 plays.")]
        [SerializeField] private GravityLevelSequence levelSequence;
        [SerializeField] private PieceVisualConfig pieceVisualConfig;
        [SerializeField] private SoundFeedbackConfig soundFeedbackConfig;
        [SerializeField] private HapticFeedbackConfig hapticFeedbackConfig;
        [SerializeField] private BuildStructureCatalog buildStructureCatalog;
        [SerializeField] private BuildScreenConfig buildScreenConfig;

        [Header("Scene")]
        [SerializeField] private HomeScreenView screenView;
        [SerializeField] private HomeRewardCollectView rewardCollectView;
        [SerializeField] private LevelPreviewGraphic levelPreview;
        [SerializeField] private HomeIdleMotionView idleMotion;
        [Tooltip("2D AudioSource that plays the button clicks.")]
        [SerializeField] private AudioSource soundFeedbackAudioSource;

        [Header("Build")]
        [SerializeField] private BuildStructureGraphic buildPreview;
        [SerializeField] private BuildScreenView buildScreenView;
        [Tooltip("2D AudioSource of the block sounds. Their pitch rises, so nothing else may use it.")]
        [SerializeField] private AudioSource buildBlockAudioSource;

        [Header("Toy Shop")]
        [SerializeField] private ToyShopView toyShopView;
        [SerializeField] private ToyShelfCelebrationView shelfCelebrationView;

        [Header("Level Chest")]
        [SerializeField] private LevelChestView levelChestView;

        [Header("Lives")]
        [SerializeField] private LivesConfig livesConfig;
        [SerializeField] private LivesPillView livesPill;
        [SerializeField] private OutOfLivesPopup outOfLivesPopup;

        [Header("Tutorial")]
        [SerializeField] private HomeTutorialView tutorialView;

        private HomeFlowController flow;
        private IPlayerLivesService lives;
        private IPlayerBuildService build;
        private BuildScreenController buildScreen;
        private ToyShopController toyShop;
        private HomeTutorialController tutorial;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            PrototypeBootstrap.EnforcePortraitOrientation();
            HapticFeedbackRuntime.Configure(hapticFeedbackConfig);
            SoundFeedbackRuntime.Configure(
                soundFeedbackConfig, soundFeedbackAudioSource, buildBlockAudioSource: buildBlockAudioSource);
            SoundFeedbackRuntime.EnterMusicPlace(MusicPlace.Home);
            GravityLevelRuntime.ConfigureLevelSequence(levelSequence);
            flow = new HomeFlowController(
                screenView, rewardCollectView, StartLevel, OpenBuildScreen, OpenToyShop, HasLife, ShowOutOfLives);
        }

        private void Start()
        {
            // Loads the saved campaign on the first call, so it comes before everything that shows a level.
            GravityLevelDefinition nextLevel = GravityLevelRuntime.FindLevelToPlay();
            IPlayerMetaService meta = new PlayerMetaService(
                metaRewardConfig, BoosterInventoryRuntime.Current, new PlayerPrefsMetaPersistence());
            build = new PlayerBuildService(
                buildStructureCatalog, meta, new PlayerPrefsBuildPersistence(), GravityLevelRuntime.AwardPlayerCoins);
            ToyShelves shelves = buildStructureCatalog.CreateShelves();
            buildScreen = new BuildScreenController(
                buildScreenView, build, buildScreenConfig, buildStructureCatalog, shelves,
                uiFlowConfig.ShowToyStory ? shelfCelebrationView : null,
                uiFlowConfig.LeaveBuildWithoutBlocks, uiFlowConfig.LeaveBuildOnTapOutside);
            buildScreen.Closed += HandleBuildScreenClosed;
            buildScreen.PlayRequested += flow.Play;
            buildScreenView.OfferPlay(uiFlowConfig.PlayFromBuild);
            ConfigureToyShop(shelves);
            ShowMiddlePicture(nextLevel);
            ConfigureLives();
            if (uiFlowConfig.AnimateHome)
                flow.StateChanged += MoveWhileIdle;
            ConfigureTutorial();

            int levelNumber = GravityLevelRuntime.CurrentLevelNumber;
            var current = new HomeScreenState(
                levelNumber,
                GravityLevelRuntime.CurrentPlayerCoinAmount,
                meta.WinStreak,
                meta.PiggyBankCoins,
                metaRewardConfig.PiggyBankCapacity,
                LevelChestRules.Resolve(levelNumber, metaRewardConfig.LevelChestInterval),
                build.BlockBalance);
            // Taken in any case, so it cannot come back later.
            bool isFromLevel = meta.TryTakeUnshownReceipt(out LevelRewardReceipt receipt) &&
                LeadsTo(receipt, levelNumber);
            if (isFromLevel && receipt.Chest.IsEarned)
            {
                LevelChestReward chest = receipt.Chest;
                current = current.WithoutCoins(chest.Coins);
                flow.AwaitChest(() => levelChestView.Open(chest, lives != null, () => HandleChestClosed(chest)));
            }

            if (isFromLevel && uiFlowConfig.CollectRewardsOnHome)
            {
                HomeScreenState before = current.Before(
                    receipt, LevelChestRules.Resolve(receipt.LevelNumber, metaRewardConfig.LevelChestInterval));
                rewardCollectView.Prepare(receipt, before, current, uiFlowConfig.ShowBuild);
            }
            else
            {
                screenView.Show(current);
            }

            SplashScreenController cover = SplashScreenController.Instance;
            if (cover != null && cover.IsCovering)
                cover.NotifyLevelReady(flow.CompleteEntrance);
            else
                flow.CompleteEntrance();
        }

        private void OnApplicationPause(bool paused)
        {
            HapticFeedbackRuntime.NotifyApplicationPaused(paused);
            SoundFeedbackRuntime.NotifyApplicationPaused(paused);
        }

        private void OnDestroy()
        {
            tutorial?.Dispose();
            if (flow != null)
                flow.StateChanged -= MoveWhileIdle;
            flow?.Dispose();
            if (buildScreen != null)
            {
                buildScreen.Closed -= HandleBuildScreenClosed;
                if (flow != null)
                    buildScreen.PlayRequested -= flow.Play;
                buildScreen.Dispose();
            }

            if (toyShop != null)
            {
                toyShop.Closed -= HandleToyShopClosed;
                toyShop.Dispose();
            }

            SoundFeedbackRuntime.Release(soundFeedbackAudioSource, buildBlockAudioSource: buildBlockAudioSource);
        }

        private void MoveWhileIdle(HomeFlowState state)
        {
            if (state == HomeFlowState.Idle)
                idleMotion.Play();
            else
                idleMotion.Stop();
        }

        private void ShowMiddlePicture(GravityLevelDefinition nextLevel)
        {
            bool showsBuild = uiFlowConfig.ShowBuild;
            screenView.OfferBuild(showsBuild);
            buildPreview.gameObject.SetActive(showsBuild);
            levelPreview.gameObject.SetActive(!showsBuild);
            if (showsBuild)
                buildPreview.Show(build.Current, build.PlacedBlocks);
            else if (nextLevel != null)
                levelPreview.Show(nextLevel, pieceVisualConfig);
        }

        private void HandleChestClosed(LevelChestReward chest)
        {
            int balance = GravityLevelRuntime.CurrentPlayerCoinAmount;
            if (chest.Coins > 0)
                rewardCollectView.CollectChestCoins(balance - chest.Coins, balance);
            flow.ReturnToIdle();
        }

        private void OpenBuildScreen()
        {
            buildScreen.Open();
        }

        private void HandleBuildScreenClosed()
        {
            buildPreview.Show(build.Current, build.PlacedBlocks);
            screenView.ShowBlocks(build.BlockBalance);
            screenView.ShowCoins(GravityLevelRuntime.CurrentPlayerCoinAmount);
            flow.ReturnToIdle();
        }

        private void ConfigureToyShop(ToyShelves shelves)
        {
            screenView.OfferShop(uiFlowConfig.ShowToyShop);
            if (!uiFlowConfig.ShowToyShop)
                return;

            toyShop = new ToyShopController(toyShopView, build, buildStructureCatalog, shelves);
            toyShop.Closed += HandleToyShopClosed;
        }

        private void OpenToyShop()
        {
            toyShop.Open();
        }

        private void HandleToyShopClosed()
        {
            flow.ReturnToIdle();
        }

        private void ConfigureLives()
        {
            // Attempts in a level previewed from the editor cost nothing, so a life is not needed either.
            bool usesLives = uiFlowConfig.UseLives && !GravityLevelRuntime.IsEditorLevelPreview;
            screenView.OfferLives(usesLives);
            if (!usesLives)
                return;

            lives = new PlayerLivesService(
                livesConfig, new PlayerPrefsLivesPersistence(), GravityLevelRuntime.TrySpendPlayerCoins);
            livesPill.Configure(lives);
            outOfLivesPopup.Configure(lives, RewardedAds.Create());
        }

        private void ConfigureTutorial()
        {
            bool tellsStory = uiFlowConfig.ShowToyStory && !ToyStoryProgress.IsTold;
            bool isTutorialOpen = uiFlowConfig.ShowHomeTutorial && !HomeTutorialProgress.IsFinished;
            bool explainsBuild = isTutorialOpen && uiFlowConfig.ShowBuild;
            bool explainsLives = isTutorialOpen && uiFlowConfig.UseLives;
            if (!(tellsStory || explainsBuild || explainsLives))
                return;

            tutorialView.SetWinsForUnlimitedLives(livesConfig.StreakStep);
            tutorial = new HomeTutorialController(
                tutorialView, flow, buildScreen, build, tellsStory, explainsBuild, explainsLives,
                ToyStoryProgress.SaveTold, HomeTutorialProgress.SaveFinished);
        }

        private bool HasLife()
        {
            return lives == null || lives.CanPlay;
        }

        private void ShowOutOfLives()
        {
            outOfLivesPopup.Open(HandleOutOfLivesClosed, HandleOutOfLivesClosed);
        }

        private void HandleOutOfLivesClosed()
        {
            screenView.ShowCoins(GravityLevelRuntime.CurrentPlayerCoinAmount);
            flow.ReturnToIdle();
        }

        /// <summary>
        /// False for a receipt left over from another path. The campaign starts over after its last level.
        /// </summary>
        private static bool LeadsTo(in LevelRewardReceipt receipt, int levelNumber)
        {
            int levelCount = Mathf.Max(1, GravityLevelRuntime.CampaignLevelCount);
            return receipt.LevelNumber % levelCount + 1 == levelNumber;
        }

        private void StartLevel()
        {
            SplashSceneLoader.LoadViaSplash(uiFlowConfig.GameplaySceneName);
        }
    }
}
