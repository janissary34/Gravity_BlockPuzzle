using System.Collections.Generic;
using GravityPuzzle.Bootstrap;
using GravityPuzzle.Config;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class FeatureMilestoneTests
    {
        [TestCase(4, "Freeze_Timer", true)]
        [TestCase(6, "Hammer", true)]
        [TestCase(8, "CombinedBlock", false)]
        [TestCase(10, "Rocket", true)]
        [TestCase(16, "Ice_block", false)]
        [TestCase(23, "BombBlock", false)]
        [TestCase(33, "Box", false)]
        [TestCase(48, "Elevator", false)]
        [TestCase(66, "KeyLock", false)]
        public void GetFeatureTargetNameForLevel_ReturnsExpectedSlotAndKind(
            int levelNumber,
            string expectedTargetName,
            bool expectedIsBooster)
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(
                "Assets/Resources/LevelSequence.asset");
            Assert.That(sequence, Is.Not.Null);

            Assert.That(
                NewBoosterPanelView.GetFeatureTargetNameForLevel(levelNumber),
                Is.EqualTo(expectedTargetName));
            Assert.That(
                NewBoosterPanelView.GetFeatureTargetNameForLevel(levelNumber, sequence.levels),
                Is.EqualTo(expectedTargetName));
            Assert.That(
                NewBoosterPanelView.IsBoosterMilestoneLevel(levelNumber),
                Is.EqualTo(expectedIsBooster));
        }

        [TestCase(48, "Elevator")]
        [TestCase(66, "KeyLock")]
        [TestCase(71, null)]
        [TestCase(81, "RopeBlock")]
        [TestCase(82, null)]
        public void Panel_PresentsRopeAtItsIntroLevel_NotAtTheEarlierSuperHard(
            int levelNumber,
            string expectedFeature)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/MainPrefabs/UI/New_Booster_Panel.prefab");
            Assert.That(prefab, Is.Not.Null);
            NewBoosterPanelView panel = prefab.GetComponentInChildren<NewBoosterPanelView>(true);
            Assert.That(panel, Is.Not.Null);

            Assert.That(panel.ResolvePresentedFeatureForLevel(levelNumber), Is.EqualTo(expectedFeature));
        }

        [TestCase(1)]
        [TestCase(5)]
        [TestCase(11)]
        [TestCase(15)]
        [TestCase(18)]
        [TestCase(21)]
        [TestCase(24)]
        [TestCase(25)]
        [TestCase(32)]
        [TestCase(53)]
        [TestCase(60)]
        [TestCase(80)]
        public void GetFeatureTargetNameForLevel_ReturnsNullForNonMilestoneLevels(int levelNumber)
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(
                "Assets/Resources/LevelSequence.asset");
            Assert.That(sequence, Is.Not.Null);

            Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(levelNumber), Is.Null);
            Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(levelNumber, sequence.levels), Is.Null);
        }

        [Test]
        public void LevelSequence_ContainsExpectedFeatureIntroductionLevels()
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(
                "Assets/Resources/LevelSequence.asset");
            Assert.That(sequence, Is.Not.Null);
            Assert.That(sequence.levels, Is.Not.Null);
            Assert.That(sequence.levels.Count, Is.GreaterThanOrEqualTo(79));

            GravityLevelDefinition combinedLevel = sequence.levels[7];
            Assert.That(combinedLevel, Is.Not.Null, "Level 8 (CombinedBlock milestone) must be assigned.");
            Assert.That(combinedLevel.joints != null && combinedLevel.joints.Count > 0, Is.True,
                "Level 8 must contain at least one Joint.");

            Assert.That(sequence.levels[9], Is.Not.Null, "Level 10 (Rocket milestone) must be assigned.");

            GravityLevelDefinition iceLevel = sequence.levels[15];
            Assert.That(iceLevel, Is.Not.Null, "Level 16 (Ice_block milestone) must be assigned.");
            Assert.That(HasIcePiece(iceLevel), Is.True, "Level 16 must contain at least one Ice piece.");

            GravityLevelDefinition bombLevel = sequence.levels[22];
            Assert.That(bombLevel, Is.Not.Null, "Level 23 (BombBlock milestone) must be assigned.");
            Assert.That(HasSpecialBlockType(bombLevel, PieceSpecialBlockType.Bomb), Is.True,
                "Level 23 must contain at least one Bomb block.");

            GravityLevelDefinition boxLevel = sequence.levels[32];
            Assert.That(boxLevel, Is.Not.Null, "Level 33 (Box milestone) must be assigned.");
            Assert.That(boxLevel.boxes != null && boxLevel.boxes.Count > 0, Is.True,
                "Level 33 must contain at least one Box reveal area.");

            GravityLevelDefinition elevatorLevel = sequence.levels[47];
            Assert.That(elevatorLevel, Is.Not.Null, "Level 48 (Elevator milestone) must be assigned.");
            Assert.That(elevatorLevel.elevators != null && elevatorLevel.elevators.Count > 0, Is.True,
                "Level 48 must contain at least one Elevator reveal area.");

            GravityLevelDefinition keyLockLevel = sequence.levels[65];
            Assert.That(keyLockLevel, Is.Not.Null, "Level 66 (KeyLock milestone) must be assigned.");
            Assert.That(
                HasSpecialBlockType(keyLockLevel, PieceSpecialBlockType.Key) &&
                HasSpecialBlockType(keyLockLevel, PieceSpecialBlockType.Lock),
                Is.True,
                "Level 66 must contain both Key and Lock blocks.");

            GravityLevelDefinition ropeLevel = sequence.levels[80];
            Assert.That(ropeLevel, Is.Not.Null, "Level 81 (RopeBlock milestone) must be assigned.");
            Assert.That(
                HasSpecialBlockType(ropeLevel, PieceSpecialBlockType.Rope) &&
                HasSpecialBlockType(ropeLevel, PieceSpecialBlockType.Scissor),
                Is.True,
                "Level 81 must contain both Rope and Scissor blocks.");
        }

        [Test]
        public void GetFeatureTargetNameForLevel_ShiftsDynamicallyWithSequence()
        {
            GravityLevelDefinition emptyLevel = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            GravityLevelDefinition ropeLevel = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            try
            {
                ropeLevel.pieces.Add(new PieceDefinition
                {
                    specialBlockType = PieceSpecialBlockType.Rope
                });

                var shifted = new[] { emptyLevel, emptyLevel, ropeLevel, emptyLevel, ropeLevel };
                Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(1, shifted), Is.Null);
                Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(2, shifted), Is.Null);
                Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(3, shifted), Is.EqualTo("RopeBlock"));
                Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(5, shifted), Is.Null);

                var furtherShifted = new[] { emptyLevel, emptyLevel, emptyLevel, emptyLevel, ropeLevel };
                Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(3, furtherShifted), Is.Null);
                Assert.That(NewBoosterPanelView.GetFeatureTargetNameForLevel(5, furtherShifted), Is.EqualTo("RopeBlock"));
            }
            finally
            {
                Object.DestroyImmediate(emptyLevel);
                Object.DestroyImmediate(ropeLevel);
            }
        }

        [Test]
        public void NewBoosterPanelPrefab_ContainsRopeBlockSlotAndConfig()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/MainPrefabs/UI/New_Booster_Panel.prefab");
            BoosterRewardConfig ropeConfig = AssetDatabase.LoadAssetAtPath<BoosterRewardConfig>(
                "Assets/Config/Boosters/RopeBlockRewardConfig.asset");

            Assert.That(prefab, Is.Not.Null);
            Assert.That(ropeConfig, Is.Not.Null);
            Assert.That(ropeConfig.BoosterType, Is.EqualTo(BoosterRewardType.RopeBlock));

            Transform ropeSlot = null;
            Transform[] children = prefab.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == "RopeBlock")
                {
                    ropeSlot = children[i];
                    break;
                }
            }

            Assert.That(ropeSlot, Is.Not.Null, "New_Booster_Panel.prefab must include a RopeBlock slot.");
            BoosterRewardContentView contentView = ropeSlot.GetComponent<BoosterRewardContentView>();
            Assert.That(contentView, Is.Not.Null);
            Assert.That(contentView.RewardConfig, Is.SameAs(ropeConfig));
        }

        private static bool HasIcePiece(GravityLevelDefinition level)
        {
            if (level == null)
                return false;

            foreach (PieceDefinition piece in level.EnumerateAllPieceDefinitions())
            {
                if (piece != null && piece.frozenMoveCount > 0)
                    return true;
            }

            return false;
        }

        [Test]
        public void RocketIntroLevel_HasAuthoredRocketTutorialTargetPiece()
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(
                "Assets/Resources/LevelSequence.asset");
            BoosterRewardConfig rocketConfig = AssetDatabase.LoadAssetAtPath<BoosterRewardConfig>(
                "Assets/Config/Boosters/RocketBoosterRewardConfig.asset");

            Assert.That(sequence, Is.Not.Null);
            Assert.That(rocketConfig, Is.Not.Null);
            Assert.That(rocketConfig.PresentationLevel, Is.EqualTo(10));
            Assert.That(sequence.levels.Count, Is.GreaterThanOrEqualTo(rocketConfig.PresentationLevel));

            GravityLevelDefinition level = sequence.levels[rocketConfig.PresentationLevel - 1];
            Assert.That(level, Is.Not.Null);
            Assert.That(string.IsNullOrWhiteSpace(rocketConfig.TutorialTargetPieceId), Is.False);

            bool foundTarget = false;
            for (int i = 0; i < level.pieces.Count; i++)
            {
                if (level.pieces[i] != null &&
                    level.pieces[i].tutorialTargetId == rocketConfig.TutorialTargetPieceId)
                {
                    foundTarget = true;
                    break;
                }
            }

            Assert.That(foundTarget, Is.True,
                $"Level {rocketConfig.PresentationLevel} ({level.name}) must tag a piece with {rocketConfig.TutorialTargetPieceId}.");
        }

        private static bool HasSpecialBlockType(GravityLevelDefinition level, PieceSpecialBlockType targetType)
        {
            if (level == null || level.pieces == null)
                return false;

            for (int i = 0; i < level.pieces.Count; i++)
            {
                if (level.pieces[i] != null && level.pieces[i].specialBlockType == targetType)
                    return true;
            }

            return false;
        }

        [Test]
        public void BoosterInventoryRuntime_PreservesCountChangedListenersAcrossConfigure()
        {
            int observedCount = -1;
            BoosterRewardType observedType = default;
            void OnCountChanged(BoosterRewardType type, int count)
            {
                observedType = type;
                observedCount = count;
            }

            BoosterInventoryRuntime.Current.CountChanged += OnCountChanged;
            try
            {
                var replacement = new StubBoosterInventory();
                BoosterInventoryRuntime.Configure(replacement);
                BoosterInventoryRuntime.Current.Grant(BoosterRewardType.FreezeTimer, 1);

                Assert.That(observedType, Is.EqualTo(BoosterRewardType.FreezeTimer));
                Assert.That(observedCount, Is.EqualTo(1));
            }
            finally
            {
                BoosterInventoryRuntime.Current.CountChanged -= OnCountChanged;
                BoosterInventoryRuntime.Configure(new PlayerPrefsBoosterInventory());
            }
        }

        [TestCase(LevelDifficulty.Normal, "Normal")]
        [TestCase(LevelDifficulty.Hard, "Hard")]
        [TestCase(LevelDifficulty.VeryHard, "Very Hard")]
        public void FormatDifficultyLabel_MapsAllEnumValues(LevelDifficulty difficulty, string expected)
        {
            Assert.That(
                RuntimePieceFactoryBootstrap.FormatDifficultyLabel(difficulty),
                Is.EqualTo(expected));
        }

        [TestCase(LevelDifficulty.Normal, false)]
        [TestCase(LevelDifficulty.Hard, true)]
        [TestCase(LevelDifficulty.VeryHard, true)]
        public void ShouldShowDifficultyTag_IsTrueOnlyForHardAndVeryHard(
            LevelDifficulty difficulty,
            bool expectedVisible)
        {
            Assert.That(
                RuntimePieceFactoryBootstrap.ShouldShowDifficultyTag(difficulty),
                Is.EqualTo(expectedVisible));
        }

        [Test]
        public void TryResolveDifficultyTagPresentation_UsesAuthoredSpritesAndHidesFallbackTextForHardAndVeryHard()
        {
            string sheetPath = AssetDatabase.GUIDToAssetPath("b4f282748a47c44718bbf15d213dcb1c");
            Assert.That(string.IsNullOrEmpty(sheetPath), Is.False, "Difficulty sprite sheet must exist by GUID.");

            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
            Sprite hardSprite = null;
            Sprite veryHardSprite = null;
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Sprite sprite)
                {
                    if (sprite.name == "Hard")
                        hardSprite = sprite;
                    else if (sprite.name == "VeryHard")
                        veryHardSprite = sprite;
                }
            }

            Assert.That(hardSprite, Is.Not.Null, "Sliced Hard sprite must exist.");
            Assert.That(veryHardSprite, Is.Not.Null, "Sliced VeryHard sprite must exist.");

            Assert.That(
                RuntimePieceFactoryBootstrap.TryResolveDifficultyTagPresentation(
                    LevelDifficulty.Normal, hardSprite, veryHardSprite, out Sprite normalResolved, out bool normalBaked),
                Is.False);
            Assert.That(normalResolved, Is.Null);
            Assert.That(normalBaked, Is.False);

            Assert.That(
                RuntimePieceFactoryBootstrap.TryResolveDifficultyTagPresentation(
                    LevelDifficulty.Hard, hardSprite, veryHardSprite, out Sprite hardResolved, out bool hardBaked),
                Is.True);
            Assert.That(hardResolved, Is.SameAs(hardSprite));
            Assert.That(hardBaked, Is.True);

            Assert.That(
                RuntimePieceFactoryBootstrap.TryResolveDifficultyTagPresentation(
                    LevelDifficulty.VeryHard, hardSprite, veryHardSprite, out Sprite veryHardResolved, out bool veryHardBaked),
                Is.True);
            Assert.That(veryHardResolved, Is.SameAs(veryHardSprite));
            Assert.That(veryHardBaked, Is.True);
        }

        [Test]
        public void ResolveFirstHardLevelNumber_FindsFirstHardOrVeryHardLevelInSequence()
        {
            GravityLevelDefinition l1 = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            GravityLevelDefinition l2 = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            GravityLevelDefinition l3 = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            GravityLevelDefinition l4 = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            try
            {
                l1.difficulty = LevelDifficulty.Normal;
                l2.difficulty = LevelDifficulty.Normal;
                l3.difficulty = LevelDifficulty.Hard;
                l4.difficulty = LevelDifficulty.Normal;

                int firstHard = GravityLevelRuntime.ResolveFirstHardLevelNumber(
                    new[] { l1, l2, l3, l4 });
                Assert.That(firstHard, Is.EqualTo(3));

                int noneHard = GravityLevelRuntime.ResolveFirstHardLevelNumber(
                    new[] { l1, l2 });
                Assert.That(noneHard, Is.EqualTo(int.MaxValue));
            }
            finally
            {
                Object.DestroyImmediate(l1);
                Object.DestroyImmediate(l2);
                Object.DestroyImmediate(l3);
                Object.DestroyImmediate(l4);
            }
        }

        [Test]
        public void TimeBoosterButtonPrefab_UsesTenSecondFreezeDuration()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/MainPrefabs/UI_Booster/Time_Booster_Button.prefab");
            Assert.That(prefab, Is.Not.Null);

            FreezeTimerBooster[] freezeBoosters = prefab.GetComponentsInChildren<FreezeTimerBooster>(true);
            Assert.That(freezeBoosters.Length, Is.GreaterThan(0));
            for (int i = 0; i < freezeBoosters.Length; i++)
                Assert.That(freezeBoosters[i].freezeDuration, Is.EqualTo(10f));
        }

        [Test]
        public void SoundFeedbackConfig_HasAllGameplaySoundCuesAssigned()
        {
            SoundFeedbackConfig config = AssetDatabase.LoadAssetAtPath<SoundFeedbackConfig>(
                "Assets/Config/Presentation/SoundFeedbackConfig.asset");
            Assert.That(config, Is.Not.Null);
            Assert.That(config.ClockTickingClip, Is.Not.Null);
            Assert.That(config.HammerBombDefuseClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.HammerBombDefuseClips[0], Is.Not.Null);
            Assert.That(config.HammerLockBreakClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.HammerLockBreakClips[0], Is.Not.Null);
            Assert.That(config.IcePieceTapClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.IcePieceTapClips[0], Is.Not.Null);
            Assert.That(config.RopePieceTapClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.RopePieceTapClips[0], Is.Not.Null);
            Assert.That(config.BombShredClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.BombShredClips[0], Is.Not.Null);
            Assert.That(config.HammerRopeBreakClips, Is.Not.Null.And.Length.EqualTo(2));
            Assert.That(config.HammerRopeBreakClips[0], Is.Not.Null);
            Assert.That(config.HammerRopeBreakClips[1], Is.Not.Null);
            Assert.That(config.FreezeTimerEntranceSwishClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.FreezeTimerEntranceSwishClips[0], Is.Not.Null);
            Assert.That(config.FreezeTimerCenterTickingClip, Is.Not.Null);
            Assert.That(config.FreezeTimerFlightSwishClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.FreezeTimerFlightSwishClips[0], Is.Not.Null);
            Assert.That(config.FreezeTimerSequenceSourcePrefab, Is.Not.Null);
            Assert.That(config.FreezeTimerImpactClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.FreezeTimerImpactClips[0], Is.Not.Null);
            Assert.That(config.RocketEntranceClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.RocketEntranceClips[0], Is.Not.Null);
            Assert.That(config.RocketLatchClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.RocketLatchClips[0], Is.Not.Null);
            Assert.That(config.RocketLaunchClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.RocketLaunchClips[0], Is.Not.Null);
            Assert.That(config.RocketImpactClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.RocketImpactClips[0], Is.Not.Null);
            Assert.That(config.ElevatorOpenClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.ElevatorOpenClips[0], Is.Not.Null);
            Assert.That(config.BoxCounterStepClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.BoxCounterStepClips[0], Is.Not.Null);
            Assert.That(config.BoxBreakClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.BoxBreakClips[0], Is.Not.Null);
            Assert.That(config.IceBlockHitClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.IceBlockHitClips[0], Is.Not.Null);
            Assert.That(config.LevelEntranceClips, Is.Not.Null.And.Not.Empty);
            Assert.That(config.LevelEntranceClips[0], Is.Not.Null);
        }

        [Test]
        public void SoundFeedbackRuntime_FreezeTimerSequence_SwitchesAndMutesCuesCleanly()
        {
            var audioGo = new GameObject("FreezeTimerSoundTest");
            var sfxSource = audioGo.AddComponent<AudioSource>();
            var sequenceSource = audioGo.AddComponent<AudioSource>();
            var config = ScriptableObject.CreateInstance<SoundFeedbackConfig>();
            AudioClip firstClip = AudioClip.Create("SwishFirst", 4410, 1, 4410, false);
            AudioClip tickClip = AudioClip.Create("AntiqueTick", 4410, 1, 4410, false);
            AudioClip secondClip = AudioClip.Create("SwishSecond", 4410, 1, 4410, false);
            bool previousSoundEnabled = SoundFeedbackRuntime.IsSoundEnabled;

            try
            {
                System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(SoundFeedbackConfig).GetField("freezeTimerEntranceSwishClips", flags)
                    .SetValue(config, new[] { firstClip });
                typeof(SoundFeedbackConfig).GetField("freezeTimerEntranceSwishVolume", flags)
                    .SetValue(config, 0.8f);
                typeof(SoundFeedbackConfig).GetField("freezeTimerCenterTickingClip", flags)
                    .SetValue(config, tickClip);
                typeof(SoundFeedbackConfig).GetField("freezeTimerCenterTickingVolume", flags)
                    .SetValue(config, 0.7f);
                typeof(SoundFeedbackConfig).GetField("freezeTimerFlightSwishClips", flags)
                    .SetValue(config, new[] { secondClip });
                typeof(SoundFeedbackConfig).GetField("freezeTimerFlightSwishVolume", flags)
                    .SetValue(config, 0.9f);

                SoundFeedbackRuntime.Configure(
                    config,
                    sfxSource,
                    freezeTimerSequenceAudioSource: sequenceSource);
                SoundFeedbackRuntime.NotifyPreferenceChanged(true);

                SoundFeedbackRuntime.StartFreezeTimerEntranceSwish();
                Assert.That(sequenceSource.clip, Is.SameAs(firstClip));
                Assert.That(sequenceSource.loop, Is.False);
                Assert.That(sequenceSource.volume, Is.EqualTo(0.8f).Within(0.001f));

                SoundFeedbackRuntime.StartFreezeTimerCenterTicking();
                Assert.That(sequenceSource.clip, Is.SameAs(tickClip));
                Assert.That(sequenceSource.loop, Is.True);
                Assert.That(sequenceSource.volume, Is.EqualTo(0.7f).Within(0.001f));

                SoundFeedbackRuntime.NotifyPreferenceChanged(false);
                Assert.That(sequenceSource.mute, Is.True);

                SoundFeedbackRuntime.NotifyPreferenceChanged(true);
                Assert.That(sequenceSource.mute, Is.False);
                Assert.That(sequenceSource.clip, Is.SameAs(tickClip));
                Assert.That(sequenceSource.loop, Is.True);

                SoundFeedbackRuntime.StartFreezeTimerFlightSwish();
                Assert.That(sequenceSource.clip, Is.SameAs(secondClip));
                Assert.That(sequenceSource.loop, Is.False);
                Assert.That(sequenceSource.volume, Is.EqualTo(0.9f).Within(0.001f));

                SoundFeedbackRuntime.StopFreezeTimerSequenceAudio();
            }
            finally
            {
                SoundFeedbackRuntime.NotifyPreferenceChanged(previousSoundEnabled);
                SoundFeedbackRuntime.Release(
                    sfxSource,
                    freezeTimerSequenceAudioSource: sequenceSource);
                Object.DestroyImmediate(audioGo);
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(firstClip);
                Object.DestroyImmediate(tickClip);
                Object.DestroyImmediate(secondClip);
            }
        }

        [Test]
        public void SoundFeedbackRuntime_HammerCues_UseSpecializedConfigAndFallBackCleanly()
        {
            var audioGo = new GameObject("HammerCueTest");
            var sfxSource = audioGo.AddComponent<AudioSource>();
            var config = ScriptableObject.CreateInstance<SoundFeedbackConfig>();
            AudioClip fallbackBreak = AudioClip.Create("FallbackBreak", 4410, 1, 4410, false);
            AudioClip bombDefuse = AudioClip.Create("BombDefuse", 4410, 1, 4410, false);
            AudioClip lockBreak = AudioClip.Create("LockBreak", 4410, 1, 4410, false);
            AudioClip ropeBreak = AudioClip.Create("RopeBreak", 4410, 1, 4410, false);
            AudioClip iceStep = AudioClip.Create("IceStep", 4410, 1, 4410, false);

            try
            {
                System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(SoundFeedbackConfig).GetField("hammerBreakClips", flags)
                    .SetValue(config, new[] { fallbackBreak });
                typeof(SoundFeedbackConfig).GetField("iceCounterStepClips", flags)
                    .SetValue(config, new[] { iceStep });

                SoundFeedbackRuntime.Configure(config, sfxSource);

                // Empty specialized slots must not fail when triggered (fall back to HammerBreak).
                Assert.DoesNotThrow(SoundFeedbackRuntime.HammerBombDefuse);
                Assert.DoesNotThrow(SoundFeedbackRuntime.HammerLockBreak);
                Assert.DoesNotThrow(SoundFeedbackRuntime.HammerRopeBreak);
                Assert.DoesNotThrow(() => SoundFeedbackRuntime.IceCounterStep(fromHammer: true));

                typeof(SoundFeedbackConfig).GetField("hammerBombDefuseClips", flags)
                    .SetValue(config, new[] { bombDefuse });
                typeof(SoundFeedbackConfig).GetField("hammerLockBreakClips", flags)
                    .SetValue(config, new[] { lockBreak });
                typeof(SoundFeedbackConfig).GetField("hammerRopeBreakClips", flags)
                    .SetValue(config, new[] { ropeBreak });
                typeof(SoundFeedbackConfig).GetField("hammerIceCounterStepVolume", flags)
                    .SetValue(config, 0.95f);

                SoundFeedbackRuntime.Configure(config, sfxSource);
                Assert.That(config.HammerBombDefuseClips[0], Is.SameAs(bombDefuse));
                Assert.That(config.HammerLockBreakClips[0], Is.SameAs(lockBreak));
                Assert.That(config.HammerRopeBreakClips[0], Is.SameAs(ropeBreak));
                Assert.That(config.HammerIceCounterStepVolume, Is.EqualTo(0.95f).Within(0.001f));
                Assert.DoesNotThrow(SoundFeedbackRuntime.HammerBombDefuse);
                Assert.DoesNotThrow(SoundFeedbackRuntime.HammerLockBreak);
                Assert.DoesNotThrow(SoundFeedbackRuntime.HammerRopeBreak);
                Assert.DoesNotThrow(() => SoundFeedbackRuntime.IceCounterStep(fromHammer: true));
            }
            finally
            {
                SoundFeedbackRuntime.Release(sfxSource);
                Object.DestroyImmediate(audioGo);
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(fallbackBreak);
                Object.DestroyImmediate(bombDefuse);
                Object.DestroyImmediate(lockBreak);
                Object.DestroyImmediate(ropeBreak);
                Object.DestroyImmediate(iceStep);
            }
        }

        [Test]
        public void SoundFeedbackRuntime_TryPlayIceBlockHit_RespectsDistanceThresholdRateLimitAndEmptyFallback()
        {
            var audioGo = new GameObject("IceBlockHitSoundTest");
            var sfxSource = audioGo.AddComponent<AudioSource>();
            var landingSource = audioGo.AddComponent<AudioSource>();
            var config = ScriptableObject.CreateInstance<SoundFeedbackConfig>();
            AudioClip iceHitClip = AudioClip.Create("IceBlockHit", 4410, 1, 4410, false);
            bool previousSoundEnabled = SoundFeedbackRuntime.IsSoundEnabled;

            try
            {
                System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(SoundFeedbackConfig).GetField("iceBlockHitMinFallDistance", flags)
                    .SetValue(config, 0.45f);
                typeof(SoundFeedbackConfig).GetField("iceBlockHitMinInterval", flags)
                    .SetValue(config, 0.25f);
                typeof(SoundFeedbackConfig).GetField("iceBlockHitVolume", flags)
                    .SetValue(config, 0.85f);

                // Unassigned ice-hit clips fall back (returns false so PieceLanded can handle long falls).
                SoundFeedbackRuntime.Configure(config, sfxSource, pieceLandingAudioSource: landingSource);
                SoundFeedbackRuntime.NotifyPreferenceChanged(true);
                Assert.That(SoundFeedbackRuntime.TryPlayIceBlockHit(2, 1.0f), Is.False);

                typeof(SoundFeedbackConfig).GetField("iceBlockHitClips", flags)
                    .SetValue(config, new[] { iceHitClip });
                SoundFeedbackRuntime.Configure(config, sfxSource, pieceLandingAudioSource: landingSource);
                SoundFeedbackRuntime.NotifyPreferenceChanged(true);

                // Micro-settles below threshold do not trigger ice hit.
                Assert.That(SoundFeedbackRuntime.TryPlayIceBlockHit(1, 0.2f), Is.False);

                // A 1-cell (1.0 world unit) fall onto ice triggers the cue and applies size pitch on landingSource.
                landingSource.pitch = 1f;
                Assert.That(SoundFeedbackRuntime.TryPlayIceBlockHit(4, 1.0f), Is.True);
                Assert.That(landingSource.pitch, Is.InRange(0.85f, 0.91f));

                // Immediate follow-up within min-interval remains claimed as an ice hit so wood thud never leaks.
                Assert.That(SoundFeedbackRuntime.TryPlayIceBlockHit(1, 2.0f), Is.True);
            }
            finally
            {
                SoundFeedbackRuntime.NotifyPreferenceChanged(previousSoundEnabled);
                SoundFeedbackRuntime.Release(sfxSource, pieceLandingAudioSource: landingSource);
                Object.DestroyImmediate(audioGo);
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(iceHitClip);
            }
        }

        [Test]
        public void SoundFeedbackRuntime_LockedTapAndBombShredCues_UseSpecializedClipsAndFallBackCleanly()
        {
            var audioGo = new GameObject("LockedTapAndBombShredTest");
            var sfxSource = audioGo.AddComponent<AudioSource>();
            var config = ScriptableObject.CreateInstance<SoundFeedbackConfig>();
            AudioClip defaultLockedTap = AudioClip.Create("DefaultLockedTap", 4410, 1, 4410, false);
            AudioClip iceTap = AudioClip.Create("IceTap", 4410, 1, 4410, false);
            AudioClip ropeTap = AudioClip.Create("RopeTap", 4410, 1, 4410, false);
            AudioClip bombShred = AudioClip.Create("BombShred", 4410, 1, 4410, false);
            bool previousSoundEnabled = SoundFeedbackRuntime.IsSoundEnabled;

            try
            {
                System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(SoundFeedbackConfig).GetField("lockedPieceTapClips", flags)
                    .SetValue(config, new[] { defaultLockedTap });
                typeof(SoundFeedbackConfig).GetField("lockedPieceTapMinInterval", flags)
                    .SetValue(config, 0f);

                SoundFeedbackRuntime.Configure(config, sfxSource);
                SoundFeedbackRuntime.NotifyPreferenceChanged(true);

                // Empty specialized slots fall back cleanly: tap cues use LockedPieceTapClips and bomb shred returns false.
                Assert.DoesNotThrow(SoundFeedbackRuntime.IcePieceTapped);
                Assert.DoesNotThrow(SoundFeedbackRuntime.RopePieceTapped);
                Assert.That(SoundFeedbackRuntime.TryPlayBombShred(), Is.False);

                typeof(SoundFeedbackConfig).GetField("icePieceTapClips", flags)
                    .SetValue(config, new[] { iceTap });
                typeof(SoundFeedbackConfig).GetField("ropePieceTapClips", flags)
                    .SetValue(config, new[] { ropeTap });
                typeof(SoundFeedbackConfig).GetField("bombShredClips", flags)
                    .SetValue(config, new[] { bombShred });

                SoundFeedbackRuntime.Configure(config, sfxSource);
                SoundFeedbackRuntime.NotifyPreferenceChanged(true);

                Assert.That(config.IcePieceTapClips[0], Is.SameAs(iceTap));
                Assert.That(config.RopePieceTapClips[0], Is.SameAs(ropeTap));
                Assert.That(config.BombShredClips[0], Is.SameAs(bombShred));
                Assert.DoesNotThrow(SoundFeedbackRuntime.IcePieceTapped);
                Assert.DoesNotThrow(SoundFeedbackRuntime.RopePieceTapped);
                Assert.That(SoundFeedbackRuntime.TryPlayBombShred(), Is.True);
            }
            finally
            {
                SoundFeedbackRuntime.NotifyPreferenceChanged(previousSoundEnabled);
                SoundFeedbackRuntime.Release(sfxSource);
                Object.DestroyImmediate(audioGo);
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(defaultLockedTap);
                Object.DestroyImmediate(iceTap);
                Object.DestroyImmediate(ropeTap);
                Object.DestroyImmediate(bombShred);
            }
        }

        [Test]
        public void DoesLandingRestOnFrozenIceBlock_DetectsFrozenSupportForSingleAndCombinedPieces()
        {
            var boardGo = new GameObject("IceLandingTestBoard");
            var iceGo = new GameObject("IcePiece");
            var topGo = new GameObject("TopPiece");
            var upperGroupGo = new GameObject("UpperGroupMember");
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            level.boardColumns = 4;
            level.boardRows = 5;
            level.subdivisions = 4;

            System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

            PrototypeBoard board = null;
            PuzzlePiece icePiece = null;
            PuzzlePiece topPiece = null;
            PuzzlePiece upperGroupMember = null;

            try
            {
                board = boardGo.AddComponent<PrototypeBoard>();
                typeof(PrototypeBoard).GetMethod("Awake", flags)?.Invoke(board, null);
                typeof(PrototypeBoard).GetMethod("OnEnable", flags)?.Invoke(board, null);

                icePiece = CreateMinimalRegisteredPiece(iceGo, sourceId: 1, flags);
                topPiece = CreateMinimalRegisteredPiece(topGo, sourceId: 2, flags);
                upperGroupMember = CreateMinimalRegisteredPiece(upperGroupGo, sourceId: 3, flags);

                var singleCells = new List<GridCoordinate>
                {
                    new GridCoordinate(0, 0),
                    new GridCoordinate(1, 0),
                    new GridCoordinate(0, 1),
                    new GridCoordinate(1, 1),
                };

                var grid = new GravityBoardGrid(16, 20);
                var iceModel = new PieceModel(1, new GridCoordinate(4, 0), default, singleCells);
                var topModel = new PieceModel(2, new GridCoordinate(4, 2), default, singleCells);
                var upperGroupModel = new PieceModel(3, new GridCoordinate(4, 4), default, singleCells);
                Assert.That(grid.TryPlace(iceModel), Is.True);
                Assert.That(grid.TryPlace(topModel), Is.True);
                Assert.That(grid.TryPlace(upperGroupModel), Is.True);

                board.InitializeBoardSnapshot(new LevelBoardSnapshot(
                    grid,
                    new List<PieceModel> { iceModel, topModel, upperGroupModel },
                    new List<LevelBoardSnapshotIssue>()));

                // Thawed / normal support below does not count as frozen ice.
                typeof(PuzzlePiece).GetField("<IsFrozen>k__BackingField", flags)?.SetValue(icePiece, false);
                Assert.That(PuzzleDragController.DoesLandingRestOnFrozenIceBlock(board, topPiece), Is.False);

                // Frozen ice support directly beneath triggers true for single piece and combined group.
                typeof(PuzzlePiece).GetField("<IsFrozen>k__BackingField", flags)?.SetValue(icePiece, true);
                Assert.That(PuzzleDragController.DoesLandingRestOnFrozenIceBlock(board, topPiece), Is.True);
                Assert.That(PuzzleDragController.DoesLandingRestOnFrozenIceBlock(board, upperGroupMember), Is.False);

                var group = new List<PuzzlePiece> { upperGroupMember, topPiece };
                Assert.That(PuzzleDragController.DoesLandingRestOnFrozenIceBlock(board, upperGroupMember, group), Is.True);
            }
            finally
            {
                if (upperGroupMember != null)
                    typeof(PuzzlePiece).GetMethod("OnDisable", flags)?.Invoke(upperGroupMember, null);
                if (topPiece != null)
                    typeof(PuzzlePiece).GetMethod("OnDisable", flags)?.Invoke(topPiece, null);
                if (icePiece != null)
                    typeof(PuzzlePiece).GetMethod("OnDisable", flags)?.Invoke(icePiece, null);
                if (board != null)
                    typeof(PrototypeBoard).GetMethod("OnDisable", flags)?.Invoke(board, null);

                Object.DestroyImmediate(upperGroupGo);
                Object.DestroyImmediate(topGo);
                Object.DestroyImmediate(iceGo);
                Object.DestroyImmediate(boardGo);
                Object.DestroyImmediate(level);
            }
        }

        private static PuzzlePiece CreateMinimalRegisteredPiece(
            GameObject go,
            int sourceId,
            System.Reflection.BindingFlags flags)
        {
            go.SetActive(false);
            var visualRoot = new GameObject("Visual Root");
            visualRoot.transform.SetParent(go.transform, false);
            PuzzlePiece piece = go.AddComponent<PuzzlePiece>();
            typeof(PuzzlePiece).GetMethod("Awake", flags)?.Invoke(piece, null);
            piece.ConfigureSourcePieceId(sourceId);
            go.SetActive(true);
            typeof(PuzzlePiece).GetMethod("OnEnable", flags)?.Invoke(piece, null);
            return piece;
        }

        [TestCase("Assets/MainPrefabs/UI_Booster/Time_Booster_Button.prefab", "Level 4")]
        [TestCase("Assets/MainPrefabs/UI_Booster/Hammer_Booster_Button.prefab", "Level 6")]
        [TestCase("Assets/MainPrefabs/UI_Booster/Rocket_Booster_Button.prefab", "Level 10")]
        public void BoosterButtonPrefabs_HaveBottomRightLockAndBottomCenterUnlockLevelText(
            string prefabPath,
            string expectedUnlockText)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null);

            TMPro.TextMeshProUGUI unlockText = null;
            RectTransform lockRect = null;
            RectTransform[] rects = prefab.GetComponentsInChildren<RectTransform>(true);
            for (int i = 0; i < rects.Length; i++)
            {
                if (rects[i].name == "Lock_img")
                    lockRect = rects[i];
                else if (rects[i].name == "UnlockLevel_txt")
                    unlockText = rects[i].GetComponent<TMPro.TextMeshProUGUI>();
            }

            Assert.That(lockRect, Is.Not.Null);
            Assert.That(lockRect.anchorMin, Is.EqualTo(new Vector2(1f, 0f)));
            Assert.That(lockRect.anchorMax, Is.EqualTo(new Vector2(1f, 0f)));

            Assert.That(unlockText, Is.Not.Null);
            Assert.That(unlockText.text, Is.EqualTo(expectedUnlockText));
            RectTransform unlockRect = unlockText.rectTransform;
            Assert.That(unlockRect.anchorMin, Is.EqualTo(new Vector2(0.5f, 0f)));
            Assert.That(unlockRect.anchorMax, Is.EqualTo(new Vector2(0.5f, 0f)));
        }

        [Test]
        public void LockUnlockedBoxes_CapturesInteriorPiecesAndMarksBoxLocked()
        {
            GravityLevelDefinition level = ScriptableObject.CreateInstance<GravityLevelDefinition>();
            try
            {
                PieceDefinition insidePiece = new PieceDefinition
                {
                    pieceId = "inside",
                    origin = new Vector2Int(4, 4),
                    cells = new System.Collections.Generic.List<PieceCellDefinition>
                    {
                        new PieceCellDefinition(Vector2Int.zero, PieceCellType.Block),
                        new PieceCellDefinition(Vector2Int.right, PieceCellType.Block)
                    }
                };
                PieceDefinition outsidePiece = new PieceDefinition
                {
                    pieceId = "outside",
                    origin = new Vector2Int(0, 0),
                    cells = new System.Collections.Generic.List<PieceCellDefinition>
                    {
                        new PieceCellDefinition(Vector2Int.zero, PieceCellType.Block)
                    }
                };

                level.pieces.Add(insidePiece);
                level.pieces.Add(outsidePiece);

                BoxRevealDefinition unlockedBox = new BoxRevealDefinition
                {
                    areaId = "box-1",
                    editorLocked = false,
                    bounds = new RevealAreaBounds
                    {
                        origin = new Vector2Int(4, 4),
                        size = new Vector2Int(4, 4)
                    }
                };
                level.boxes.Add(unlockedBox);

                int captured = level.LockUnlockedBoxes();
                Assert.That(captured, Is.EqualTo(1));
                Assert.That(unlockedBox.editorLocked, Is.True);
                Assert.That(unlockedBox.hiddenPieces.Count, Is.EqualTo(1));
                Assert.That(unlockedBox.hiddenPieces[0], Is.SameAs(insidePiece));
                Assert.That(level.pieces.Count, Is.EqualTo(1));
                Assert.That(level.pieces[0], Is.SameAs(outsidePiece));
            }
            finally
            {
                Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void BoosterFirstUseTutorial_ActivatesOnUnlockLevelEvenAfterPriorCompletion()
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(
                "Assets/Resources/LevelSequence.asset");
            BoosterRewardConfig freezeConfig = AssetDatabase.LoadAssetAtPath<BoosterRewardConfig>(
                "Assets/Config/Boosters/FreezeTimerBoosterRewardConfig.asset");
            BoosterEconomyConfig economyConfig = AssetDatabase.LoadAssetAtPath<BoosterEconomyConfig>(
                "Assets/Config/Boosters/BoosterEconomyConfig.asset");

            Assert.That(sequence, Is.Not.Null);
            Assert.That(freezeConfig, Is.Not.Null);
            Assert.That(economyConfig, Is.Not.Null);

            var stubInventory = new StubBoosterInventory();
            var stubPersistence = new StubEconomyPersistence();
            var stubCampaign = new StubCampaignPersistence();
            BoosterFirstUseTutorialState originalTutorialState = BoosterFirstUseTutorialProgress.GetState(freezeConfig);

            try
            {
                CampaignProgressRuntime.Configure(stubCampaign);
                BoosterInventoryRuntime.Configure(stubInventory);
                BoosterEconomyRuntime.Configure(new BoosterEconomyService(economyConfig, stubInventory, stubPersistence));
                GravityLevelRuntime.ResetCampaignState();
                GravityLevelRuntime.ConfigureLevelSequence(sequence);
                GravityLevelRuntime.FindLevelToPlay();

                // Advance from Level 1 to Level 4 (FreezeTimer unlock level).
                Assert.That(GravityLevelRuntime.TryStepLevel(GravityLevelRuntime.LevelStep.Next), Is.True);
                Assert.That(GravityLevelRuntime.TryStepLevel(GravityLevelRuntime.LevelStep.Next), Is.True);
                Assert.That(GravityLevelRuntime.TryStepLevel(GravityLevelRuntime.LevelStep.Next), Is.True);
                Assert.That(GravityLevelRuntime.CurrentLevelNumber, Is.EqualTo(4));

                // Simulate a prior completion saved in PlayerPrefs (e.g., from Editor or previous install).
                BoosterFirstUseTutorialProgress.SetState(freezeConfig, BoosterFirstUseTutorialState.Completed);

                var claimCoordinator = new BoosterFirstUseTutorialCoordinator(null);
                claimCoordinator.BeginClaim(freezeConfig);
                Assert.That(claimCoordinator.IsFirstUseActive(BoosterRewardType.FreezeTimer), Is.True);

                BoosterFirstUseTutorialProgress.SetState(freezeConfig, BoosterFirstUseTutorialState.Completed);
                var resumeCoordinator = new BoosterFirstUseTutorialCoordinator(null);
                resumeCoordinator.ResumePending(new[] { freezeConfig });

                Assert.That(resumeCoordinator.IsFirstUseActive(BoosterRewardType.FreezeTimer), Is.True);
                Assert.That(resumeCoordinator.IsBoosterHighlighted(BoosterRewardType.FreezeTimer), Is.True);
                Assert.That(stubInventory.GetCount(BoosterRewardType.FreezeTimer), Is.GreaterThanOrEqualTo(2));

                // Stepping to an unrelated level must not activate FreezeTimer's first-use tutorial.
                Assert.That(GravityLevelRuntime.TryStepLevel(GravityLevelRuntime.LevelStep.Next), Is.True);
                Assert.That(GravityLevelRuntime.CurrentLevelNumber, Is.EqualTo(5));

                var nextLevelCoordinator = new BoosterFirstUseTutorialCoordinator(null);
                nextLevelCoordinator.ResumePending(new[] { freezeConfig });
                Assert.That(nextLevelCoordinator.IsFirstUseActive(BoosterRewardType.FreezeTimer), Is.False);
            }
            finally
            {
                if (originalTutorialState == BoosterFirstUseTutorialState.NotStarted)
                    BoosterFirstUseTutorialProgress.ClearState(freezeConfig);
                else
                    BoosterFirstUseTutorialProgress.SetState(freezeConfig, originalTutorialState);

                BoosterInventoryRuntime.Configure(new PlayerPrefsBoosterInventory());
                BoosterEconomyRuntime.Configure(new BoosterEconomyService(
                    economyConfig,
                    BoosterInventoryRuntime.Current,
                    new PlayerPrefsBoosterEconomyPersistence()));
                CampaignProgressRuntime.ResetToDefault();
                GravityLevelRuntime.ResetCampaignState();
            }
        }

        [TestCase(PieceSpecialBlockType.Normal)]
        [TestCase(PieceSpecialBlockType.Ice)]
        [TestCase(PieceSpecialBlockType.Bomb)]
        [TestCase(PieceSpecialBlockType.Key)]
        [TestCase(PieceSpecialBlockType.Lock)]
        public void UsesIceCountdown_AllowsIceLayerOnAllBlockTypes(PieceSpecialBlockType blockType)
        {
            Assert.That(PuzzlePiece.UsesIceCountdown(blockType), Is.True);
        }

        private sealed class StubBoosterInventory : IPlayerBoosterInventory
        {
            private int freezeCount;
            public event System.Action<BoosterRewardType, int> CountChanged;

            public int GetCount(BoosterRewardType boosterType) =>
                boosterType == BoosterRewardType.FreezeTimer ? freezeCount : 0;

            public bool IsUnlocked(BoosterRewardType boosterType) => freezeCount > 0;

            public void Grant(BoosterRewardType boosterType, int amount)
            {
                if (boosterType == BoosterRewardType.FreezeTimer)
                    freezeCount += amount;
                CountChanged?.Invoke(boosterType, GetCount(boosterType));
            }

            public bool TryConsume(BoosterRewardType boosterType) => false;
        }

        private sealed class StubEconomyPersistence : IBoosterEconomyPersistence
        {
            private readonly System.Collections.Generic.HashSet<BoosterRewardType> initialClaims =
                new System.Collections.Generic.HashSet<BoosterRewardType>();
            private readonly System.Collections.Generic.HashSet<int> levelClaims =
                new System.Collections.Generic.HashSet<int>();

            public bool HasClaimedInitialUnlock(BoosterRewardType boosterType) => initialClaims.Contains(boosterType);
            public void MarkInitialUnlockClaimed(BoosterRewardType boosterType) => initialClaims.Add(boosterType);
            public bool HasClaimedLevelCompletion(int levelNumber) => levelClaims.Contains(levelNumber);
            public void MarkLevelCompletionClaimed(int levelNumber) => levelClaims.Add(levelNumber);
        }

        private sealed class StubCampaignPersistence : ICampaignProgressPersistence
        {
            private bool hasSaved;
            private int savedIndex;

            public bool TryLoadLevelIndex(out int levelIndex)
            {
                levelIndex = savedIndex;
                return hasSaved;
            }

            public void SaveLevelIndex(int levelIndex)
            {
                savedIndex = levelIndex;
                hasSaved = true;
            }

            public void Clear()
            {
                hasSaved = false;
                savedIndex = 0;
            }
        }
    }
}
