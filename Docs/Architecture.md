# Architecture

## Authority and composition

* `PrototypeBootstrap` is the scene composition root.
* The board grid/matrix is authoritative for occupancy and gameplay rules.
* Piece transforms, colliders, sprites, VFX, and tweens represent gameplay state; they do not define it.
* Haptics are presentation-only. `HapticFeedbackConfig` owns cue presets (each cue may instead play a tunable intensity/sharpness/duration pulse, cached per cue in `HapticFeedbackRuntime`, with the preset as fallback; iOS presets have fixed strength, so strong feedback needs the pulse mode), per-cue cooldowns, priorities, and the global minimum interval; `RuntimePieceFactoryBootstrap` configures the centralized `HapticFeedbackRuntime`. Gameplay owners notify it only after a successful authoritative outcome. `HapticFeedbackRuntime` decides whether a cue plays (preference, cooldown, global interval with higher-priority bypass); the third-party `Assets/MOST_HapticFeedback` package is the only device backend (iOS UIKit presets / Android waveforms, its own Xcode post-process and VIBRATE manifest). Shredder feedback is a repeating tick (a light pulse whose intensity, and that of the piece-completed pulse, ramps with consecutive completions within `ShredderComboResetMilliseconds`; `HapticFeedbackRuntime` owns the combo count) driven by `BlockShredder`'s feed tick from real cutter contact until every concurrent feed ends, and haptics stop on app pause, preference disable, or scene teardown.
* Sound cues are presentation-only. `SoundFeedbackConfig` owns the clip sets and volumes; `RuntimePieceFactoryBootstrap` configures the centralized `SoundFeedbackRuntime` with that config and its own 2D `AudioSource`. Each cue plays its clips in shuffled rounds so the same clip rarely repeats. `PrototypeBoard.BeginLevelEntrance` loops its placement clip on a dedicated `AudioSource` from the first piece's entrance and fades it out as the last piece lands; a linked sequence on the same tween clock as the pieces ends it. `ButtonClickSound` (added to game buttons by `Gravity Puzzle/Audio/Wire Sound Feedback`) plays the click cue on interactable clicks; `PuzzleDragController` plays the drop cue, with the valid-drop haptic, only after a committed valid drop; a rejected drop plays the invalid-drop haptic and the piece shake instead, tapping a movement-locked piece plays `IcePieceTapped` on Ice, `RopePieceTapped` on Rope, or `LockedPieceTapped` on Lock, and gravity landings on a visible frozen Ice block play `IceBlockHit` (`SoundFeedbackRuntime.TryPlayIceBlockHit`) in place of the normal `PieceLanded` thud. `HammerBooster` plays target-specific audio on effective hits: `HammerBombDefuse` on armed Bomb defusal, `HammerLockBreak` on Lock break, `HammerRopeBreak` on Rope break (each falling back to `HammerBreak` if unassigned), `HammerBreak` on normal cells/Boxes/frozen shredders, and suppresses `HammerBreak` on Ice blocks so `PuzzlePiece`'s foregrounded `IceCounterStep` (`HammerIceCounterStepVolume`) or `IceBroken` cue stands out cleanly. Cues respect the `GravityPuzzle.SoundEnabled` preference. `PuzzlePiece` plays a quiet ice counter-step cue when ice counters drop and an ice-break cue when ice fully melts (each once per frame, since every ice counter drops together), and a key-unlock cue when a Key flies into its Lock and opens it (not on a Hammer break). `RopeBadgePresentation` plays a scissor-cut cue as a flown-in Scissor's blades close on its rope (not on a Hammer break), once per frame. `JointSpringPresenter` plays a spring-break cue whenever combined-block springs break apart (map exit or shredder seam), once per frame. `BombExplosionPresentation` plays the bomb-explosion cue at the burst moment. `TimerBooster` plays the Freeze Timer entrance swish, center ticking loop, and post-freeze flight swish on a dedicated prewarmed `AudioSource` (`FreezeTimerAudioSource.prefab`) so each stage stops cleanly on transition, then triggers `FreezeTimerImpact` on arrival. `RocketBooster` plays `RocketEntrance` while flying onto the board; for a piece it adds the `RocketFlight` thrust, a one-shot cut to the flight time (`SoundTimingTests` guards the match), and `RocketImpact` at the hit; for a Box it plays `RocketLatch` when locking on and `RocketLaunch` on take-off, synchronized with `TweenConfig` rocket timings. A cue with two or more clips never repeats the same clip back to back. `BlockShredder` plays `BombShredClips` (`SoundFeedbackRuntime.TryPlayBombShred`) in place of the continuous `particleShredClip` loop when an armed Bomb block first contacts the cutter, and plays the piece-completed cue when a feed finishes a whole piece (once per frame); completions within `ShredderComboResetSeconds` of each other rise in pitch by a semitone step up to a cap. That pitch is set on a dedicated combo `AudioSource` on the bootstrap so other one-shots never inherit it; without that source the cue plays at base pitch on the shared source. Views that own a motion play its cue from the same sequence, so a killed sequence also silences what has not started: `HammerBooster` the entrance and swing whooshes, `KeyLockBadgePresentation` / `RopeBadgePresentation` the `UnlockFlight` whoosh, `AddedTimePresentation` `TimeAdded`, `DifficultyTagEntrance` `DifficultyTagPopped`, and the win and Home views the logo, streak, lives, coin and Play button cues. `TimerBooster` plays `FreezeTimerEnded` only while the level still runs. `PanelOpened` / `PanelClosed` are played by the owners of Settings, the retry question and the out-of-lives popup, not by `PanelEntrancePresentation`, because the other panels that use it have cues of their own. `SplashScreenController` plays `CoverClosing` on the `AudioSource` of the scene it leaves, so that clip may not outlast the closing (`SoundTimingTests`), and `CoverOpening` on the new scene's source. `LevelProgressManager` plays the rate-limited bar-fill cue as shredded voxels fill the progress bar; it plays on that same combo source, so it carries the current combo pitch.
* Performance measurement is development-only. `Unity.Profiling.ProfilerMarker`s named `Gravity.*` wrap the owned tick paths (`PuzzleDragController.Update`/`FixedUpdate`, `BlockShredder.FixedUpdate`, `PrototypeBoard.Update`) and cost nothing outside a profiler. `FpsOverlayView` (scene-authored on a HUD text) shows the average FPS and slowest frame of a rolling `FrameRateMonitor` window in Editor and development builds and disables itself in release builds.
* Booster unlock milestones, initial unlock grants, and first-clear periodic completion rewards are data-driven by `BoosterEconomyConfig`. `RuntimePieceFactoryBootstrap` configures `BoosterEconomyRuntime` with `BoosterEconomyService`, `BoosterInventoryRuntime.Current`, and `PlayerPrefsBoosterEconomyPersistence`. `PrototypeBoard` notifies `BoosterEconomyRuntime.Current.ProcessFirstTimeLevelCompletion` only on authoritative level completion (replays do not re-grant), while `BoosterButton`, `NewBoosterPanelView`, and `BoosterFirstUseTutorialCoordinator` read unlock levels from the same service and receive live quantity/unlock refreshes via `IPlayerBoosterInventory.CountChanged`. The coin prices are in the same config; `TryPurchase` spends the coins first and then grants, and never sells a locked booster, because granting also unlocks.
* A booster the player has run out of is sold in the running level (`UiFlowConfig.SellBoosters`; not in an editor preview). `RuntimePieceFactoryBootstrap` hands `BoosterPurchasePopup.Open` to every `BoosterButton`; `BoosterButton.IsForSale` is the only source of that state, and the Hammer, Rocket and Freeze components ask it before they grey the button out or start. While the popup is open it owns a timer pause, an idle hint pause and a drag pause of `PrototypeBoard`: board input does not know about UI, so a popup over a running level must take `TryPauseDrag`. It closes by itself when the level ends.
* Campaign level persistence is owned by `CampaignProgressRuntime` (`ICampaignProgressPersistence` / `PlayerPrefsCampaignProgressPersistence`), configured at boot in `RuntimePieceFactoryBootstrap.Awake`. `GravityLevelRuntime` restores the saved 0-based `LevelSequence` index on initial launch (`FindLevelToPlay`, ignored during editor level previews), saves changes when stepping levels or restarting, and records the next unlocked level when `PrototypeBoard` clears a board (`SaveCompletedLevelProgression`) without mutating the active win panel's level display.
* Level completion is committed by `PrototypeBoard` as soon as every authoritative piece is `Despawned` and no reveal content is pending: it enters `LevelComplete` and raises the cleared events in that frame. `LevelProgressManager`'s final voxel flights and slider fill are presentation only and never gate that transition; they gate only the win panel reveal, which opens when they finish or after `TweenConfig.LevelCompleteRevealMaxDelay`, whichever comes first.
* The final blow is presentation only: when a shredder finishes the last remaining piece (`PrototypeBoard.IsFinalRemainingPiece`, a read-only query) its finish flash plays bigger and longer (`ShredderConfig` final-piece scales).
* Progress bar feedback is presentation only and owned by `LevelProgressManager`: each voxel arrival punches the slider (rate-limited), and crossing a `TweenConfig.ProgressMilestones` point plays a stronger punch plus a shine that `ProgressSegmentedFillView` sweeps along the filled part through its fill shader.
* The coin balance is owned by `GravityLevelRuntime`: `InitialPlayerCoinAmount` plus earned minus spent coins, both persisted in PlayerPrefs. `PrototypeBoard` credits the level's `coinAmount` through `AwardPlayerCoins` once, at board clear, so leaving the win panel early never loses it. `WinCoinRewardPresentation` (config `CoinRewardPresentationConfig`) is presentation only: it holds the HUD at the old balance and, while the win panel is open, raises the HUD coin canvas above the panel's dark background. When the player presses Claim, `PrototypeBoard` asks it to fly a few symbolic coins to the HUD counter and waits the returned duration (time, not a tween callback) before loading the next level; when Home collects the rewards, the claim skips that flight and Home plays it with its own `WinCoinRewardPresentation` and config; each arrival ticks the counter, punches it, plays a small gold sparkle and the `SoundFeedbackRuntime.CoinCollected` cue. It lives on an always-active layer above the win panel so its prewarm runs at scene load. The previous win panel's x2 button is not wired to the balance; the one in `WinFlow` is.
* Rewards that build up across levels (win streak, piggy bank, collected block total) are owned by `PlayerMetaService`, created in `RuntimePieceFactoryBootstrap` and handed to `PrototypeBoard.ConfigureWinFlow`. The balance lives in `MetaRewardConfig`, the pure rules in `Gameplay/Meta`, the save in one `GravityPuzzle.Meta.State.v1` record. At board clear `PrototypeBoard` commits the level through `CompleteLevel` and keeps the returned `LevelRewardReceipt`; screens only present that receipt. The same receipt waits in the saved record (`unshownReceipt`) until `HomeBootstrap` takes it once with `TryTakeUnshownReceipt`, so it needs no static state and survives a restart; a watched x2 ad corrects its coins through `UpdateUnshownCoinReward`. It is only for showing: everything on it was already credited. `PrototypeBoard.RecordRetry`, called by the one retry handler in `LevelTimerUI`, ends the streak and is ignored before the first move. A continue keeps the streak. The streak reward is always a booster the player already unlocked, because `IPlayerBoosterInventory.Grant` also unlocks; until there is one, the full bar waits.
* The structures built from collected blocks are owned by `PlayerBuildService` (`GravityPuzzle.Build.State.v2`): which structure of `BuildStructureCatalog` is being built, how many of its blocks are placed and how many blocks were ever spent. The balance is `PlayerMetaService.CollectedBlocks` minus the spent ones, so neither service writes the other's value. The structures are toys on the shelves of `ToyCategory`, one shelf after the other; the pure `ToyShelves` (from `BuildStructureCatalog.CreateShelves`) says which toy stands on which shelf and which toy fills one, and holds no progress. `Tools/toys/build_toys.py` models each one in space and draws two readable PNGs into `Assets/Art/Toys`: the front view, where one pixel is one block to build, and `_solid`, every layer from front to back side by side, which `BuildStructureCatalog.CreateSolid` reads for looking at the finished toy. All toys together need a little fewer blocks than the campaign gives (about 4100 of 4370), so weigh new toys against new levels. For the front view `BuildPlan` turns it into blocks and `BuildOrder` into their order: colour area by colour area, wide areas cut into sections that rise one after the other. The save holds only the number of placed blocks, so a new order moves the blocks of a half-built structure. The saved progress is an index into the catalog, so once players have the game new structures go to its end or need a new save version; `Gravity Puzzle/Art/Refresh Build Structures` imports the pictures, appends new ones and drops entries without one. `Refresh Toys And Thumbnails` does the same and bakes the shelf pictures; the Home tool runs it, and both need graphics. A block counts when it leaves the pile, the last one pays the structure's coins and saves in the same call; flights and the celebration only present that. `BuildScreenController` (`Closed → Opening → Idle → Building → Finishing → Celebrating`, then `CelebratingShelf` when the toy filled its shelf; `Building → RunningOut → Closed` when the blocks ran out) runs the screen inside `Home.unity` and saves when a hold ends. Without anything left to build it closes by itself, after a celebration on its button (`UiFlowConfig.LeaveBuildWithoutBlocks`); a player who opens it again leaves with the close button or a tap beside the controls (`LeaveBuildOnTapOutside`), or plays the next level from there (`PlayFromBuild`), which goes through `HomeFlowController.Play` like the button on Home and so needs a life. `UiFlowConfig.ShowBuild` off shows the next level in the medallion instead and keeps collecting blocks.
* The toy shop is a view of that progress: `ToyShopController` (`Closed ⇄ Shelves ⇄ Looking`) reads `IPlayerBuildService.FinishedStructures` and changes nothing. Home opens it from its tab (`HomeFlowState.Shopping`). Only built toys open. `UiFlowConfig.ShowToyShop` off brings back the locked tab, `ShowToyStory` off leaves out the story and the shelf celebration; both need `ShowBuild`.
* Lives are owned by `PlayerLivesService` (`GravityPuzzle.Lives.State.v1`), created by the composition root of each scene; balance is in `LivesConfig`, the pure rules in `LivesRules`. It saves Unix times and works out the lives whenever it is asked, so refills and unlimited time also run while the game is closed; a clock that was set back starts the refill over and cannot stretch unlimited time. An attempt starts with the first move (`PrototypeBoard.StartTimer`) and costs one life, once, when it ends without a win: `PrototypeBoard.RecordLostAttempt`, called when the fail panel opens, by the retry handler and when the player quits. An attempt that began with unlimited lives costs nothing even if the time ends during it, a continue costs nothing, and neither does closing the app. The win that fills step `LivesConfig.StreakStep` of the streak bar starts the unlimited time. `OutOfLivesPopup` is the only gate: Home opens it from the play button, `LevelTimerUI` after a retry and when a level opens without lives (the app starts right in a level). It ends once there is a life, by waiting, coins or a rewarded ad, or leads to Home. The quit button of the settings (`UiFlowConfig.ShowQuitButton`, needs lives) opens `QuitLevelPopup`; confirmed, `RuntimePieceFactoryBootstrap.QuitLevel` gives the attempt up like a retry, which also ends the win streak, and opens Home. `UiFlowConfig.UseLives` off, or a level previewed from the editor, creates no service in either scene: nothing costs a life, Home starts a level without one, and the streak bar does not offer unlimited lives.
* `UiFlowConfig.UseNewWinFlow` chooses the win screen: on opens `WinFlowController` (`WinFlow.prefab`), off opens the previous `winPanel`. While it is off no streak or piggy progress is recorded. `WinFlowController` owns which win screen is open (`Hidden → Celebration → Reward → Leaving`) and only raises requests; the celebration ends on a timer or a tap, never on a tween; `PrototypeBoard` keeps ownership of the coins and of loading the next level. The x2 offer asks `IRewardedAdService`, which is unavailable in release builds until an ad SDK exists, so the button is hidden there; the Editor and development builds simulate a watched ad.
* `Home.unity` stands between two levels while `UiFlowConfig.ShowHome` and the new win flow are on: after a claimed win `PrototypeBoard.LoadNextLevelAfterWinPanel` advances the campaign first and then loads Home, so Home always shows the next level. Off, the next level loads directly. A level previewed from the editor also leads to Home, which then shows and plays the level after it; the saved campaign level stays as it was. App launch, retries and fails never pass through Home, except that a player without lives can leave for it. `HomeBootstrap` is that scene's composition root and builds no board and no gameplay pools; it reads the campaign from `GravityLevelRuntime` and the streak and piggy bank from a `PlayerMetaService`, and Home changes none of them. `HomeFlowController` (`Entering → Collecting → OpeningChest → Idle ⇄ Building`, where `Collecting` and `OpeningChest` are skipped when nothing waits, `Idle ⇄ Shopping`, `Idle ⇄ OutOfLives`, `Idle → Leaving`) ignores its buttons until the cover has opened and starts a level once. `Collecting` runs only when a receipt waits that leads to the shown level and `UiFlowConfig.CollectRewardsOnHome` is on; it ends on time or on a tap, never on a tween, and pressing play or the medallion cuts it short. With that switch off the coins fly on the reward screen and Home opens with everything counted. `HomeTutorialController` (`Waiting ⇄ Story`, `Waiting → OpenBuild → Hold → Building ⇄ HoldAgain → LeaveBuild → Lives → Done`; `LeaveBuild` is skipped when the build screen closes by itself) tells the story of the toy workshop on the first visit (`ToyStoryProgress`) and explains building and lives once, when Home first takes input with blocks to build, which is after the first won level. It follows the events of `HomeFlowController` and `BuildScreenController`, limits the buttons until it is over (`InputLock`: everything during the story, all but building afterwards) and saves only that it was finished (`HomeTutorialProgress`), so an interrupted one starts over. `UiFlowConfig.ShowHomeTutorial` switches the explanations off, `ShowToyStory` the story. A level chest waits at every multiple of `MetaRewardConfig.LevelChestInterval` (`LevelChestRules`). `PlayerMetaService.CompleteLevel` resolves its contents, grants the booster and saves the level as opened; `PrototypeBoard` credits its coins and hands its unlimited lives to `PlayerLivesService` in the same step, and the receipt carries it to Home. There `HomeFlowController` goes through `OpeningChest` before `Idle` and `LevelChestView` shows it; the coin counter holds the chest's coins back until then. When the campaign starts over, a chest that was opened before gives only its coins. `UiFlowConfig.OpenLevelChests` off leaves the chest a progress bar without a reward. Shop, quests, events and teams have no system behind them: Home shows them as fixed or locked pictures that take no input.
* Runtime piece roots come from the typed `BlockPiece` pool and must fully reset presentation, physics, subscriptions, and temporary state when returned.
* Every level start reloads `Scene1` and prewarms its pools again, so pool and prefab size is level-load time. The `BlockPiece` pool holds the level's own pieces plus `PoolConfig.BlockPieceSpareCapacity` roots for Hammer splits, and the Box and Elevator pools hold what the level uses plus one Box for `RevealAreaWarmUp`. `Gravity Puzzle/Refactor/Trim BlockPiece Slots` removes unused slots from the prefab; `RuntimePieceFactoryBootstrap` rejects a level whose pieces need more part slots than it has.
* Nothing is drawn while the main thread works, so a level loads in small steps: `RuntimePieceFactoryBootstrap.LoadLevel` fills the pools (`GameObjectPool.PrewarmNext`) and builds the level (`GravityLevelRuntime.Build`) as one iterator, and its `Start` ends a frame after `PoolConfig.LoadingSecondsPerFrame` while the loading cover hides the scene. Without a cover all steps run in the first frame. New loading work belongs in a step of its own, not in an `Awake`. `PrototypeBoard.BeginPieceCreation` / `EndPieceCreation` keep `IsLevelRunning` false until every piece stands, so the unfinished board is not read as cleared.
* Hidden Box and Elevator pieces are built while the level loads, not when their area opens: building several at once took about 25 ms on an iPhone 13. `HiddenPieceReserve`, owned by `PrototypeBoard`, keeps them switched off, without an id and outside the grid. `TryActivateRevealPieces` takes them from it; `PuzzlePiece.ResumeForReveal` then applies what changed meanwhile without feedback: the ice count and used-up Keys and Scissors.
* Code that writes many cell colliders of a piece wraps them in `PuzzlePiece.BatchCompositeGeometry`; otherwise every write rebuilds the piece's composite collider.
* `PoolConfig.ProgressVoxelCapacity` must cover the grains in flight at once: board columns x `ShredderConfig` progress voxel multiplier x feed speed x flight seconds, plus one Rocket and one Hammer burst (about 500 on the 12-column board). Progress flights keep moving while the level timer is paused.
* A shader first drawn in the middle of a level is compiled in that frame (up to about 110 ms on an iPhone 13). List such shaders, with the keywords their material uses, in `Assets/Config/PrewarmedShaders.shadervariants`; `RuntimePieceFactoryBootstrap` compiles them once, behind the loading screen, through `PoolConfig.PrewarmedShaders`.
* Compiling a shader is only half of its first-draw cost: the GPU also builds a render pipeline on the first real draw (8–33 ms each on an iPhone 13), and `PrewarmedShaders` does not cover that. An effect that first appears mid-level is therefore drawn once, invisibly, during the first second of the scene, behind the loading screen: particle effects call `PrewarmedParticleEffect.WarmUpRendering` when they are created (Hammer shards, Freeze Timer impact), and `FallTrailPresentation` adds an invisible speck to its mesh. `ShredderFeedWarmUp`, started by `RuntimePieceFactoryBootstrap` through `BlockShredder.WarmUpFeed`, does the same for the first cut: it rents the feed mask and a contact glow for two frames and draws one invisible debris grain; further glow views wear the last-piece wheel highlight and, in a level with bombs, the bomb fragment material for those frames and get their own material back when they return to the pool. The mask pool holds a single mask, so a feed that starts earlier ends the warm-up first. `RevealAreaWarmUp`, started by `RuntimePieceFactoryBootstrap` in levels with a Box or Elevator, borrows a spare pooled Box view for two frames to draw the burst fragments, the reveal flash and, when the level has bombs, the fuse materials; `BombFuseParticleVfxPool` and `LandingDustParticleSystem` warm their own particles. The effect must be inside the camera view while it warms up, otherwise it is culled and nothing is built.
* When profiling a device, multi-second frames that end with `Profiler Used Memory` dropping back are the Profiler sending its data, not the game.
* Long audio clips (background music, clock ticking, heartbeats, bomb fuse) must not use `Decompress On Load`: music streams, the other loops stay compressed in memory.
* `GravityLevelDefinition` and the associated ScriptableObject configs own authored level and tuning data. Mutable session state belongs to runtime objects. Each level also owns its authored difficulty label (`Normal`, `Hard`, or `Very Hard`); this is presentation metadata, with `Normal` reserved for the future Easy UI indicator. Level definitions own viewport coverage; `BoardPresentationConfig` owns the shared board-top viewport inset, which runtime applies through the gameplay camera when it builds every level.

Partially opened Tunnels use the explicit content-activation and presentation-lease contract in `Decisions/ADR-003-partial-box-content-activation.md`. The reveal coordinator owns content activation records and Box progress counters. A completed shredder handoff or a Hammer removal of an entire authoritative piece reports its stable piece ID to that coordinator; partial Hammer topology edits do not count. A closed Box (Locked or PartiallyRevealed) is itself a targeted-booster target when no targetable piece is under the tap (`BoardTargetResolver.TryResolveBox`): a Hammer hit lowers its remaining counter by one (`RevealAreaCoordinator.TryApplyHammerHitToBox`), and a Rocket lifts the Box away regardless of its counter (`TryLiftBoxWithRocket`): the coordinator unlocks it and activates its content at take-off, then the rocket carries the intact Box view off-screen (`IBoxRocketCarryPresentation`) before it returns to its pool. Box targeting is disabled while that booster's first-use tutorial is active. While Hammer or Rocket targeting is shown, `BoosterTargetingPresentation` draws the same white pooled target outline used for pieces around every closed Box. A Tunnel view may report only monotonic shutter exposure. A renderer, collider, or transform never decides whether a content piece exists, may move, or participates in gravity.

Key/Lock pairs are linked by the Key piece's authored `pieceId` (`PieceDefinition.lockKeyPieceId` on the Lock). `KeyLockCoordinator`, owned by `PrototypeBoard`, receives the same piece-destruction notification that lowers ice counters and records the consumed Key. Each Lock piece owns its own `IsKeyLocked` flag. The coordinator opens it through `PuzzlePiece.TryReleaseKeyLock` when the Key flight completes (an explicit presentation-to-gameplay contract, ADR-006). A Lock spawned after its Key was consumed (for example from a Box) starts open via `PrototypeBoard.IsKeyConsumed`. Movement, gravity, joint-group, and shredder gates read `PuzzlePiece.IsMovementLocked` (ice or unopened Lock); ice-only behaviour still reads `IsFrozen`.

Scissor/Rope is a separate mechanic that can share a level with Key/Lock. A Rope piece lists up to `PieceDefinition.MaxRopeScissorCount` (10) Scissor piece ids (`PieceDefinition.ropeScissorPieceIds`); each Scissor cuts exactly one rope. `RopeScissorCoordinator`, owned by `PrototypeBoard` next to `KeyLockCoordinator`, receives the same piece-destruction notification and records consumed Scissors; it talks to pieces only through `IRopeScissorPiece`. Each Rope piece owns its uncut rope list and its `IsRopeLocked` flag, which stays true until every rope is cut, so `IsMovementLocked` also covers it. A destroyed Scissor flies to its rope band and cuts only that rope when its flight completes (the ADR-006 arrival contract generalised to several concurrent flights, ADR-007). A Rope spawned later (Box/Elevator content) is created with already-consumed ropes cut, and spawns open when all are consumed. The Hammer cuts every remaining rope at once and breaks the linked Scissor icons still on the board; ice breaks first. Locked Ropes cannot be Rocket targets. Scissor/Rope pair colours come from `PieceVisualConfig.GetScissorRopePairColor(GravityLevelDefinition.GetScissorPairIndex)`, counted independently of Key pairs. `RopeBadgePresentation` borrows the piece's pooled ice slots for the Scissor icon, the straight rope bands, and the flights; icons and bands are hidden while the piece is frozen.

Frozen shredder sections are authored per level as runs of coarse board columns (`GravityLevelDefinition.frozenShredderSections`: `startColumn`, `columnCount`, `requiredPieceCount`). `FrozenShredderCoordinator` (plain C#, owned by `PrototypeBoard`) copies them into runtime records when `GravityLevelRuntime.CreateShredders` builds the level and is the only owner of each section's remaining counter; the ScriptableObject is never written. The same `NotifyPieceDestroyed` notification that lowers ice counters lowers every still-frozen section by one; a Hammer hit lowers one section by one (`PrototypeBoard.TryApplyHammerHitToFrozenShredder`). A section thaws at zero and the coordinator wakes grid gravity (the destroy path defers to the board's own wakeup). While Hammer targeting is shown and no first-use tutorial is active, a tap that resolves no piece and no Box resolves a frozen section through `BoardTargetResolver.TryResolveFrozenShredder` (its wheel-band world bounds); Rocket never targets it. See `Decisions/ADR-007-frozen-shredder-sections.md`.

See `Decisions/ADR-001-presentation-is-not-gameplay-authority.md` for the reasoning behind the presentation boundary.

## Startup splash and transition cover

`Splash.unity` is the build's entry scene. Its `LoadingScreen` prefab uses the
art-authored `SplashScreen` sprites and `SplashScreenController`. The controller
marks its root GameObject with `DontDestroyOnLoad` so it persists across subsequent
scene loads as a transition cover. During game boot, `Scene1` loads asynchronously
and activates immediately without artificial display holds. For subsequent level
advances, retries, and transitions, `SplashSceneLoader` routes directly through
`SplashScreenController`'s transition cover: the loading overlay displays over
the active scene, `Scene1` reloads asynchronously in a single hop, and
`PrototypeBootstrap.StartForActiveScene` calls `NotifyLevelReady` once the board
is completely constructed, some frames after the scene is active, to dismiss the cover.
When the level is built behind the cover, the board holds the piece entrance and its cue (`HoldLevelEntranceForCover`)
until the cover reports that it has fully opened. `HomeBootstrap` answers the cover the
same way in `Home.unity`. Boot always shows the title picture; between scenes the cover
shows its own look while `UiFlowConfig.UseNewLoadingLook` is on, held closed for at least
`LoadingLookMinimumSeconds`. Legacy gameplay bootstrap objects in
`Splash.unity` remain disabled so `RuntimePieceFactoryBootstrap` in `Scene1` is the
sole gameplay composition root.

## Shredder admission and temporary physics

Grid gravity and map-exit admission are rules of the plain C# simulation core
(`Core/Simulation/BoardSimulationResolver`, `GravityResolver`,
`MapExitResolver`, ADR-010). `PrototypeBoard.TryResolveSimulation` runs them on
events (board occupancy changes, `WakeUpGravity`, game-state and entrance-lock
changes), never on an idle poll: each pass settles resting `Placed` pieces or
combined groups (`IBoardRuleQueries`, implemented by `PrototypeBoard`: movement
locks, reveal areas, shredder support) lowest landing first, then admits the
lowest-Y (smallest piece id tie-break) eligible `Placed` piece whose footprint
reaches row `0` in an unfrozen shredder lane with clear hanging branches. Each
committed exit clears its grid cells, breaks its joints (ADR-009), transitions
to `OpenFreefall`, and immediately applies Frozen Shredder countdown, Box progress,
and Key/Scissor consumption before the next pass, while Ice counter decrements
and thaw (`DestroyedPieceCount` / `RefreshFreezeState`) wait until the piece
actually enters the shredder cutter (`TryCaptureFreefallPieceAtCutter` ->
`NotifyPieceDestroyed`, matching Hammer/Rocket destruction and Key/Scissor badge
flights). A commit/iteration bound logs an
error and stops any rule loop. Moved pieces stay `Placed` at their landing and
board rules never consult `PieceGridFallView.IsAnimating` or off-board
`BlockShredder` physics bodies.

`PuzzleDragController.PlayResolvedGravityMoves` plays committed gravity moves
(coalesced per piece when cascaded in one resolve) followed by
`BlockShredder.BeginCommittedOpenFreefall` for committed exits. Every grid fall
uses the same `TweenConfig` acceleration curve, keeping start speed bounded by
adjacent falls in shared columns (`ResolveFallStartSpeedBounds`), while
`PieceGridFallView.SetVisualFloorCenterY` prevents falling visuals from visually
overlapping active off-board freefall/feed bodies, slower falls, held settling
pieces and release-snap pieces below them. `FallVisualFloorPlanner` (plain C#,
`Presentation/Views`) computes those floors in one bottom-up pass per tick and moves
the falling members of a combined block as one rigid body (the largest offset any
member needs, no member floors another). Which piece is the lower one is read cell by
cell from the committed landings (`CommittedColumnOrder`), never from whole-piece visual
extents: interlocking shapes overlap in height, so extents would let a stacked pair swap.
A fall held by another board visual waits at that height (its hidden progress does not
run on), so it never drops into or past the piece below when the floor moves; only a
floor made by an off-board body lets the fall end there, as a settling hold;
a combined block above an off-board body is held, and finished early, as one body;
non-exiting settling holds expire on a visual timeout (`MaxOffBoardVisualWaitSeconds`)
so presentation queues never deadlock, and dragging across any fall or hold
clears the clamp and finishes it at once, together with the falls it lands on
(`FinishFallsCrossingSelection`).
`FixedUpdate` runs zero rule polling while idle.

A runtime map exit also reserves the exited block's footprint in the grid
(`GravityBoardGrid.TryReserveExitedFootprint`, ADR-011). `ExitedFootprintReservations`,
owned by `PrototypeBoard`, only releases those cells as the shredder body leaves them
(or when the body is gone or a timeout elapses) and wakes gravity on each release, so
nothing is dragged or dropped through a block still entering the shredder.

`BlockShredder` owns visual off-board presentation (`OpenFreefall` and the
cutter `Shredding` feed) after map-exit admission has already been committed by
the simulation core. There is no transform-driven approach phase: `Rigidbody2D`
owns vertical freefall descent until the cutter seam while presentation never
mutates grid occupancy or destruction counters. Because freefall visuals ignore
obstacles and the map floor, `MapExitResolver` requires at least one bottom-row
(`y = 0`) cell inside an unfrozen shredder lane and every hanging branch column
above row `0` to have an unobstructed empty drop down to an unfrozen shredder
lane.

A combined block member leaves alone (ADR-009), but only while every partner could come
down behind it; a partner held up by a wall, another piece, a closed Box or a lock keeps
the whole block on the board (ADR-012). A loose piece below a partner is no obstacle when
it can come down along with the block (ADR-013). When a joint-group member
commits map exit in `BoardSimulationResolver`, `OnBeforePieceExitMap` transfers
its spring presentation (`JointSpringPresenter.PrepareForShredder`) right before
its joints break in `PieceJointGraph`; each carried spring snaps when reaching
the cutter line (`JointSpringPresenter.UpdateShredderSprings`, presentation
only). Partners stay on the grid, fall and exit on their own. A partner
is not an exit surface: a hanging branch above a partner keeps the member on
the grid.

The partner is still drawn attached while the leaving member goes down.
`PrototypeBoard.DetachedJointPartners` lists the joints the last resolve broke and the
loose pieces that come along (ADR-013);
`LeavingPartnerRidePresenter` (ticked from `PuzzleDragController.LateUpdate`, after
tweens and Rigidbody interpolation) then shows the partner at its fixed joint distance
above the leaving body. It may be drawn below its committed cells, but only as far as
`LeavingPartnerDropPlanner` says it will fall once the leaving member's reserved cells
(ADR-011) are free. A ride never lifts the partner above the height it was last drawn at;
the partner's live transform is not that height, because its own fall may already have moved
it this frame. A ride never changes the grid, joints or lifecycle. It ends when the
partner cannot drop further, when it left the map too and the cutter feeds the leaving
member, or when a drag, Hammer or Rocket takes the partner.

Below the board `BlockShredder` takes over: `OffBoardPartnerBonds` holds the same broken
joints, and the freefall speed of a member is capped so it never passes its joint distance
to a member the cutter is feeding, or to one falling ahead of it. Without that cap a member
beside the fed one overtakes it, because the feed is far slower than the fall.

`PieceModel` is the sole gameplay lifecycle authority. `PuzzlePiece` is the sole
Unity-side writer of normal-piece Rigidbody2D, collider, material, and layer
profiles, applying a full profile only after that lifecycle changes. `Grid` is
non-simulated with colliders disabled; drag selection resolves the occupied
authoritative grid cell rather than a physics overlap. `OpenFreefall` is Dynamic on
`ShredderPhysicsFreefall` with full geometry and can collide only with other
pieces on that layer; `Shredding` disables simulation and colliders before the
controlled cutter presentation starts. In particular, open freefall
must never inherit the support-island layer, feed material, blocker contacts, or
guide contacts. While the model is `OpenFreefall`, `BlockShredder` owns only its
vertical descent speed and keeps it on its map-exit X with zero rotation (a
straight drop; any drift is restored and logged once). No grid reservation,
queue, drag, or targeting logic owns it after that release.

Grid drag, gravity presentation, and release snap are transform-owned by
`PieceGridFallView`; they do not tween the non-simulated grid Rigidbody2D. Active dragging tracks sub-cell offset within `(-1, 1)` fine cells in pure
integer fixed-point `1/65536` ticks via `Core/Simulation/DragMoveResolver` +
`DragSessionState` so a piece steps onto a fine cell at `±65536` ticks without
visual snaps or float drift, applies bounded `1:1` corner beveling around
blocked diagonals and adjacent `±1` fine-cell corridor openings (so 1-block pieces
glide smoothly into exact 1-block gaps without snapping or catching), and shows a
piece grabbed mid-fall or mid-snap at its committed cells at once, while every drag
end/interruption and resettle gates through `Core/Simulation/ReleaseSnapResolver`
+ `GridReleaseSnapPlanner` so resting `Placed` pieces stay aligned to canonical
coarse-block coordinates (`Anchor % subdivisions == 0`) without falling back to
unsnapped half-block commits. Gravity preserves 1-fine-cell tracking when a piece
tracking when a piece is transitively supported by an active shredder `Reserved`
reservation or an off-board `OpenFreefall`/`Shredding` cell protruding above the board
bottom (traversing across both grid support links and `PieceJointGraph` edges for
cantilevered combined blocks), and otherwise trims non-shredder falls to canonical coarse
rows; coarse Box partial-exposure row gates (`RevealAreaCoordinator`) likewise quantize
to whole `subdivisions` rows. `BlockShredder` exposes how far off-board cells hold a
piece above its landing, column by column (`TryGetLiftAboveOffBoard`), solely for visual fall clamping
(`PieceGridFallView.SetVisualFloorCenterY`) and never gates board rules or
wakes grid gravity for off-board transform movement. Gravity resolves immediately
while a drag is active (on committed fine-grid drag
steps and wakeups) without waiting for any fall or the drag to finish. A dragged
selection never waits for a fall: a fall whose remaining visual sweep crosses the
selection's cells finishes at its landing at once (`FinishFallsCrossingSelection`, presentation only). A held piece has no
board rows below the floor, so it cannot be carried into the shredder pit by the grid drag. Instead, while the held
piece would be admitted to the map exit if released now (`MapExitResolver.IsExitEligibleWhileHeld`: floor-row cell in
an unfrozen lane, clear hanging branches, no combined partner held up) a sustained downward pointer push of `TweenConfig.DragExitPushFineCells`
(`DragExitPushState`, fixed-point ticks) ends the drag through the normal `ReleasePiece` path. It is an input policy only:
the exit itself is still the release snap plus `ResolveToRest`, so the core rules and solver moves are unchanged. `PuzzleDragController`
clamps overhanging sub-cell drag remainders through `DragMoveResolver` after
gravity commits, while `ReleaseSnapResolver` owns canonical release snapping,
fallback order, and delayed resettle strictly from grid state. If every canonical
candidate is blocked at release (a transient blocker such as a shredder follower
or an off-board freefall footprint), the piece holds its release cell and joins
`pendingCanonicalResettlePieces`; each gravity resolve retries the same snap
rules until a reachable canonical anchor opens. Within `OpenFreefall`, `BlockShredder`
topologically orders freefall pieces per shared X column (`under` before `above`)
instead of scalar lowest-Y alone and softly caps unobstructed seam arrivals so
intersecting/interlocking or tall pieces cannot invert or pop upward on entry. Gravity
falls accelerate from a start speed to a terminal speed (`TweenConfig` grid-fall
values); a retarget keeps the current speed. A piece captured in the same frame its
fall arrives or is cancelled at the exit boundary enters `OpenFreefall` with that downward
speed (never below `ShredderConfig.PhysicsFreefallEntrySpeed`), is clamped immediately
against active obstacles below, and keeps accelerating to `PhysicsFreefallMaxSpeed`,
so the drop has no visible speed reset. When
the presentation completes, `PuzzlePiece.SetGridPresentationPosition` synchronizes
the dormant body pose with the committed grid transform before any later handoff.

The freefall capture plane is the rendered cutter seam rather than the older
approach plane. Only when the lowest real cell crosses that seam does the board
transition the already-off-board model from `OpenFreefall` to `Shredding`.
This transition never recreates a grid reservation. It ends freefall physics and
starts the established controlled cutter feed, which owns row-by-row clipping,
visual-only tremor (skipping transforms shared with collision cells), pooled debris,
HUD progress, and final pool return. `BlockShredder` defers gravity/destruction
wakeups until the transitioning piece is aligned and registered in active feeds, and
steps `TickActiveFeeds` inside `FixedUpdate` before `TickFreefallPieces` so followers
never observe a one-frame registration gap or post-physics feed lag. It does not
take transform or Rigidbody ownership before the cutter transition, so it cannot
block or slow a piece in the open freefall area.

Frozen shredder gate: `MapExitResolver` (reading `IBoardRuleQueries.IsShredderFineColumnFrozen`)
rejects a piece when any of its exposed bottom-row (`y = 0`) cells or hanging
branch landing columns lies in a fine column whose shredder section is frozen
(`PrototypeBoard.IsShredderFineColumnFrozen`). A blocked piece stays `Placed`
on the bottom row, supports pieces above it, and can still be dragged sideways
onto an open column. Thawing a frozen section immediately calls `WakeUpGravity`
so waiting pieces exit in the same deterministic resolve step.

Scene-free play: `HeadlessLevelDataBuilder` converts a level
asset into immutable `HeadlessLevelData` without changing the asset, and
`HeadlessBoardSimulator` plays it with the same resolvers as the game.
`HeadlessBoardRuleQueries` and `HeadlessRevealAreas` restate the rules that
`PrototypeBoard` and `RevealAreaCoordinator` answer from runtime objects, so a
change to ice, lock, rope, Box, elevator or frozen shredder rules must be made
in both. Intended timing differences are listed in `Docs/SolverHandoff.md`.

Level solver (`Core/Simulation/Solver`): `LevelSolver` searches the scene-free
board for a win without boosters. `SolverBoard` owns the only mutable board and
captures or restores it as an immutable `SolverState`; `SolverMoveGenerator`
lists every resting board one drag away. The solver holds no rules of its own:
moves go through `DragMoveResolver`, `ReleaseSnapResolver` and
`HeadlessBoardSimulator.Settle`, and each solution is played back that way
before it is reported. `SolverSupportGraph` and `SolverGuide` are shortcuts for
speed and search order only. `Assets/Editor/LevelSolverBatch` owns threads and
the time limit, because the core uses no clock; `LevelSolverWindow` shows the
results. Level assets are read on the main thread and never changed.
`LevelPreviewDrawer` draws the board pictures in both solver windows and, through
`GravityLevelDefinitionEditor`, the level thumbnails in the Project window and
the asset picker.
Level variations (`Assets/Editor/LevelVariation`, Editor only): `LevelBlueprint` is
a level in whole blocks that any thread may use. `LevelDesignCatalog` holds the
patterns of the campaign, `LevelVariationFactory` makes and judges one new level per
seed, and `LevelVariationSearch` owns the threads, takes the tries in seed order and
does the final checks on the main thread. `LevelVariationWriter` is the only writer:
a new asset and its solution (`LevelVariationRecord`) in `Assets/Levels/Generated`.
The source and the play order stay untouched.
`GravityResolver`, `PieceModel` and `StateMachine` are shared with the game, so
a change made there for solver speed must keep the game parity tests green.

Level outcome evaluation (`Core/Simulation/BoardOutcomeResolver`, ADR-010):
`PrototypeBoard` delegates Win (`Completed` / `LogicallyWonPendingPresentation`),
timer-expiry/bomb failure checks, `IsFinalRemainingPiece`, and timer continue
eligibility (`CanResumeAfterTimerExpiry`) to `BoardOutcomeResolver`. Once all
playable pieces leave the board (`OpenFreefall`, `Shredding`, or `Despawned`)
with no pending reveal content, `logicalWinLocked` pauses timer countdown and
prevents timer-expiry failure while off-board visual feeds finish; `CompleteLevel`
transitions `GameState` to `LevelComplete` once all pieces reach `Despawned`.

`ShredderCatchZone.ContainsFreefallCutterFootprint` validates cutter arrival
using per-cell geometry rather than collider enclosing bounds. The older
`ShredderPhysicsIsland` / physics-mouth admission path has been removed (3c);
off-board `OpenFreefall` and `Shredding` bodies exist solely for presentation.

## Current level construction

`GravityLevelRuntime` computes the selected level's scene representations when a level starts:

* board background and composite board frame;
* map-boundary collision geometry;
* obstacle collision objects;
* merged or sliced obstacle presentation objects;
* reveal presentations, shredders, pins, and pooled pieces.

Board, frame, map collision, and obstacle representation components are owned by
the scene-authored `LevelRuntimeRoot` prefab. The prefab preallocates renderer and
collider slots in Edit Mode. Runtime construction only renames, positions, sizes,
enables, and skins those existing components; it does not instantiate these
objects or add their components.

`SceneTunaBoardFrame.prefab` is nested under `Composite Board Frame` inside that
runtime-root prefab. It is an editable artist baseline and pre-authored slot
owner for the modular frame. `GravityLevelRuntime` configures those slots from
the selected level's perimeter (corners first, then directional edge runs); its
sprites are presentation-only and do not own map collision or grid topology.

The following hierarchy groups therefore remain visible outside Play Mode:

* `Board Background`
* `Composite Board Frame`
* `Map Collision - Obstacle Boxes`
* `Obstacle Collisions`
* `Obstacle Visuals`

Obstacle collision and obstacle presentation are intentionally separate. Collision objects own static physics contact; merged and sliced visual objects render the connected shape. Neither presentation object is board-state authority.

Reveal-area and joint-spring presentation instances are prewarmed typed pools.
`GameObjectPool` owns the rented-instance inventory and can return a whole pool
at level reset; views return themselves immediately when their presentation
completes. Presentation coordinators must not maintain a second active-instance
list, because that duplicates pool state and risks stale pooled views.

`RuntimePieceFactoryBootstrap` supplies the root explicitly to
`GravityLevelRuntime`. If the reference is absent or a level exceeds an authored
capacity, construction fails with a contextual error rather than silently
creating fallback objects.

Use `Gravity Puzzle/Level Authoring/Rebuild Level Runtime Root` after adding or
resizing campaign levels. The editor command validates every level in the
configured sequence, expands capacity when required, saves
`Assets/Prefabs/LevelRuntimeRoot.prefab`, and reconnects the active scene.

## Remaining legacy boundary

Generated pin presentation and collision still use their older
runtime-construction paths. Reveal presentations, piece connections (joint springs),
shredders, and pieces use prewarmed typed pools. The remaining pin path is
technical debt and must not be copied into new features.

See `Decisions/ADR-002-scene-authored-hybrid-level-geometry.md` for ownership and
performance trade-offs.
