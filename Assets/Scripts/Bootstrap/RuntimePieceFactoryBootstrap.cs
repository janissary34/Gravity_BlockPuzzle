using GravityPuzzle.Config;
using System;
using System.Collections;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Infrastructure.Pooling;
using GravityPuzzle.Presentation.Views;
using GravityPuzzle.Presentation.VFX;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace GravityPuzzle.Bootstrap
{
    public sealed class RuntimePieceFactoryBootstrap : MonoBehaviour
    {
        [Header("Piece Pool")]
        [Tooltip("Root prefab with PuzzlePiece, Rigidbody2D, CompositeCollider2D, and LineRenderer.")]
        [SerializeField] private PuzzlePiece blockPiecePrefab;

        [Tooltip("Prefab with VoxelShard, SpriteRenderer, Rigidbody2D, and BoxCollider2D.")]
        [SerializeField] private VoxelShard voxelShardPrefab;

        [Tooltip("Controls the BlockPiece pool prewarm capacity.")]
        [SerializeField] private PoolConfig poolConfig;

        [Header("Level Selection")]
        [Tooltip("Authored campaign sequence. Runtime level selection is supplied from this scene reference.")]
        [SerializeField] private GravityLevelSequence levelSequence;

        [Tooltip("Camera used by the authored level bootstrap.")]
        [SerializeField] private Camera gameplayCamera;

        [Header("Scene Gameplay Dependencies")]
        [Tooltip("The sole board-state owner for the active scene. Author this on the bootstrap object.")]
        [SerializeField] private PrototypeBoard prototypeBoard;

        [Tooltip("The sole gameplay input adapter for the active scene. Author this on the bootstrap object.")]
        [SerializeField] private PuzzleDragController puzzleDragController;

        [Header("Reveal Area Presentations")]
        [Tooltip("Optional scene-authored Box/Elevator views, bound by Area Id from the level asset.")]
        [SerializeField] private RevealAreaPresentation[] revealAreaPresentations;

        [Tooltip("Optional animation and sorting tuning for generated reveal-area covers.")]
        [SerializeField] private RevealPresentationConfig revealPresentationConfig;

        [Header("Board Presentation")]
        [Tooltip("Shared Scene_Tuna board skin used by every authored level in this scene.")]
        [SerializeField] private BoardPresentationConfig boardPresentationConfig;

        [Tooltip("Scene-authored, preallocated board/frame/obstacle presentation and collision slots.")]
        [SerializeField] private LevelRuntimeRoot levelRuntimeRoot;

        [Header("Gameplay HUD")]
        [Tooltip("Text that displays the active campaign level number.")]
        [SerializeField] private TMP_Text levelDisplayText;

        [Tooltip("Text that displays the active level difficulty (Normal, Hard, Very Hard).")]
        [SerializeField] private TMP_Text difficultyDisplayText;

        [Tooltip("Badge/root object for the level difficulty tag, hidden on Normal levels.")]
        [SerializeField] private GameObject difficultyTagRoot;

        [Tooltip("Image component on Difficulty_tag updated with Hard / Very Hard sprites.")]
        [SerializeField] private Image difficultyTagImage;

        [Tooltip("Sprite displayed on Difficulty_tag for Hard levels.")]
        [SerializeField] private Sprite hardDifficultySprite;

        [Tooltip("Sprite displayed on Difficulty_tag for Very Hard levels.")]
        [SerializeField] private Sprite veryHardDifficultySprite;

        [Tooltip("Text that displays the player's current coin total in the HUD.")]
        [SerializeField] private TMP_Text coinDisplayText;

        [Tooltip("Text in the retry confirmation panel that displays the active campaign level number.")]
        [SerializeField] private TMP_Text retryLevelText;

        [Tooltip("Text in the fail panel that displays the active campaign level number.")]
        [SerializeField] private TMP_Text failedLevelText;

        [Header("Piece Visuals")]
        [Tooltip("Optional visual lookup for level piece Visual Id values. Empty IDs keep their authored legacy colours.")]
        [SerializeField] private PieceVisualConfig pieceVisualConfig;

        [Header("Haptics")]
        [Tooltip("Presentation-only mobile haptic tuning. Leave unassigned only for scenes that intentionally have no haptic feedback.")]
        [SerializeField] private HapticFeedbackConfig hapticFeedbackConfig;

        [Header("Sound")]
        [Tooltip("Presentation-only one-shot sound cues (button clicks, piece drops).")]
        [SerializeField] private SoundFeedbackConfig soundFeedbackConfig;

        [Header("Boosters")]
        [Tooltip("Centralized booster unlock levels, initial unlock gifts, and first-clear periodic rewards.")]
        [SerializeField] private BoosterEconomyConfig boosterEconomyConfig;
        [Tooltip("Sells a booster the player has run out of. Empty sells nothing.")]
        [SerializeField] private BoosterPurchasePopup boosterPurchasePopup;
        [Tooltip("The booster buttons that open the purchase.")]
        [SerializeField] private BoosterButton[] boosterButtons;

        [Header("Meta Rewards")]
        [Tooltip("Win streak and piggy bank balance. Empty keeps the previous win panel.")]
        [SerializeField] private MetaRewardConfig metaRewardConfig;

        [Header("Lives")]
        [Tooltip("Decides whether attempts cost lives. Empty means they do not.")]
        [SerializeField] private UiFlowConfig uiFlowConfig;
        [SerializeField] private LivesConfig livesConfig;
        [SerializeField] private LevelTimerUI levelTimerUI;
        [SerializeField] private OutOfLivesPopup outOfLivesPopup;

        [Header("Quit")]
        [SerializeField] private SettingsPopupView settingsPopup;
        [SerializeField] private QuitLevelPopup quitLevelPopup;

        [Tooltip("2D AudioSource that plays the sound cues. Uses the AudioSource on this object when empty.")]
        [SerializeField] private AudioSource soundFeedbackAudioSource;

        [Tooltip("Dedicated looping 2D AudioSource for the final-10-second clock ticking urgency cue.")]
        [SerializeField] private AudioSource clockTickingAudioSource;

        [Tooltip("Dedicated 2D AudioSource for the shredder piece-completed cue. Its pitch rises with the combo, so it must not be shared with other cues. When empty the cue plays on the shared source without the combo pitch.")]
        [SerializeField] private AudioSource shredderComboAudioSource;

        [Tooltip("Optional dedicated 2D AudioSource for size-pitched piece landing cues.")]
        [SerializeField] private AudioSource pieceLandingAudioSource;

        [Tooltip("Optional dedicated 2D AudioSource for Freeze Timer sequence cues (entrance swish, center ticking loop, flight swish). Falls back to SoundFeedbackConfig.FreezeTimerSequenceSourcePrefab when empty.")]
        [SerializeField] private AudioSource freezeTimerSequenceAudioSource;

        [Header("Ice Block Particles")]
        [Tooltip("Prefab template prewarmed once per possible ice block. A separate instance plays at every ice block.")]
        [SerializeField] private ParticleSystem iceCrackParticleSystem;

        [Tooltip("Template for the shared ice shard effect thrown when ice breaks. Its look comes from IceShatterConfig.")]
        [SerializeField] private ParticleSystem iceBreakParticleSystem;

        [Header("Bomb Explosion")]
        [Tooltip("Expired-bomb explosion tuning and particle template. Empty keeps an instant fail result with no explosion.")]
        [SerializeField] private BombExplosionConfig bombExplosionConfig;

        [Tooltip("Any ParticleSystem (scene object or prefab). Two copies are prewarmed and reconfigured from BombExplosionConfig.")]
        [SerializeField] private ParticleSystem bombExplosionParticleSystem;

        [Header("Bomb Fuse")]
        [Tooltip("Optional override for the looping fuse particle prefab played on urgent bombs. Falls back to PieceVisualConfig.BombFuseParticlePrefab when empty.")]
        [SerializeField] private ParticleSystem bombFuseParticleSystem;
        [Tooltip("Optional dedicated 2D AudioSource for the final-10-second bomb fuse burning cue. Falls back to SoundFeedbackConfig.BombFuseBurningSourcePrefab when empty.")]
        [SerializeField] private AudioSource bombFuseBurningAudioSource;

        [Tooltip("Optional parent for inactive pooled pieces. Uses this object when empty.")]
        [SerializeField] private Transform poolParent;

        private PoolService poolService;
        private AudioSource activeBombFuseAudioSource;
        private AudioSource activePieceLandingAudioSource;
        private AudioSource activeFreezeTimerSequenceAudioSource;
        private AmbientBackgroundParticles ambientParticles;
        private FinalPieceInvitePresenter finalPieceInvitePresenter;
        private TimeExpiredPresenter timeExpiredPresenter;
        private int shownCoinAmount;
        // Null until Awake has found everything a level needs.
        private IEnumerator levelLoading;

        private void ConfigureLives(IRewardedAdService rewardedAds)
        {
            if (uiFlowConfig == null || !uiFlowConfig.UseLives || GravityLevelRuntime.IsEditorLevelPreview)
                return;

            var lives = new PlayerLivesService(
                livesConfig, new PlayerPrefsLivesPersistence(), GravityLevelRuntime.TrySpendPlayerCoins);
            prototypeBoard.ConfigureLives(lives);
            outOfLivesPopup.Configure(lives, rewardedAds);
            levelTimerUI.ConfigureLives(lives, outOfLivesPopup, uiFlowConfig.HomeSceneName);
        }

        private void ConfigureQuit()
        {
            if (uiFlowConfig != null && uiFlowConfig.ShowQuitButton)
                settingsPopup.OfferQuit(AskToQuit);
        }

        private void AskToQuit()
        {
            quitLevelPopup.Open(QuitLevel);
        }

        private void QuitLevel()
        {
            // The last pieces may have won the level behind the popup.
            if (prototypeBoard.IsLevelRunning)
                prototypeBoard.RecordRetry();
            SplashSceneLoader.LoadViaSplash(uiFlowConfig.HomeSceneName);
        }

        private void ConfigureBoosterPurchases()
        {
            // An editor preview tests the level with the boosters it was given.
            if (uiFlowConfig == null || !uiFlowConfig.SellBoosters || boosterPurchasePopup == null ||
                boosterEconomyConfig == null || prototypeBoard == null || GravityLevelRuntime.IsEditorLevelPreview)
                return;

            boosterPurchasePopup.Configure(BoosterEconomyRuntime.Current, prototypeBoard);
            foreach (BoosterButton button in boosterButtons)
            {
                if (button.HasBoosterType && boosterEconomyConfig.TryGetPurchaseOffer(button.BoosterType, out _))
                    button.OfferPurchase(boosterPurchasePopup.Open);
            }
        }

        private void Awake()
        {
            // Mobile players default to 30 FPS when no frame-rate target is set.
            // This scene bootstrap is the first active gameplay composition root.
            Application.targetFrameRate = 60;

            // Inventory and booster economy are configured before level/UI setup so every
            // booster adapter reads one persistent authority from its first refresh.
            BoosterInventoryRuntime.Configure(new PlayerPrefsBoosterInventory());
            if (boosterEconomyConfig == null)
            {
                Debug.LogWarning(
                    "[BoosterEconomy] BoosterEconomyConfig is not assigned on RuntimePieceFactoryBootstrap; periodic level rewards are disabled.",
                    this);
            }
            BoosterEconomyRuntime.Configure(new BoosterEconomyService(
                boosterEconomyConfig,
                BoosterInventoryRuntime.Current,
                new PlayerPrefsBoosterEconomyPersistence(),
                GravityLevelRuntime.TrySpendPlayerCoins));
            CampaignProgressRuntime.Configure(new PlayerPrefsCampaignProgressPersistence());
            IRewardedAdService rewardedAds = null;
            if (metaRewardConfig == null)
            {
                Debug.LogWarning(
                    "[WinFlow] MetaRewardConfig is not assigned on RuntimePieceFactoryBootstrap; the previous win panel is used.",
                    this);
            }
            else if (prototypeBoard != null)
            {
                rewardedAds = RewardedAds.Create();
                prototypeBoard.ConfigureWinFlow(
                    new PlayerMetaService(
                        metaRewardConfig, BoosterInventoryRuntime.Current, new PlayerPrefsMetaPersistence(),
                        uiFlowConfig != null && uiFlowConfig.OpenLevelChests),
                    rewardedAds);
            }
            HapticFeedbackRuntime.Configure(hapticFeedbackConfig);
            if (soundFeedbackAudioSource == null)
                soundFeedbackAudioSource = GetComponent<AudioSource>();
            activeBombFuseAudioSource = bombFuseBurningAudioSource;
            activePieceLandingAudioSource = pieceLandingAudioSource;
            if (activePieceLandingAudioSource == null && soundFeedbackConfig != null && soundFeedbackConfig.PieceLandingSourcePrefab != null)
                activePieceLandingAudioSource = Instantiate(soundFeedbackConfig.PieceLandingSourcePrefab, transform);
            activeFreezeTimerSequenceAudioSource = freezeTimerSequenceAudioSource;
            if (activeFreezeTimerSequenceAudioSource == null && soundFeedbackConfig != null && soundFeedbackConfig.FreezeTimerSequenceSourcePrefab != null)
            {
                activeFreezeTimerSequenceAudioSource = Instantiate(soundFeedbackConfig.FreezeTimerSequenceSourcePrefab, transform);
                activeFreezeTimerSequenceAudioSource.name = "FreezeTimerAudioSource";
            }
            AudioSource persistentMusicSource = null;
            if (!SoundFeedbackRuntime.HasBackgroundMusicSource &&
                soundFeedbackConfig != null &&
                soundFeedbackConfig.BackgroundMusicSourcePrefab != null)
            {
                persistentMusicSource = Instantiate(soundFeedbackConfig.BackgroundMusicSourcePrefab);
                persistentMusicSource.name = "BackgroundMusicAudioSource";
            }
            SoundFeedbackRuntime.Configure(
                soundFeedbackConfig,
                soundFeedbackAudioSource,
                clockTickingAudioSource,
                shredderComboAudioSource,
                activeBombFuseAudioSource,
                activePieceLandingAudioSource,
                persistentMusicSource,
                activeFreezeTimerSequenceAudioSource);
            SoundFeedbackRuntime.EnterMusicPlace(MusicPlace.Level);

            if (gameplayCamera == null)
            {
                Debug.LogError("[Bootstrap] RuntimePieceFactoryBootstrap is missing its Gameplay Camera reference.", this);
                return;
            }

            PrototypeBootstrap.ConfigureSceneCamera(gameplayCamera);
            GravityLevelRuntime.ConfigureLevelSequence(levelSequence);
            GravityLevelRuntime.ConfigureSceneGameplayDependencies(
                prototypeBoard,
                puzzleDragController);
            GravityLevelRuntime.ConfigureRevealPresentationConfig(revealPresentationConfig);
            GravityLevelRuntime.ConfigureBoardPresentationConfig(boardPresentationConfig);
            GravityLevelRuntime.ConfigureLevelRuntimeRoot(levelRuntimeRoot);

            RegisterRevealPresentations();
            GravityLevelDefinition selectedLevel = GravityLevelRuntime.FindLevelToPlay();
            if (selectedLevel == null)
            {
                Debug.LogError("[LevelSequence] RuntimePieceFactoryBootstrap could not resolve a playable level.", this);
                return;
            }

            // Not before the level is selected: only then is it known to be a preview from the editor.
            if (rewardedAds != null)
                ConfigureLives(rewardedAds);
            ConfigureQuit();
            ConfigureBoosterPurchases();

            JointSpringPresenter springPresenter = GetComponent<JointSpringPresenter>();
            if (springPresenter != null && prototypeBoard != null)
            {
                springPresenter.Configure(
                    prototypeBoard,
                    prototypeBoard.PieceJointGraph,
                    selectedLevel,
                    poolParent != null ? poolParent : transform);
            }

            ResolveDifficultyDisplayText();
            ResolveCoinDisplayText();
            GravityLevelRuntime.PlayerCoinAmountChanged -= HandlePlayerCoinAmountChanged;
            GravityLevelRuntime.PlayerCoinAmountChanged += HandlePlayerCoinAmountChanged;
            UpdateLevelDisplays(selectedLevel);

            string pieceValidationError = "BlockPiece prefab or PoolConfig is not assigned.";
            if (blockPiecePrefab == null || poolConfig == null ||
                !TryValidateBlockPiecePrefab(blockPiecePrefab, selectedLevel, out pieceValidationError))
            {
                Debug.LogError(
                    $"[PiecePool] RuntimePieceFactoryBootstrap is not ready. {pieceValidationError}",
                    this);
                return;
            }

            levelLoading = LoadLevel(selectedLevel);
        }

        /// <summary>
        /// Loads the level in small steps. Behind the loading cover a frame ends once its share of
        /// time is spent, so the cover keeps moving. Without a cover nothing hides the scene, and
        /// the level must stand in its first frame.
        /// </summary>
        private IEnumerator Start()
        {
            if (levelLoading == null)
                yield break;

            SplashScreenController cover = SplashScreenController.Instance;
            bool isHidden = cover != null && cover.IsCovering;
            // Activating the scene has filled this frame already.
            if (isHidden)
                yield return null;

            double frameEnd = Time.realtimeSinceStartupAsDouble + poolConfig.LoadingSecondsPerFrame;
            while (levelLoading.MoveNext())
            {
                if (!isHidden || Time.realtimeSinceStartupAsDouble < frameEnd)
                    continue;

                yield return null;
                frameEnd = Time.realtimeSinceStartupAsDouble + poolConfig.LoadingSecondsPerFrame;
            }
        }

        private IEnumerator LoadLevel(GravityLevelDefinition level)
        {
            IEnumerator pools = FillPools(level);
            while (pools.MoveNext())
                yield return null;

            if (prototypeBoard != null && BlockShredder.Instance != null)
                finalPieceInvitePresenter = new FinalPieceInvitePresenter(prototypeBoard, BlockShredder.Instance);
            TweenConfig tweenConfig = blockPiecePrefab.GetComponent<PieceGridFallView>().Config;
            if (prototypeBoard != null)
                timeExpiredPresenter = new TimeExpiredPresenter(
                    prototypeBoard, BoosterTargetingPresentation.Active, tweenConfig);
            IEnumerator start = PrototypeBootstrap.StartForActiveScene();
            while (start.MoveNext())
                yield return null;

            WarmUpShredderFeed();
            WarmUpRevealAreas();
            if (difficultyTagRoot != null && difficultyTagRoot.activeInHierarchy)
                new DifficultyTagEntrance(difficultyTagRoot, difficultyTagImage, tweenConfig).Play();
            ambientParticles?.Play(gameplayCamera);
        }

        /// <summary>Creates the level's effects and then one pooled object in each step.</summary>
        private IEnumerator FillPools(GravityLevelDefinition selectedLevel)
        {
            if (poolConfig.PrewarmedShaders != null && !poolConfig.PrewarmedShaders.isWarmedUp)
                poolConfig.PrewarmedShaders.WarmUp();

            Transform parent = poolParent != null ? poolParent : transform;
            poolService = new PoolService();
            // Every prewarmed root costs load time, so the pool follows the level
            // instead of a fixed size. The spare roots cover Hammer splits.
            int pieceCapacity = CountRuntimePieceRoots(selectedLevel) + poolConfig.BlockPieceSpareCapacity;

            GameObjectPool<PuzzlePiece> piecePool = new GameObjectPool<PuzzlePiece>(
                blockPiecePrefab,
                parent,
                pieceCapacity);
            poolService.Register<PuzzlePiece>(piecePool);
            var prewarms = new List<Func<bool>> { piecePool.PrewarmNext };
            ConfigureRevealAreaPool(selectedLevel, parent);
            prewarms.Add(RevealAreaPool.PrewarmNext);
            if (LevelProgressManager.Instance != null)
                prewarms.Add(LevelProgressManager.Instance.PrewarmNextFlight);
            RuntimePieceFactory.SetRootProvider(new PooledRuntimePieceRootProvider(poolService));
            RuntimePieceFactory.SetVisualConfig(pieceVisualConfig);
            int iceEffectCapacity = CountIcePieces(selectedLevel);
            if (bombExplosionConfig != null && prototypeBoard != null && HasBombPiece(selectedLevel))
            {
                prototypeBoard.ConfigureBombExplosionPresentation(
                    new BombExplosionPresentation(
                        bombExplosionConfig,
                        bombExplosionParticleSystem,
                        gameplayCamera,
                        parent));
            }

            RuntimePieceFactory.SetIceParticleVfx(new IceBlockParticleVfxPool(
                this,
                iceCrackParticleSystem,
                iceBreakParticleSystem,
                pieceVisualConfig != null ? pieceVisualConfig.IceShatterConfig : null,
                parent,
                iceEffectCapacity));

            ParticleSystem fuseTemplate = bombFuseParticleSystem != null
                ? bombFuseParticleSystem
                : (pieceVisualConfig != null ? pieceVisualConfig.BombFuseParticlePrefab : null);
            int bombFuseCapacity = CountBombPieces(selectedLevel);
            BombFuseParticleVfxPool bombFusePool = fuseTemplate != null && bombFuseCapacity > 0
                ? new BombFuseParticleVfxPool(fuseTemplate, parent, bombFuseCapacity)
                : null;
            RuntimePieceFactory.SetBombFuseParticleVfx(bombFusePool);
            if (bombFusePool != null)
                StartCoroutine(bombFusePool.WarmUpRendering());
            UnlockBurstConfig unlockBurstConfig = pieceVisualConfig != null ? pieceVisualConfig.UnlockBurstConfig : null;
            RuntimePieceFactory.SetUnlockBurstVfx(
                unlockBurstConfig != null && HasLockOrRopePiece(selectedLevel)
                    ? new UnlockBurstParticleVfx(unlockBurstConfig, parent)
                    : null);
            if (activeBombFuseAudioSource == null && bombFuseCapacity > 0 &&
                soundFeedbackConfig != null && soundFeedbackConfig.BombFuseBurningSourcePrefab != null)
            {
                activeBombFuseAudioSource = Instantiate(soundFeedbackConfig.BombFuseBurningSourcePrefab, parent);
                activeBombFuseAudioSource.name = "BombFuseAudioSource";
                SoundFeedbackRuntime.SetBombFuseBurningSource(activeBombFuseAudioSource);
            }

            if (boardPresentationConfig != null && boardPresentationConfig.AmbientParticles != null)
                ambientParticles = new AmbientBackgroundParticles(boardPresentationConfig.AmbientParticles, parent);

            RuntimePieceFactory.SetPresentationMode(poolConfig.UseVoxelShardGrid);

            if (poolConfig.UseVoxelShardGrid)
            {
#if UNITY_EDITOR
                if (voxelShardPrefab == null)
                    voxelShardPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<VoxelShard>("Assets/Prefabs/VoxelShard.prefab");
#endif

                if (voxelShardPrefab != null && poolConfig.ShredVoxelCapacity > 0)
                {
                    int requiredVoxelCapacity = VoxelBlockBuilder.EstimateMaximumVoxelCount(
                        selectedLevel,
                        poolConfig.VoxelSubdivisions,
                        RuntimePieceFactory.UsesLegacyVoxelPresentation);
                    int voxelCapacity = Mathf.Max(poolConfig.ShredVoxelCapacity, requiredVoxelCapacity);

                    GameObjectPool<VoxelShard> voxelPool = new GameObjectPool<VoxelShard>(
                        voxelShardPrefab,
                        parent,
                        voxelCapacity);
                    prewarms.Add(voxelPool.PrewarmNext);
                    poolService.Register<VoxelShard>(voxelPool);
                    VoxelBlockBuilder.SetPoolService(poolService, poolConfig.VoxelSubdivisions);
                }
            }

            WarnForUnresolvedVisualIds(selectedLevel);

            for (int index = 0; index < prewarms.Count; index++)
            {
                while (prewarms[index]())
                    yield return null;
            }
        }

        private void ConfigureRevealAreaPool(GravityLevelDefinition level, Transform parent)
        {
            if (revealPresentationConfig == null)
                return;

            int boxes = level.boxes != null ? level.boxes.Count : 0;
            int elevators = level.elevators != null ? level.elevators.Count : 0;
            // The warm-up of the reveal effects borrows one more box.
            int boxCapacity = boxes + elevators > 0 ? boxes + 1 : 0;
            RevealAreaPool.Configure(
                revealPresentationConfig.boxPrefab,
                Mathf.Min(boxCapacity, revealPresentationConfig.boxPoolCapacity),
                revealPresentationConfig.elevatorPrefab,
                Mathf.Min(elevators, revealPresentationConfig.elevatorPoolCapacity),
                parent);
        }

        private void OnApplicationPause(bool paused)
        {
            HapticFeedbackRuntime.NotifyApplicationPaused(paused);
            SoundFeedbackRuntime.NotifyApplicationPaused(paused);
        }

        private void OnDestroy()
        {
            GravityLevelRuntime.PlayerCoinAmountChanged -= HandlePlayerCoinAmountChanged;
            finalPieceInvitePresenter?.Dispose();
            finalPieceInvitePresenter = null;
            timeExpiredPresenter?.Dispose();
            timeExpiredPresenter = null;
            HapticFeedbackRuntime.StopAll();
            HammerTargetCellOutlineView.ReleaseDefaultOutlineMaterial();
            SoundFeedbackRuntime.Release(
                soundFeedbackAudioSource,
                clockTickingAudioSource,
                shredderComboAudioSource,
                activeBombFuseAudioSource,
                activePieceLandingAudioSource,
                activeFreezeTimerSequenceAudioSource);
            activeBombFuseAudioSource = null;
            activePieceLandingAudioSource = null;
            activeFreezeTimerSequenceAudioSource = null;
        }

        private void HandlePlayerCoinAmountChanged(int coinAmount)
        {
            int previousAmount = shownCoinAmount;
            shownCoinAmount = coinAmount;
            // Earned coins are counted by the win claim; only a spend rolls here.
            if (coinAmount < previousAmount && prototypeBoard != null &&
                prototypeBoard.TryPresentCoinSpend(previousAmount, coinAmount))
                return;

            if (coinDisplayText != null)
                coinDisplayText.SetText("{0}", coinAmount);
        }

        public static bool ShouldShowDifficultyTag(LevelDifficulty difficulty)
        {
            return difficulty.ShowsDifficultyTag();
        }

        public static string FormatDifficultyLabel(LevelDifficulty difficulty)
        {
            return difficulty switch
            {
                LevelDifficulty.Hard => "Hard",
                LevelDifficulty.VeryHard => "Very Hard",
                _ => "Normal"
            };
        }

        /// <summary>
        /// Resolves whether the difficulty tag should appear and whether an
        /// authored difficulty sprite replaces the fallback TMP label.
        /// </summary>
        public static bool TryResolveDifficultyTagPresentation(
            LevelDifficulty difficulty,
            Sprite hardSprite,
            Sprite veryHardSprite,
            out Sprite resolvedSprite,
            out bool usesBakedSpriteLabel)
        {
            if (!ShouldShowDifficultyTag(difficulty))
            {
                resolvedSprite = null;
                usesBakedSpriteLabel = false;
                return false;
            }

            resolvedSprite = difficulty switch
            {
                LevelDifficulty.Hard => hardSprite,
                LevelDifficulty.VeryHard => veryHardSprite,
                _ => null
            };
            usesBakedSpriteLabel = resolvedSprite != null;
            return true;
        }

        private void ResolveDifficultyDisplayText()
        {
            Transform levelRoot = levelDisplayText != null
                ? levelDisplayText.transform.parent
                : (difficultyDisplayText != null ? difficultyDisplayText.transform.parent : null);
            if (levelRoot != null)
            {
                if (difficultyDisplayText == null)
                {
                    Transform difficultyTransform = levelRoot.Find("Level_Display_txt (1)");
                    if (difficultyTransform != null)
                        difficultyDisplayText = difficultyTransform.GetComponent<TMP_Text>();
                }

                if (difficultyTagRoot == null)
                {
                    Transform tagTransform = levelRoot.Find("Difficulty_tag");
                    if (tagTransform != null)
                        difficultyTagRoot = tagTransform.gameObject;
                }
            }

            if (difficultyTagImage == null && difficultyTagRoot != null)
                difficultyTagImage = difficultyTagRoot.GetComponent<Image>();
        }

        private void ResolveCoinDisplayText()
        {
            if (coinDisplayText != null || levelDisplayText == null)
                return;

            Transform hudRoot = levelDisplayText.transform.parent != null
                ? levelDisplayText.transform.parent.parent
                : null;
            if (hudRoot == null)
                return;

            Transform coinTextTransform = hudRoot.Find("UI_Coin/gold_txt");
            if (coinTextTransform != null)
                coinDisplayText = coinTextTransform.GetComponent<TMP_Text>();
        }

        private void UpdateLevelDisplays(GravityLevelDefinition selectedLevel)
        {
            int currentLevelNumber = GravityLevelRuntime.CurrentLevelNumber;

            if (levelDisplayText != null)
                levelDisplayText.SetText("Level {0}", currentLevelNumber);

            LevelDifficulty difficulty = selectedLevel != null
                ? selectedLevel.difficulty
                : LevelDifficulty.Normal;
            bool showDifficultyTag = TryResolveDifficultyTagPresentation(
                difficulty,
                hardDifficultySprite,
                veryHardDifficultySprite,
                out Sprite difficultySprite,
                out bool usesBakedSpriteLabel);

            if (difficultyTagRoot != null)
                difficultyTagRoot.SetActive(showDifficultyTag);

            if (showDifficultyTag && difficultyTagImage != null && difficultySprite != null)
            {
                difficultyTagImage.sprite = difficultySprite;
                difficultyTagImage.type = Image.Type.Simple;
                difficultyTagImage.preserveAspect = true;
                difficultyTagImage.color = Color.white;
            }

            if (difficultyDisplayText != null)
            {
                bool showText = showDifficultyTag && !usesBakedSpriteLabel;
                difficultyDisplayText.gameObject.SetActive(showText);
                if (showText)
                    difficultyDisplayText.SetText(FormatDifficultyLabel(difficulty));
            }

            shownCoinAmount = GravityLevelRuntime.CurrentPlayerCoinAmount;
            if (coinDisplayText != null)
                coinDisplayText.SetText("{0}", shownCoinAmount);

            if (retryLevelText != null)
                retryLevelText.SetText("Level {0}", currentLevelNumber);

            if (failedLevelText != null)
                failedLevelText.SetText("Level {0} failed", currentLevelNumber);
        }

        private void RegisterRevealPresentations()
        {
            if (prototypeBoard == null || revealAreaPresentations == null)
                return;

            for (int index = 0; index < revealAreaPresentations.Length; index++)
            {
                RevealAreaPresentation presentation = revealAreaPresentations[index];
                if (presentation != null)
                    prototypeBoard.RegisterRevealPresentation(presentation.AreaId, presentation);
            }
        }

        private static int CountIcePieces(GravityLevelDefinition level)
        {
            int count = 0;
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece != null && PuzzlePiece.UsesIceCountdown(piece.specialBlockType) && piece.frozenMoveCount > 0)
                    count++;
            }

            return Mathf.Max(1, count);
        }

        private static bool HasBombPiece(GravityLevelDefinition level)
        {
            return CountBombPieces(level) > 0;
        }

        private static bool HasLockOrRopePiece(GravityLevelDefinition level)
        {
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece != null &&
                    (piece.specialBlockType == PieceSpecialBlockType.Lock ||
                     piece.specialBlockType == PieceSpecialBlockType.Rope))
                    return true;
            }

            return false;
        }

        private static int CountBombPieces(GravityLevelDefinition level)
        {
            int count = 0;
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece != null && piece.specialBlockType == PieceSpecialBlockType.Bomb)
                    count++;
            }

            return count;
        }

        private void WarmUpShredderFeed()
        {
            if (BlockShredder.Instance == null)
                return;

            bool hasBomb = pieceVisualConfig != null && HasBombPiece(GravityLevelRuntime.FindLevelToPlay());
            BlockShredder.Instance.WarmUpFeed(hasBomb ? pieceVisualConfig.BombDefuseSplitMaterial : null);
        }

        private void WarmUpRevealAreas()
        {
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            bool hasRevealArea = level != null &&
                ((level.boxes != null && level.boxes.Count > 0) || (level.elevators != null && level.elevators.Count > 0));
            if (!hasRevealArea || revealPresentationConfig == null)
                return;

            List<Material> revealedMaterials = new List<Material>();
            PieceLiftPresentationConfig liftConfig = blockPiecePrefab.GetComponent<PieceLiftView>().Config;
            if (liftConfig != null && liftConfig.RevealFlashMaterial != null)
                revealedMaterials.Add(liftConfig.RevealFlashMaterial);
            if (pieceVisualConfig != null && HasBombPiece(level))
            {
                if (pieceVisualConfig.BombFuseCordMaterial != null)
                    revealedMaterials.Add(pieceVisualConfig.BombFuseCordMaterial);
                if (pieceVisualConfig.BombFuseOverlayMaterial != null)
                    revealedMaterials.Add(pieceVisualConfig.BombFuseOverlayMaterial);
            }

            StartCoroutine(new RevealAreaWarmUp(revealPresentationConfig, revealedMaterials).Run());
        }

#if UNITY_EDITOR
        [ContextMenu("Configure Scene Gameplay Dependencies")]
        private void ConfigureSceneGameplayDependenciesInEditor()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Bootstrap] Configure scene gameplay dependencies outside Play mode.", this);
                return;
            }

            if (prototypeBoard == null)
                prototypeBoard = GetComponent<PrototypeBoard>();
            if (prototypeBoard == null)
                prototypeBoard = Undo.AddComponent<PrototypeBoard>(gameObject);

            if (puzzleDragController == null)
                puzzleDragController = GetComponent<PuzzleDragController>();
            if (puzzleDragController == null)
                puzzleDragController = Undo.AddComponent<PuzzleDragController>(gameObject);

            EditorUtility.SetDirty(this);
            Debug.Log("[Bootstrap] Scene PrototypeBoard and PuzzleDragController are configured.", this);
        }
#endif

        private static bool TryValidateBlockPiecePrefab(
            PuzzlePiece prefab,
            GravityLevelDefinition level,
            out string error)
        {
            error = null;
            if (prefab == null)
            {
                error = "BlockPiece prefab is not assigned.";
                return false;
            }

            PieceGridFallView gridFallView = prefab.GetComponent<PieceGridFallView>();
            if (prefab.GetComponent<Rigidbody2D>() == null ||
                prefab.GetComponent<CompositeCollider2D>() == null ||
                !prefab.HasAuthoredPrimaryOutline ||
                gridFallView == null)
            {
                error = "BlockPiece prefab is missing a required component (root Rigidbody2D, CompositeCollider2D, PieceGridFallView, or its primary outline LineRenderer).";
                return false;
            }

            if (gridFallView.Config == null)
            {
                error = "BlockPiece prefab PieceGridFallView is missing its TweenConfig.";
                return false;
            }

            PiecePartSlot[] slots = prefab.GetComponentsInChildren<PiecePartSlot>(true);
            if (slots.Length == 0)
            {
                error = "BlockPiece prefab has no authored PiecePartSlots.";
                return false;
            }

            for (int index = 0; index < slots.Length; index++)
            {
                if (slots[index] == null || slots[index].Visual == null || slots[index].Collision == null)
                {
                    error = $"BlockPiece prefab has an incomplete PiecePartSlot at index {index}.";
                    return false;
                }
            }

            int requiredSlots = GetMaximumRequiredPartSlots(level);
            if (requiredSlots > slots.Length)
            {
                error = $"BlockPiece prefab has {slots.Length} PiecePartSlots but this level needs up to {requiredSlots}.";
                return false;
            }

            return true;
        }

        private static bool IsVoxelShardPrefabReady(VoxelShard prefab)
        {
            return prefab != null;
        }

        private static int GetMaximumRequiredPartSlots(GravityLevelDefinition level)
        {
            if (level == null)
                return 0;

            int maximum = 0;
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece != null && piece.cells != null)
                    maximum = Mathf.Max(maximum, RuntimePieceFactory.GetRequiredPartSlots(level, piece));
            }

            return maximum;
        }

        // A definition without a Block cell is ignored by RuntimePieceFactory and must not
        // consume a prewarmed root. Hook-only/empty authoring mistakes therefore cannot make
        // the configured pool appear undersized.
        private static int CountRuntimePieceRoots(GravityLevelDefinition level)
        {
            if (level == null)
                return 0;

            int count = 0;
            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece == null || piece.cells == null)
                    continue;

                for (int cellIndex = 0; cellIndex < piece.cells.Count; cellIndex++)
                {
                    if (piece.cells[cellIndex].type != PieceCellType.Block)
                        continue;

                    count++;
                    break;
                }
            }

            return count;
        }

        private void WarnForUnresolvedVisualIds(GravityLevelDefinition level)
        {
            if (level == null || pieceVisualConfig == null)
                return;

            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece == null || string.IsNullOrWhiteSpace(piece.visualId) ||
                    pieceVisualConfig.TryGet(piece.visualId, out _))
                    continue;

                Debug.LogWarning(
                    $"[PieceVisual] Level piece '{piece.name}' references missing Visual Id '{piece.visualId}'. Using its authored colour.",
                    this);
            }
        }
    }
}
