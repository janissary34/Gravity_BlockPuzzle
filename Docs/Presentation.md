# Presentation Invariants

## Booster targeting dimmer

The world-space board dimmer is presentation-only. While Hammer targeting is
armed, every active board piece temporarily leases foreground sorting above that
dimmer; while Rocket targeting is armed, only targetable pieces (excluding
`IsMovementLocked` pieces: ice and unopened Lock) lease foreground sorting so
ice and unopened Lock pieces remain dimmed beneath the overlay without outline
highlights. This keeps targetable pieces readable without making their render
order gameplay authority. The lease captures and restores sprite and
world-space text sorting on cancellation, target confirmation, pooling, and
runtime reconfiguration. A first-use tutorial can replace that broad lease
with its single explicit target lease. While normal targeting is open, pointer
hover over a valid target piece or Hammer cell/Box/frozen-shredder outline
applies a brighter hover emphasis (`SetBoosterHoverHighlighted` /
`HammerTargetCellOutlineView.SetHoverHighlighted`), and closing/cancelling
targeting fades the dimmer alpha out over `TweenConfig.BoosterDimFadeOutDuration`
while restoring gameplay HUD and sorting immediately.

When a first-use booster prompt raises that dimmer, the authored feature panel
is visible as well. Its copy identifies the Rocket, Hammer, or Freeze Timer
action; it does not own targeting validation or booster state.

## Freeze Timer button ownership

`Time_Booster_Button` owns the Freeze Timer presentation, its scene-authored
timer references, and the authoritative freeze activation. Its
`Time_Booster_Button(Enable)` and `(Disable)` children are visual button-state
variants. The enabled child keeps the raycast Button but forwards activation to
the parent `TimerBooster` through its explicit `presentationSequenceOwner`
reference; it must not own a duplicate timer presentation setup. This preserves
one timer-sequence owner while allowing authored enabled/disabled visuals.

`TimerBooster` drives the Freeze Timer sequence audio through `SoundFeedbackRuntime`
on a dedicated 2D `AudioSource` prewarmed once in `RuntimePieceFactoryBootstrap.Awake()`
from `SoundFeedbackConfig.FreezeTimerSequenceSourcePrefab` (`Assets/MainPrefabs/FreezeTimerAudioSource.prefab`),
separate from `LevelTimerUI`'s countdown urgency `clockTickingAudioSource`:
`StartFreezeTimerEntranceSwish` plays `FreezeTimerEntranceSwishClips` while the clock
moves to screen center, `StartFreezeTimerCenterTicking` stops it and loops
`FreezeTimerCenterTickingClip` while the clock freezes at center,
`StartFreezeTimerFlightSwish` stops the ticking loop once the radial freeze completes
and plays `FreezeTimerFlightSwishClips` until impact, and `StopFreezeTimerSequenceAudio`
stops the source at impact (before `FreezeTimerImpact` plays on the shared SFX source)
and on early sequence kill or `OnDisable`. `SoundFeedbackRuntime` preserves the mute state
and restarts an active center ticking loop after `NotifyApplicationPaused(false)` or SFX unmute.

## New Booster reward visuals

`NewBoosterPanelView` owns which pre-authored reward slot is visible. Each
`BoosterRewardContentView` owns the active state of its child
`BoosterVisualView` roots: opening a selected reward re-enables its icon and
hiding the slot disables it. This prevents a Rocket, Hammer, or Timer visual
from inheriting an inactive state from an earlier reward presentation. These
objects remain presentation-only and are never runtime-instantiated.

## Modal action buttons

`PanelEntrancePresentation` can list direct children in `Center Scale Excluded
Content`. Those controls keep their authored scale while the modal enters. The
Fullscreen Success Claim and x2 action buttons use this path so modal entry
does not look like a button press or collapse their button artwork.

Settings, the retry confirmation and the continue panels close to the board through
`PanelEntrancePresentation.Close()`: buttons stop at once, the content shrinks and the
backdrop fades, then the GameObject is disabled. Gameplay resumes without waiting for it.
A panel that can reopen quickly must be shown with `Open()`, because `SetActive(true)` on a
closing panel does nothing. Panels that swap into another panel still switch at once.

## Time Expired, Added Time and HUD Accents

* On timer expiry `PrototypeBoard` delays the result by `TweenConfig.TimeExpiredHoldSeconds`;
  `TimeExpiredPresenter` only observes the board, runs the wheels down and holds the board
  dimmer (`BoosterTargetingPresentation.SetBoardDim`), and undoes both when play continues.
* `AddedTimePresentation` rolls bought seconds into the timer. The board owns the full time at
  once; `LevelTimerUI` only shows it reduced by `SecondsNotShown` until the roll ends.
* `DifficultyTagEntrance` pops the Hard / Very Hard tag after the loading circle opens and
  sweeps one light over it (`UIShineSweep` material, assigned only during the sweep).
* The win panel opens no earlier than `TweenConfig.LevelCompleteHoldSeconds` after board clear.
* `FailPanelContent` fills the fail panel from `FailPanelConfig`: a bomb loss gets its own title and
  art, and the level line shows the blocks left or the shredded percentage. It finds the title,
  level text and icon by name once at scene load, so renaming them in `Fail_Panel` needs a code change.

## Piece renderer ownership

Every piece visual (part slot sprites, `Ice Presentation Slots`, counters, outline
loops, lift shadows) lives under the prefab's `Visual Root` child; collision slots
stay directly under the piece root. Runtime code parents piece visuals to
`PuzzlePiece.PresentationRoot`, never to the piece root. Presentation may scale or
offset `Visual Root`; the piece root transform, body and collision slots stay the
grid/physics representation. `Visual Root` must be at rest (identity) whenever
the piece is not selected. Run `Gravity Puzzle/Refactor/Add BlockPiece Visual Root`
after re-authoring the prefab hierarchy.

`PieceLiftView` gives a selected piece its "held in hand" feedback: `Visual Root`
grows about the piece centre (a combined group uses the group's shared centre) and
pooled `Lift Shadow` renderers copy the visible sprites one sorting order beneath
them. While lifted, the piece's sprites are raised by
`PieceLiftPresentationConfig.LiftedSortingOrderOffset` (captured and restored on
drop or reset), so the grown piece and its shadow draw over resting neighbours
(5..12) and stay under the shredder mouth shade (24); every combined-group member
is lifted, and springs already render at 20. Boxes normally render at 194..201; while
any piece is `Dragging`, `RevealAreaCoordinator.NotifyPieceStateChanged` shifts every
still-present Box view down as one unit to `boxSortingOrderWhileDragging` (6..13), so the
held piece also draws over the Box. Deselection drops the piece back; spawn, despawn and fragment reset restore it
immediately. A rejected drop (the release could not commit and the piece is
restored) plays a short side-to-side shake on `Visual Root` for every group member,
composed with the lift; it fades to zero so the piece always ends at rest. The same
shake (with the invalid-drop haptic, and no drop sound) plays for a blocked drag: the
piece could not move at all and ends in its start cell although the pointer travelled
at least `BlockedDragMinDistance`. A piece that moved never shakes.
`PieceLiftPresentationConfig` owns scale, timing, shadow offset and colour, and the
shake amplitude, duration, cycle count and blocked-drag distance.

`PuzzlePiece` keeps authored presentation renderers in `Ice Presentation Slots` on the pooled `BlockPiece` prefab.

The first renderer in this collection is reserved for the intact whole-piece silhouette (`wholePieceRenderer`). It must not be borrowed by bomb, ice, frost, release, or other overlay effects.

Overlay allocation must use the existing available-slot selection path so it excludes:

* `wholePieceRenderer`;
* renderers already owned by an active overlay;
* and renderers currently composing a joined piece presentation.

Bomb overlays, Key/Lock icons, the Key flight renderer, and ice layers all use
`TryGetAvailableIceSlot`. Do not restore
direct collection indexing: slot zero may be the whole-piece renderer even when
the active overlay list is empty.

When an armed bomb's countdown expires, `PrototypeBoard` fails the level in the
same frame and asks the bootstrap-supplied `IBombExplosionPresentation`
(`BombExplosionPresentation`, tuned by `BombExplosionConfig`) to play a swell,
debris burst, flash and camera shake. The explosion hides the bomb's renderers
only; grid, colliders and lifecycle stay untouched. Its returned delay sets
`PrototypeBoard.IsFailResultReady`, which gates only the fail popup in
`LevelTimerUI`. Gameplay never waits on the explosion tween.

Bomb and ice overlays have separate ownership and cleanup. Ice refresh and release
must not fade or clear the bomb icon or its counter; bomb cleanup is performed
explicitly on presentation rebuild, Hammer defuse, destruction, and pool reset.
A Hammer hit on an armed bomb removes only its icon and countdown, preserving every
piece cell, joint, and authoritative grid footprint. After defusal, the piece is
handled as a normal block by later Hammer hits and by the shredder.
While Hammer targeting is active, normal and defused pieces use the pooled per-cell
outline. Each cell outline rounds only the corners that lie on the piece silhouette
(no same-piece cell continues either adjacent edge), matching the rounded brick art;
corners shared with neighbouring cells stay square. An armed bomb instead uses its existing composite whole-piece outline, so
the target feedback matches Hammer's one-action bomb defuse behavior.
The Hammer's visual strike is centered on the armed Bomb icon (or the visible Lock icon center, or Rope bands center) while gameplay still
validates the selected grid cell. At impact, `SpriteSplitBreakEffect` leases two temporary pooled presentation slots to
render the left and right halves of the armed Bomb (or Hammer-struck Lock) icon with `BombDefuseSplitMaterial`, separates
them briefly, then fades and returns both slots. This is presentation-only; a bomb is defused immediately and
its counter is removed without changing the piece's grid footprint, and a Lock opens immediately while its paired Key badge breaks in place (`PlayBadgeBreak`).
An armed Bomb icon is replaced by a pooled visual voxel grid as it enters the
shredder. Those icon fragments use the same cutter dissolve and clipping path as
the block, so the Bomb artwork is physically consumed cell-by-cell; its counter is
hidden only when the final icon fragment has crossed the cutter line.
`PieceVisualConfig` owns the globally shared fragment material and visual grid
resolution; it does not alter gameplay voxels, progress, or shredder occupancy.

When `PrototypeBoard.IsTimerStarted` is active and an armed bomb's integer countdown drops to or below `TweenConfig.BombUrgencyThresholdSeconds`
(default 10 s), `PuzzlePiece` drives a presentation-only scale punch/pulse on the
Bomb icon (without tinting or duplicating the Bomb icon), a counter colour shift
and scale punch on each whole-second tick, a visibly charring/shortening braided fuse cord
(`PieceVisualConfig.BombFuseCordSprite` + `BombFuseBurnSprite.shader` via `MaterialPropertyBlock`,
with the static collar stub clipped by `BombFuseOverlay.shader`), and a prewarmed burning fuse particle
effect (`BombFuseParticleVfxPool`, driven by `PieceVisualConfig.BombFuseParticlePrefab`)
tracking the burning fuse tip smoothly from tip to collar (`BombFuseScale`). Optional `BombFuseGlowSprite` is used only when explicitly assigned.
Urgency never starts before `PrototypeBoard.StartTimer()`, scales pulse/VFX speed via whole-second counter ticks,
advances continuous fuse burn inside `TickBombTimer`, pauses/resumes with `PrototypeBoard` timer pauses, and clears on freeze, defuse,
Box hide, shredder handoff, explosion, level end, and pool despawn. `SoundFeedbackRuntime`
tracks active urgent bombs (`SetBombUrgencyBurning`) to loop `SoundFeedbackConfig.BombFuseBurningClip`
continuously across the final-10-second window, ramping volume in even loudness steps from
`BombFuseBurningStartVolumeScale` up to `BombFuseBurningVolume` as detonation approaches, and pauses it alongside `PrototypeBoard` timer pauses.
The clip must be a seamless loop with constant loudness (no fade-in/out): the rise comes only from this volume ramp.

### Level Entrance, Idle Hint & Win Panel Presentation

- **Level Entrance (`TweenConfig.LevelEntrance*`)**: On level build, `PrototypeBoard.BeginLevelEntrance`
  sorts visible pieces bottom-to-top and triggers `PieceLiftView.PlayLevelEntrance` (plus
  `JointSpringPresenter.PlayLevelEntrance`) at `0.015–0.02 s` stagger intervals (`0.018 s` default).
  Input and `PrototypeBoard.StartTimer()` remain locked for the deterministically calculated
  total duration (`IsEntranceInputLocked`) without gameplay ever awaiting tween callbacks.
  The entrance never plays unseen: while the loading cover is not fully open, or a level-start
  feature panel is open, pieces and springs hold their entrance start pose
  (`HoldLevelEntranceStartPose`), and the entrance and its cue start when both are gone. Input also
  stays locked while the cover holds the entrance. A first-use booster lesson begun by that panel's
  Continue starts when the entrance lock ends, so the highlighted booster accepts the first tap.
- **Idle Hint (`TweenConfig.EarlyLevelThreshold` / `EarlyLevelIdleDelay` / `StandardLevelIdleDelay` / `IdleHint*`)**:
  `IdleHintCoordinator` (owned by `PrototypeBoard` and ticked from `PrototypeBoard.Update`) tracks
  inactivity strictly at level start (`GameState.Ready`, before the first move / `PrototypeBoard.StartTimer()`).
  Thresholds scale by campaign level (`EarlyLevelIdleDelay`, `6 s` default for Levels 1–`EarlyLevelThreshold` [`5`];
  `StandardLevelIdleDelay`, `12 s` default for later levels). Counting pauses during entrance lock, pre-move popups
  (`TryPauseIdleHint`), active boosters, and tutorials, and immediately clears and disarms as soon as active
  gameplay starts (`StartTimer()` / `GameState.Playing`), as well as on win, fail, reset, `OnDisable`, and `OnDestroy`.
  The search for the piece rates one group after another over several frames (`MaxSearchGridChecksPerTick`), because
  rating a whole board in one frame is a visible stutter; a board change restarts it.
  Target selection excludes locked (`IsMovementLocked`), shredder-locked, box/elevator-hidden,
  non-`Placed`, and completely trapped pieces, prioritizing pieces with a clear canonical path to an
  active non-frozen shredder first, then pieces that unblock another piece, then any valid movable piece,
  while simultaneously highlighting currently usable booster buttons (`Hammer`, `Rocket`, `FreezeTimer` when interactable)
  via `BoosterButton.SetIdleHintHighlighted`.
  `PuzzlePiece.SetIdleHintHighlighted` applies a subtle specular shimmer by pulsing `_ShineColor` and
  `_ShineStrength` via `MaterialPropertyBlock` on palette-material renderers without modifying base
  albedo `_Color` (or soft `SpriteRenderer.color` lift on fallback renderers), gently pulses the piece
  outline, and breathes via `PieceLiftView.SetIdleHintScale`, clearing all property blocks and tweens on
  hide/despawn/disable. Touching or dragging a movable piece (or using an
  available booster) immediately clears and resets the timer; tapping empty space or a trapped
  piece does not reset the inactivity timer. Tapping a movement-locked block (Ice, Rope, Lock) counts as the
  first player action: it starts the level timer, which disarms the hint.
- **Win Panel & Confetti**: `FullscreenSuccess.prefab` uses `PanelEntrancePresentation` in
  `SequentialScale` mode (`LevelText (TMP)` -> `GoodJob` -> `Coin` -> `Claim_btn` -> optional
  `x2_add_btn`), staggering active entries by `ModalPanelSequenceDelay` without dead intervals and enabling button pulse
  upon completion while `PrototypeBoard.RestartWinParticleEffects` fires `WinVFX` confetti at reveal.
  Their first draw would stall the winning frame, so `WinPresentationWarmUp` (started by the composition
  root through `PrototypeBoard.WarmUpWinPresentation` before the cover is told the level is ready) draws the
  panel and one speck per confetti system for two frames behind the loading cover, then hides them. The
  entrance motion is off meanwhile, because content at zero scale is not drawn, and the panel is almost but
  not fully transparent, because a fully transparent graphic is culled.
- **Win Flow celebration screen**: opens first with the fanfare; confetti and the raised HUD coin wait for the
  reward screen. `WinCelebrationView` pops the medallion, the logo's first word letter by letter and its second
  word, then fires the fireworks. The letters are cut out of the one-piece logo and share its outline, so the
  whole logo sprite covers them once both words are in place. Draw order on the win canvas (500): fireworks 510,
  emblem canvas 520, HUD coin 600, coin flight 610. The fireworks are instances of
  `WinFirework.prefab`, run on unscaled time, use the hierarchy scale and are part of the panel warm-up.
  Each one plays `SoundFeedbackRuntime.FireworkBurst` in the callback that starts it, so a skip silences the
  fireworks not yet fired. Every `FireworkBurstClips` entry is one burst that starts at once and is no
  longer than the sparks (`SoundTimingTests`). `LogoPartPopped` and `LogoLetterPopped` mark the pops before them.
  `UiFlowConfig.ShowCelebration` off opens the rewards directly.
- **Win Flow reward screen**: `WinFlow.prefab` replaces the panel above while `UiFlowConfig.UseNewWinFlow` is
  on and uses the same confetti, fanfare, warm-up and coin flight. All timings are in `UiFlowConfig`. The
  streak panel stands still from the first frame; everything else pops in from zero scale. The claim and x2
  buttons are animated through their parent slot, because `JuicyButton` owns the scale of the button itself.
  The screen presents a `LevelRewardReceipt`: a completed streak is shown full although the saved count has
  already started over. `Gravity Puzzle/UI Flow/Build Win Flow` rebuilds the prefab and discards manual
  changes to it; `WinStreakBarView` needs one step per `MetaRewardConfig.StreakLength`.
- **Home screen**: `Gravity Puzzle/UI Flow/Build Home And Loading Look` builds `Home.unity` and the loading
  cover's transition look from one tool and discards manual changes to both. `HomeScreenView` shows one
  `HomeScreenState`. The medallion is the button of the build screen and shows the current structure. With
  `UiFlowConfig.ShowBuild` off, `LevelPreviewGraphic` draws the next level's starting pieces there as a single
  mesh in their palette colours; content hidden in a Box or Elevator is left out.
  Everything is laid out within 1044 of the 1125 reference width, which the slimmest phones still show;
  tablets see more of the background. Objects named `(Soon)` stand for features that do not exist yet and
  must stay without buttons and raycast targets.
- **Home reward collection**: `HomeRewardCollectView` first shows the screen as it was before the win
  (`HomeScreenState.Before`), then plays one sequence timed by `HomeRewardCollectConfig`; the coin flight has
  its own `HomeCoinRewardConfig`. `Finish` puts every moved object back and shows the final state, so the
  collection can end at any moment. The picture in the medallion is hidden until the amounts have left the middle of the
  screen. The play button moves through `PlaySlot`, because `JuicyButton` owns the scale of the button itself.
  Flying objects live on the nested `CollectEffects` canvas, so they do not rebuild the screen below.
  `SparkBurstGraphic` draws its sparks as one mesh, because an overlay canvas shows no particle systems. The
  full-screen tap area lies right above the background and takes input only while the collection runs.
- **Level chest**: `LevelChestView` lies over Home below the tutorial. The closed chest of the progress bar shakes,
  its open picture takes its place, and only the rewards it held pop in side by side above it. Closing it flies the coins through the coin
  flight of the reward collection. Timings are under "Level Chest" in `HomeRewardCollectConfig`.
- **Home idle motion**: `HomeIdleMotionView` keeps Home alive while `HomeFlowState` is `Idle`: the play button and
  the heart beat, the middle picture breathes, the side pictures float, a few pictures wiggle in turn and
  `TwinkleGraphic` draws small lights behind it all as one mesh on a canvas of its own. `HomeBootstrap` starts and stops it with the
  state, because the reward collection moves some of the same objects; `Stop` puts all of them back at rest.
  Buttons move through a parent slot (`PlaySlot`, `ToyShopSlot`), because `JuicyButton` owns the button itself.
  Strength and pace are in `HomeIdleMotionConfig`; `UiFlowConfig.AnimateHome` off keeps Home still.
- **Build screen**: part of `Home.unity`, on a nested canvas. It grows out of the medallion; the controller's
  clock drives that and `Opened` comes after it, because the tutorial measures its targets on the open screen. `BuildStructureGraphic` draws the whole structure
  as one mesh, missing blocks as a faint blueprint; `BuildFlightGraphic` lies on the same rect and draws the
  blocks in the air and their landing pop, so no block is a GameObject. Flights land in launch order, and the
  counter and the bar follow the landings, not the saved progress. The pile dips on the vertical axis only, and
  a running dip ends before the next begins, or the fast launches would make it tremble. Pace, flight and celebration are tuned in
  `BuildScreenConfig`. The block sound climbs `SoundFeedbackConfig.BuildBlockNotes` during one hold on its own
  AudioSource, because changing a source's pitch would bend every other cue on it. Building gives no haptics;
  only the finished structure does. The backdrop is a silent button that takes the taps beside the controls, so
  pictures on this screen must stay without raycast targets.
- **Solid toys**: `ToyVoxels` reads the layers of a finished toy and `ToyMeshBuilder` turns them into one mesh of
  outside faces, its front towards negative Z. The 2D renderer has no 3D lights, so `ToyBlock.shader` brings its
  own, fixed to the view. `Gravity Puzzle/Art/Render Toy Previews` renders every toy from four sides into
  `Logs/ToyPreviews`.
- **Toy shop**: part of `Home.unity`, on a nested canvas. Its shelves show baked pictures
  (`Art/UI/Home/ToyThumbnails.png`, set in `BuildStructureCatalog`), so nothing is rendered when it opens; an unbuilt
  toy is the same picture multiplied with black. Shelves, boards and places are laid out by the Home tool for the
  toys of the catalog, so rebuild Home after adding one. Only `ToyTurntable` shows a real mesh: an overlay canvas
  has no depth, so the `ToyStage` camera draws it into `ToyView.renderTexture`. That camera is on and the texture in
  memory only while a toy is looked at. Names, turning, zoom and timing are in `ToyShopConfig`.
  `ToyShelfCelebrationView` lies over the build screen, uses the same shelves and shows the next one as outlines.
- **Home tutorial**: part of `Home.unity`, on a nested canvas above the build screen. `SpotlightScrimGraphic`
  darkens everything but one round-ended opening, drawn as one mesh, and lets only the taps inside it through.
  `TutorialHandView` is the hand of the booster tutorial, copied from `InGameUI.prefab` by the Home tool;
  `PointAt` turns it to the side where it fits on the screen. Once the player builds, nothing is dark any more
  and the hand only hints, so the screen can always be left. Timings are in `HomeTutorialConfig`, texts and
  targets on `HomeTutorialView`. The story step has no target and brings its own panel instead of an opening.
  `Gravity Puzzle/Debug/Replay Home Tutorial` shows all of it again.
- **Lives**: `LivesPillView` shows the count and the time to the next life, or the infinite heart and the time
  left; the same pill sits in Home's top bar and on the fail panel. `OutOfLivesPopup.prefab` wraps the authored
  `Arda_UI/OutOfLives_Panel.prefab` in a canvas of its own (sorting 700: above the win flow, below the loading
  cover). `Gravity Puzzle/UI Flow/Build Lives` rebuilds the popup and wires Scene1; the Home tool does the same
  for Home. The confirmation panels always show their authored warning, "You will lose 1 life!", also when
  the attempt costs nothing (before the first move, or begun with unlimited lives).
  `QuitLevelPopup.prefab` wraps `UI/Retry_Panel.prefab` the same way and lies over the open settings, which keep
  the level paused; closing it returns to them. `Gravity Puzzle/UI Flow/Build Quit Level` rebuilds it together
  with the quit button of `Settings_Panel.prefab`, which stays hidden until `SettingsPopupView.OfferQuit`.
  `WinStreakBarView` carries the marker of the unlimited lives; its step and minutes are authored from
  `LivesConfig`, so rebuild the win flow and Home after changing them there.
- **Booster purchase**: `Gravity Puzzle/UI Flow/Build Booster Purchase` builds `BoosterPurchasePopup.prefab`
  (sorting 700, like the lives popup), adds `PurchaseBadge` to the three booster button prefabs at the place of the
  count badge, and wires Scene1. The badge replaces the count while the booster is for sale. Titles, texts and
  pictures are on the prefab, prices in `BoosterEconomyConfig`.

Presentation slots are pooled state. Every renter must receive reset sprite, material, colour, transform, sorting, mask, enabled state, and property-block state.

Normal brick colours use the named Scene Tuna material palette in `PieceVisualConfig`.
Level pieces own their semantic palette ID; the material owns the rendered colour,
so normal renderers use white tint. The level editor assigns a palette when a
piece is added or its authoring colour changes and exposes the ID for deliberate
overrides. Legacy assets can be assigned via the non-destructive palette migration
menu, which preserves existing IDs. The fallback material remains for missing or
unsupported palette materials, not as the intended normal appearance.

Piece selection glow is presentation-only: it neither changes collision nor board
occupancy. `RuntimePieceFactory` derives its contour solely from the piece's retained
fine-grid occupancy. It removes shared cardinal edges, traces the remaining closed
boundary loops, and emits explicit fixed-segment arcs at convex corners. Concave
corners use intersecting offset edges. Sprite alpha, Sprite physics shapes,
`CompositeCollider2D` paths, and collider skin are never read for this presentation.

`BlockPiece.prefab` owns eight outline renderers named `Outline Loop 0` (the
primary contour, `PuzzlePiece.primaryOutline`) through `Outline Loop 7`. `PuzzlePiece` caches that fixed
pool once in `Awake`; every loop is independently configured, reset, hidden for Box
reveal and shredder presentation, and restored with the same colour, width, and
sorting state. The eight-renderer capacity is an authored presentation limit: if a
future piece needs more loops, increase the prefab slot count deliberately rather
than creating a renderer at runtime.

`PieceVisualConfig` owns line width, visual inset, outer padding, corner radius, and
corner-segment count. The selected-line half width and padding move the stroke out;
the atlas visual inset moves its centre back only enough for the inner edge to meet
the visible block art. Convex and concave grid corners both receive explicit arcs,
so an L-notch is not left as a sharp offset-line intersection. Freeze/thaw only
reapplies visual state; spawning and fragment rebuilds regenerate the grid outline.
Selecting a piece in the Unity editor draws every generated loop's points and
segments as magenta Gizmos.

`TweenConfig` owns `LockedIceCounterPulseScale` / `Duration` and `LockedTapCooldownSeconds` for tapping pieces locked by Ice, Lock, or Rope: the locked member plays `PlayRejectShake()`, an `Ice` block gently pulses its counter (`PlayLockedCounterFeedback`), and a visible linked `Key` or `Scissor` piece (excluding pieces under Ice, inside a Box/Elevator, or leaving to the shredder) plays one short breath of the idle-hint outline glow and scale, without the body shine (`PlayUnlockSourcePulse`; `IdleHint*` glow colour and scale, `LockedSourceHighlightHalfDuration` timing) alongside lock-specific tap audio (`SoundFeedbackRuntime.IcePieceTapped` for Ice, `SoundFeedbackRuntime.RopePieceTapped` for Rope, and `SoundFeedbackRuntime.LockedPieceTapped` for Lock, each falling back to `LockedPieceTapClips` if unassigned) and `HapticFeedbackRuntime.InvalidDrop`. `IdleHintCoordinator` does not treat a locked tap as valid activity.

## Landing Dust & Audio

When a single piece or combined block group comes to rest on a visible frozen Ice block (`PuzzlePiece.IsFrozen`, excluding pieces hidden in a Box or Elevator) after a grid fall that dropped at least `SoundFeedbackConfig.IceBlockHitMinFallDistance`, `PuzzleDragController.PlayLandingFeedback` triggers `SoundFeedbackRuntime.TryPlayIceBlockHit` (`SoundFeedbackConfig.IceBlockHitClips`, rate-limited by `IceBlockHitMinInterval` and pitched by cell count when a dedicated `pieceLandingAudioSource` is supplied) instead of the normal landing thud; combined groups wait until all falling members settle so the cue plays once for the group. Otherwise, when a single piece comes to rest after a grid fall that dropped at least `PieceLiftPresentationConfig.LandingMinFallDistance` (world units, `PieceGridFallView.LastFallDrop`, retargets included), `PlayLandingFeedback` triggers `SoundFeedbackRuntime.PieceLanded` (rate-limited, pitched by cell count when `pieceLandingAudioSource` is supplied). On falls of at least `LandingMinFallDistance`, single pieces also collect only their bottom grid cells whose cell immediately below is solid (`Blocked`, `Occupied`, or `Reserved` in `GravityBoardGrid`, falling back to `PuzzlePiece.TryGetLandingEdge` over `collisionCells` when no board is attached), group contiguous contacting horizontal segments, and trigger `LandingDustParticleSystem.EmitLanding` tightly under those contacting edges (`LandingDustConfig`). Overhanging cells and empty sprite-bounds notches do not emit dust. The piece itself does not squash: blocks are solid. Nothing plays for a piece the shredder just captured, a piece that keeps falling, or a held piece, and combined block members do not emit landing dust. Presentation only.

A fall of at least `HeavyLandingMinFallDistance` by a piece or whole combined block of at least `HeavyLandingMinCells` also gives the camera one small vertical shake (`LandingDustConfig` Heavy Landing Shake), but not during a drag or another shake. All gameplay camera shakes (Hammer, bomb, final piece, heavy landing) go through `CameraShake.Play`, which finishes a running shake first; overlapping shakes would leave the camera displaced.

## Booster Particles

`BoosterVfxConfig` (referenced by `TweenConfig`) tunes these effects, and each booster prewarms its own. `BlockShardVfx` throws block-coloured shards from the cell a Hammer removes, or from every cell of a piece a Rocket shatters; ice, Lock, Rope, Box and frozen-shredder hits keep their own effects. `RocketSmokeVfx` leaves distance-spaced puffs at `BoosterVisualView.TailWorldPosition` behind the flying Rocket, plus a cloud when it takes off with a Box, sorted behind the Rocket and the Box. The Rocket hits a piece at the average centre of its visible cells (`PuzzlePiece.GetPreferredRocketAttachmentPoint`), or at the closest visible cell when that point is empty; the first-use tutorial hand points at the same spot.

A Rocket shatters a piece: it comes up on the side away from the piece, loops around the board in shrinking turns with the nose along the flight, and curls into the piece, which shatters, snaps its springs and leaves the grid at the hit. `RocketFlightPath` builds that route by distance, so the tween ease alone sets the speed; `TweenConfig` `rocketImpactTourArea` (viewport units), `rocketImpactTourLoops` and `rocketImpactLastLoopRadius` shape it. The grid cells are reserved at the tap (`TryBeginRocketHandoff`); booster use, progress and destruction reporting happen at the hit (`CompleteRocketImpact`). A closed Box is grabbed and carried away instead, because its content stays on the board. A hit on a bomb piece uses the same shards, never the bomb explosion, which means a lost level.

## Lock and Rope Opening Particles

`UnlockBurstParticleVfx` (tuning in `UnlockBurstConfig`, referenced by `PieceVisualConfig`) emits metal sparks from the Lock icon when a Lock opens, and fibers in the rope's pair colour along each rope band as it is cut; Key, Scissor and Hammer openings all play it. `RuntimePieceFactoryBootstrap` prewarms one shared world-space system per effect, only for levels that contain a Lock or Rope, and `RuntimePieceFactory` hands it to pieces as `IUnlockBurstVfx`. `PuzzlePiece` emits before the icon or band starts its break; a hidden icon or band emits nothing. Presentation only.

While a Key or Scissor flies, `KeyLockBadgePresentation` / `RopeBadgePresentation` feed its position to `IUnlockBurstVfx.EmitFlightTrail`, which leaves evenly spaced glow points just under the icon's sorting order.

## Opening Dust, Last-Piece Invite and Ambient Motes

* `PrototypeBoard.RevealAreaOpening` reports the world rectangle of a Box or Elevator that starts opening (`RevealAreaDefinition.GetWorldRect`); `PuzzleDragController` answers with `LandingDustParticleSystem.EmitAreaOpening` along its sides and bottom.
* `FinalPieceInvitePresenter` (created by `RuntimePieceFactoryBootstrap`) only observes board events. While exactly one piece is left on the board and no Box or Elevator is pending, `BlockShredder.SetFinalPieceInvite` lights up the wheels themselves: `ShredderWheelHighlight` swaps in a highlight material and breathes one global strength (`ShredderConfig` Final Piece Invite). Frozen wheels keep their ice look. A level that starts with one piece gets no invite.
* `AmbientBackgroundParticles` (`AmbientParticleConfig`, referenced by `BoardPresentationConfig`) loops faint motes sized to the camera view. They sort between the environment backdrop and the board, so they never cover play.
* The HUD coin balance counts to its new value: `WinCoinRewardPresentation` rolls it on each claimed coin and, through `PrototypeBoard.TryPresentCoinSpend`, on a spend. Keep `CounterRollDuration` at or below `HoldAfterLastArrival`, or the next level loads mid-count.

## Whole-piece and modular fallback selection

Gameplay colliders and board cells remain unchanged when presentation switches between these paths:

1. Use an exact artist-authored atlas silhouette when the normalized module shape has a configured match. Straight `3x1` and `4x1` obstacle runs use their matching `map.png` sprites instead of sliced fallback rectangles.
2. Otherwise compose contiguous horizontal and vertical runs from joined fallback sprites.
3. Use individual 1x1 modules only for cells not covered by an exact or joined presentation.

Hammer fragments must rebuild presentation from their retained authoritative cells. A two-cell horizontal or vertical fragment must use the exact `2x1` or `1x2` atlas sprite when available; it must not resize a `3x1` or `1x3` texture into two cells because that compresses the stud count and lighting.

## Obstacles

Obstacle gameplay collision and obstacle visuals have separate ownership:

* `Obstacle N Collision` objects provide static collision.
* A matching atlas silhouette is rendered as `Merged Obstacle Visual`.
* Shapes without a matching silhouette are decomposed into `Sliced Obstacle Visual` rectangles and join visuals.
  Cached full-rectangle sprites retain the source atlas's secondary textures, including `_ShineMask`, so the shared obstacle shader can use the same UV-aligned highlight data as imported sprites. The sliced sprite uses the one-cell source's pixel height as pixels per unit: its border then has the same world-space proportions as the source fitted to one grid cell. Switching the renderer to sliced mode must precede restoring unit transform scale. These adaptations do not change the atlas import settings for unrelated artwork.

Visual merging must never change authored obstacle cells, collider dimensions, or board occupancy.

The outer bounds of a merged or sliced obstacle visual must match its authored
cell footprint. Presentation overlap is allowed only for internal seam coverage;
it must not extend a sliced rectangle into a neighbouring playable cell.

## Straight-piece asset authoring

Generated straight-piece sprites are presentation silhouettes, so their canvas
and visible alpha bounds must describe the same logical shape. A `1x3` sprite,
for example, uses a `1:3` canvas and must not contain distant low-alpha pixels or
large transparent end gutters. Runtime fitting intentionally uses the imported
sprite bounds; it does not compensate for malformed source-image bounds.

## Presentation refreshes

A presentation refresh may rewrite sprites, materials, visibility, sorting, and overlay state. It must not repair gameplay state as a side effect. If a visual appears only after another piece is destroyed or shredded, treat that as evidence of stale or conflicting presentation ownership rather than relying on the later refresh.

## Build verification level advance

`InGameUI` contains authored debug level buttons for device-build verification. `DebugLevelStepButton` is an input adapter only; its `step` field (Next/Previous) selects the direction. It delegates to `PrototypeBoard.TryStepLevelForDebug`, which steps the existing `GravityLevelRuntime` campaign sequence (wrapping at both ends) and reloads the active scene through `SplashSceneLoader`. It intentionally does not clear the board, queue booster unlocks, or persist tutorial progress; stepping `Next` invokes `BoosterEconomyRuntime.Current.ProcessFirstTimeLevelCompletion` for the current level so campaign periodic booster rewards can be verified end-to-end without double-granting replays.

Holding either button for `holdSecondsForLevelPrompt` and releasing opens the device number keyboard; the entered level opens through `PrototypeBoard.TryJumpToLevelForDebug`. A jump grants no booster rewards for skipped levels, and an unknown number leaves the current level running. Where `TouchScreenKeyboard` is unsupported (the Editor), a held click steps normally.

## Directional Board Frame

The decorative frame uses the Scene Tuna atlas pieces `Corner_Top_Left`, `Corner_Top_Right`, `Edge_Top`, `Edge_Left`, and `Edge_Right`. Scene Tuna's grid cells are 0.77 world units wide; its authored 0.5 sprite scale is therefore converted to `0.5 / 0.77` for the one-unit runtime grid. The top strip retains the source's vertical flip. Source-relative join positions live in `BoardPresentationConfig`; no generated backdrop or replacement frame art participates in this frame.

`Assets/MainPrefabs/SceneTunaBoardFrame.prefab` provides pre-authored pools under `LevelRuntimeRoot/Composite Board Frame`. For open-bottom boards, `GravityLevelRuntime` places the two top corners first and fills the outer bounds with matching source strips; the last full-size strip overlaps to fit the remainder rather than stretching its artwork. The first SpriteRenderer in each active role's Slots group is its editable template: its sprite, material, color, sorting order and flip are copied to that role's placed modules. Edit those templates in the frame prefab; module positions and scales are controlled by level geometry and `BoardPresentationConfig`. A rented slot's GameObject is activated as well as its renderer, because copied Scene Tuna objects may have been authored inactive. These modules are presentation-only; `CreateMapCollisionBlocks` remains the sole source of collision and grid occupancy.

Run `Gravity Puzzle/Level Authoring/Rebuild Level Runtime Root` after changing module capacity or adding larger levels. It validates configured levels against worst-case mobile portrait aspects (`9:21` and `9:16`), preserves minimum slot floors, and leaves the first valid level as an edit-mode preview. The pre-authored objects remain disabled until a preview/build configures them; this avoids runtime `Instantiate`/`Destroy`.

## Board and Shredder Camera Framing

`BoardPresentationConfig` owns the gameplay viewport safe band (`BoardTopViewportInset`, `DifficultyTagTopViewportInset`, `BoardBottomViewportInset`, `FrameTopAllowance`, `FrameSideAllowance`, `TopHudGapInGridCells`, `ShredderToBoosterGapInGridCells`, `CameraSizeMultiplier`, and `CenterBoardAndShredderVertically`). `ShredderConfig` retains ownership of the shredder clearance values (`PhysicsHandoffDistanceBelowMap` and `PhysicsFreefallDistanceBelowHandoff`).

* `GravityGridMetrics.EffectiveShredderDropBelowBoard` trims excess open empty rows at the bottom of an authored board from the below-map freefall offset while always preserving at least `PhysicsHandoffDistanceBelowMap` clearance below `-halfHeight`. Board topology, bottom-row sliding, exit handoff, and freefall rules remain unchanged.
* When `CenterBoardAndShredderVertically` is enabled, `GravityLevelRuntime` chooses the top viewport inset dynamically per level (`BoardPresentationConfig.ResolveTopViewportInset(difficulty.ShowsDifficultyTag())`) so `Normal` levels tighten up to `Time` (`BoardTopViewportInset`) while `Hard`/`VeryHard` levels reserve space for the `Difficulty_tag` directly beneath `Time` (`DifficultyTagTopViewportInset`). It then fits the full vertical span from the top decorative frame rail plus `TopHudGapInGridCells` (`+halfHeight + FrameTopAllowance + TopHudGapInGridCells`) down to the bottom of the shredder wheels minus `ShredderToBoosterGapInGridCells` (`-halfHeight - effectiveDrop - 2 * wheelRadius - ShredderToBoosterGapInGridCells`) inside `[BoardBottomViewportInset, 1 - effectiveTopInset]`, fits horizontal width using world-space `FrameSideAllowance` (`columns + 2 * FrameSideAllowance`), stops zoom-in whenever the horizontal side border limit controls, and centers the vertical span between the top HUD and bottom Booster bar. Smaller boards zoom in naturally without an artificial minimum camera floor.
* The top HUD is anchored to the physical screen edge and is authored below the notch, so the top viewport insets already include the cutout and `Screen.safeArea` must not be added to them. Only the bottom and horizontal safe-area insets are added at runtime (`RespectRuntimeSafeArea`).

## Counters and Piece Overlays

* Ice counters and Bomb counters have separate presentation ownership. `BlockPiece` provides dedicated TextMeshPro child slots (`Ice Counter Presentation` and `Bomb Counter Presentation`) so that active bomb pieces do not mutate or overwrite ice counter styling.
* An ice counter is anchored at the piece bounds centre only when a full one-block footprint around it is covered by occupied cells; concave shapes (such as L pieces) instead use the occupied cell closest to the area-weighted shape centre. The text uses geometry-centred (`MidlineGeoAligned`) alignment with zero margin and centred pivot so the digit itself sits in the middle of the block.
* Both ice and bomb counter font sizes and offsets are global: `PieceVisualConfig.IceCounterFontSize` (default 0.55) / `IceCounterOffset` (default zero) and `PieceVisualConfig.BombCounterFontSize` (default 0.65) are the sole runtime controls; per-piece level-definition font sizes and ice offsets are ignored at runtime. A bomb overlay uses a 0.936 fill and a one-authored-block fit target—not the complete 1-, 2-, 3-, or 4-block footprint. It uses the shape center only when that one-block footprint is fully covered; concave shapes, such as L pieces, instead use the occupied block closest to the area-weighted shape center. Scene Tuna's raw font-size value uses that scene's independent scale and must not be copied directly into the runtime configuration.
* `PrototypeBoard` owns both the level and armed-bomb countdowns. Its owner-scoped timer pause freezes both timers, including the Freeze Timer booster's presentation lead-in and active duration; bomb counters therefore update only while that board timer is running. A timer pause stops clocks only, never particles: blocks flying to the progress bar and bomb fuse sparks keep playing behind menus, so nothing hangs in mid-air. Furthermore, an armed bomb block pauses its individual countdown while it is inside a closed or partially exposed Box (`RevealAreaCoordinator.IsPieceInBox`), an opening/unlocking Elevator (`RevealAreaCoordinator.IsPieceInElevator`, excluding top-layer pieces resting on top of a Locked elevator), or frozen in Ice (`PuzzlePiece.IsFrozen`). Once it leaves the Box, Elevator, or Ice (or the enclosing reveal area fully unlocks / ice thaws), its countdown resumes and runs toward zero.
* Modular ice (a frozen shape without dedicated whole-piece `IceSprite`, or with `PreferModularIce`) draws one `IceOverlaySprite` layer per cell and hides the palette brick beneath it (`PuzzlePiece.HidesBrickBeneathModularIce`): the overlay is the complete frozen surface, and the brick would otherwise leak its colour through the overlay's rounded corners. The brick returns when the ice thaws, before the release fade. Keep `IceOverlayTint` alpha at 1 and `ModularIceCellScale` at 1; a larger scale makes neighbouring ice cells overlap at equal sorting order.
* A counter step and the final break are different effects. A step plays only the crack particles (`PlayCrack`). The break (`PlayBreak`) clears any crack particles still on screen and throws only tumbling ice shards from every occupied cell through `IceShatterPresentation`, one prewarmed particle system shared by all ice blocks and owned by `IceBlockParticleVfxPool`. `IceShatterConfig` (referenced by `PieceVisualConfig`) owns the shard sheet, amount, size and motion; shards sort below the ice counters so blocks that are still frozen stay readable.
* A whole-piece `IceSprite` with a non-zero sprite border is drawn 9-sliced at one-module scale, so a single bar can cover longer straight pieces: `Ice_1X2_I` / `Ice_2X1_I` (40 px borders in `Blocks_Sprite_Ice.png.meta`) serve the 1x3 and 1x4 shapes, and `Ice_1X1` the single block. The Box preview and the thaw release layer keep the same draw mode.
* Ice locks player input, gravity movement, and shredder capture until its counter is cleared. A frozen piece remains fixed in place, acts as a solid gravity support for pieces resting on it, and does not fall until its countdown reaches zero. Each board-wide piece destruction lowers every ice counter by one; a Hammer hit on a frozen piece lowers only that piece's counter by one (`PuzzlePiece.TryChipIceWithHammer`) and never removes a cell. Hammer targeting outlines a frozen piece as a whole, like an armed bomb. Rocket cannot target a frozen piece (`IsMovementLocked`): during Rocket targeting it has no target outline and stays under the dimmer backdrop.
* Key and Lock pieces show one whole-piece icon each (`PieceVisualConfig` Key/Lock sprites and fill), placed with the same centre rule as the Bomb icon. Every Key, flying Key and Lock icon uses the single `PieceVisualConfig` Key/Lock badge colour (yellow). So the icon never vanishes on its block, `RuntimePieceFactory.ResolveVisual` renders a Key or Lock block whose palette is listed in `PieceVisualConfig` Key/Lock block palette replacements (Yellow, Orange, GreenLight, White by default) with the replacement palette instead; the level asset keeps its authored palette, and the editor's "#n" label (`GravityLevelDefinition.GetKeyPairIndex`) still tells pairs apart. `KeyLockBadgePresentation`, a plain class owned by `PuzzlePiece`, borrows the icon and flight renderers from that piece's presentation slots and resets them on clear and pool return. A Lock piece behaves like ice while `IsKeyLocked`: it stays fixed, supports pieces above it, and cannot be dragged or shredded (`PuzzlePiece.IsMovementLocked` covers both). When the Key piece is destroyed (shredder capture, final Hammer cell, or Rocket removal), its icon is removed and a Key jumps from that point to the Lock icon, lying down horizontally on the way with its bit toward the Lock; it lands at the Lock's near edge, drops behind the Lock icon in sorting order and slides its bit in (so the Lock hides the inserted part), then turns about its own long axis like a key in a keyhole (`TweenConfig` Key/Lock values). The Lock opens when that turn completes and both icons fade out in place; a Lock opened without a Key flight because no flight could play grows and fades instead. A Hammer hit on a Lock aims at the visible Lock icon center, breaks it at once by splitting the Lock icon into two separating/fading halves (`SpriteSplitBreakEffect` using `BombDefuseSplitMaterial`), consumes its Key (growing and fading the Key icon on the Key piece, which becomes a normal piece), and removes no cells; Hammer targeting outlines it as a whole, like ice. Rocket cannot target an unopened Lock (`IsMovementLocked`): during Rocket targeting it has no target outline and stays under the dimmer backdrop. A Key activated later from a Box is then a normal piece. See `Decisions/ADR-006-key-lock-opens-on-key-arrival.md`.
* Scissor and Rope pieces are presented by `RopeBadgePresentation`, a plain class owned by `PuzzlePiece` that borrows its renderers from the piece's presentation slots and resets them on clear and pool return. A Scissor shows one whole-piece icon (`PieceVisualConfig` Scissor sprite and fill, Bomb centre rule). A Rope shows one straight horizontal band per uncut rope (`ropeBandSprite`; sliced when the sprite has borders), stacked on the vertical run of cells under the icon centre and sized to the horizontal run of cells at each band's height, so L/U shapes keep bands on real cells; thickness, spacing and width come from `PieceVisualConfig`. Each band keeps a fixed slot from the authored rope order, so cutting one never moves the others. A Scissor icon, its flight and its band share one colour from `PieceVisualConfig` Scissor/Rope pair colours, chosen by the Scissor's order (`GravityLevelDefinition.GetScissorPairIndex`, independent of Key order). Several Scissor flights can run at once, each landing on its own band. A flying Scissor is two blade sprites (`scissorFlightBladeBack/FrontSprite`, pivot at the blade crossing; the front blade is parented to the back blade); on landing the blades open slightly and snip shut on the rope (`TweenConfig` Scissor snip values). Only when the snip completes is that rope cut; the band and the closed Scissor then snap together (Lock break values). Without blade sprites the whole icon flies and turns like a Key. Icons and bands are hidden while the piece is frozen and rebuilt after thaw, Hammer cell removal, whole-piece presentation rebuilds and Box-reveal leases. See `Decisions/ADR-007-rope-block-multi-scissor-lock.md`.
* Tunnel reveal presentation has two independent visual layers. The sole `Tunnel Frame` renderer uses the open-bottom `Tunnel` sprite from `map.png`, remains static above all other Tunnel layers, and is the only visible frame. That atlas imports with a Full Rect mesh because this sprite is 9-sliced; do not return it to Tight mesh, which makes Unity tile the U frame unreliably. The backing, moving `TunnelShutter`, and preview mask are sized from the reveal-area size minus `boxPanelInsetPixels` (Tunnel sprite pixels scaled by `Box Frame Thickness`), so the shutter fills the area under the tube at every Tunnel size; they must never be calculated from the U frame's 9-slice border. The frame is extended downward by `boxFramePaddingBottomPixels`, the transparent rows below the `Tunnel` sprite legs, so its legs end on the area bottom, and outward by `boxFrameOutsetPixels` on the left, right and top so its rounded outer corners still cover the square area corners. Panel insets are measured from those outer frame edges. `BoxShutter.shader` samples `boxPanelSourceUvRect`, which excludes the rounded perimeter baked into `TunnelShutter.png`, so only its slatted interior is visible and it cannot create a nested frame or dark lower corners. The preview `SpriteMask` uses the opaque rectangular backing sprite rather than the rounded shutter sprite. Preserve the unmodified source art and update `SceneTunaVisualAuthoring` with this composition whenever it changes: regeneration must produce one frame renderer, the backing, the shutter, and the rectangular preview mask—never a flipped bottom-frame copy. `Box Frame Thickness` scales both the U frame and the pixel-based panel insets.

  Before opening, a Box also prepares presentation-only previews of its hidden pieces. `RuntimePieceFactory.AppendPreviewVisuals` resolves the same base piece sprites, palette materials, whole-shape visuals, placement, and scale used by the eventual pooled pieces; it does not rent gameplay roots or create colliders. For frozen (`Ice`) pieces whose resolved shape uses modular ice presentation (no dedicated whole-piece `IceSprite`, `PreferModularIce`, or `UseUnifiedModularIce`), `AppendPreviewVisuals` emits the modular `IceOverlaySprite` cells as the base visuals (`SortingOrderOffset == 0`, no brick beneath, matching the live piece); only without an `IceOverlaySprite` does it emit the base brick plus the dual-layer frost fallback overlay (`SortingOrderOffset >= 1`, `IsOverlay == true`). The pre-authored `Preview Content` slots in `BoxRevealArea.prefab` render the opaque backing at `boxSortingOrder - 6`, non-overlay shadows at `boxSortingOrder - 5`, base previews at `boxSortingOrder - 4`, and overlays at `boxSortingOrder - 4 + SortingOrderOffset` under a `SpriteMask` custom range `[boxSortingOrder - 6, boxSortingOrder - 1]`. `IsOverlay` slots skip `Preview Shadow` activation so translucent ice overlays do not cast duplicate cavity shadows. Their recess distance, brightness, and scale ease to the real piece appearance from the same shutter opening value. The shadow uses the same sprite and material as its preview, offset and expanded slightly through config; it fades with the cavity in the final shutter movement. At rupture, the backing and shadows are removed and the aperture mask is disabled, allowing the preview pieces—including their edge pixels—to remain visible until the unchanged reveal callback activates the real pieces. A Box with an empty `hiddenPieces` list is intentionally an empty cavity. Locking a Box in the level editor automatically migrates every whole board piece fully inside its bounds into that list; unlocking restores those pieces to the editable board and clears the Box contents. Elevators lock and unlock the same way. Hidden pieces of one area are placed on the grid together, so they may not share a cell: a piece that overlaps the interior stays on the board as a top piece when the area is locked, and Run Validation reports any overlap left in the asset. **Capture Fully Covered Board Pieces** remains available to capture additional complete pieces after authoring changes. `Box Preview Slot Capacity` belongs to `RevealPresentationConfig`; after changing it, run `Gravity Puzzle/Art/Refresh Box Reveal Preview Slots` to resize the paired pre-authored pool. A slot-capacity warning means a Box has more visual parts than its prefab was authored to show; gameplay activation remains unaffected. The coordinator supplies the original target, remaining count, and hidden-piece data; it remains the sole owner of unlock timing and board activation.

  A partially opened Tunnel can activate a complete hidden definition once the shutter has exposed its entire footprint. While it remains inside, the activated root stays renderer-hidden (`PuzzlePiece.HideBoxRevealContentVisual`) and its original recessed preview continues to represent it; it cannot be dragged or booster-targeted. Freeze, bomb, and Key/Lock presentation updates while that Box-reveal lease is held synchronize with the captured hide snapshot so active ice/bomb visuals remain hidden inside the Tunnel and thawed visuals never re-enable stale freeze overlays upon release. The coordinator releases that root to normal grid gravity immediately. If the authoritative grid has a clear downward exit, the fall commits, the root leaves the Tunnel, and its normal rendering and gameplay resume permanently. If the exit is blocked, the root remains hidden and non-interactive until gravity can move it. This is a per-instance presentation lease, never a shared-material mutation. See `Decisions/ADR-003-partial-box-content-activation.md` for the gameplay transition contract.

  After the shutter reaches the top, the frame briefly recoils and fades as its 12 pre-authored fragments sample the original blue frame artwork through `BoxFragment.mat`, scatter from the frame perimeter, rise, fall and fade. The ten top/side edge fragments are scaled slightly larger and hold at the aperture for the configured initial portion of their lifetime before scattering. `boxFragment*Region` values in the reveal config describe normalized subrectangles of the original Tunnel sprite; keep them aligned with that sprite if its artwork changes. The cavity backing and preview shadows fade during the final `boxBackingFadeStart` portion, and are disabled together with the aperture mask at rupture; preview-piece borders must therefore never be replaced by a dark cavity edge. The box view owns the whole linked sequence and kills it on pool return; no shredder particle system participates. Hidden pieces and collision remain governed by the reveal lifecycle, not the visible aperture. The dedicated TextMeshPro counter renders at sorting order 201 by default.
* Elevator mechanics do not have a countdown state in the gameplay contract; elevators feature animated doors rather than a number counter. Generated views use `Elevator` and `Elevator_Door` from `map.png` (both 9-sliced; borders live in `map.png.meta`); `RevealPresentationConfig` owns these references. The cabinet and doors are drawn at a uniform art scale fitted to the shorter side and sliced to the area, so wide or tall areas stretch only the art's middle. Each door is two layers: a rim (`Assets/Art/Generated/Elevator_DoorRim.png`, generated from `Elevator_Door` with its blue panel made transparent; left mirrored) and a flat panel (`elevatorDoorPanelSprite` tinted `elevatorDoorPanelColor`, inset by `elevatorDoorPanelInsetPixels`). The coordinator activates the fixed interior pieces when the last top-layer occupant leaves the board (a piece counts as gone once it is map-exited or enters `HandoffToPhysics`/`OpenFreefall`/`Shredding`, not when its shred presentation ends); the doors, which stay behind pieces while closed, rise to `elevatorDoorSortingOrder` (rims one order above panels). Each panel and its rim share one centre; both X scales shrink from 1 to 0 toward the door's outer edge (compensated from the door's measured closed bounds, height untouched), so the live pieces appear from the middle outward and nothing remains in the doorway. `Gravity Puzzle/Art/Author Elevator Doorway` authors the rim renderers, the opaque doorway backdrop and the config sprite references. The view then disables every Elevator visual layer and returns its root to the pool. Content activation does not wait for the tween.

* Counter step punch: each time an ice counter counts down, its text plays a short `DOPunchScale` (`TweenConfig` Ice Presentation punch values; stopped and reset with the ice visuals). A Box counter does the same on every decrement (`RevealPresentationConfig` `boxCounterPunchScale`/`Duration`; stopped on pool return). Both play next to the existing counter sound.
* Reveal flash: a piece revealed from a Box or Elevator gets a short white silhouette flash (`PuzzlePiece.PlayRevealFlash` → `PieceLiftView.PlayRevealFlash`). It borrows the piece's pooled `Lift Shadow` renderers with the `SpriteSolidFlash` material (`Assets/Shaders/SpriteSolidFlash.shader`) one order above the piece's top sprite and fades out (`PieceLiftPresentationConfig` Reveal Flash). A lift or reset ends it and restores the shadow material. `RevealAreaCoordinator` triggers it once per Box content piece (first presentation release, or Box unlock) and for every Elevator interior piece when the doors finish opening. Presentation only.

## Joint Springs

* Piece joints are visualized using `JointSpringView` pooled instances managed by `JointSpringPresenter`.
* A combined block member that reaches the shredder leaves alone (ADR-009) unless a partner is held up (ADR-012, ADR-013). Map-exit freefall breaks that piece's gameplay joints while a partner stays on the board, so `PrototypeBoard.TryEnterOpenFreefallAtMapExit` hands its springs to the presenter (`PrepareForShredder`) before the joint is removed. Each spring rides down parented to the leaving piece and plays the release effect when it reaches the cutter line plus `ShredderConfig.SpringReleaseLead` (`UpdateShredderSprings`, ticked by `BlockShredder.TickFreefallPieces` and the feed). A piece that leaves freefall without reaching the feed drops its carried springs (`FinishShredderSprings`).
* On cutter or physics-island shredder handoff the presenter transfers affected spring views to the feeding piece before the gameplay joints are removed. The existing feed tick releases each view near the cutter; it kicks diagonally upward and sideways, rotates and then fades independently before returning to its pool. Direction and intensity vary deterministically by spring key, and the world-space flick preserves the initial orientation of either seam. Feed cleanup returns any remaining views, and reconfiguration returns both feeding and animating views. ShredderConfig owns the visual release tuning; the effect does not delay or change joint or piece state.
* A Rocket that takes a combined block member snaps that member's springs with the same release effect (`JointSpringPresenter.ReleaseSprings`) and breaks its joints at the hit.
* Springs observe `PieceJointGraph.JointsChanged` events and are parented to an endpoint piece's `PresentationRoot` (`Visual Root`, falling back to `anchorPiece.transform`), so they follow normal board movement, dragging, group lift scaling, reject shakes, and gravity falls without per-frame polling. `PlayLevelEntrance` lets `PresentationRoot` drive scale-in directly when both members enter together and only staggers `JointSpringView` when the partner enters later. `PrepareForShredder` detaches springs back onto the leaving piece's root transform at resting scale. They never dictate board connections or physics handoff.
* While a Box preview stands in for a combined piece, its springs draw just above the preview (`boxSortingOrder - 2`, following the Box down while a piece is dragged) instead of at order 20, which the preview would cover. `RevealAreaCoordinator.TryGetPreviewedPieceOverlayOrder` is the only source of that order and `ContentLayeringChanged` announces every change; the presenter answers with `RefreshBoxContentSorting`, which leaves other springs alone. Stud anchors use `PuzzlePiece.IsRendererShown`, because the hidden root's own renderers are disabled and a refit would otherwise fall back to legacy placement.
* Ice covers the seam: a spring is hidden while either joint member is frozen. `PuzzlePiece.RefreshFreezeState` calls `JointSpringPresenter.OnPieceFreezeChanged` only when the frozen state flips, after the brick presentation is restored; it requests a full reconcile on the presenter's next `LateUpdate`, never immediately, because freeze states also change while a level is still spawning and other members' brick visuals are not built yet. Modular ice hides the brick, so stud anchors are unavailable while frozen and the spring falls back to legacy placement; the re-fit on thaw returns it to the studs.
* `JointAnchorConfig` stores sprite-relative normalized stud centres and the two spring-end centres for horizontal joints, plus an optional vertical spring sprite (`verticalSpringSprite`) and its end centres (`verticalSpringEndA` lower, `verticalSpringEndB` upper, gated by `verticalSpringEndsAuthored`). The presenter transforms authored studs in resting piece space (immune to temporary `PresentationRoot` lift/entrance scaling) through the active `Simple` or `Tiled` sprite renderer (including flips, scale, rotation, and 3-module cap/interior tiling), selects the pair near each grid-owned joint, projects each stud pair and sprite endpoint pair onto the joint's canonical axis so cross-shape stud perspective differences do not tilt springs diagonally, and fits the spring's two ends to them. When a vertical joint has authored vertical spring data and valid stud anchors, the presenter uses `verticalSpringSprite` upright instead of rotating the horizontal sprite; otherwise it falls back to horizontal authored anchors or legacy placement. `JointSpringView` resets its `SpriteRenderer.sprite` to its prefab default on pool despawn and updates it on reconcile so pooled views never leak orientation-specific sprites across reuses. The grid remains the joint authority. Sprites without complete authored data retain the legacy placement; layouts are not assumed interchangeable between different artwork.
* The 28 `BrickBlocks.png` atlas sprites plus `BrickBlock_3x1_Generated.png` and `BrickBlock_1x3_Generated.png` have stud layouts measured from their artwork; the original manually placed 1x1 markers are retained. Other atlases and newly added sprites require their own layouts and must not reuse these coordinates without verification.
* To author, select `Assets/Config/Presentation/JointAnchorConfig.asset`. Add or select a sprite layout and click each stud in the zoomable preview (right-click removes a nearby marker). Select Edit Spring Ends, choose Horizontal or Vertical, click end A (left for horizontal, lower for vertical), Shift-click end B (right for horizontal, upper for vertical), then enable the corresponding Ends Authored toggle. Coordinates are normalized from zero to one, not pixels; out-of-range data triggers a warning and fallback placement. Reload the level after editing. Scene1's presenter references this shared asset; other gameplay scenes with their own presenter must reference it too. Only add a sprite layout after checking that sprite's actual stud centres. Enable Log Anchor Diagnostics on the presenter to log the chosen path when joints reconcile.
* For a separate visual reference, use the EditorOnly object `Spring Calibration Example (Editor Only)` in `Scene1`, away from the board. It has two example blocks and a prefab instance named `Adjust This Spring`; edit that child's transform in the Inspector. The example uses the first authored block sprite and approximates one-unit block bounds. It is a manual reference only: its transform does not alter the presenter or automatically calibrate gameplay.
* The optional reference-fit points are distinct from the visible black spring ends. The current values are an average derived from the two adjusted Scene1 example springs and the authored 1x1 stud points; this transfers the example's approximate size and offset without changing its marked black ends. They are static configuration, not a live connection to the example. Changing that example later requires recalibration and visual verification.
* The legacy fallback uses two springs per cell seam with `±0.25` spacing and the presenter's scale and hole offset; these are not evidence of pixel-perfect alignment.
* **Inspector Alignment & Tuning**: `JointSpringPresenter` owns the legacy tuning fields and orientation nudges. Its `OnValidate()` reconciles active views in Play Mode. The similarly named `PieceVisualConfig` fields are not currently consumed by this presenter.
* **Lifecycle & Teardown**: `JointSpringPresenter.Configure` prewarms at least `prewarmCapacity` pooled views and scales capacity automatically to `2` views per authored level joint (or active graph joint) so dense combined-block levels never exhaust the pool. In-scene reconfigurations (`Configure`) return active springs via `ClearAll()`. Teardown (`OnDestroy`) unbinds graph events, releases board references, and clears tracked dictionaries without attempting to reparent active views to a destroying pool parent.

## Shredder Feed Presentation

* **Occlusion & Masking**: Pieces entering the shredder are visually clipped using a pooled `ShredderFeedMask` whose top edge is inset into the shredder mouth (`FeedMaskMouthInset`).
* **Progress Grain Budget**: `ShredderConfig.ProgressVoxelMultiplier` is the direct number of Canvas grains per authored board block. It must not be combined with an implicit per-block multiplier. `TweenConfig.ProgressVoxelUiBurstCount` is only the renderer's per-burst safety cap; it does not define the shredder reward value.
* **Visual Layering**:
  * Puzzle Pieces: sorting orders 5..12 (held piece: +`LiftedSortingOrderOffset`, default 15..22; its lift shadow one below)
  * Box while a piece is dragged: sorting orders 6..13 (otherwise 194..201)
  * Joint springs and selected outline: sorting order 20 (springs of pieces previewed in a Box: 198, or 10 while a piece is dragged)
  * Mouth Shade: sorting order 24
  * Shredder Wheels (disc, teeth, hub): sorting orders 25..27
  * Contact Debris Particles: sorting order 28
  * Friction Contact Glow: sorting order 29
* **Mouth Shade**: `ShredderMouthShadeView` (scene child `Mouth Shade` of the BlockShredder, using the gradient sprite `Assets/Sprites/ShredderMouthShade.png`) is a vertical clear-to-dark gradient above pieces and below the wheels. `GravityLevelRuntime.CreateShredders` fits it through `BlockShredder.ShowMouthShade` from the wheel layout: it spans the wheel row, starts `MouthShadeHeightAboveMouth` above the clipped feed edge and ends at the wheel centres. Colour, height and sorting live in `ShredderConfig` (Mouth Shade).
* **Combo Intensity**: a feed reads `SoundFeedbackRuntime.NextShredderComboStep` once when it starts (the step its completion would get; 0 outside a chain). Per step the contact glow is brighter, cutter debris counts grow (still capped per frame) and the wheels spin faster while shredding (`ShredderWheel.SetShredSpeedMultiplier`); `ShredderConfig` Combo Intensity owns the per-step amounts.
* **Additive Friction Contact Glow**:
  * Handled by pooled `ShredderContactGlowView` (`ShredderContactGlowPool`), prewarmed at bootstrap.
  * Uses an additive Universal2D shader (`ShredderContactGlow.shader`, `Blend One One`) and high-frequency friction pulsation to blow out pixel contrast right at the contact seam, disguising the horizontal clipping boundary.
  * When a feed finishes a whole piece, the glow does not vanish: `PlayFinishFlash` grows it (wider and much taller), whitens it and fades it out (`ShredderConfig` Piece Finish Flash values). Flashes are larger for later steps of the shredder completion combo, whose step `SoundFeedbackRuntime.ShredderPieceCompleted` returns. The flash owns the view from then on and returns it to the pool when it ends.
  * Rented once per piece feed coroutine and tracked against `TryGetCutterContactSurface` bounds without per-frame garbage allocations, then safely returned in the feed coroutine's `finally` block.



## Frozen Shredder Presentation

* `ShredderWheelLayout` is the single wheel-row formula (count, radius, X positions, band Y). `GravityLevelRuntime.CreateShredders` and the level editor's shredder strip both use it, so the editor preview shows exactly which wheels sit under which board columns.
* A wheel belongs to a frozen section when at least half of its diameter lies under the section's columns. `ShredderWheel.SetFrozen` stops its rotation and contact tremor and multiplies `ShredderConfig.FrozenWheelTint` into the authored colours cached in `Awake`; thaw, `OnSpawn` and `OnDespawn` restore them.
* Each section rents one `FrozenShredderOverlayView` from the prewarmed `FrozenShredderOverlayPool` (configured by `BlockShredder.Awake` from `ShredderConfig`), fitted over the section's wheel band plus `FrozenShredderOverlayPadding`. Ice sorts at 30 and the counter at 31, above the wheels, debris and contact glow. A counter decrease plays a shake/punch; a thaw grows and fades the cover and then the view returns itself to the pool. The gameplay section is already open before the fade starts.
* `FrozenShredderSectionPresentation` (plain class, one per section, built once per level) binds the coordinator's counter to those wheels and overlay. A missing overlay prefab only logs a warning; the gameplay gate still applies.
* Create the overlay with `Gravity Puzzle/Refactor/Create And Configure Frozen Shredder Overlay` (`Assets/MainPrefabs/FrozenShredderOverlay.prefab`); it is assigned to `Assets/ShredderConfig.asset`.

## Piece Motion Trail

`Presentation/VFX/FallTrailPresentation` draws a straight, flat streak in the
piece's own colour behind moving pieces (grid falls, open freefall, the shredder feed and, when
`FallTrailConfig.ShowWhileDragging` is on, drag). It is presentation only: it
reads `PuzzlePiece.ActivePieces`, each piece's lifecycle state, transform and
active cell bounds, and never writes gameplay or piece state.

* All streaks are one dynamic world-space mesh rebuilt in `LateUpdate`, so the
  feature has no pooled objects and costs one draw call. The object must stay
  at the world origin with identity rotation and scale.
* Board falls shorter than `FallTrailConfig.MinimumGridFallDistance` (e.g. a
  one-block drop) get no streak. The decision uses
  `PieceGridFallView.PlannedFallDistance`, which is known when the fall starts,
  so no streak flickers in and out; a retarget that lengthens the run can enable it.
  Motion without a planned target (stacked pieces settling through physics,
  open freefall, the feed) shows a streak only after the piece has moved that
  far since it last rested. Once shown, a streak still retracts after landing.
* Each piece gets one contiguous streak across its full width (minus
  `SideInset` for the art's transparent border), pointing straight back along
  the dominant motion axis. It starts just inside the nearest trailing column
  (hidden behind the piece art), so stepped shapes such as L read as one
  streak. It extends past the piece's back-most edge by the distance travelled
  during `TrailDuration` (capped by `MaximumLength`) and fades continuously
  along its whole length.
* Colour is `PuzzlePiece.VisualColor` blended toward white by `WhiteBlend`,
  `HeadAlpha` opaque behind the piece and fading along `alphaOverLength`. The mesh sorts below piece art (order 5) via
  `SortingOrder`.
* When a piece stops, its samples age out and the streak retracts; a per-frame
  jump above `TeleportDistance` resets it so pool reuse and snaps never draw a
  streak across the board.
* `Assets/Shaders/FallTrail.shader` renders the mesh with premultiplied vertex
  colour. Blend mode (Alpha Blend or Additive) and Intensity are set on
  `Assets/Materials/M_FallTrail.mat`, the material is their single owner.
* Scene object: `Fall Trail Presentation` in `Scene1`, using
  `Assets/Config/Presentation/FallTrailConfig.asset` and
  `Assets/Materials/M_FallTrail.mat`.

## Background Music & Scene Transition

* `SoundFeedbackConfig` owns `BackgroundMusicPlaylist` (tracks play in order and the list repeats; a single entry loops), `BackgroundMusicVolume`, and the pre-authored `BackgroundMusicSourcePrefab` (`Assets/MainPrefabs/MusicAudioSource.prefab`), as well as `LevelWinClips` and `LevelFailClips`. `RuntimePieceFactoryBootstrap` instantiates the music source once if absent and `SoundFeedbackRuntime` persists it via `DontDestroyOnLoad` across level reloads, starts the playlist over when the player goes from Home to a level or back (`EnterMusicPlace`, called by both composition roots; it fades out over `MusicRestartFadeDuration` first, and levels or retries that follow each other keep it playing), advances tracks with a single DOTween delayed call scheduled from the remaining clip time (no polling; the track index is static so it survives level reloads, and the timer reschedules from the real position if it fires while audio was paused), governed independently of SFX mute by `GravityPuzzle.MusicEnabled` (`SettingsPopupView` / `SettingsPanelButton`). `SoundFeedbackRuntime.LevelCompleted` and `LevelFailed` briefly duck background music (`MusicJingleDuckMultiplier`, `MusicJingleDuckDuration`, `MusicJingleDuckRecoverDuration`) so win/fail jingles stay clean. `SetMusicQuiet` lowers the music for as long as a `MusicQuietReason` holds (`MusicQuietMultiplier`, `MusicQuietFadeDuration`): `PrototypeBoard.ShowWinPanel` sets `WinScreens`, which the next scene clears in `EnterMusicPlace`, and `SplashScreenController` sets `LoadingCover` until the cover starts to open. It multiplies the jingle duck, so the music does not come back while the win screens are open. `RuntimePieceFactoryBootstrap.OnApplicationPause` forwards to `SoundFeedbackRuntime.NotifyApplicationPaused`: it pauses `AudioListener` while the app is backgrounded (the project has `runInBackground` enabled) and, on return, re-evaluates the music, clock-ticking and bomb-fuse loops so sources stopped by an OS audio interruption restart.
* `BlockShredder` triggers a subtle `DOShakePosition` micro-shake on `PrototypeBootstrap.SceneCamera` when the final remaining piece finishes shredding (`ShredderConfig.FinalPieceCameraShake*`).
* `SplashScreenController` (`Assets/MainPrefabs/LoadingScreen.prefab`) fades its `CanvasGroup` (`FadeDurationSeconds`, default `0.15 s`) in before `LoadSceneAsync` on in-game transitions and out after `NotifyLevelReady()`. With `irisMaterial` assigned the cover closes and opens as a circle instead: its images share the `UIScreenIris` material and the global `_ScreenIrisRadius`, and its text, which that shader cannot cut, shows only while the cover is fully closed. The cover has two looks: the title picture at launch and `TransitionLook` between scenes. The controller switches `TransitionLook` off with the cover, so its gears turn only while they are visible. Unity replaces the old scene in one long frame that cannot be split; the gears turn slowly (`gearStartSpeed`) until it is over, so it does not show, and then spin up. Every image added to it must be a plain `Image`, or the circle does not cut it.
