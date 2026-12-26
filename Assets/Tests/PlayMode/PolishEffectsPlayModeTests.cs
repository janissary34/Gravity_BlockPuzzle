#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>Checks that the config-driven polish effects are wired in Scene1 and really emit.</summary>
    public sealed class PolishEffectsPlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        private const string LevelIndexKey = "GravityPuzzle.Campaign.CurrentLevelIndex";
        // Not the levels that introduce Lock or Rope: their panel keeps the pieces at entrance scale.
        private const int LockLevelIndex = 67;
        private const int RopeLevelIndex = 81;
        private const int RevealAreaLevelIndex = 47;
        private const int BombLevelIndex = 23;
        private const int RocketLevelIndex = 11;
        private const string RocketCountKey = "GravityPuzzle.BoosterInventory.Rocket.Count";
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static readonly Type PieceType = GameType("PuzzlePiece");
        private static readonly Type BoardType = GameType("PrototypeBoard");
        private static readonly Type ShredderType = GameType("BlockShredder");

        private int? savedLevelIndex;

        [SetUp]
        public void SetUp()
        {
            savedLevelIndex = PlayerPrefs.HasKey(LevelIndexKey) ? PlayerPrefs.GetInt(LevelIndexKey) : (int?)null;
        }

        [UnityTearDown]
        public IEnumerator UnloadScene1()
        {
            yield return PlayModeSceneIsolation.UnloadScenesAndResetStatics();
        }

        [TearDown]
        public void TearDown()
        {
            if (savedLevelIndex.HasValue)
                PlayerPrefs.SetInt(LevelIndexKey, savedLevelIndex.Value);
            else
                PlayerPrefs.DeleteKey(LevelIndexKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator Lock_KeyFlightLeavesTrail_AndOpeningThrowsSparks()
        {
            yield return LoadLevel(LockLevelIndex);
            Assert.That(ParticleCount("Ambient Background Particles"), Is.GreaterThan(0), "Background motes are not running.");

            object lockPiece = FindPiece("IsKeyLocked");
            Vector3 start = ((Component)lockPiece).transform.position + new Vector3(2f, 3f, 0f);
            Assert.That(Call(lockPiece, "TryBeginKeyArrival", start, null), Is.True);
            yield return Wait(.3f);
            Assert.That(ParticleCount("Unlock Flight Trail"), Is.GreaterThan(0));

            Assert.That(Call(lockPiece, "TryReleaseKeyLock", false, false), Is.True);
            Assert.That(ParticleCount("Lock Spark Burst"), Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator Rope_CuttingThrowsFibers()
        {
            yield return LoadLevel(RopeLevelIndex);
            object ropePiece = FindPiece("IsRopeLocked");
            Assert.That(Call(ropePiece, "TryReleaseAllRopes", new List<string>()), Is.True);
            Assert.That(ParticleCount("Rope Fiber Burst"), Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator BoosterEffects_EmitShardsAndSmoke_AndOverlappingShakesKeepTheCameraInPlace()
        {
            yield return LoadLevel(LockLevelIndex);
            object shards = ActiveBoosterEffect("HammerBooster", "shardVfx");
            Call(shards, "Emit", Vector2.zero, Vector2.one, Color.red);
            Assert.That(ParticleCount(shards), Is.GreaterThan(0));

            object smoke = ActiveBoosterEffect("RocketBooster", "smokeVfx");
            Call(smoke, "Begin", Vector2.zero);
            Call(smoke, "Follow", new Vector2(0f, 3f));
            Assert.That(ParticleCount(smoke), Is.GreaterThan(5));

            Camera camera = Camera.main;
            Vector3 home = camera.transform.position;
            MethodInfo shake = Type.GetType("GravityPuzzle.Presentation.VFX.CameraShake, Assembly-CSharp", true).GetMethod("Play");
            shake.Invoke(null, new object[] { camera, .2f, new Vector3(0f, .5f, 0f), 14, 0f });
            yield return Wait(.05f);
            shake.Invoke(null, new object[] { camera, .2f, new Vector3(.5f, .5f, 0f), 14, 90f });
            yield return Wait(.4f);
            Assert.That(Vector3.Distance(camera.transform.position, home), Is.LessThan(.001f));
        }

        [UnityTest]
        public IEnumerator Rocket_ShattersThePieceAtTheHit_OrCarriesItAway([Values("Impact", "CarryAway")] string effectName)
        {
            int? savedCount = PlayerPrefs.HasKey(RocketCountKey) ? PlayerPrefs.GetInt(RocketCountKey) : (int?)null;
            PlayerPrefs.SetInt(RocketCountKey, 1);
            object config = null;
            FieldInfo effectSetting = Type.GetType("GravityPuzzle.Config.TweenConfig, Assembly-CSharp", true).GetField("rocketPieceEffect", Any);
            object authoredEffect = null;
            try
            {
                yield return LoadLevel(RocketLevelIndex);
                UnityEngine.Object rocket = UnityEngine.Object.FindObjectOfType(GameType("RocketBooster"));
                config = rocket.GetType().GetField("tweenConfig", Any).GetValue(rocket);
                authoredEffect = effectSetting.GetValue(config);
                effectSetting.SetValue(config, Enum.Parse(effectSetting.FieldType, effectName));

                object board = BoardType.GetProperty("Active", Any).GetValue(null);
                Call(board, "StartTimer");
                object piece = FindUnlockedPiece();
                int destroyedBefore = (int)BoardType.GetProperty("DestroyedPieceCount", Any).GetValue(board);
                Assert.That(Call(rocket, "TryStartRocketImpact", piece), Is.True);

                object shards = ActiveBoosterEffect("RocketBooster", "shardVfx");
                int mostShards = 0;
                Transform visual = FindRocketVisual();
                float turned = 0f;
                float lastAngle = visual.eulerAngles.z;
                float start = Time.time;
                while (IsActive(piece) && Time.time - start < 4f)
                {
                    yield return null;
                    mostShards = Mathf.Max(mostShards, ParticleCount(shards));
                    if (!visual.gameObject.activeInHierarchy)
                        continue;
                    turned += Mathf.Abs(Mathf.DeltaAngle(lastAngle, visual.eulerAngles.z));
                    lastAngle = visual.eulerAngles.z;
                }

                float duration = Time.time - start;
                Assert.That(IsActive(piece), Is.False, "The Rocket never removed the piece.");
                Assert.That((int)BoardType.GetProperty("DestroyedPieceCount", Any).GetValue(board), Is.EqualTo(destroyedBefore + 1));
                Assert.That((bool)GameType("RocketBooster").GetProperty("IsExecuting", Any).GetValue(null), Is.False);
                Assert.That(PlayerPrefs.GetInt(RocketCountKey), Is.EqualTo(0), "The hit must spend one Rocket.");
                if (effectName == "Impact")
                {
                    Assert.That(mostShards, Is.GreaterThan(5), "The piece vanished without shards.");
                    Assert.That(turned, Is.GreaterThan(500f), "The Rocket did not loop around the board.");
                    Assert.That(duration, Is.LessThan(2.5f));
                }
                else
                {
                    Assert.That(mostShards, Is.LessThanOrEqualTo(1), "A carried piece must not shatter.");
                    Assert.That(turned, Is.LessThan(5f), "A carrying Rocket flies straight.");
                    Assert.That(duration, Is.GreaterThan(1f));
                }
            }
            finally
            {
                if (authoredEffect != null)
                    effectSetting.SetValue(config, authoredEffect);
                if (savedCount.HasValue)
                    PlayerPrefs.SetInt(RocketCountKey, savedCount.Value);
                else
                    PlayerPrefs.DeleteKey(RocketCountKey);
                PlayerPrefs.Save();
            }
        }

        private static Transform FindRocketVisual()
        {
            foreach (UnityEngine.Object view in UnityEngine.Object.FindObjectsOfType(
                Type.GetType("GravityPuzzle.Presentation.Views.BoosterVisualView, Assembly-CSharp", true)))
            {
                if (view.name.StartsWith("Rocket_Impact_obj", StringComparison.Ordinal))
                    return ((Component)view).transform;
            }

            Assert.Fail("The Rocket visual is not flying.");
            return null;
        }

        private static bool IsActive(object piece) =>
            ((IList)PieceType.GetProperty("ActivePieces", Any).GetValue(null)).Contains(piece);

        private static object FindUnlockedPiece()
        {
            foreach (object piece in (IList)PieceType.GetProperty("ActivePieces", Any).GetValue(null))
            {
                if (!(bool)PieceType.GetProperty("IsMovementLocked", Any).GetValue(piece))
                    return piece;
            }

            Assert.Fail("The level has no piece the Rocket can target.");
            return null;
        }

        /// <summary>The first draw of a material stalls its frame, so it must happen behind the loading screen.</summary>
        [UnityTest]
        public IEnumerator HammerFreezeAndFallEffects_AreDrawnOnceWhileTheLevelLoads()
        {
            PlayerPrefs.SetInt(LevelIndexKey, LockLevelIndex);
            GameType("GravityLevelRuntime").GetMethod("ResetCampaignState", Any).Invoke(null, null);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            yield return null;
            Camera.main.Render();

            Assert.That(ParticleCount(ActiveBoosterEffect("HammerBooster", "shardVfx")), Is.EqualTo(1));
            var fallTrail = (Component)UnityEngine.Object.FindObjectOfType(
                Type.GetType("GravityPuzzle.Presentation.VFX.FallTrailPresentation, Assembly-CSharp", true));
            Assert.That(fallTrail.GetComponent<Renderer>().isVisible, Is.True, "The fall trail is first drawn in the first fall.");
            object timer = SceneTimerBooster();
            string[] freezeEffects = { "timerImpactParticles", "impactShardLong", "impactShardDiamond", "impactShardChunk" };
            foreach (string field in freezeEffects)
            {
                var effect = (ParticleSystem)timer.GetType().GetField(field, Any).GetValue(timer);
                Assert.That(effect.particleCount, Is.EqualTo(1), $"{field} is first drawn when the freeze bursts.");
                Assert.That(effect.GetComponent<Renderer>().isVisible, Is.True, $"{field} was warmed up outside the camera view.");
            }
        }

        [UnityTest]
        public IEnumerator FirstCutEffects_AreDrawnOnceWhileTheLevelLoads_AndGoBackToTheirPools()
        {
            PlayerPrefs.SetInt(LevelIndexKey, LockLevelIndex);
            GameType("GravityLevelRuntime").GetMethod("ResetCampaignState", Any).Invoke(null, null);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));

            Type debrisType = Type.GetType("GravityPuzzle.Presentation.VFX.ShredderDebrisParticleSystem, Assembly-CSharp", true);
            Type glowType = Type.GetType("GravityPuzzle.Presentation.Views.ShredderContactGlowView, Assembly-CSharp", true);
            Type maskType = GameType("ShredderFeedMask");
            bool maskDrawn = false, glowDrawn = false, debrisDrawn = false;
            for (int frame = 0; frame < 5; frame++)
            {
                Camera.main.Render();
                maskDrawn |= IsAnyDrawn(maskType);
                glowDrawn |= IsAnyDrawn(glowType);
                debrisDrawn |= IsAnyDrawn(debrisType);
                yield return null;
            }

            Assert.That(maskDrawn, Is.True, "The feed mask is first drawn in the first cut.");
            Assert.That(glowDrawn, Is.True, "The contact glow is first drawn in the first cut.");
            Assert.That(debrisDrawn, Is.True, "The debris is first drawn in the first cut.");
            Assert.That(UnityEngine.Object.FindObjectOfType(maskType), Is.Null, "The warm-up kept the only feed mask.");
            Assert.That(UnityEngine.Object.FindObjectOfType(glowType), Is.Null, "The warm-up kept a contact glow.");
        }

        [UnityTest]
        public IEnumerator BombFragmentsAndWheelHighlight_AreDrawnOnceWhileABombLevelLoads()
        {
            PlayerPrefs.SetInt(LevelIndexKey, BombLevelIndex);
            GameType("GravityLevelRuntime").GetMethod("ResetCampaignState", Any).Invoke(null, null);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));

            Type glowType = Type.GetType("GravityPuzzle.Presentation.Views.ShredderContactGlowView, Assembly-CSharp", true);
            const string fragmentShader = "GravityPuzzle/Bomb Defuse Split Sprite";
            const string highlightShader = "GravityPuzzle/Shredder Wheel Highlight";
            var drawnShaders = new HashSet<string>();
            for (int frame = 0; frame < 5; frame++)
            {
                Camera.main.Render();
                foreach (UnityEngine.Object view in UnityEngine.Object.FindObjectsOfType(glowType))
                {
                    Renderer renderer = ((Component)view).GetComponent<Renderer>();
                    if (renderer.isVisible)
                        drawnShaders.Add(renderer.sharedMaterial.shader.name);
                }
                yield return null;
            }

            Assert.That(drawnShaders, Does.Contain(fragmentShader), "The bomb fragments are first drawn in the first bomb cut.");
            Assert.That(drawnShaders, Does.Contain(highlightShader), "The wheel light is first drawn when one piece is left.");
            foreach (UnityEngine.Object view in UnityEngine.Object.FindObjectsOfType(glowType, true))
            {
                Assert.That(((Component)view).GetComponent<Renderer>().sharedMaterial.shader.name,
                    Is.Not.EqualTo(fragmentShader).And.Not.EqualTo(highlightShader),
                    "A pooled contact glow kept a warm-up material.");
            }
        }

        private static bool IsAnyDrawn(Type viewType)
        {
            foreach (UnityEngine.Object view in UnityEngine.Object.FindObjectsOfType(viewType))
            {
                if (((Component)view).GetComponent<Renderer>().isVisible)
                    return true;
            }

            return false;
        }

        private static object SceneTimerBooster()
        {
            FieldInfo impact = GameType("TimerBooster").GetField("timerImpactParticles", Any);
            foreach (UnityEngine.Object timer in UnityEngine.Object.FindObjectsOfType(GameType("TimerBooster")))
            {
                if ((ParticleSystem)impact.GetValue(timer) != null)
                    return timer;
            }

            Assert.Fail("Scene1 has no Freeze Timer booster with impact particles.");
            return null;
        }

        [UnityTest]
        public IEnumerator RevealAreaOpening_PuffsDust()
        {
            yield return LoadLevel(RevealAreaLevelIndex);
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            object coordinator = BoardType.GetField("revealAreaCoordinator", Any).GetValue(board);
            var opening = (Delegate)coordinator.GetType().GetField("AreaUnlockStarted", Any).GetValue(coordinator);
            var presentations = (IDictionary)BoardType.GetField("revealPresentations", Any).GetValue(board);
            foreach (string areaId in presentations.Keys)
            {
                Type eventType = opening.Method.GetParameters()[0].ParameterType;
                opening.DynamicInvoke(Activator.CreateInstance(eventType, areaId, Enum.ToObject(eventType.GetProperty("Kind").PropertyType, 0)));
                break;
            }

            Assert.That(ParticleCount("Landing Dust"), Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator LastPieceInvite_BreathesThenFades_AndCoinCounterRollsToTarget()
        {
            yield return LoadLevel(LockLevelIndex);
            object shredder = ShredderType.GetProperty("Instance", Any).GetValue(null);
            Call(shredder, "SetFinalPieceInvite", true);
            var wheels = (IList)GameType("ShredderWheel").GetProperty("ActiveWheels", Any).GetValue(null);
            Assert.That(wheels.Count, Is.GreaterThan(0));
            var wheel = ((Component)wheels[0]).GetComponentInChildren<SpriteRenderer>();
            int highlight = Shader.PropertyToID("_ShredderWheelHighlight");

            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            Assert.That(Call(board, "TryPresentCoinSpend", 100, 60), Is.True);
            yield return Wait(.5f);
            Assert.That(wheel.sharedMaterial.name, Is.EqualTo("ShredderWheelHighlight"));
            Assert.That(Shader.GetGlobalVector(highlight).w, Is.GreaterThan(.05f), "The wheels are not lit.");
            object coins = BoardType.GetField("winCoinRewardPresentation", Any).GetValue(board);
            object text = coins.GetType().GetField("hudAmountText", Any).GetValue(coins);
            Assert.That(text.GetType().GetProperty("text").GetValue(text), Is.EqualTo("60"));

            Call(shredder, "SetFinalPieceInvite", false);
            yield return Wait(.5f);
            Assert.That(wheel.sharedMaterial.name, Is.Not.EqualTo("ShredderWheelHighlight"), "The wheels kept the highlight.");
        }

        [UnityTest]
        public IEnumerator TimeExpiry_StopsTheWheels_AndContinuingRollsTheAddedTimeIn()
        {
            yield return LoadLevel(LockLevelIndex);
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            object timerUi = GameType("LevelTimerUI").GetProperty("Active", Any).GetValue(null);
            var wheel = (Component)((IList)GameType("ShredderWheel").GetProperty("ActiveWheels", Any).GetValue(null))[0];
            var continuePanel = (GameObject)timerUi.GetType().GetField("keepOnPlayingPanel", Any).GetValue(timerUi);
            FieldInfo wheelSpeed = wheel.GetType().GetField("currentSpeed", Any);

            Call(board, "FailLevel", true, .9f);
            yield return Wait(.3f);
            Assert.That(continuePanel.activeSelf, Is.False, "The continue panel did not wait.");
            yield return Wait(1f);
            Assert.That(wheelSpeed.GetValue(wheel), Is.EqualTo(0f));
            Assert.That(continuePanel.activeSelf, Is.True);

            BoardType.GetProperty("TimeRemaining", Any).SetValue(board, 0f);
            Call(timerUi, "OnLiveAddsClicked");
            object addedTime = timerUi.GetType().GetField("addedTime", Any).GetValue(timerUi);
            PropertyInfo notShown = addedTime.GetType().GetProperty("SecondsNotShown");
            Assert.That(notShown.GetValue(addedTime), Is.GreaterThan(0f));
            Assert.That(continuePanel.activeSelf, Is.True, "The panel vanished without its exit.");
            yield return Wait(2f);
            Assert.That(continuePanel.activeSelf, Is.False);
            Assert.That(continuePanel.transform.GetChild(0).localScale.x, Is.GreaterThan(.1f), "The closed panel stayed shrunk.");
            Assert.That(notShown.GetValue(addedTime), Is.EqualTo(0f));
            Assert.That(wheelSpeed.GetValue(wheel), Is.GreaterThan(0f), "The wheels did not start again.");
        }

        [UnityTest]
        public IEnumerator RetryPanel_ShrinksAway_AndReopeningWhileClosingKeepsItOpen()
        {
            yield return LoadLevel(LockLevelIndex);
            object timerUi = GameType("LevelTimerUI").GetProperty("Active", Any).GetValue(null);
            var panel = (GameObject)timerUi.GetType().GetField("retryConfirmationPanel", Any).GetValue(timerUi);
            Call(timerUi, "OpenRetryConfirmation");
            yield return Wait(.4f);
            Call(timerUi, "CloseRetryConfirmation");
            Assert.That(panel.activeSelf, Is.True, "The panel vanished without its exit.");
            Call(timerUi, "OpenRetryConfirmation");
            yield return Wait(.5f);
            Assert.That(panel.activeSelf, Is.True);
            Call(timerUi, "CloseRetryConfirmation");
            yield return Wait(.5f);
            Assert.That(panel.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator BombFailure_NamesTheBomb_AndTellsHowCloseThePlayerWas()
        {
            yield return LoadLevel(LockLevelIndex);
            object board = BoardType.GetProperty("Active", Any).GetValue(null);
            object timerUi = GameType("LevelTimerUI").GetProperty("Active", Any).GetValue(null);
            object progress = GameType("LevelProgressManager").GetProperty("Instance", Any).GetValue(null);
            float total = Convert.ToSingle(progress.GetType().GetProperty("TotalBlockUnits").GetValue(progress));
            progress.GetType().GetField("currentShreddedUnits", Any).SetValue(progress, total * .505f);

            Call(board, "FailLevel", false, 0f);
            yield return Wait(.6f);
            var panel = (GameObject)timerUi.GetType().GetField("failPopupPanel", Any).GetValue(timerUi);
            Assert.That(panel.activeSelf, Is.True);
            Assert.That(PanelText(panel, "Time'sUp_txt"), Is.EqualTo("Boom!"));
            Assert.That(PanelText(panel, "LevelFailText"), Does.Contain("50% completed"));
        }

        private static string PanelText(GameObject panel, string childName)
        {
            Component text = panel.transform.Find(childName).GetComponent("TextMeshProUGUI");
            return (string)text.GetType().GetProperty("text").GetValue(text);
        }

        private static IEnumerator LoadLevel(int levelIndex)
        {
            PlayerPrefs.SetInt(LevelIndexKey, levelIndex);
            GameType("GravityLevelRuntime").GetMethod("ResetCampaignState", Any).Invoke(null, null);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Wait(3f);
        }

        private static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
                yield return null;
        }

        private static Type GameType(string name)
        {
            return Type.GetType($"GravityPuzzle.{name}, Assembly-CSharp", true);
        }

        private static object Call(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method, Any).Invoke(target, arguments);
        }

        private static object ActiveBoosterEffect(string boosterName, string effectField)
        {
            UnityEngine.Object booster = UnityEngine.Object.FindObjectOfType(GameType(boosterName));
            Assert.That(booster != null, Is.True, $"The level has no active {boosterName}.");
            object effect = booster.GetType().GetField(effectField, Any).GetValue(booster);
            Assert.That(effect, Is.Not.Null, $"{boosterName} did not prewarm {effectField}.");
            return effect;
        }

        private static object FindPiece(string stateProperty)
        {
            foreach (object piece in (IList)PieceType.GetProperty("ActivePieces", Any).GetValue(null))
            {
                if ((bool)PieceType.GetProperty(stateProperty, Any).GetValue(piece) &&
                    !(bool)PieceType.GetProperty("IsFrozen", Any).GetValue(piece))
                    return piece;
            }

            Assert.Fail($"The level has no piece with {stateProperty}.");
            return null;
        }

        // Every booster button prewarms its own effect under the same name, so
        // count on the effect that was triggered instead of finding it by name.
        private static int ParticleCount(object boosterEffect)
        {
            return ((ParticleSystem)boosterEffect.GetType().GetField("effect", Any).GetValue(boosterEffect)).particleCount;
        }

        private static int ParticleCount(string objectName)
        {
            GameObject effect = GameObject.Find(objectName);
            Assert.That(effect, Is.Not.Null, $"'{objectName}' was not prewarmed.");
            return effect.GetComponent<ParticleSystem>().particleCount;
        }
    }
}
#endif
