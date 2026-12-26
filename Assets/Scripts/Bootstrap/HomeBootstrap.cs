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

        [Header("Scene")]
        [SerializeField] private HomeScreenView screenView;
        [SerializeField] private LevelPreviewGraphic levelPreview;
        [Tooltip("2D AudioSource that plays the button clicks.")]
        [SerializeField] private AudioSource soundFeedbackAudioSource;

        private HomeFlowController flow;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            PrototypeBootstrap.EnforcePortraitOrientation();
            HapticFeedbackRuntime.Configure(hapticFeedbackConfig);
            SoundFeedbackRuntime.Configure(soundFeedbackConfig, soundFeedbackAudioSource);
            GravityLevelRuntime.ConfigureLevelSequence(levelSequence);
            flow = new HomeFlowController(screenView, StartLevel);
        }

        private void Start()
        {
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level != null)
                levelPreview.Show(level, pieceVisualConfig);

            IPlayerMetaService meta = new PlayerMetaService(
                metaRewardConfig, BoosterInventoryRuntime.Current, new PlayerPrefsMetaPersistence());
            int levelNumber = GravityLevelRuntime.CurrentLevelNumber;
            screenView.Show(new HomeScreenState(
                levelNumber,
                GravityLevelRuntime.CurrentPlayerCoinAmount,
                meta.WinStreak,
                meta.PiggyBankCoins,
                metaRewardConfig.PiggyBankCapacity,
                LevelChestRules.Resolve(levelNumber, metaRewardConfig.LevelChestInterval)));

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
            flow?.Dispose();
            SoundFeedbackRuntime.Release(soundFeedbackAudioSource);
        }

        private void StartLevel()
        {
            SplashSceneLoader.LoadViaSplash(uiFlowConfig.GameplaySceneName);
        }
    }
}
