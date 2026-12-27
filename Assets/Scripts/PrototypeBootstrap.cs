using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Core.Simulation;
using GravityPuzzle.Core.StateMachine;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Input;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Gameplay.Pieces;
using GravityPuzzle.Gameplay.Reveal;
using GravityPuzzle.Gameplay.Shredder;
using GravityPuzzle.Gameplay.Tutorial;
using GravityPuzzle.Infrastructure.Services;
using GravityPuzzle.Presentation.Views;
using GravityPuzzle.Presentation.VFX;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityPuzzle
{
    /// <summary>
    /// Builds our first playable test board when Play starts.
    /// Keeping this in code makes the prototype quick to reset and iterate on.
    /// </summary>
    public static class PrototypeBootstrap
    {
        internal const float ColliderCornerRadius = .025f;
        private static Sprite squareSprite;
        private static Sprite circleSprite;
        private static Camera sceneCamera;
        private static bool sceneStartupHandled;
        private static readonly List<Collider2D> authoredObstacleColliders = new List<Collider2D>();
        // This material gives casts/contact resolution a stable, non-bouncy surface.
        private static PhysicsMaterial2D puzzleContactMaterial;

        /// <summary>
        /// The authored gameplay camera supplied by the scene composition root.
        /// Runtime systems consume this cached reference instead of performing
        /// independent Camera.main lookups.
        /// </summary>
        internal static Camera SceneCamera => sceneCamera;

        /// <summary>
        /// Invoked by the scene composition root after inspector-provided configs and pools are ready.
        /// The caller may let a frame pass after each step.
        /// </summary>
        internal static IEnumerator StartForActiveScene()
        {
            if (sceneStartupHandled)
                yield break;

            sceneStartupHandled = true;

            SplashScreenController cover = SplashScreenController.Instance;
            GravityLevelDefinition authoredLevel = GravityLevelRuntime.FindLevelToPlay();
            if (authoredLevel != null)
            {
                GravityLevelRuntime.ConsumePreviewLaunchRequest();
                PrototypeBoard board = PrototypeBoard.Active;
                bool waitsForCover = board != null && cover != null && cover.IsCovering;
                if (waitsForCover)
                    board.HoldLevelEntranceForCover();
                IEnumerator build = GravityLevelRuntime.Build(authoredLevel);
                while (build.MoveNext())
                    yield return null;
                ConfigurePuzzleColliders();
                if (board != null)
                    board.WarmUpWinPresentation();
                if (cover != null)
                    cover.NotifyLevelReady(waitsForCover ? board.ReleaseLevelEntranceFromCover : (System.Action)null);
                yield break;
            }

            Debug.LogError("[Bootstrap] No authored level was resolved. Assign a populated Level Sequence to Runtime Piece Factory Bootstrap.");
            if (cover != null)
                cover.NotifyLevelReady();
        }

        public static void EnforcePortraitOrientation()
        {
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.orientation = ScreenOrientation.Portrait;
        }

        internal static void ConfigureSceneCamera(Camera camera)
        {
            EnforcePortraitOrientation();
            sceneCamera = camera;
            sceneStartupHandled = false;
            authoredObstacleColliders.Clear();
        }

        internal static void StartAuthoredLevel(GravityLevelDefinition level)
        {
            IEnumerator build = GravityLevelRuntime.Build(level);
            while (build.MoveNext())
            {
            }

            ConfigurePuzzleColliders();
        }

        private static void ConfigurePuzzleColliders()
        {
            EnsurePhysicsMaterials();
            EnsurePuzzleObstacleCollisionLayers();
            Physics2D.velocityIterations = Mathf.Max(Physics2D.velocityIterations, 10);
            Physics2D.positionIterations = Mathf.Max(Physics2D.positionIterations, 10);

            ApplyPieceMaterials();
            ApplyObstacleMaterials();
        }

        private static void EnsurePhysicsMaterials()
        {
            if (puzzleContactMaterial == null)
            {
                puzzleContactMaterial = new PhysicsMaterial2D("Puzzle Contact")
                {
                    friction = .4f,
                    bounciness = 0f
                };
            }
        }

        private static void EnsurePuzzleObstacleCollisionLayers()
        {
            int pieceLayer = LayerMask.NameToLayer("PuzzlePiece");
            int obstacleLayer = LayerMask.NameToLayer("Obstacle");

            // Projects without named custom layers keep Unity's Default layer; make
            // that pair explicit as well so a stale matrix cannot disable contacts.
            if (pieceLayer < 0 || obstacleLayer < 0)
            {
                Physics2D.IgnoreLayerCollision(0, 0, false);
                return;
            }

            Physics2D.IgnoreLayerCollision(pieceLayer, obstacleLayer, false);
            IReadOnlyList<PuzzlePiece> activePieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < activePieces.Count; index++)
            {
                PuzzlePiece piece = activePieces[index];
                if (piece == null)
                    continue;

                SetLayerRecursively(piece.gameObject, pieceLayer);
            }

            for (int index = 0; index < authoredObstacleColliders.Count; index++)
            {
                Collider2D collider = authoredObstacleColliders[index];
                if (collider != null)
                    SetLayerRecursively(collider.gameObject, obstacleLayer);
            }
        }

        private static void ApplyPieceMaterials()
        {
            IReadOnlyList<PuzzlePiece> activePieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < activePieces.Count; index++)
            {
                PuzzlePiece piece = activePieces[index];
                if (piece != null)
                    ApplyPieceMaterial(piece, puzzleContactMaterial);
            }
        }

        private static void ApplyObstacleMaterials()
        {
            for (int index = 0; index < authoredObstacleColliders.Count; index++)
            {
                Collider2D collider = authoredObstacleColliders[index];
                if (collider != null)
                    collider.sharedMaterial = puzzleContactMaterial;
            }
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            target.layer = layer;
            foreach (Transform child in target.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        private static void ApplyPieceMaterial(PuzzlePiece piece, PhysicsMaterial2D material)
        {
            foreach (Collider2D pieceCollider in piece.GetComponentsInChildren<Collider2D>())
                pieceCollider.sharedMaterial = material;
        }

        internal static void ConfigureCamera()
        {
            ConfigureCamera(5.4f, new Color(.06f, .07f, .14f), 0f);
        }

        internal static void ConfigureCamera(
            float orthographicSize,
            Color backgroundColor,
            float cameraVerticalPosition)
        {
            if (sceneCamera == null)
            {
                Debug.LogError("[Bootstrap] No gameplay camera was supplied by RuntimePieceFactoryBootstrap.");
                return;
            }

            sceneCamera.orthographic = true;
            sceneCamera.orthographicSize = orthographicSize;
            sceneCamera.transform.position = new Vector3(0f, cameraVerticalPosition, -10f);
            sceneCamera.backgroundColor = backgroundColor;
        }

        internal static void CreateStaticBlock(
            string blockName,
            Vector2 position,
            Vector2 size,
            Color color,
            bool roundCorners = true,
            Material presentationMaterial = null,
            Sprite presentationSprite = null,
            bool renderVisual = true)
        {
            GameObject block = CreateVisualBlock(
                blockName,
                position,
                size,
                color,
                presentationMaterial,
                0,
                presentationSprite,
                presentationSprite != null,
                renderVisual);
            BoxCollider2D collider = block.AddComponent<BoxCollider2D>();
            if (roundCorners)
                RoundColliderCorners(collider, size);
            authoredObstacleColliders.Add(collider);
        }

        internal static void CreateStaticCircle(string obstacleName, Vector2 position, float radius, Color color)
        {
            GameObject obstacle = new GameObject(obstacleName);
            obstacle.transform.position = position;
            obstacle.transform.localScale = Vector3.one * (radius * 2f);

            SpriteRenderer renderer = obstacle.AddComponent<SpriteRenderer>();
            renderer.sprite = GetCircleSprite();
            renderer.color = color;

            CircleCollider2D collider = obstacle.AddComponent<CircleCollider2D>();
            authoredObstacleColliders.Add(collider);
        }

        internal static void RoundColliderCorners(BoxCollider2D collider, Vector2 size)
        {
            // Two perfectly sharp Box2D corners can interlock when a dragged
            // piece reaches the end of an obstacle. This sub-pixel rounding is
            // visually imperceptible but lets the contact normal turn smoothly.
            collider.edgeRadius = Mathf.Min(
                ColliderCornerRadius,
                Mathf.Min(size.x, size.y) * .25f);
        }

        internal static void RegisterAuthoredObstacleCollider(Collider2D collider)
        {
            if (collider != null && !authoredObstacleColliders.Contains(collider))
                authoredObstacleColliders.Add(collider);
        }

        internal static GameObject CreateVisualBlock(
            string blockName,
            Vector2 position,
            Vector2 size,
            Color color,
            Material presentationMaterial = null,
            int sortingOrder = 0,
            Sprite presentationSprite = null,
            bool fitSpriteToSize = false,
            bool renderVisual = true,
            bool sliceSpriteToSize = false,
            bool flipX = false,
            bool flipY = false)
        {
            GameObject block = new GameObject(blockName);
            block.transform.position = position;
            block.transform.localScale = new Vector3(size.x, size.y, 1f);

            SpriteRenderer renderer = block.AddComponent<SpriteRenderer>();
            renderer.sprite = presentationSprite != null ? presentationSprite : GetSquareSprite();
            renderer.color = color;
            renderer.sharedMaterial = presentationMaterial;
            renderer.sortingOrder = sortingOrder;
            renderer.enabled = renderVisual;
            renderer.flipX = flipX;
            renderer.flipY = flipY;

            if (sliceSpriteToSize && presentationSprite != null)
            {
                // Preserve authored corners while allowing arbitrary solid
                // obstacle rectangles. Sprite border data owns the fixed
                // edge thickness; only the centre region stretches.
                block.transform.localScale = Vector3.one;
                renderer.drawMode = SpriteDrawMode.Sliced;
                renderer.size = size;
            }
            else if (fitSpriteToSize && presentationSprite != null)
            {
                Vector2 spriteSize = presentationSprite.bounds.size;
                if (spriteSize.x > 0f && spriteSize.y > 0f)
                {
                    block.transform.localScale = new Vector3(
                        size.x / spriteSize.x,
                        size.y / spriteSize.y,
                        1f);
                }
            }

            return block;
        }

        internal static Sprite GetSquareSprite()
        {
            if (squareSprite != null)
                return squareSprite;

            Texture2D texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            squareSprite = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 1f);
            KeepGeneratedSpriteLoaded(squareSprite);
            return squareSprite;
        }

        internal static Sprite GetCircleSprite()
        {
            if (circleSprite != null)
                return circleSprite;

            const int textureSize = 64;
            Texture2D texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;

            Vector2 centre = Vector2.one * ((textureSize - 1) * .5f);
            float radius = textureSize * .48f;

            for (int y = 0; y < textureSize; y++)
            {
                for (int x = 0; x < textureSize; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), centre);
                    float alpha = Mathf.Clamp01(radius - distance + 1f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            circleSprite = Sprite.Create(
                texture,
                new Rect(0, 0, textureSize, textureSize),
                new Vector2(.5f, .5f),
                textureSize);
            KeepGeneratedSpriteLoaded(circleSprite);
            return circleSprite;
        }

        // These process-wide generated sprites are cached statically and are
        // referenced by pooled UI Images. Scene loads run UnloadUnusedAssets,
        // which would otherwise destroy them while an Image still points at
        // them (MissingReferenceException on Image.m_Sprite).
        private static void KeepGeneratedSpriteLoaded(Sprite sprite)
        {
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            sprite.texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }
    }

    /// <summary>
    /// Lightweight responsive home screen. It intentionally uses generated UI
    /// textures so the prototype has no external asset or Canvas dependency.
    /// </summary>
    public sealed class GravityMainMenu : MonoBehaviour
    {
        private GravityLevelDefinition level;
        private int levelNumber;
        private bool settingsOpen;
        private bool soundEnabled = true;
        private bool hapticsEnabled = true;
        private bool startingLevel;

        private Texture2D backgroundTexture;
        private Texture2D cardTexture;
        private Texture2D pillTexture;
        private Texture2D greenButtonTexture;
        private Texture2D greenButtonHoverTexture;
        private Texture2D purpleButtonTexture;
        private Texture2D profileTexture;
        private GUIStyle titleStyle;
        private GUIStyle subtitleStyle;
        private GUIStyle pillStyle;
        private GUIStyle levelButtonStyle;
        private GUIStyle settingsButtonStyle;
        private GUIStyle cardStyle;
        private GUIStyle profileLabelStyle;

        public void Initialize(GravityLevelDefinition levelToPlay, int nextLevelNumber)
        {
            level = levelToPlay;
            levelNumber = Mathf.Max(1, nextLevelNumber);
        }

        private void OnGUI()
        {
            if (level == null || startingLevel)
                return;

            EnsureStyles();
            float scale = Mathf.Clamp(
                Mathf.Min(Screen.width / 390f, Screen.height / 844f),
                .65f,
                1.6f);
            UpdateFontSizes(scale);

            Rect safe = Screen.safeArea;
            float safeTop = Screen.height - safe.yMax;
            float margin = 16f * scale;
            float top = safeTop + margin;

            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), backgroundTexture);

            float profileSize = 64f * scale;
            Rect profileRect = new Rect(safe.xMin + margin, top, profileSize, profileSize);
            GUI.DrawTexture(profileRect, profileTexture, ScaleMode.ScaleToFit, true);
            GUI.Label(
                new Rect(profileRect.x - 6f * scale, profileRect.yMax + 2f * scale,
                    profileRect.width + 12f * scale, 20f * scale),
                "PLAYER",
                profileLabelStyle);

            float pillHeight = 42f * scale;
            float firstPillX = profileRect.xMax + 12f * scale;
            GUI.Box(new Rect(firstPillX, top + 4f * scale, 100f * scale, pillHeight), "HP  5 / 5", pillStyle);
            GUI.Box(new Rect(firstPillX + 108f * scale, top + 4f * scale, 112f * scale, pillHeight), "GOLD  1000", pillStyle);

            Rect settingsRect = new Rect(
                safe.xMax - margin - 48f * scale,
                top,
                48f * scale,
                48f * scale);
            if (GUI.Button(settingsRect, "SET", settingsButtonStyle))
                settingsOpen = !settingsOpen;

            float cardWidth = Mathf.Min(330f * scale, Screen.width - margin * 2f);
            float cardHeight = 360f * scale;
            Rect card = new Rect(
                (Screen.width - cardWidth) * .5f,
                Mathf.Max(top + 110f * scale, Screen.height * .24f),
                cardWidth,
                cardHeight);
            GUI.Box(card, GUIContent.none, cardStyle);

            GUI.Label(
                new Rect(card.x + 20f * scale, card.y + 34f * scale,
                    card.width - 40f * scale, 100f * scale),
                "GRAVITY\nPUZZLE",
                titleStyle);
            GUI.Label(
                new Rect(card.x + 28f * scale, card.y + 142f * scale,
                    card.width - 56f * scale, 54f * scale),
                "Move the pieces, escape the map,\nand clear every puzzle.",
                subtitleStyle);

            // Keep the primary action large and centred in the usable screen,
            // independent of the decorative card's position or phone aspect.
            float safeCentreY = safeTop + safe.height * .5f;
            float levelButtonWidth = Mathf.Min(310f * scale, safe.width - margin * 2f);
            float levelButtonHeight = 96f * scale;
            Rect levelButton = new Rect(
                safe.center.x - levelButtonWidth * .5f,
                safeCentreY - levelButtonHeight * .5f,
                levelButtonWidth,
                levelButtonHeight);
            if (GUI.Button(levelButton, $"LEVEL {levelNumber}", levelButtonStyle))
                StartLevel();

            if (settingsOpen)
                DrawSettingsPanel(settingsRect, scale, safe);
        }

        private void DrawSettingsPanel(Rect settingsButton, float scale, Rect safe)
        {
            float width = 190f * scale;
            Rect panel = new Rect(
                Mathf.Max(safe.xMin + 8f * scale, settingsButton.xMax - width),
                settingsButton.yMax + 10f * scale,
                width,
                154f * scale);
            GUI.Box(panel, "SETTINGS", cardStyle);

            Rect soundButton = new Rect(
                panel.x + 18f * scale,
                panel.y + 46f * scale,
                panel.width - 36f * scale,
                40f * scale);
            if (GUI.Button(soundButton, $"SOUND: {(soundEnabled ? "ON" : "OFF")}", settingsButtonStyle))
                soundEnabled = !soundEnabled;

            Rect hapticsButton = new Rect(
                soundButton.x,
                soundButton.yMax + 10f * scale,
                soundButton.width,
                soundButton.height);
            if (GUI.Button(hapticsButton, $"HAPTICS: {(hapticsEnabled ? "ON" : "OFF")}", settingsButtonStyle))
                hapticsEnabled = !hapticsEnabled;
        }

        private void StartLevel()
        {
            if (startingLevel)
                return;

            startingLevel = true;
            PrototypeBootstrap.StartAuthoredLevel(level);
            // The legacy IMGUI menu is scene-owned. Disable it after selection so
            // the authored level can take over without a runtime Destroy call.
            gameObject.SetActive(false);
        }

        private void EnsureStyles()
        {
            if (backgroundTexture != null)
                return;

            backgroundTexture = CreateSolidTexture(new Color(.075f, .035f, .16f));
            cardTexture = CreateRoundedTexture(64, 15, new Color(.14f, .075f, .27f, .98f));
            pillTexture = CreateRoundedTexture(64, 22, new Color(.24f, .12f, .39f, .98f));
            greenButtonTexture = CreateRoundedTexture(64, 18, new Color(.16f, .78f, .28f));
            greenButtonHoverTexture = CreateRoundedTexture(64, 18, new Color(.24f, .92f, .38f));
            purpleButtonTexture = CreateRoundedTexture(64, 18, new Color(.37f, .12f, .68f));
            profileTexture = CreateProfileTexture(96);

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            titleStyle.normal.textColor = Color.white;

            subtitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            subtitleStyle.normal.textColor = new Color(.86f, .79f, 1f);

            pillStyle = CreateTexturedStyle(pillTexture, TextAnchor.MiddleCenter);
            levelButtonStyle = CreateTexturedStyle(greenButtonTexture, TextAnchor.MiddleCenter);
            levelButtonStyle.hover.background = greenButtonHoverTexture;
            levelButtonStyle.active.background = greenButtonHoverTexture;
            settingsButtonStyle = CreateTexturedStyle(purpleButtonTexture, TextAnchor.MiddleCenter);
            cardStyle = CreateTexturedStyle(cardTexture, TextAnchor.UpperCenter);
            cardStyle.padding = new RectOffset(12, 12, 13, 10);
            profileLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            profileLabelStyle.normal.textColor = new Color(1f, .82f, .2f);
        }

        private void UpdateFontSizes(float scale)
        {
            titleStyle.fontSize = Mathf.RoundToInt(34f * scale);
            subtitleStyle.fontSize = Mathf.RoundToInt(15f * scale);
            pillStyle.fontSize = Mathf.RoundToInt(14f * scale);
            levelButtonStyle.fontSize = Mathf.RoundToInt(30f * scale);
            settingsButtonStyle.fontSize = Mathf.RoundToInt(12f * scale);
            cardStyle.fontSize = Mathf.RoundToInt(17f * scale);
            profileLabelStyle.fontSize = Mathf.RoundToInt(11f * scale);
        }

        private static GUIStyle CreateTexturedStyle(Texture2D texture, TextAnchor alignment)
        {
            GUIStyle style = new GUIStyle(GUI.skin.button)
            {
                alignment = alignment,
                fontStyle = FontStyle.Bold,
                border = new RectOffset(18, 18, 18, 18)
            };
            style.normal.background = texture;
            style.hover.background = texture;
            style.active.background = texture;
            style.normal.textColor = Color.white;
            style.hover.textColor = Color.white;
            style.active.textColor = Color.white;
            return style;
        }

        private static Texture2D CreateSolidTexture(Color color)
        {
            Texture2D texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            texture.hideFlags = HideFlags.DontSave;
            return texture;
        }

        private static Texture2D CreateRoundedTexture(int size, int radius, Color color)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nearestX = Mathf.Clamp(x, radius, size - 1 - radius);
                float nearestY = Mathf.Clamp(y, radius, size - 1 - radius);
                float distance = Vector2.Distance(new Vector2(x, y), new Vector2(nearestX, nearestY));
                Color pixel = color;
                pixel.a *= Mathf.Clamp01(radius - distance + 1f);
                texture.SetPixel(x, y, pixel);
            }

            texture.Apply();
            texture.hideFlags = HideFlags.DontSave;
            return texture;
        }

        private static Texture2D CreateProfileTexture(int size)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            Vector2 centre = Vector2.one * ((size - 1) * .5f);
            float outerRadius = size * .48f;
            float faceRadius = size * .39f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 point = new Vector2(x, y);
                float distance = Vector2.Distance(point, centre);
                Color pixel = Color.clear;
                if (distance <= outerRadius)
                    pixel = distance > faceRadius
                        ? new Color(1f, .72f, .12f)
                        : new Color(.18f, .78f, .63f);

                float eyeY = centre.y + size * .08f;
                bool leftEye = Vector2.Distance(point, new Vector2(centre.x - size * .13f, eyeY)) < size * .045f;
                bool rightEye = Vector2.Distance(point, new Vector2(centre.x + size * .13f, eyeY)) < size * .045f;
                bool smile = y < centre.y - size * .08f && y > centre.y - size * .14f &&
                             Mathf.Abs(x - centre.x) < size * .14f;
                if (distance <= faceRadius && (leftEye || rightEye || smile))
                    pixel = new Color(.08f, .05f, .16f);

                texture.SetPixel(x, y, pixel);
            }

            texture.Apply();
            texture.hideFlags = HideFlags.DontSave;
            return texture;
        }
    }

    /// <summary>
    /// Removes pieces that fall through the open bottom and detects the win state.
    /// </summary>
    public sealed class PrototypeBoard : MonoBehaviour, IBoardRuleQueries
    {
        public static PrototypeBoard Active { get; private set; }

        private const float NextLevelDelay = 1.25f;
        private float finalShredderGraceSeconds = 1f;
        private float removalHeight = -5.5f;
        private bool finalShredderOutcomeLocked;
        private bool logicalWinLocked;
        private bool boardCleared;
        private bool winPanelRevealPending;
        private float winPanelRevealDeadline;
        private float winPanelEarliestReveal;
        private RectTransform nextLevelButtonRect;
        private Vector2 nextLevelButtonDefaultAnchoredPos;
        private bool hasNextLevelButtonDefaultAnchoredPos;
        private bool boardFailed;
        private float failResultRevealTime;
        private IBombExplosionPresentation bombExplosionPresentation;
        private float bombElapsedSeconds;
        public float BombElapsedSeconds => bombElapsedSeconds;
        private bool sequentialLevelsEnabled = true;
        private bool awaitingBoosterRewardDismissal;
        private BoosterRewardConfig pendingBoosterRewardConfig;
        private BoosterFirstUseTutorialCoordinator boosterFirstUseTutorial;
        private int timerExpiryContinueCount;
        private readonly HashSet<object> timerPauseOwners = new HashSet<object>();
        // The level's pieces are created over several frames; until all stand, the board must
        // not read the missing ones as cleared.
        private bool areLevelPiecesMissing;
        // The pause owners that stop nothing but the clocks.
        private readonly HashSet<object> timerFreezeOwners = new HashSet<object>();
        private readonly HashSet<object> idleHintPauseOwners = new HashSet<object>();
        private readonly IdleHintCoordinator idleHintCoordinator = new IdleHintCoordinator();
        private readonly Dictionary<string, IRevealAreaPresentation> revealPresentations =
            new Dictionary<string, IRevealAreaPresentation>();
        // Board-owned runtime state for combined-piece edges. The serialized
        // level only provides joints; movement groups are derived here.
        private readonly PieceJointGraph pieceJointGraph = new PieceJointGraph();
        private readonly KeyLockCoordinator keyLockCoordinator =
            new KeyLockCoordinator(PuzzleDragController.WakeUpGravity);
        private readonly RopeScissorCoordinator ropeScissorCoordinator =
            new RopeScissorCoordinator(PuzzleDragController.WakeUpGravity);
        private readonly FrozenShredderCoordinator frozenShredderCoordinator =
            new FrozenShredderCoordinator(PuzzleDragController.WakeUpGravity);
        private ExitedFootprintReservations exitedFootprints;
        private readonly List<DetachedJointPartner> detachedJointPartners = new List<DetachedJointPartner>(4);
        private readonly List<int> followerIds = new List<int>(8);
        private readonly List<int> jointGroupMemberIds = new List<int>();
        private readonly List<PieceModel> jointGroupModels = new List<PieceModel>();
        private readonly List<GridCoordinate> jointGroupTargetAnchors = new List<GridCoordinate>();
        private GravityResolver gravityResolver;
        private BoardSimulationResolver boardSimulationResolver;
        private MapExitResolver followerQuery;
        private DragMoveResolver dragMoveResolver;
        private ReleaseSnapResolver releaseSnapResolver;
        private readonly List<PieceState> preReleaseStates = new List<PieceState>(8);
        private readonly List<PuzzlePiece> jointGroupPieceBuffer = new List<PuzzlePiece>();
        private readonly List<PieceJointGraph.Joint> jointBuffer = new List<PieceJointGraph.Joint>();
        private readonly List<PieceJointGraph.Joint> hammerJointReplacements = new List<PieceJointGraph.Joint>();
        private readonly List<int> hammerRemovedJointIds = new List<int>();
        private readonly Dictionary<int, PuzzlePiece> activePiecesById = new Dictionary<int, PuzzlePiece>(64);
        private readonly List<PieceModel> hammerSingleModelBuffer = new List<PieceModel>(1);
        private readonly List<int> shredderSupportVisitIds = new List<int>(32);
        private int jointBlockSize = GravityGridMetrics.FineCellsPerGridCell;
        // Authored joints whose endpoints are reveal content. They are
        // resolved when that content rents its runtime roots, never earlier.
        private GravityLevelDefinition jointLevel;
        private readonly Dictionary<string, int> revealBatchIndexByPieceId = new Dictionary<string, int>();
        private RevealAreaCoordinator revealAreaCoordinator;
        private readonly HiddenPieceReserve hiddenPieceReserve = new HiddenPieceReserve();
        private readonly StateMachine<GameState> gameStateMachine = new StateMachine<GameState>(
            GameState.Initialize,
            GameStateTransitionRules.Create());
        private bool entranceInputLockActive;
        private float entranceUnlockTime;
        private readonly List<PuzzlePiece> entrancePiecesBuffer = new List<PuzzlePiece>(64);
        private readonly Dictionary<int, GridCoordinate> entranceSortKeyByPieceId = new Dictionary<int, GridCoordinate>(64);
        private readonly Dictionary<int, float> entranceDelayByPieceId = new Dictionary<int, float>(64);
        private System.Comparison<PuzzlePiece> cachedEntranceSortComparison;
        private Sequence levelEntranceSoundSequence;
        private TweenConfig deferredEntranceTweenConfig;
        private bool entranceHeldByCover;
        private bool tutorialResumeAfterEntrance;
        private TweenCallback cachedLevelEntranceFadeComplete;
        private TweenConfig cachedEntranceTweenConfig;

        public static event System.Action OnLevelCleared;
        public event System.Action<GameState, GameState> GameStateChanged;
        public event System.Action<bool> EntranceInputLockChanged;
        public event System.Action<int, PieceState, PieceState> PieceStateChanged;
        public event System.Action<int> BlockShredded;
        public event System.Action BoardOccupancyChanged;
        /// <summary>A Box or Elevator starts opening; carries its world rectangle.</summary>
        public event System.Action<Rect> RevealAreaOpening;
        public event System.Action LevelCleared;
        public event System.Action LevelFailed;

        [Header("Win UI Scene Configuration")]
        [Tooltip("If set, this scene will be loaded when the level is cleared instead of the default auto-reload behavior.")]
        public string winSceneName = "";

        [Tooltip("Canvas altında bulunan, level tamamlandığında gösterilecek win paneli.")]
        [SerializeField] private GameObject winPanel;

        [Tooltip("Win Panel içindeki, sonraki leveli yükleyecek buton.")]
        [SerializeField] private UnityEngine.UI.Button nextLevelButton;

        [Tooltip("Win Panel içindeki x2 reklam ödül butonu. Boş bırakılırsa winPanel altında 'x2_add_btn' olarak bulunur.")]
        [SerializeField] private GameObject winPanelX2Button;

        [Tooltip("Next Level Button içindeki, sıradaki level numarasını gösteren TMP metni.")]
        [SerializeField] private TMP_Text nextLevelButtonLabel;

        [Tooltip("Win Panel içindeki, tamamlanan levelin coin ödülünü gösteren TMP metni.")]
        [SerializeField] private TMP_Text winPanelCoinAmountText;

        [Tooltip("Win Panel içindeki, tamamlanan campaign levelini gösteren TMP metni.")]
        [SerializeField] private TMP_Text completedLevelText;

        [Tooltip("Claim'e basınca coin'lerin HUD'a uçma sunumu. Boşsa ödül yine bakiyeye eklenir.")]
        [SerializeField] private WinCoinRewardPresentation winCoinRewardPresentation;

        [Tooltip("Yeni kazanma akışı. Boşsa veya UiFlowConfig'de kapalıysa yukarıdaki Win Panel kullanılır.")]
        [SerializeField] private WinFlowController winFlow;
        private IPlayerMetaService playerMeta;
        private IPlayerLivesService playerLives;
        private bool isAttemptFree;
        private bool isAttemptLost;
        private IRewardedAdService rewardedAds;
        private LevelRewardReceipt levelRewardReceipt;

        [Header("Win Audio")]
        [Tooltip("Audio clip played when the win panel opens (e.g. Level Up Fanfare).")]
        [SerializeField] private AudioClip winFanfareAudioClip;
        [SerializeField] private AudioSource winAudioSource;

        [Header("Level Entrance Audio")]
        [Tooltip("Dedicated AudioSource used to play the level-entrance block placement sound.")]
        [SerializeField] private AudioSource levelEntranceAudioSource;
        [Tooltip("Audio clip looped while blocks spawn onto the board (blok_yerlesme_sesi).")]
        [SerializeField] private AudioClip levelEntranceAudioClip;
        [SerializeField, Range(0f, 1f)] private float levelEntranceAudioVolume = 1f;
        [Tooltip("Short fade-out duration when blocks finish settling to prevent an abrupt stop click.")]
        [SerializeField, Range(0.05f, 0.1f)] private float levelEntranceFadeOutDuration = 0.08f;

        [Header("Booster Reward Unlock UI")]
        [SerializeField] private NewBoosterPanelView newBoosterPanel;
        [SerializeField] private BoosterRewardConfig[] boosterRewardConfigs;
        [SerializeField] private GameObject winVfx;
        private ParticleSystem[] winVfxParticleSystems;
        private WinPresentationWarmUp winPresentationWarmUp;

        [Header("Level Clear Effects")]
        [Tooltip("Scene instance of the first one-shot particle effect to play when the level is cleared.")]
        [SerializeField] private ParticleSystem levelClearParticleEffectA;

        [Tooltip("Scene instance of the second one-shot particle effect to play when the level is cleared.")]
        [SerializeField] private ParticleSystem levelClearParticleEffectB;

        [Tooltip("Scene instance of an additional one-shot particle effect to play when the level is cleared.")]
        [SerializeField] private ParticleSystem levelClearParticleEffectC;

        [Tooltip("Scene instance of an additional one-shot particle effect to play when the level is cleared.")]
        [SerializeField] private ParticleSystem levelClearParticleEffectD;

        [Tooltip("Scene instance of an additional one-shot particle effect to play when the level is cleared.")]
        [SerializeField] private ParticleSystem levelClearParticleEffectE;

        [Tooltip("Scene instance of an additional one-shot particle effect to play when the level is cleared.")]
        [SerializeField] private ParticleSystem levelClearParticleEffectF;

        [Tooltip("Scene instance of an additional one-shot particle effect to play when the level is cleared.")]
        [SerializeField] private ParticleSystem levelClearParticleEffectG;

        public float TimeLimit { get; private set; }
        public float TimeRemaining { get; private set; }
        public int DestroyedPieceCount { get; private set; }
        public bool IsTimerStarted { get; private set; }
        public bool IsTimerActive =>
            TimeLimit > 0f && IsTimerStarted && !boardCleared && !boardFailed &&
            !logicalWinLocked && !finalShredderOutcomeLocked;
        public bool IsTimerPaused => timerPauseOwners.Count > 0;
        /// <summary>
        /// A menu or a tutorial holds the game, so what moves on the board waits as well. A
        /// Freeze Timer alone stops only the clocks.
        /// </summary>
        public bool IsPlayPaused => timerPauseOwners.Count > timerFreezeOwners.Count;
        public bool IsIdleHintPaused => idleHintPauseOwners.Count > 0;
        public bool IsAwaitingBoosterRewardDismissal => awaitingBoosterRewardDismissal;
        public bool HasCleared => boardCleared;
        public bool IsIdleHintActive => idleHintCoordinator.IsHintActive;
        public IdleHintCoordinator.IdleHintPhase IdleHintPhase => idleHintCoordinator.Phase;
        public float IdleHintElapsed => idleHintCoordinator.InactivityElapsed;
        public bool IsEntranceInputLocked => areLevelPiecesMissing || IsLevelRunning &&
            (entranceHeldByCover || (entranceInputLockActive && Time.time < entranceUnlockTime));
        public bool IsLevelRunning =>
            !areLevelPiecesMissing && (GameState == GameState.Ready || GameState == GameState.Playing);
        public bool HasFailed => boardFailed;
        public bool WasTimerExpiryFailure { get; private set; }
        /// <summary>
        /// False while a failure presentation (such as a bomb explosion) still
        /// owns the screen. The board is already failed; only the result UI waits.
        /// </summary>
        public bool IsFailResultReady => boardFailed && Time.unscaledTime >= failResultRevealTime;
        public bool HasUsedTimerExpiryContinue => timerExpiryContinueCount > 0;
        public int TimerExpiryContinueCount => timerExpiryContinueCount;
        public GameState GameState => gameStateMachine.Current;
        public LevelBoardSnapshot BoardSnapshot { get; private set; }
        public PieceJointGraph PieceJointGraph => pieceJointGraph;
        public Presentation.Views.JointSpringPresenter JointSpringPresenter { get; set; }

        private System.Func<PieceModel, GridCoordinate, bool> cachedCanMovePieceDelegate;
        public System.Func<PieceModel, GridCoordinate, bool> CanMovePieceDelegate =>
            cachedCanMovePieceDelegate ?? (cachedCanMovePieceDelegate = CanMovePiece);

        public bool CanMovePiece(PieceModel piece, GridCoordinate targetAnchor)
        {
            if (piece == null)
                return false;

            PuzzlePiece activePiece = FindActivePiece(piece.Id);
            if (activePiece != null && activePiece.IsMovementLocked)
                return false;

            if (revealAreaCoordinator != null && !revealAreaCoordinator.CanMovePiece(piece, targetAnchor))
                return false;

            return true;
        }

        public bool CanPieceParticipateInGravity(PieceModel piece)
        {
            if (piece == null)
                return false;

            PuzzlePiece activePiece = FindActivePiece(piece.Id);
            if (activePiece != null && activePiece.IsMovementLocked)
                return false;

            return revealAreaCoordinator == null || revealAreaCoordinator.CanParticipateInGravity(piece);
        }

        public bool CanUseTargetedBooster(PuzzlePiece piece)
        {
            return piece != null && TryGetPieceModel(piece, out PieceModel model) &&
                   (revealAreaCoordinator == null || revealAreaCoordinator.CanUseTargetedBooster(model));
        }

        /// <summary>Resolves a still-closed Box at a fine-grid cell for targeted boosters.</summary>
        public bool TryGetTargetableBox(GridCoordinate cell, out string areaId, out RevealAreaBounds bounds)
        {
            areaId = null;
            bounds = default;
            return IsLevelRunning && revealAreaCoordinator != null &&
                   revealAreaCoordinator.TryGetTargetableBox(cell, out areaId, out bounds);
        }

        /// <summary>Read-only: bounds of every closed Box, for targeting presentation.</summary>
        public void CollectTargetableBoxBounds(List<RevealAreaBounds> results)
        {
            if (IsLevelRunning)
                revealAreaCoordinator?.CollectTargetableBoxBounds(results);
        }

        /// <summary>Hammer: lowers a closed Box's remaining counter by one.</summary>
        public bool TryApplyHammerHitToBox(string areaId)
        {
            return revealAreaCoordinator != null && revealAreaCoordinator.TryApplyHammerHitToBox(areaId);
        }

        /// <summary>Rocket: unlocks a closed Box immediately and hands back its view to carry away.</summary>
        public bool TryLiftBoxWithRocket(string areaId, out IBoxRocketCarryPresentation carry)
        {
            carry = null;
            return revealAreaCoordinator != null && revealAreaCoordinator.TryLiftBoxWithRocket(areaId, out carry);
        }

        public void WakeUpGravity()
        {
            PuzzleDragController.WakeUpGravity();
        }

        /// <summary>
        /// Copies the level's frozen shredder sections into board-owned runtime
        /// state. The band is the wheel row used for Hammer targeting.
        /// </summary>
        public void ConfigureFrozenShredders(GravityLevelDefinition level, float bandBottomY, float bandTopY)
        {
            if (level == null)
            {
                frozenShredderCoordinator.Reset();
                return;
            }

            frozenShredderCoordinator.Configure(
                level.frozenShredderSections,
                level.boardColumns,
                level.subdivisions,
                bandBottomY,
                bandTopY);
        }

        public int FrozenShredderSectionCount => frozenShredderCoordinator.SectionCount;

        public bool TryGetFrozenShredderColumns(int sectionIndex, out int startColumn, out int endColumnExclusive)
        {
            return frozenShredderCoordinator.TryGetSectionColumns(sectionIndex, out startColumn, out endColumnExclusive);
        }

        public bool TryGetFrozenShredderWorldBounds(int sectionIndex, out Bounds bounds)
        {
            return frozenShredderCoordinator.TryGetSectionWorldBounds(sectionIndex, out bounds);
        }

        public int GetFrozenShredderRemainingCount(int sectionIndex)
        {
            return frozenShredderCoordinator.GetRemainingCount(sectionIndex);
        }

        public void RegisterFrozenShredderPresentation(int sectionIndex, IFrozenShredderSectionPresentation presentation)
        {
            frozenShredderCoordinator.RegisterPresentation(sectionIndex, presentation);
        }

        /// <summary>True while the shredder under this fine board column is frozen.</summary>
        public bool IsShredderFineColumnFrozen(int fineColumn)
        {
            return frozenShredderCoordinator.IsFineColumnFrozen(fineColumn);
        }

        /// <summary>Resolves a still-frozen shredder section under a world position for the Hammer.</summary>
        public bool TryResolveTargetableFrozenShredder(Vector2 worldPosition, out int sectionIndex, out Bounds worldBounds)
        {
            sectionIndex = -1;
            worldBounds = default;
            return IsLevelRunning &&
                   frozenShredderCoordinator.TryResolveTargetableSection(worldPosition, out sectionIndex, out worldBounds);
        }

        /// <summary>Read-only: bounds of every frozen section, for targeting presentation.</summary>
        public void CollectTargetableFrozenShredderBounds(List<Bounds> results)
        {
            if (IsLevelRunning)
                frozenShredderCoordinator.CollectTargetableBounds(results);
        }

        /// <summary>Hammer: lowers a frozen section's counter by one; thaws it at zero.</summary>
        public bool TryApplyHammerHitToFrozenShredder(int sectionIndex)
        {
            return frozenShredderCoordinator.TryApplyHammerHit(sectionIndex);
        }

        /// <summary>Supplies the presentation played when a bomb countdown expires.</summary>
        public void ConfigureBombExplosionPresentation(IBombExplosionPresentation presentation)
        {
            bombExplosionPresentation = presentation;
        }

        public void ConfigureRevealAreas(RevealAreaCoordinator coordinator)
        {
            if (revealAreaCoordinator != null)
            {
                BlockShredded -= revealAreaCoordinator.NotifyPieceShredded;
                BoardOccupancyChanged -= revealAreaCoordinator.NotifyBoardChanged;
                PieceStateChanged -= revealAreaCoordinator.NotifyPieceStateChanged;
                revealAreaCoordinator.AreaUnlockStarted -= HandleRevealAreaUnlockStarted;
                revealAreaCoordinator.ContentLayeringChanged -= HandleRevealContentLayeringChanged;
            }

            revealAreaCoordinator = coordinator;
            if (revealAreaCoordinator != null)
            {
                BlockShredded += revealAreaCoordinator.NotifyPieceShredded;
                BoardOccupancyChanged += revealAreaCoordinator.NotifyBoardChanged;
                PieceStateChanged += revealAreaCoordinator.NotifyPieceStateChanged;
                revealAreaCoordinator.AreaUnlockStarted += HandleRevealAreaUnlockStarted;
                revealAreaCoordinator.ContentLayeringChanged += HandleRevealContentLayeringChanged;
            }
            foreach (KeyValuePair<string, IRevealAreaPresentation> entry in revealPresentations)
                revealAreaCoordinator?.RegisterPresentation(entry.Key, entry.Value);
        }

        private void HandleRevealContentLayeringChanged()
        {
            JointSpringPresenter?.RefreshBoxContentSorting();
        }

        /// <summary>Order that draws above the Box preview standing in for a piece; false for any other piece.</summary>
        public bool TryGetPreviewedPieceOverlayOrder(int pieceId, out int sortingOrder)
        {
            sortingOrder = 0;
            return revealAreaCoordinator != null &&
                   revealAreaCoordinator.TryGetPreviewedPieceOverlayOrder(pieceId, out sortingOrder);
        }

        private void HandleRevealAreaUnlockStarted(RevealAreaEvent areaEvent)
        {
            if (revealAreaCoordinator.TryGetAreaWorldRect(areaEvent.AreaId, out Rect worldRect))
                RevealAreaOpening?.Invoke(worldRect);
        }

        public void RegisterRevealPresentation(string areaId, IRevealAreaPresentation presentation)
        {
            if (string.IsNullOrWhiteSpace(areaId) || presentation == null)
                return;

            revealPresentations[areaId] = presentation;
            revealAreaCoordinator?.RegisterPresentation(areaId, presentation);
        }

        public bool HasRevealPresentation(string areaId)
        {
            return !string.IsNullOrWhiteSpace(areaId) &&
                   revealPresentations.ContainsKey(areaId);
        }

        /// <summary>Builds the level's hidden pieces while the loading screen covers it.</summary>
        public IEnumerator PrepareHiddenPieces(GravityLevelDefinition level)
        {
            return hiddenPieceReserve.Prepare(level);
        }

        /// <summary>Called after regular level roots have been created and synchronized.</summary>
        public void InitializeRevealAreas(GravityLevelDefinition level)
        {
            revealAreaCoordinator?.Initialize(this, level);
        }

        /// <summary>
        /// Ensures all authored bomb pieces have their countdown visuals and overlay
        /// rendered immediately on level open before any player action.
        /// </summary>
        public void RefreshInitialBombTimers()
        {
            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int i = 0; i < pieces.Count; i++)
            {
                PuzzlePiece piece = pieces[i];
                if (piece != null && piece.IsBomb && !piece.IsBombDefused &&
                    !piece.IsShredderInteractionLocked)
                {
                    piece.RefreshBombState();
                }
            }
        }

        private void Awake()
        {
            CacheWinPanelLayoutReferences();
            if (winPanel != null)
                winPanel.SetActive(false);
            if (winFlow != null)
            {
                winFlow.gameObject.SetActive(false);
                winFlow.RewardOpened += PresentWinReward;
                winFlow.ClaimRequested += LoadNextLevelFromWinPanel;
                winFlow.DoubleRequested += DoubleLevelRewardFromWinFlow;
            }

            // Win VFX lives below the artist-authored result UI. Cache it at
            // composition time and explicitly stop it so Play On Awake cannot
            // consume its one-shot before the level is actually complete.
            if (winVfx != null)
            {
                winVfxParticleSystems = winVfx.GetComponentsInChildren<ParticleSystem>(true);
                StopParticleEffects(winVfxParticleSystems);
                winVfx.SetActive(false);
            }

            winPresentationWarmUp = new WinPresentationWarmUp(
                winFlow != null && winFlow.IsEnabled ? winFlow.gameObject : winPanel,
                winVfx,
                winVfxParticleSystems);

            if (nextLevelButton != null)
                nextLevelButton.onClick.AddListener(LoadNextLevelFromWinPanel);
            if (winAudioSource == null)
                winAudioSource = GetComponent<AudioSource>();
            if (levelEntranceAudioSource == null)
                levelEntranceAudioSource = GetComponent<AudioSource>();
#if UNITY_EDITOR
            if (winFanfareAudioClip == null)
                winFanfareAudioClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sounds/Level Up Fanfare.mp3");
            if (levelEntranceAudioClip == null)
                levelEntranceAudioClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sounds/blok_yerlesme_sesi.wav");
#endif
            boosterFirstUseTutorial = new BoosterFirstUseTutorialCoordinator(this);
            BoosterFirstUseTutorialRuntime.Configure(boosterFirstUseTutorial);
            if (newBoosterPanel != null)
            {
                newBoosterPanel.Claimed += ClaimQueuedBoosterReward;
                newBoosterPanel.Continued += HandleNewBoosterPanelContinued;
                newBoosterPanel.Dismissed += HandleNewBoosterPanelDismissed;
            }
        }

        private void OnEnable()
        {
            Active = this;
            if (GameState == GameState.Ready && !IsTimerStarted)
                idleHintCoordinator.ArmIfNeeded();
        }

        private void OnDisable()
        {
            idleHintCoordinator.ClearAndDisarm();
            idleHintPauseOwners.Clear();
            entranceInputLockActive = false;
            entranceUnlockTime = 0f;
            deferredEntranceTweenConfig = null;
            entranceHeldByCover = false;
            tutorialResumeAfterEntrance = false;
            CancelLevelEntranceSound(stopAudio: true);
            if (Active == this)
                Active = null;
        }

        private void OnDestroy()
        {
            idleHintCoordinator.ClearAndDisarm();
            idleHintPauseOwners.Clear();
            if (nextLevelButton != null)
                nextLevelButton.onClick.RemoveListener(LoadNextLevelFromWinPanel);
            if (winFlow != null)
            {
                winFlow.RewardOpened -= PresentWinReward;
                winFlow.ClaimRequested -= LoadNextLevelFromWinPanel;
                winFlow.DoubleRequested -= DoubleLevelRewardFromWinFlow;
            }
            if (newBoosterPanel != null)
            {
                newBoosterPanel.Claimed -= ClaimQueuedBoosterReward;
                newBoosterPanel.Continued -= HandleNewBoosterPanelContinued;
                newBoosterPanel.Dismissed -= HandleNewBoosterPanelDismissed;
            }
        }

        public void SetTimeLimit(float timeLimit)
        {
            TimeLimit = timeLimit;
            TimeRemaining = timeLimit;
            IsTimerStarted = false;
            DestroyedPieceCount = 0;
            keyLockCoordinator.Reset();
            ropeScissorCoordinator.Reset();
            winPanelRevealPending = false;
            idleHintCoordinator.ClearAndDisarm();
            idleHintPauseOwners.Clear();
            awaitingBoosterRewardDismissal = false;
            entranceInputLockActive = false;
            entranceUnlockTime = 0f;
            deferredEntranceTweenConfig = null;
            tutorialResumeAfterEntrance = false;
            timerPauseOwners.Clear();
            timerFreezeOwners.Clear();
            finalShredderOutcomeLocked = false;
            logicalWinLocked = false;
            WasTimerExpiryFailure = false;
            failResultRevealTime = 0f;
            timerExpiryContinueCount = 0;
            bombElapsedSeconds = 0f;
        }

        public void SetFinalShredderGraceSeconds(float seconds)
        {
            finalShredderGraceSeconds = Mathf.Max(0f, seconds);
        }

        /// <summary>
        /// Locks the result to a win when the final live piece reaches the
        /// shredder inside the configured final-seconds window. The allowance
        /// is an entry window, not a second timer running beside the shred
        /// animation: once earned, the feed and its progress voxels may finish.
        /// </summary>
        public void TryLockFinalShredderOutcome(PuzzlePiece shredderPiece)
        {
            if (shredderPiece == null ||
                TimeLimit <= 0f ||
                !IsTimerStarted ||
                TimeRemaining > finalShredderGraceSeconds)
                return;

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            int livePieceCount = 0;
            for (int index = 0; index < pieces.Count; index++)
            {
                if (pieces[index] != null)
                    livePieceCount++;
            }

            if (livePieceCount == 1)
                finalShredderOutcomeLocked = true;
        }

        // Phase 2 keeps this snapshot parallel to the legacy physics runtime.
        // A later phase will make it the sole gameplay authority.
        public void InitializeBoardSnapshot(LevelBoardSnapshot snapshot)
        {
            BoardSnapshot = snapshot;
            exitedFootprints?.Clear();
            if (TryTransitionGameState(GameState.Ready))
                idleHintCoordinator.ArmAndReset();
        }

        /// <summary>Nothing runs on the board until <see cref="EndPieceCreation"/>.</summary>
        public void BeginPieceCreation()
        {
            areLevelPiecesMissing = true;
        }

        public void EndPieceCreation()
        {
            areLevelPiecesMissing = false;
        }

        /// <summary>
        /// Resolves authored joint endpoints to the initial board model ids.
        /// Only active level pieces participate here; joints between hidden
        /// reveal content are resolved by <see cref="TryActivateRevealPieces"/>
        /// when both endpoints activate in the same batch.
        /// </summary>
        public void ConfigurePieceJoints(GravityLevelDefinition level)
        {
            jointLevel = level;
            List<int> memberIds = new List<int>();
            List<PieceJointGraph.Joint> runtimeJoints = new List<PieceJointGraph.Joint>();
            if (level == null || BoardSnapshot == null || level.pieces == null)
            {
                pieceJointGraph.Configure(memberIds, runtimeJoints);
                return;
            }

            Dictionary<string, int> sourceIdByPieceId = new Dictionary<string, int>();
            Dictionary<string, PieceDefinition> definitionByPieceId = new Dictionary<string, PieceDefinition>();
            jointBlockSize = Mathf.Max(1, level.subdivisions);
            for (int index = 0; index < level.pieces.Count; index++)
            {
                if (!BoardSnapshot.TryGetPiece(index, out _) ||
                    level.pieces[index] == null)
                {
                    continue;
                }

                memberIds.Add(index);
                if (!string.IsNullOrEmpty(level.pieces[index].pieceId))
                {
                    sourceIdByPieceId[level.pieces[index].pieceId] = index;
                    definitionByPieceId[level.pieces[index].pieceId] = level.pieces[index];
                }
            }

            if (level.joints != null)
            {
                for (int index = 0; index < level.joints.Count; index++)
                {
                    JointDefinition joint = level.joints[index];
                    if (joint == null || joint.endpointA == null || joint.endpointB == null ||
                        !sourceIdByPieceId.TryGetValue(joint.endpointA.pieceId, out int memberA) ||
                        !sourceIdByPieceId.TryGetValue(joint.endpointB.pieceId, out int memberB) ||
                        !definitionByPieceId.TryGetValue(joint.endpointA.pieceId, out PieceDefinition definitionA) ||
                        !definitionByPieceId.TryGetValue(joint.endpointB.pieceId, out PieceDefinition definitionB) ||
                        !BoardSnapshot.TryGetPiece(memberA, out _) ||
                        !BoardSnapshot.TryGetPiece(memberB, out _) ||
                        !LevelBoardSnapshotBuilder.TryResolveJointLocalBlock(definitionA, joint.endpointA.localBlockOrigin, out GridCoordinate blockA) ||
                        !LevelBoardSnapshotBuilder.TryResolveJointLocalBlock(definitionB, joint.endpointB.localBlockOrigin, out GridCoordinate blockB) ||
                        memberA == memberB)
                    {
                        continue;
                    }

                    runtimeJoints.Add(new PieceJointGraph.Joint(
                        index,
                        memberA,
                        memberB,
                        blockA,
                        blockB));
                }
            }

            pieceJointGraph.Configure(memberIds, runtimeJoints);
        }

        public bool TryGetPieceModel(PuzzlePiece piece, out PieceModel model)
        {
            model = null;
            return piece != null &&
                   BoardSnapshot != null &&
                   BoardSnapshot.TryGetPiece(piece.SourcePieceId, out model);
        }

        public bool TrySetPieceState(PuzzlePiece piece, PieceState state)
        {
            if (!TryGetPieceModel(piece, out PieceModel model))
                return false;

            return TryTransitionPieceState(model, state);
        }

        public bool TryClearPieceFromGrid(PuzzlePiece piece, PieceState state)
        {
            if (!TryGetPieceModel(piece, out PieceModel model))
                return false;

            // State and occupancy must change as one logical transaction.
            // Clearing first used to leave a still-falling piece absent from
            // the authoritative grid when Dragging was rejected. Targeted
            // boosters then had no cell to resolve even though the piece was
            // still visible on the board.
            if (!TryTransitionPieceState(model, state))
                return false;

            BoardSnapshot.Grid.ClearPiece(model);
            return true;
        }

        /// <summary>
        /// Begins a drag without vacating the piece's grid cells. Unlike
        /// TryClearPieceFromGrid, the footprint stays Occupied for the whole
        /// drag so a falling piece above can never enter it. Movement during
        /// the drag goes through TryMoveIgnoringPiece, which already ignores
        /// this piece's own cells while checking each step.
        /// </summary>
        public bool TryBeginPieceDrag(PuzzlePiece piece)
        {
            if (!TryGetPieceModel(piece, out PieceModel model))
                return false;

            if (!TryCollectJointGroupModels(model.Id, jointGroupModels))
                return false;

            for (int index = 0; index < jointGroupModels.Count; index++)
            {
                if (jointGroupModels[index].State != PieceState.Placed &&
                    jointGroupModels[index].State != PieceState.Dragging)
                {
                    return false;
                }
            }

            for (int index = 0; index < jointGroupModels.Count; index++)
            {
                if (!TryTransitionPieceState(jointGroupModels[index], PieceState.Dragging))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Keeps a piece's current footprint occupied while it is travelling
        /// through the shredder.  Reserved cells block placement and grid
        /// gravity, but are released normally when the pooled piece despawns.
        /// </summary>
        /// <param name="allowMovementLocked">Only the Rocket may reserve a frozen or locked piece: it carries the piece away whole.</param>
        public bool TryReservePieceInGrid(PuzzlePiece piece, PieceState state, bool allowMovementLocked = false)
        {
            if (piece == null || (piece.IsMovementLocked && !allowMovementLocked) || !TryGetPieceModel(piece, out PieceModel model))
                return false;

            bool wasAlreadyReserved = BoardSnapshot.Grid.IsFullyReservedBy(model);
            if (!BoardSnapshot.Grid.TryReserve(model))
                return false;

            if (TryTransitionPieceState(model, state))
                return true;

            // A rejected lifecycle transition must not leave an otherwise
            // playable piece behind as a permanent Reserved grid footprint.
            if (!wasAlreadyReserved)
                BoardSnapshot.Grid.TryRestoreReservedPiece(model);
            return false;
        }

        /// <summary>
        /// Commits a piece that has already left the authoritative grid to the
        /// shredder. Freefall pieces have no remaining board footprint, so
        /// this transition must never recreate a reservation merely to enter
        /// the presentation phase.
        /// </summary>
        public bool TryBeginOffBoardShredding(PuzzlePiece piece)
        {
            if (!TryGetPieceModel(piece, out PieceModel model) ||
                model.State != PieceState.OpenFreefall ||
                model.IsOnBoard)
            {
                return false;
            }

            return TryTransitionPieceState(model, PieceState.Shredding);
        }

        /// <summary>
        /// Restores the authoritative occupancy for a model that is still
        /// present in the snapshot but was temporarily cleared by an earlier
        /// drag or presentation transition. Targeted boosters use this small
        /// recovery transaction before acting, so their board decision remains
        /// model/grid based instead of falling back to collider hit testing.
        /// </summary>
        public bool TryRestorePieceGridOccupancy(PuzzlePiece piece)
        {
            if (!TryGetPieceModel(piece, out PieceModel model))
                return false;

            GridPlacementResult placement = BoardSnapshot.Grid.CheckPlacementIgnoringPiece(
                model,
                model.Anchor,
                model.Id);
            if (!placement.IsSuccess)
                return false;

            BoardSnapshot.Grid.ClearPiece(model);
            return BoardSnapshot.Grid.TryPlace(model);
        }

        /// <summary>
        /// Releases a runtime piece's occupied cells before its prefab root is
        /// returned to the typed pool.  A later rent can therefore never
        /// inherit a stale grid reservation from its previous lifetime.
        /// </summary>
        public bool TryDespawnPieceFromGrid(PuzzlePiece piece)
        {
            if (!TryGetPieceModel(piece, out PieceModel model))
                return false;

            BreakJointsForPiece(piece);
            BoardSnapshot.Grid.ClearPiece(model);
            bool despawned = TryTransitionPieceState(model, PieceState.Despawned);
            if (despawned)
            {
                BoardOccupancyChanged?.Invoke();
                idleHintCoordinator.NotifyBoardStateChanged(this);
                PuzzleDragController.WakeUpGravity();
                EvaluateBoardOutcomeAfterStateChange();
            }
            return despawned;
        }

        /// <summary>
        /// Replaces a damaged source model with the connected visual fragments
        /// created by the hammer. The grid is updated before gravity is woken,
        /// so fragments immediately block one another and every other piece.
        /// </summary>
        public bool TryRegisterHammerFragments(
            IReadOnlyList<PuzzlePiece> fragments,
            PieceState initialState)
        {
            if (BoardSnapshot == null || fragments == null || fragments.Count == 0)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null || !TryGetPieceModel(fragments[0], out PieceModel sourceModel))
                return false;

            // The retained runtime root keeps the source id.  Leaving the old
            // model in the snapshot and assigning every fragment a new id made
            // the grid and visual roots disagree after a hammer split.
            List<PieceModel> fragmentModels = new List<PieceModel>(fragments.Count);
            int nextId = BoardSnapshot.NextPieceId;
            for (int index = 0; index < fragments.Count; index++)
            {
                PuzzlePiece fragment = fragments[index];
                int fragmentId = index == 0
                    ? sourceModel.Id
                    : nextId + index - 1;
                if (fragment == null ||
                    !fragment.TryCreateGridModel(level, fragmentId, out PieceModel model))
                    return false;

                if (!TryTransitionPieceState(model, initialState))
                    return false;
                fragmentModels.Add(model);
            }

            BoardSnapshot.Grid.ClearPiece(sourceModel);
            int placedCount = 0;
            for (; placedCount < fragmentModels.Count; placedCount++)
            {
                if (BoardSnapshot.Grid.TryPlace(fragmentModels[placedCount]))
                    continue;

                for (int rollbackIndex = 0; rollbackIndex < placedCount; rollbackIndex++)
                    BoardSnapshot.Grid.ClearPiece(fragmentModels[rollbackIndex]);

                BoardSnapshot.Grid.TryPlace(sourceModel);
                Debug.LogWarning(
                    "[GridSplit] Hammer fragments could not be registered; restored the source grid model.",
                    this);
                return false;
            }

            // Replace the source entry first, then append only newly created
            // roots. This makes the snapshot's model id match the retained
            // PuzzlePiece and lets gravity resolve every remainder separately.
            if (!BoardSnapshot.TryReplacePlacedPiece(fragmentModels[0]))
            {
                for (int rollbackIndex = 0; rollbackIndex < fragmentModels.Count; rollbackIndex++)
                    BoardSnapshot.Grid.ClearPiece(fragmentModels[rollbackIndex]);

                BoardSnapshot.Grid.TryPlace(sourceModel);
                Debug.LogError("[GridSplit] The retained fragment could not replace its source model.", this);
                return false;
            }

            for (int index = 1; index < fragmentModels.Count; index++)
            {
                if (BoardSnapshot.TryRegisterPlacedPiece(fragmentModels[index]))
                    continue;

                Debug.LogError("[GridSplit] Registered fragment id sequence was invalid.", this);
                return false;
            }

            for (int index = 0; index < fragmentModels.Count; index++)
            {
                fragments[index].ConfigureSourcePieceId(fragmentModels[index].Id);
                pieceJointGraph.RegisterMember(fragmentModels[index].Id);
            }

            RemapHammeredJointEndpoints(sourceModel.Id, sourceModel.Anchor, fragmentModels);

            BoardOccupancyChanged?.Invoke();
            idleHintCoordinator.NotifyBoardStateChanged(this);
            return true;
        }

        /// <summary>
        /// Safe interim hammer behaviour: one runtime root keeps its identity,
        /// while the grid footprint is rebuilt from its remaining cells.  This
        /// deliberately avoids creating disconnected runtime roots until the
        /// full split lifecycle has a dedicated grid transaction.
        /// </summary>
        public bool TryRefreshHammerPieceGeometry(PuzzlePiece piece)
        {
            if (BoardSnapshot == null || piece == null ||
                !TryGetPieceModel(piece, out PieceModel existingModel))
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null ||
                !piece.TryCreateGridModel(level, existingModel.Id, out PieceModel refreshedModel))
                return false;

            List<GridCoordinate> previousCells = new List<GridCoordinate>(existingModel.LocalCells);
            GridCoordinate previousAnchor = existingModel.Anchor;
            GridCoordinate previousPivotOffset = existingModel.PivotOffset;

            if (!TryTransitionPieceState(existingModel, PieceState.Placed))
                return false;

            // The snapshot owns the stable PieceModel instance for this runtime
            // root.  Replacing it with a new instance after the grid update can
            // fail even though the visual edit is valid, leaving the booster
            // with no authoritative target. Keep that identity and update only
            // its geometry as one grid transaction instead.
            BoardSnapshot.Grid.ClearPiece(existingModel);
            existingModel.ReplaceGeometry(
                refreshedModel.Anchor,
                refreshedModel.PivotOffset,
                new List<GridCoordinate>(refreshedModel.LocalCells));

            if (!BoardSnapshot.Grid.TryPlace(existingModel))
            {
                existingModel.ReplaceGeometry(
                    previousAnchor,
                    previousPivotOffset,
                    previousCells);
                BoardSnapshot.Grid.TryPlace(existingModel);
                Debug.LogWarning(
                    "[GridHammer] The edited piece footprint could not be committed; restored its previous grid shape.",
                    this);
                return false;
            }

            hammerSingleModelBuffer.Clear();
            hammerSingleModelBuffer.Add(existingModel);
            RemapHammeredJointEndpoints(existingModel.Id, previousAnchor, hammerSingleModelBuffer);
            hammerSingleModelBuffer.Clear();

            PuzzleDragController.WakeUpGravity();
            BoardOccupancyChanged?.Invoke();
            idleHintCoordinator.NotifyBoardStateChanged(this);
            return true;
        }

        /// <summary>
        /// Aligns an authored piece model with the footprint assembled on its
        /// pooled runtime root. This is a setup-time integrity transaction:
        /// grid rules remain model-driven after the footprint has been
        /// committed. It prevents a generated slot layout from rendering a
        /// different silhouette than the one gravity reserves on the board.
        /// </summary>
        public bool TrySynchronizeRuntimePieceGeometry(PuzzlePiece piece)
        {
            if (BoardSnapshot == null || piece == null ||
                !TryGetPieceModel(piece, out PieceModel existingModel))
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null ||
                !piece.TryCreateGridModel(level, existingModel.Id, out PieceModel runtimeModel))
                return false;

            if (HasMatchingGeometry(existingModel, runtimeModel))
                return true;

            if (existingModel.State != PieceState.Placed)
            {
                Debug.LogWarning(
                    $"[GridFootprint] Cannot synchronize '{piece.name}' while it is {existingModel.State}.",
                    this);
                return false;
            }

            List<GridCoordinate> previousCells = new List<GridCoordinate>(existingModel.LocalCells);
            GridCoordinate previousAnchor = existingModel.Anchor;
            GridCoordinate previousPivotOffset = existingModel.PivotOffset;

            BoardSnapshot.Grid.ClearPiece(existingModel);
            existingModel.ReplaceGeometry(
                runtimeModel.Anchor,
                runtimeModel.PivotOffset,
                new List<GridCoordinate>(runtimeModel.LocalCells));

            if (BoardSnapshot.Grid.TryPlace(existingModel))
            {
                Debug.LogWarning(
                    $"[GridFootprint] Synchronized runtime footprint for '{piece.name}' (id={existingModel.Id}).",
                    this);
                BoardOccupancyChanged?.Invoke();
                return true;
            }

            existingModel.ReplaceGeometry(
                previousAnchor,
                previousPivotOffset,
                previousCells);
            BoardSnapshot.Grid.TryPlace(existingModel);
            Debug.LogError(
                $"[GridFootprint] Runtime footprint for '{piece.name}' conflicts with the board; restored its authored footprint.",
                this);
            return false;
        }

        /// <summary>
        /// Adds hidden reveal content to the existing board snapshot. The
        /// roots are rented from the typed BlockPiece pool and the method
        /// rolls back the complete batch if any authored footprint is invalid.
        /// Authored joints whose two endpoints are both in the batch are
        /// registered with the new roots, so combined content stays combined.
        /// When <paramref name="activatedPieces"/> is supplied it receives one
        /// root per definition with block cells, in definition order.
        /// </summary>
        public bool TryActivateRevealPieces(
            IReadOnlyList<PieceDefinition> definitions,
            List<PuzzlePiece> activatedPieces = null)
        {
            activatedPieces?.Clear();
            if (BoardSnapshot == null || definitions == null)
                return false;

            List<PuzzlePiece> createdPieces = new List<PuzzlePiece>(definitions.Count);
            List<PieceModel> createdModels = new List<PieceModel>(definitions.Count);
            List<PieceDefinition> createdDefinitions = new List<PieceDefinition>(definitions.Count);
            for (int index = 0; index < definitions.Count; index++)
            {
                PieceDefinition definition = definitions[index];
                if (!HasBlockCells(definition))
                    continue;

                if (!TryCreateAndRegisterRevealPiece(definition, out PuzzlePiece piece, out PieceModel model))
                {
                    RollbackRevealActivation(createdPieces, createdModels);
                    Debug.LogWarning(
                        $"[Reveal] Could not activate hidden piece '{definition.name}'.",
                        this);
                    return false;
                }

                createdPieces.Add(piece);
                createdModels.Add(model);
                createdDefinitions.Add(definition);
            }

            for (int index = 0; index < createdModels.Count; index++)
                pieceJointGraph.RegisterMember(createdModels[index].Id);

            RegisterRevealBatchJoints(createdDefinitions, createdModels);
            activatedPieces?.AddRange(createdPieces);
            BoardOccupancyChanged?.Invoke();
            idleHintCoordinator.NotifyBoardStateChanged(this);
            return true;
        }

        private void RegisterRevealBatchJoints(
            IReadOnlyList<PieceDefinition> batchDefinitions,
            IReadOnlyList<PieceModel> batchModels)
        {
            if (jointLevel == null || jointLevel.joints == null || jointLevel.joints.Count == 0 ||
                batchDefinitions.Count < 2)
                return;

            revealBatchIndexByPieceId.Clear();
            for (int index = 0; index < batchDefinitions.Count; index++)
            {
                string pieceId = batchDefinitions[index].pieceId;
                if (!string.IsNullOrEmpty(pieceId))
                    revealBatchIndexByPieceId[pieceId] = index;
            }

            for (int index = 0; index < jointLevel.joints.Count; index++)
            {
                JointDefinition joint = jointLevel.joints[index];
                if (joint == null || joint.endpointA == null || joint.endpointB == null ||
                    string.IsNullOrEmpty(joint.endpointA.pieceId) ||
                    string.IsNullOrEmpty(joint.endpointB.pieceId) ||
                    !revealBatchIndexByPieceId.TryGetValue(joint.endpointA.pieceId, out int batchA) ||
                    !revealBatchIndexByPieceId.TryGetValue(joint.endpointB.pieceId, out int batchB) ||
                    batchA == batchB ||
                    !LevelBoardSnapshotBuilder.TryResolveJointLocalBlock(batchDefinitions[batchA], joint.endpointA.localBlockOrigin, out GridCoordinate blockA) ||
                    !LevelBoardSnapshotBuilder.TryResolveJointLocalBlock(batchDefinitions[batchB], joint.endpointB.localBlockOrigin, out GridCoordinate blockB))
                {
                    continue;
                }

                // The authored list index is the joint id, matching
                // ConfigurePieceJoints, so ids never collide across batches.
                pieceJointGraph.TryAddJoint(new PieceJointGraph.Joint(
                    index,
                    batchModels[batchA].Id,
                    batchModels[batchB].Id,
                    blockA,
                    blockB));
            }

            revealBatchIndexByPieceId.Clear();
        }

        private bool TryCreateAndRegisterRevealPiece(
            PieceDefinition definition,
            out PuzzlePiece piece,
            out PieceModel model)
        {
            piece = null;
            model = null;
            if (BoardSnapshot == null || definition == null)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return false;

            int pieceId = BoardSnapshot.NextPieceId;
            PieceModel authoredModel = LevelBoardSnapshotBuilder.CreatePieceModel(pieceId, definition);
            piece = hiddenPieceReserve.Take(level, definition, pieceId);
            if (piece == null)
            {
                Debug.LogWarning(
                    $"[Reveal] Hidden piece '{definition.name}' failed: no piece could be built (pieceId={pieceId}).",
                    this);
                return false;
            }

            Physics2D.SyncTransforms();
            GridPlacementResult placementResult = default;
            if (!piece.TryCreateGridModel(level, pieceId, out model))
            {
                Debug.LogWarning(
                    $"[Reveal] Hidden piece '{definition.name}' failed: TryCreateGridModel returned false (pieceId={pieceId}).",
                    this);
            }
            else if (!HasMatchingGeometry(authoredModel, model))
            {
                Debug.LogWarning(
                    $"[Reveal] Hidden piece '{definition.name}' failed: geometry mismatch " +
                    $"(authoredAnchor={authoredModel.Anchor}, runtimeAnchor={model.Anchor}, " +
                    $"authoredCells={authoredModel.LocalCells.Count}, runtimeCells={model.LocalCells.Count}).",
                    this);
            }
            else if (!BoardSnapshot.Grid.TryPlace(model, out placementResult))
            {
                Debug.LogWarning(
                    $"[Reveal] Hidden piece '{definition.name}' failed: Grid.TryPlace returned {placementResult.Reason} " +
                    $"at cell {placementResult.Coordinate} (state={placementResult.CellState}, occupantId={placementResult.OccupantId}).",
                    this);
            }
            else if (!BoardSnapshot.TryRegisterPlacedPiece(model))
            {
                Debug.LogWarning(
                    $"[Reveal] Hidden piece '{definition.name}' failed: TryRegisterPlacedPiece returned false (pieceId={pieceId}, nextPieceId={BoardSnapshot.NextPieceId}).",
                    this);
            }
            else
            {
                return true;
            }

            if (model != null)
                BoardSnapshot.Grid.ClearPiece(model);
            piece.ReleaseInstance();
            piece = null;
            model = null;
            return false;
        }

        private static bool HasBlockCells(PieceDefinition definition)
        {
            if (definition == null || definition.cells == null)
                return false;

            for (int index = 0; index < definition.cells.Count; index++)
            {
                if (definition.cells[index].type == PieceCellType.Block)
                    return true;
            }

            return false;
        }

        private void RollbackRevealActivation(
            IReadOnlyList<PuzzlePiece> createdPieces,
            IReadOnlyList<PieceModel> createdModels)
        {
            for (int index = 0; index < createdModels.Count; index++)
            {
                PieceModel model = createdModels[index];
                BoardSnapshot.Grid.ClearPiece(model);
                BoardSnapshot.TryRemoveRegisteredPiece(model);
            }

            for (int index = 0; index < createdPieces.Count; index++)
                createdPieces[index].ReleaseInstance();
        }

        private static bool HasMatchingGeometry(PieceModel authored, PieceModel runtime)
        {
            if (!authored.Anchor.Equals(runtime.Anchor) ||
                !authored.PivotOffset.Equals(runtime.PivotOffset) ||
                authored.LocalCells.Count != runtime.LocalCells.Count)
                return false;

            // Runtime factory may compact a complete module to a single
            // collider and expand it back to fine cells when rebuilding the
            // model. That is the same footprint, but it does not guarantee
            // the authored serialization order. Compare the coordinate set so
            // a valid compacted module is accepted while any missing or extra
            // collider cell still rejects the reveal transaction.
            HashSet<GridCoordinate> authoredCells = new HashSet<GridCoordinate>(authored.LocalCells);
            if (authoredCells.Count != authored.LocalCells.Count)
                return false;

            for (int index = 0; index < runtime.LocalCells.Count; index++)
            {
                if (!authoredCells.Remove(runtime.LocalCells[index]))
                    return false;
            }

            return authoredCells.Count == 0;
        }

        public bool TryMovePieceOnGrid(
            PuzzlePiece piece,
            GridCoordinate targetAnchor,
            out GridPlacementResult result)
        {
            result = GridPlacementResult.Failure(
                GridPlacementFailureReason.EmptyPiece,
                targetAnchor,
                GridCellState.Empty,
                default);

            return TryMovePieceGroupOnGrid(piece, targetAnchor, true, out result);
        }

        /// <summary>
        /// Commits one selected-piece drag step without changing its Dragging
        /// lifecycle state. Input owns the visual handoff; the board owns the
        /// reveal-area rule check and authoritative grid mutation.
        /// </summary>
        public bool TryMoveDraggingPieceOnGrid(
            PuzzlePiece piece,
            GridCoordinate targetAnchor,
            out GridPlacementResult result)
        {
            result = GridPlacementResult.Failure(
                GridPlacementFailureReason.EmptyPiece,
                targetAnchor,
                GridCellState.Empty,
                default);

            return TryMovePieceGroupOnGrid(piece, targetAnchor, false, out result);
        }

        /// <summary>
        /// Checks a translation without committing it. Drag presentation uses
        /// this for its sub-cell cursor offset so every member of a combined
        /// group follows the pointer together without visually entering a
        /// blocked footprint.
        /// </summary>
        public bool CanMovePieceGroupBy(PuzzlePiece piece, GridCoordinate delta)
        {
            return TryGetPieceModel(piece, out PieceModel source) &&
                   DragMoveResolverInstance.CanMoveSelectionBy(BoardSnapshot, pieceJointGraph, source, delta);
        }

        /// <summary>
        /// Supplies one stable pivot for an entire joint graph component. Input
        /// uses it only to preserve relative presentation and snap offsets;
        /// grid ownership remains on each member model.
        /// </summary>
        public bool TryGetJointGroupDragReference(
            PuzzlePiece piece,
            out GridCoordinate groupPivot,
            out GridCoordinate sourcePivotOffset)
        {
            groupPivot = default;
            sourcePivotOffset = default;
            if (!TryGetPieceModel(piece, out PieceModel source) ||
                !TryCollectJointGroupModels(source.Id, jointGroupModels) ||
                jointGroupModels.Count == 0)
            {
                return false;
            }

            PieceModel reference = jointGroupModels[0];
            for (int index = 1; index < jointGroupModels.Count; index++)
            {
                PieceModel candidate = jointGroupModels[index];
                if (candidate.Id < reference.Id)
                    reference = candidate;
            }

            groupPivot = new GridCoordinate(
                reference.Anchor.X - reference.PivotOffset.X,
                reference.Anchor.Y - reference.PivotOffset.Y);
            GridCoordinate sourcePivot = new GridCoordinate(
                source.Anchor.X - source.PivotOffset.X,
                source.Anchor.Y - source.PivotOffset.Y);
            sourcePivotOffset = new GridCoordinate(
                sourcePivot.X - groupPivot.X,
                sourcePivot.Y - groupPivot.Y);
            return true;
        }

        /// <summary>
        /// Validates the orthogonal route used by release snapping. It mirrors
        /// single-piece snap safety but checks each intermediate footprint as
        /// one graph-derived group.
        /// </summary>
        public bool CanTraversePieceGroupTo(PuzzlePiece piece, GridCoordinate targetAnchor)
        {
            return TryGetPieceModel(piece, out PieceModel source) &&
                   DragMoveResolverInstance.CanTraverseGroupTo(BoardSnapshot, pieceJointGraph, source, targetAnchor);
        }

        public bool CanBeginPieceInteraction(PuzzlePiece piece)
        {
            if (!TryGetPieceModel(piece, out PieceModel model) ||
                !TryCollectJointGroupModels(model.Id, jointGroupModels))
            {
                return false;
            }

            CollectJointGroupPieces(piece, jointGroupPieceBuffer);
            if (jointGroupPieceBuffer.Count != jointGroupModels.Count)
                return false;

            for (int index = 0; index < jointGroupModels.Count; index++)
            {
                if (jointGroupPieceBuffer[index].IsMovementLocked ||
                    jointGroupPieceBuffer[index].IsShredderInteractionLocked ||
                    (revealAreaCoordinator != null &&
                     !revealAreaCoordinator.CanBeginInteraction(jointGroupModels[index])))
                {
                    return false;
                }
            }

            return true;
        }

        public void CollectJointGroupPieces(PuzzlePiece piece, List<PuzzlePiece> results)
        {
            if (results == null)
                return;

            results.Clear();
            if (!TryGetPieceModel(piece, out PieceModel model))
                return;

            pieceJointGraph.CollectGroupMembers(model.Id, jointGroupMemberIds);
            if (jointGroupMemberIds.Count == 0)
            {
                // A board can be interacted with during an editor domain
                // reload before its level graph has been reconfigured. A
                // missing graph must never make an otherwise valid normal
                // piece undraggable.
                results.Add(piece);
                return;
            }

            bool containsSelectedPiece = false;
            for (int memberIndex = 0; memberIndex < jointGroupMemberIds.Count; memberIndex++)
            {
                PuzzlePiece runtimePiece = FindActivePiece(jointGroupMemberIds[memberIndex]);
                if (runtimePiece != null)
                {
                    results.Add(runtimePiece);
                    containsSelectedPiece |= runtimePiece == piece;
                }
            }

            // The caller already holds a valid live reference to this root.
            // Keep a transient static-registry miss from invalidating normal
            // drag selection; a missing *other* combined member still fails
            // the group-count validation in CanBeginPieceInteraction.
            if (!containsSelectedPiece)
            {
                int selectedMemberIndex = 0;
                for (; selectedMemberIndex < jointGroupMemberIds.Count; selectedMemberIndex++)
                {
                    if (jointGroupMemberIds[selectedMemberIndex] == model.Id)
                        break;
                }

                results.Insert(Mathf.Min(selectedMemberIndex, results.Count), piece);
            }
        }

        public int BreakJointsForPiece(PuzzlePiece piece, bool wakeGravity = true)
        {
            int removed = TryGetPieceModel(piece, out PieceModel model)
                ? pieceJointGraph.RemoveJointsForMember(model.Id)
                : 0;
            if (removed > 0 && wakeGravity && IsLevelRunning)
                PuzzleDragController.WakeUpGravity();
            return removed;
        }

        /// <summary>
        /// Commits the joint portion of a successful hammer hit. The grid cell
        /// is resolved before presentation mutates the modular piece, so only
        /// edges attached to the struck complete block are removed.
        /// </summary>
        public int BreakJointsAtPieceCell(int sourcePieceId, GridCoordinate worldCell)
        {
            jointGroupMemberIds.Clear();
            CollectJointIdsAtPieceCell(sourcePieceId, worldCell, jointGroupMemberIds);
            return BreakJointsById(jointGroupMemberIds);
        }

        /// <summary>
        /// Resolves joint ids against the unmodified grid model. Callers that
        /// change a piece's topology must capture this before the edit and
        /// commit it only after the edit succeeds, because a split can move an
        /// endpoint to a fragment with a different runtime identity.
        /// </summary>
        public void CollectJointIdsAtPieceCell(
            int sourcePieceId,
            GridCoordinate worldCell,
            List<int> results)
        {
            if (results == null)
                return;

            results.Clear();
            if (BoardSnapshot == null || !BoardSnapshot.TryGetPiece(sourcePieceId, out PieceModel model))
                return;

            GridCoordinate localCell = new GridCoordinate(
                worldCell.X - model.Anchor.X,
                worldCell.Y - model.Anchor.Y);
            pieceJointGraph.CollectJoints(jointBuffer);
            for (int index = 0; index < jointBuffer.Count; index++)
            {
                PieceJointGraph.Joint joint = jointBuffer[index];
                if ((joint.MemberA == sourcePieceId && IsInsideJointBlock(localCell, joint.BlockA)) ||
                    (joint.MemberB == sourcePieceId && IsInsideJointBlock(localCell, joint.BlockB)))
                {
                    results.Add(joint.Id);
                }
            }
        }

        public int BreakJointsById(IReadOnlyList<int> jointIds)
        {
            return pieceJointGraph.RemoveJointsById(jointIds);
        }

        private readonly List<PieceModel> shredderCheckModels = new List<PieceModel>(1);
        private readonly List<GridCoordinate> shredderCheckAnchors = new List<GridCoordinate>(1);
        private readonly List<int> shredderJointBuffer = new List<int>(8);

        public bool AreAllJointGroupMembersCanonical(PuzzlePiece piece, int alignmentStride)
        {
            if (alignmentStride <= 1)
                return true;

            return TryGetPieceModel(piece, out PieceModel source) &&
                   DragMoveResolverInstance.AreAllGroupMembersCanonical(
                       BoardSnapshot,
                       pieceJointGraph,
                       source,
                       alignmentStride);
        }

        public bool WouldJointGroupRemainCanonical(
            PuzzlePiece piece,
            GridCoordinate targetAnchor,
            int alignmentStride)
        {
            if (alignmentStride <= 1)
                return true;

            return TryGetPieceModel(piece, out PieceModel source) &&
                   DragMoveResolverInstance.WouldGroupRemainCanonical(
                       BoardSnapshot,
                       pieceJointGraph,
                       source,
                       targetAnchor,
                       alignmentStride);
        }

        private DragMoveResolver DragMoveResolverInstance => dragMoveResolver ??= new DragMoveResolver(this);

        private ReleaseSnapResolver ReleaseSnapResolverInstance =>
            releaseSnapResolver ??= new ReleaseSnapResolver(DragMoveResolverInstance, this);

        public void TryRecordCanonicalDragAnchor(
            PuzzlePiece piece,
            GridCoordinate candidateAnchor,
            int alignmentStride,
            ref DragSessionState session)
        {
            if (!TryGetPieceModel(piece, out PieceModel source))
                return;

            DragMoveResolverInstance.TryRecordCanonicalAnchor(
                BoardSnapshot,
                pieceJointGraph,
                alignmentStride,
                source,
                candidateAnchor,
                ref session);
        }

        public bool TryApplyDragDeltaFixed(
            PuzzlePiece piece,
            int alignmentStride,
            long deltaTicksX,
            long deltaTicksY,
            ref DragSessionState session,
            out bool committedGridStep)
        {
            committedGridStep = false;
            if (!TryGetPieceModel(piece, out PieceModel source))
                return false;

            if (!DragMoveResolverInstance.TryApplyDragDeltaFixed(
                    BoardSnapshot,
                    pieceJointGraph,
                    alignmentStride,
                    source,
                    deltaTicksX,
                    deltaTicksY,
                    ref session,
                    out committedGridStep))
            {
                return false;
            }

            if (committedGridStep)
                BoardOccupancyChanged?.Invoke();

            return true;
        }

        public bool ClampDragRemainderToLegalCells(PuzzlePiece piece, ref DragSessionState session)
        {
            return TryGetPieceModel(piece, out PieceModel source) &&
                   DragMoveResolverInstance.ClampRemainderToLegalCells(
                       BoardSnapshot,
                       pieceJointGraph,
                       source,
                       ref session);
        }

        public bool TryCommitCanonicalSnapRelease(
            PuzzlePiece piece,
            int alignmentStride,
            GridCoordinate visualAnchor,
            DragSessionState session,
            out GridCoordinate committedAnchor)
        {
            committedAnchor = default;
            if (!TryGetPieceModel(piece, out PieceModel source))
                return false;

            CaptureGroupStates(source);
            if (!ReleaseSnapResolverInstance.TryCommitCanonicalSnapRelease(
                    BoardSnapshot,
                    pieceJointGraph,
                    alignmentStride,
                    source,
                    visualAnchor,
                    session,
                    out committedAnchor))
            {
                preReleaseStates.Clear();
                return false;
            }

            NotifyGroupPlacedAndOccupancyChanged(notifyPlacedTransitions: true, evaluateOutcome: true);
            return true;
        }

        public ReleaseFallbackOutcome TryRestoreDragEndFallback(
            PuzzlePiece piece,
            int alignmentStride,
            DragSessionState session,
            out GridCoordinate restoredAnchor)
        {
            restoredAnchor = default;
            if (!TryGetPieceModel(piece, out PieceModel source))
                return ReleaseFallbackOutcome.Failed;

            CaptureGroupStates(source);
            ReleaseFallbackOutcome outcome = ReleaseSnapResolverInstance.TryRestoreDragEndFallback(
                BoardSnapshot,
                pieceJointGraph,
                alignmentStride,
                source,
                session,
                out restoredAnchor);
            if (outcome == ReleaseFallbackOutcome.Failed)
            {
                preReleaseStates.Clear();
                return ReleaseFallbackOutcome.Failed;
            }

            NotifyGroupPlacedAndOccupancyChanged(notifyPlacedTransitions: true, evaluateOutcome: true);
            return outcome;
        }

        public bool TryResettlePendingCanonical(
            PuzzlePiece piece,
            int alignmentStride,
            out GridCoordinate resettledAnchor)
        {
            resettledAnchor = default;
            if (!TryGetPieceModel(piece, out PieceModel source))
                return false;

            if (!ReleaseSnapResolverInstance.TryResettlePendingCanonical(
                    BoardSnapshot,
                    pieceJointGraph,
                    alignmentStride,
                    source,
                    out resettledAnchor))
            {
                return false;
            }

            BoardOccupancyChanged?.Invoke();
            EvaluateBoardOutcomeAfterStateChange();
            return true;
        }

        /// <summary>
        /// Pieces that come down behind a map exit of the last <see cref="TryResolveSimulation"/>,
        /// in commit order: the partners whose joint it broke and the loose pieces between them.
        /// Presentation keeps them visibly attached.
        /// </summary>
        public IReadOnlyList<DetachedJointPartner> DetachedJointPartners => detachedJointPartners;

        /// <summary>
        /// Settles grid gravity and map-exit admission together to steady state
        /// in the simulation core, appending the committed moves and exits in
        /// deterministic order. Counters update synchronously with each exit;
        /// presentation plays the moves and off-board feed afterwards.
        /// </summary>
        public bool TryResolveSimulation(
            List<GridGravityMove> committedMoves,
            List<MapExitEvent> committedExits)
        {
            detachedJointPartners.Clear();
            if (BoardSnapshot == null || (committedMoves == null && committedExits == null))
                return false;

            int firstMoveIndex = committedMoves != null ? committedMoves.Count : 0;
            int firstExitIndex = committedExits != null ? committedExits.Count : 0;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            int alignmentStride = level != null ? Mathf.Max(1, level.subdivisions) : 1;
            boardSimulationResolver ??= new BoardSimulationResolver(this);
            boardSimulationResolver.ResolveToRest(
                BoardSnapshot,
                pieceJointGraph,
                alignmentStride,
                committedMoves,
                committedExits,
                out bool hitIterationLimit);
            if (hitIterationLimit)
            {
                int moveCount = committedMoves != null ? committedMoves.Count - firstMoveIndex : 0;
                int exitCount = committedExits != null ? committedExits.Count - firstExitIndex : 0;
                Debug.LogError(
                    $"[Simulation] Resolve stopped at its iteration limit after {moveCount} moves and {exitCount} exits; " +
                    "a board rule is looping.",
                    this);
            }

            bool hasMoves = committedMoves != null && committedMoves.Count > firstMoveIndex;
            bool hasExits = committedExits != null && committedExits.Count > firstExitIndex;
            if (!hasMoves && !hasExits)
                return false;

            if (hasMoves)
            {
                for (int index = firstMoveIndex; index < committedMoves.Count; index++)
                    revealAreaCoordinator?.NotifyPieceMovedByGravity(committedMoves[index].PieceId);
            }

            BoardOccupancyChanged?.Invoke();
            EvaluateBoardOutcomeAfterStateChange();
            return true;
        }

        public bool TryResolveGravity(List<GridGravityMove> committedMoves)
        {
            if (BoardSnapshot == null || committedMoves == null)
                return false;

            int firstMoveIndex = committedMoves.Count;
            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            int alignmentStride = level != null ? Mathf.Max(1, level.subdivisions) : 1;
            gravityResolver ??= new GravityResolver(this);
            gravityResolver.ResolveToRest(
                BoardSnapshot,
                pieceJointGraph,
                alignmentStride,
                committedMoves,
                out bool hitIterationLimit);
            if (hitIterationLimit)
            {
                Debug.LogError(
                    $"[Gravity] Resolve stopped at its iteration limit after {committedMoves.Count - firstMoveIndex} moves; " +
                    "a board rule is moving pieces in a loop.",
                    this);
            }

            if (committedMoves.Count == firstMoveIndex)
                return false;

            for (int index = firstMoveIndex; index < committedMoves.Count; index++)
                revealAreaCoordinator?.NotifyPieceMovedByGravity(committedMoves[index].PieceId);

            BoardOccupancyChanged?.Invoke();
            EvaluateBoardOutcomeAfterStateChange();
            return true;
        }

        bool IBoardRuleQueries.CanParticipateInGravity(PieceModel piece)
        {
            PuzzlePiece activePiece = piece != null ? FindActivePiece(piece.Id) : null;
            return activePiece != null &&
                   !activePiece.IsShredderInteractionLocked &&
                   CanPieceParticipateInGravity(piece);
        }

        bool IBoardRuleQueries.IsLandingSupportedByShredder(
            IReadOnlyList<PieceModel> pieces,
            IReadOnlyList<GridCoordinate> targetAnchors)
        {
            return HasTransitiveShredderSupportBelow(pieces, targetAnchors);
        }

        bool IBoardRuleQueries.CanAdmitToMapExit(PieceModel piece)
        {
            return CanAdmitToMapExit(piece, ignoreSelection: false);
        }

        /// <summary>
        /// Admission for a piece the player is still holding: identical to the
        /// committed rule except that being selected is expected.
        /// </summary>
        public bool CanAdmitHeldPieceToMapExit(PieceModel piece)
        {
            return CanAdmitToMapExit(piece, ignoreSelection: true);
        }

        private bool CanAdmitToMapExit(PieceModel piece, bool ignoreSelection)
        {
            if (piece == null || ShredderCatchZone.ActiveZones.Count == 0)
                return false;

            PuzzlePiece activePiece = FindActivePiece(piece.Id);
            if (activePiece == null)
                return true;

            if ((activePiece.IsSelected && !ignoreSelection) ||
                activePiece.IsShredderInteractionLocked ||
                activePiece.IsMovementLocked)
            {
                return false;
            }

            return revealAreaCoordinator == null || revealAreaCoordinator.CanParticipateInGravity(piece);
        }

        bool IBoardRuleQueries.IsInsideShredderLane(int fineColumn)
        {
            if (BoardSnapshot == null || BoardSnapshot.Grid == null)
                return false;

            if (fineColumn < 0 || fineColumn >= BoardSnapshot.Grid.Columns)
                return false;

            IReadOnlyList<ShredderCatchZone> zones = ShredderCatchZone.ActiveZones;
            if (zones.Count == 0)
                return false;

            GravityLevelDefinition level = GravityLevelRuntime.FindLevelToPlay();
            if (level == null)
                return true;

            float worldX = GravityLevelGridCoordinates.FineCellToWorld(level, new GridCoordinate(fineColumn, 0)).x;
            for (int index = 0; index < zones.Count; index++)
            {
                ShredderCatchZone zone = zones[index];
                if (zone != null && worldX >= zone.LeftX && worldX <= zone.RightX)
                    return true;
            }

            return false;
        }

        void IBoardRuleQueries.OnBeforePieceExitMap(PieceModel piece)
        {
            if (piece == null)
                return;

            PuzzlePiece activePiece = FindActivePiece(piece.Id);
            if (activePiece != null)
                JointSpringPresenter?.PrepareForShredder(activePiece);
            RecordDetachingPartners(piece);
        }

        private void RecordDetachingPartners(PieceModel leavingPiece)
        {
            followerQuery ??= new MapExitResolver(this);
            followerQuery.CollectFollowers(BoardSnapshot, pieceJointGraph, leavingPiece, followerIds);
            for (int index = 0; index < followerIds.Count; index++)
            {
                int partnerId = followerIds[index];
                if (!BoardSnapshot.TryGetPiece(partnerId, out PieceModel partner) || !partner.IsOnBoard)
                    continue;

                detachedJointPartners.Add(new DetachedJointPartner(
                    leavingPiece.Id,
                    partnerId,
                    new GridCoordinate(
                        partner.Anchor.X - partner.PivotOffset.X - (leavingPiece.Anchor.X - leavingPiece.PivotOffset.X),
                        partner.Anchor.Y - partner.PivotOffset.Y - (leavingPiece.Anchor.Y - leavingPiece.PivotOffset.Y)),
                    pieceJointGraph.AreInSameGroup(leavingPiece.Id, partnerId)));
            }

            followerIds.Clear();
        }

        void IBoardRuleQueries.OnPieceCommittedMapExit(PieceModel piece, PieceState previousState)
        {
            if (piece == null)
                return;

            if (previousState != PieceState.OpenFreefall)
                PieceStateChanged?.Invoke(piece.Id, previousState, PieceState.OpenFreefall);

            if (boardFailed || boardCleared)
                return;

            PuzzlePiece exitedPiece = FindActivePiece(piece.Id);
            if (exitedPiece != null)
            {
                ReserveExitedFootprint(piece);
                exitedPiece.MarkMapExitCountersCommitted();
                TryLockFinalShredderOutcome(exitedPiece);
                if (exitedPiece.IsKey)
                    keyLockCoordinator.ConsumeKeyId(exitedPiece.KeyLinkId);
                if (exitedPiece.IsScissor)
                    ropeScissorCoordinator.ConsumeScissorId(exitedPiece.ScissorLinkId);
            }
            else
            {
                // Headless model-only simulations have no runtime shredder capture,
                // so track their destruction count immediately at map exit.
                DestroyedPieceCount++;
            }

            BlockShredded?.Invoke(piece.Id);
            frozenShredderCoordinator.NotifyPieceDestroyed(wakeGravityOnThaw: false);
            idleHintCoordinator.NotifyBoardStateChanged(this);
        }

        // ADR-011: the cells an exited block's shredder body still covers stay
        // reserved. Headless model-only simulations have no body and skip this.
        private void ReserveExitedFootprint(PieceModel piece)
        {
            ShredderConfig config = BlockShredder.Instance != null ? BlockShredder.Instance.Config : null;
            if (config == null || !config.ReserveExitedFootprint)
                return;

            exitedFootprints ??= new ExitedFootprintReservations(FindActivePiece, PuzzleDragController.WakeUpGravity);
            exitedFootprints.TryReserve(BoardSnapshot, piece, Time.time);
        }

        private void TickExitedFootprints()
        {
            if (exitedFootprints == null || !exitedFootprints.HasReservations)
                return;

            ShredderConfig config = BlockShredder.Instance != null ? BlockShredder.Instance.Config : null;
            exitedFootprints.Tick(
                BoardSnapshot,
                GravityLevelRuntime.FindLevelToPlay(),
                Time.time,
                config != null ? config.ExitedFootprintMaxSeconds : 0f);
        }

        public bool IsLandingSupportedByShredderReservation(PieceModel model, GridCoordinate candidateAnchor)
        {
            if (BoardSnapshot == null || model == null)
                return false;

            shredderCheckModels.Clear();
            shredderCheckAnchors.Clear();
            shredderCheckModels.Add(model);
            shredderCheckAnchors.Add(candidateAnchor);
            return HasTransitiveShredderSupportBelow(shredderCheckModels, shredderCheckAnchors);
        }

        private bool HasTransitiveShredderSupportBelow(
            IReadOnlyList<PieceModel> models,
            IReadOnlyList<GridCoordinate> candidateAnchors)
        {
            if (BoardSnapshot == null || models == null || candidateAnchors == null ||
                models.Count == 0 || models.Count != candidateAnchors.Count)
            {
                return false;
            }

            shredderSupportVisitIds.Clear();
            GravityBoardGrid grid = BoardSnapshot.Grid;

            for (int index = 0; index < models.Count; index++)
            {
                PieceModel member = models[index];
                if (member == null)
                    continue;

                AddUniqueVisitId(member.Id);
                EnqueueJointPartnersForShredderSupport(member.Id);
            }

            for (int cursor = 0; cursor < shredderSupportVisitIds.Count; cursor++)
            {
                int pieceId = shredderSupportVisitIds[cursor];
                GridCoordinate anchor;
                PieceModel pieceModel = FindPieceModelInList(models, pieceId, out int listIndex);
                if (pieceModel != null)
                {
                    anchor = candidateAnchors[listIndex];
                }
                else
                {
                    if (!BoardSnapshot.TryGetPiece(pieceId, out pieceModel) || !pieceModel.IsOnBoard)
                        continue;

                    anchor = pieceModel.Anchor;
                }

                if (CollectShredderOrOccupiedBelow(grid, pieceModel, anchor, models))
                    return true;
            }

            return false;
        }

        private void EnqueueJointPartnersForShredderSupport(int pieceId)
        {
            pieceJointGraph.CollectGroupMembers(pieceId, shredderJointBuffer);
            for (int i = 0; i < shredderJointBuffer.Count; i++)
                AddUniqueVisitId(shredderJointBuffer[i]);
        }

        private static PieceModel FindPieceModelInList(
            IReadOnlyList<PieceModel> models,
            int pieceId,
            out int foundIndex)
        {
            for (int index = 0; index < models.Count; index++)
            {
                if (models[index] != null && models[index].Id == pieceId)
                {
                    foundIndex = index;
                    return models[index];
                }
            }

            foundIndex = -1;
            return null;
        }

        private bool CollectShredderOrOccupiedBelow(
            GravityBoardGrid grid,
            PieceModel model,
            GridCoordinate anchor,
            IReadOnlyList<PieceModel> ignoredModels)
        {
            for (int cellIndex = 0; cellIndex < model.LocalCells.Count; cellIndex++)
            {
                GridCoordinate below = anchor.Offset(model.LocalCells[cellIndex]).Offset(new GridCoordinate(0, -1));
                if (!grid.IsInside(below))
                    continue;

                GridCellState state = grid.GetCellState(below);
                if (state == GridCellState.Empty)
                    continue;

                if (state != GridCellState.Reserved && state != GridCellState.Occupied)
                    continue;

                if (!grid.TryGetOccupantId(below, out int occupantId) ||
                    ContainsModelId(ignoredModels, occupantId))
                {
                    continue;
                }

                if (!BoardSnapshot.TryGetPiece(occupantId, out PieceModel occupant))
                    continue;

                if (state == GridCellState.Reserved)
                {
                    if (occupant.State == PieceState.HandoffToPhysics ||
                        occupant.State == PieceState.OpenFreefall ||
                        occupant.State == PieceState.Shredding)
                        return true;

                    continue;
                }

                // A piece held by the player (Dragging) is temporary input geometry, never shredder follow support.
                if (occupant.State == PieceState.Placed || occupant.State == PieceState.Falling)
                {
                    AddUniqueVisitId(occupantId);
                    EnqueueJointPartnersForShredderSupport(occupantId);
                }
            }

            return false;
        }

        private static bool ContainsModelId(IReadOnlyList<PieceModel> models, int pieceId)
        {
            for (int index = 0; index < models.Count; index++)
            {
                if (models[index] != null && models[index].Id == pieceId)
                    return true;
            }

            return false;
        }

        private void AddUniqueVisitId(int pieceId)
        {
            for (int index = 0; index < shredderSupportVisitIds.Count; index++)
            {
                if (shredderSupportVisitIds[index] == pieceId)
                    return;
            }

            shredderSupportVisitIds.Add(pieceId);
        }

        public void CollectJointGroupPieces(int sourcePieceId, List<PuzzlePiece> results)
        {
            if (results == null)
                return;

            results.Clear();
            pieceJointGraph.CollectGroupMembers(sourcePieceId, jointGroupMemberIds);
            if (jointGroupMemberIds.Count == 0)
            {
                PuzzlePiece fallbackPiece = FindActivePiece(sourcePieceId);
                if (fallbackPiece != null)
                    results.Add(fallbackPiece);
                return;
            }

            for (int memberIndex = 0; memberIndex < jointGroupMemberIds.Count; memberIndex++)
            {
                PuzzlePiece runtimePiece = FindActivePiece(jointGroupMemberIds[memberIndex]);
                if (runtimePiece != null)
                    results.Add(runtimePiece);
            }

            if (results.Count == 0)
            {
                PuzzlePiece fallbackPiece = FindActivePiece(sourcePieceId);
                if (fallbackPiece != null)
                    results.Add(fallbackPiece);
            }
        }

        private bool TryMovePieceGroupOnGrid(
            PuzzlePiece piece,
            GridCoordinate targetAnchor,
            bool transitionToPlaced,
            out GridPlacementResult result)
        {
            result = GridPlacementResult.Failure(
                GridPlacementFailureReason.EmptyPiece,
                targetAnchor,
                GridCellState.Empty,
                default);
            if (!TryGetPieceModel(piece, out PieceModel source))
                return false;

            if (transitionToPlaced)
                CaptureGroupStates(source);

            if (!DragMoveResolverInstance.TryCommitGroupMove(
                    BoardSnapshot,
                    pieceJointGraph,
                    source,
                    targetAnchor,
                    transitionToPlaced,
                    out result))
            {
                preReleaseStates.Clear();
                return false;
            }

            NotifyGroupPlacedAndOccupancyChanged(
                notifyPlacedTransitions: transitionToPlaced,
                evaluateOutcome: transitionToPlaced && jointGroupModels.Count > 1);
            return true;
        }

        private void CaptureGroupStates(PieceModel source)
        {
            preReleaseStates.Clear();
            if (!TryCollectJointGroupModels(source.Id, jointGroupModels))
                return;

            for (int index = 0; index < jointGroupModels.Count; index++)
                preReleaseStates.Add(jointGroupModels[index].State);
        }

        private void NotifyGroupPlacedAndOccupancyChanged(bool notifyPlacedTransitions, bool evaluateOutcome)
        {
            if (notifyPlacedTransitions)
            {
                for (int index = 0; index < jointGroupModels.Count; index++)
                {
                    PieceModel member = jointGroupModels[index];
                    if (index < preReleaseStates.Count && preReleaseStates[index] != member.State)
                        PieceStateChanged?.Invoke(member.Id, preReleaseStates[index], member.State);
                }
            }

            preReleaseStates.Clear();
            BoardOccupancyChanged?.Invoke();
            if (evaluateOutcome)
                EvaluateBoardOutcomeAfterStateChange();
        }

        private bool TryCollectJointGroupModels(int sourceId, List<PieceModel> results)
        {
            results.Clear();
            if (BoardSnapshot == null)
                return false;

            pieceJointGraph.CollectGroupMembers(sourceId, jointGroupMemberIds);
            if (jointGroupMemberIds.Count == 0)
            {
                if (!BoardSnapshot.TryGetPiece(sourceId, out PieceModel source))
                    return false;

                results.Add(source);
                return true;
            }

            for (int index = 0; index < jointGroupMemberIds.Count; index++)
            {
                if (!BoardSnapshot.TryGetPiece(jointGroupMemberIds[index], out PieceModel member))
                {
                    results.Clear();
                    return false;
                }

                results.Add(member);
            }

            return results.Count > 0;
        }

        public PuzzlePiece FindActivePiece(int sourcePieceId)
        {
            if (activePiecesById.TryGetValue(sourcePieceId, out PuzzlePiece cached))
            {
                if (cached != null && cached.isActiveAndEnabled && cached.SourcePieceId == sourcePieceId)
                    return cached;

                activePiecesById.Remove(sourcePieceId);
            }

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece != null && piece.SourcePieceId == sourcePieceId)
                {
                    activePiecesById[sourcePieceId] = piece;
                    return piece;
                }
            }

            return null;
        }

        /// <summary>
        /// Rebases every joint endpoint of a hammer-edited member. Endpoint
        /// blocks are local to the model anchor, and a hammer edit can move
        /// that anchor (an edge row removed) or split the member into
        /// fragments. Each endpoint follows the candidate that still owns its
        /// complete world block; otherwise the joint is removed.
        /// </summary>
        private void RemapHammeredJointEndpoints(
            int sourceMemberId,
            GridCoordinate sourceAnchor,
            IReadOnlyList<PieceModel> candidates)
        {
            if (candidates == null)
                return;

            pieceJointGraph.CollectJoints(jointBuffer);
            hammerJointReplacements.Clear();
            hammerRemovedJointIds.Clear();
            for (int jointIndex = 0; jointIndex < jointBuffer.Count; jointIndex++)
            {
                PieceJointGraph.Joint joint = jointBuffer[jointIndex];
                if (!joint.ContainsMember(sourceMemberId))
                    continue;

                int memberA = joint.MemberA;
                GridCoordinate blockA = joint.BlockA;
                int memberB = joint.MemberB;
                GridCoordinate blockB = joint.BlockB;
                if ((memberA == sourceMemberId &&
                     !TryRemapJointEndpoint(sourceAnchor, candidates, ref memberA, ref blockA)) ||
                    (memberB == sourceMemberId &&
                     !TryRemapJointEndpoint(sourceAnchor, candidates, ref memberB, ref blockB)) ||
                    memberA == memberB)
                {
                    hammerRemovedJointIds.Add(joint.Id);
                    continue;
                }

                hammerJointReplacements.Add(new PieceJointGraph.Joint(joint.Id, memberA, memberB, blockA, blockB));
            }

            pieceJointGraph.ApplyJointEdits(hammerJointReplacements, hammerRemovedJointIds);
            hammerJointReplacements.Clear();
            hammerRemovedJointIds.Clear();
        }

        private bool TryRemapJointEndpoint(
            GridCoordinate sourceAnchor,
            IReadOnlyList<PieceModel> candidates,
            ref int memberId,
            ref GridCoordinate block)
        {
            GridCoordinate worldBlock = sourceAnchor.Offset(block);
            for (int index = 0; index < candidates.Count; index++)
            {
                PieceModel candidate = candidates[index];
                if (!ContainsCompleteJointBlock(candidate, worldBlock))
                    continue;

                memberId = candidate.Id;
                block = new GridCoordinate(
                    worldBlock.X - candidate.Anchor.X,
                    worldBlock.Y - candidate.Anchor.Y);
                return true;
            }

            return false;
        }

        private bool ContainsCompleteJointBlock(PieceModel model, GridCoordinate worldBlock)
        {
            if (model == null)
                return false;

            for (int y = 0; y < jointBlockSize; y++)
            for (int x = 0; x < jointBlockSize; x++)
            {
                GridCoordinate expected = new GridCoordinate(worldBlock.X + x, worldBlock.Y + y);
                bool contains = false;
                for (int localIndex = 0; localIndex < model.LocalCells.Count; localIndex++)
                {
                    if (model.GetWorldCell(localIndex).Equals(expected))
                    {
                        contains = true;
                        break;
                    }
                }

                if (!contains)
                    return false;
            }

            return true;
        }

        private bool IsInsideJointBlock(GridCoordinate localCell, GridCoordinate blockOrigin)
        {
            return localCell.X >= blockOrigin.X && localCell.X < blockOrigin.X + jointBlockSize &&
                   localCell.Y >= blockOrigin.Y && localCell.Y < blockOrigin.Y + jointBlockSize;
        }

        private bool TryTransitionPieceState(PieceModel model, PieceState nextState)
        {
            if (model == null)
                return false;

            PieceState previousState = model.State;
            if (model.TrySetState(nextState))
            {
                if (previousState != nextState)
                    PieceStateChanged?.Invoke(model.Id, previousState, nextState);
                return true;
            }

            Debug.LogWarning(
                $"[PieceState] Rejected transition for piece {model.Id}: {previousState} -> {nextState}.",
                this);
            return false;
        }

        public void StartTimer()
        {
            // Every drag/tap path may request a start. The first accepted
            // player action owns the bomb countdown's epoch; later requests
            // must never reset it. Timer must not start while entrance lock holds.
            if (IsTimerStarted || IsEntranceInputLocked)
                return;

            if (!TryTransitionGameState(GameState.Playing))
                return;

            IsTimerStarted = true;
            isAttemptFree = playerLives != null && playerLives.HasUnlimitedLives;
            idleHintCoordinator.ClearAndDisarm();
            bombElapsedSeconds = 0f;
            RefreshActiveBombUrgencyOnTimerStart();
        }

        private static void RefreshActiveBombUrgencyOnTimerStart()
        {
            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece != null && piece.IsBomb && !piece.IsBombDefused)
                    piece.RefreshBombUrgencyOnTimerStart();
            }
        }

        /// <summary>
        /// Triggers the staggered bottom-to-top level entrance presentation and locks
        /// input for the deterministically calculated duration. Gameplay never waits on tweens.
        /// </summary>
        public void BeginLevelEntrance(TweenConfig tweenConfig)
        {
            CancelLevelEntranceSound(stopAudio: true);
            cachedEntranceTweenConfig = tweenConfig;
            deferredEntranceTweenConfig = null;
            idleHintCoordinator.ClearAndDisarm();
            entrancePiecesBuffer.Clear();
            entranceSortKeyByPieceId.Clear();
            entranceDelayByPieceId.Clear();

            IReadOnlyList<PuzzlePiece> activePieces = PuzzlePiece.ActivePieces;
            if (tweenConfig == null || activePieces.Count == 0 || !IsLevelRunning)
            {
                if (entranceInputLockActive)
                {
                    entranceInputLockActive = false;
                    entranceUnlockTime = 0f;
                    EntranceInputLockChanged?.Invoke(false);
                }
                if (IsLevelRunning)
                    idleHintCoordinator.ArmAndReset();
                return;
            }

            for (int index = 0; index < activePieces.Count; index++)
            {
                PuzzlePiece piece = activePieces[index];
                if (piece == null || !piece.gameObject.activeInHierarchy || IsPieceInBoxOrElevator(piece))
                    continue;

                entrancePiecesBuffer.Add(piece);
                entranceSortKeyByPieceId[piece.GetInstanceID()] = ResolveEntranceSortKey(piece);
            }

            if (entrancePiecesBuffer.Count == 0)
            {
                if (entranceInputLockActive)
                {
                    entranceInputLockActive = false;
                    entranceUnlockTime = 0f;
                    EntranceInputLockChanged?.Invoke(false);
                }
                if (IsLevelRunning)
                    idleHintCoordinator.ArmAndReset();
                return;
            }

            if (entranceHeldByCover || awaitingBoosterRewardDismissal)
            {
                HoldLevelEntranceStartPose(tweenConfig);
                return;
            }

            cachedEntranceSortComparison ??= CompareEntrancePiecesBottomToTop;
            entrancePiecesBuffer.Sort(cachedEntranceSortComparison);

            float staggerDelay = tweenConfig.LevelEntranceStaggerDelay;
            float pieceDuration = tweenConfig.LevelEntrancePieceDuration;
            float totalDuration = (entrancePiecesBuffer.Count - 1) * staggerDelay + pieceDuration;

            entranceUnlockTime = Time.time + totalDuration;
            entranceInputLockActive = totalDuration > 0f;

            for (int index = 0; index < entrancePiecesBuffer.Count; index++)
            {
                PuzzlePiece piece = entrancePiecesBuffer[index];
                float delay = index * staggerDelay;
                entranceDelayByPieceId[piece.SourcePieceId] = delay;
                piece.PlayLevelEntrance(delay, tweenConfig);
            }

            JointSpringPresenter?.PlayLevelEntrance(entranceDelayByPieceId, tweenConfig);
            PlayLevelEntranceSound(totalDuration);
            entrancePiecesBuffer.Clear();
            entranceSortKeyByPieceId.Clear();
            entranceDelayByPieceId.Clear();

            if (entranceInputLockActive)
                EntranceInputLockChanged?.Invoke(true);
            idleHintCoordinator.ArmAndReset();
        }

        /// <summary>
        /// Resets the player-inactivity hint timer and clears any active idle hint.
        /// Called on valid piece interactions, usable booster clicks, and board mutations.
        /// </summary>
        public void NotifyPlayerActivity()
        {
            if (IsTimerStarted || GameState != GameState.Ready)
                idleHintCoordinator.ClearAndDisarm();
            else
                idleHintCoordinator.NotifyValidActivity();
        }

        /// <summary>
        /// Returns true iff <paramref name="piece"/> (and its joint group) is eligible
        /// and has at least one valid move on the authoritative board grid.
        /// </summary>
        public bool HasValidIdleHintMove(PuzzlePiece piece)
        {
            return idleHintCoordinator.HasValidMoveForPiece(this, piece);
        }

        public bool TryPauseIdleHint(object owner)
        {
            return owner != null && idleHintPauseOwners.Add(owner);
        }

        public void ResumeIdleHint(object owner)
        {
            if (owner != null)
                idleHintPauseOwners.Remove(owner);
        }

        internal bool IsPieceInBoxOrElevatorForHint(PuzzlePiece piece)
        {
            return IsPieceInBoxOrElevator(piece);
        }

        internal bool TryCollectJointGroupModelsForHint(int sourceId, List<PieceModel> results)
        {
            return TryCollectJointGroupModels(sourceId, results);
        }

        internal bool IsTutorialTargetingActiveForIdleHint()
        {
            IBoosterFirstUseTutorialGate gate = BoosterFirstUseTutorialRuntime.Gate;
            if (gate != null &&
                (gate.BlocksBoardDrag ||
                 gate.IsFirstUseActive(BoosterRewardType.Hammer) ||
                 gate.IsFirstUseActive(BoosterRewardType.Rocket) ||
                 gate.IsFirstUseActive(BoosterRewardType.FreezeTimer)))
            {
                return true;
            }

            if (TutorialHandView.Active != null && TutorialHandView.Active.IsPlaying)
                return true;

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                PuzzlePiece piece = pieces[index];
                if (piece != null && piece.IsTutorialTargeted)
                    return true;
            }

            return false;
        }

        private GridCoordinate ResolveEntranceSortKey(PuzzlePiece piece)
        {
            if (TryGetPieceModel(piece, out PieceModel model) && model.LocalCells.Count > 0)
            {
                int minY = int.MaxValue;
                int minX = int.MaxValue;
                for (int index = 0; index < model.LocalCells.Count; index++)
                {
                    GridCoordinate cell = model.GetWorldCell(index);
                    if (cell.Y < minY)
                    {
                        minY = cell.Y;
                        minX = cell.X;
                    }
                    else if (cell.Y == minY && cell.X < minX)
                    {
                        minX = cell.X;
                    }
                }

                return new GridCoordinate(minX, minY);
            }

            Vector3 pos = piece.transform.position;
            return new GridCoordinate(Mathf.RoundToInt(pos.x * 100f), Mathf.RoundToInt(pos.y * 100f));
        }

        /// <summary>
        /// Called before the level is built behind the loading cover: the entrance
        /// waits, with input locked, until <see cref="ReleaseLevelEntranceFromCover"/>.
        /// </summary>
        public void HoldLevelEntranceForCover()
        {
            entranceHeldByCover = true;
        }

        /// <summary>The loading cover has fully opened; the waiting entrance may start.</summary>
        public void ReleaseLevelEntranceFromCover()
        {
            if (!entranceHeldByCover)
                return;

            entranceHeldByCover = false;
            if (deferredEntranceTweenConfig != null)
                BeginLevelEntrance(deferredEntranceTweenConfig);
            if (!IsEntranceInputLocked)
                EntranceInputLockChanged?.Invoke(false);
        }

        /// <summary>
        /// The loading cover or a level-start feature panel hides the board: pieces
        /// wait in their entrance start pose, and the entrance (animation, cue,
        /// input lock) starts when both are gone.
        /// </summary>
        private void HoldLevelEntranceStartPose(TweenConfig tweenConfig)
        {
            deferredEntranceTweenConfig = tweenConfig;
            LoadLevelEntranceClip();
            JointSpringPresenter?.HoldLevelEntranceStartPose(tweenConfig);
            for (int index = 0; index < entrancePiecesBuffer.Count; index++)
                entrancePiecesBuffer[index].HoldLevelEntranceStartPose(tweenConfig);

            entrancePiecesBuffer.Clear();
            entranceSortKeyByPieceId.Clear();
        }

        /// <summary>
        /// Loops the level-entrance clip on spawn start and fades it out briefly
        /// when the blocks finish settling to avoid an abrupt stop click.
        /// </summary>
        private void PlayLevelEntranceSound(float placementDuration)
        {
            CancelLevelEntranceSound(stopAudio: true);

            if (!SoundFeedbackRuntime.IsSoundEnabled)
            {
                if (levelEntranceAudioSource != null)
                    levelEntranceAudioSource.mute = true;
                return;
            }

            if (levelEntranceAudioSource == null || levelEntranceAudioClip == null)
                return;

            LoadLevelEntranceClip();

            levelEntranceAudioSource.mute = false;
            levelEntranceAudioSource.playOnAwake = false;
            levelEntranceAudioSource.loop = true;
            levelEntranceAudioSource.clip = levelEntranceAudioClip;
            levelEntranceAudioSource.volume = levelEntranceAudioVolume * SoundFeedbackRuntime.SoundVolume;
            levelEntranceAudioSource.Play();

            float settleDelay = Mathf.Max(0f, placementDuration);
            float fadeDuration = Mathf.Clamp(levelEntranceFadeOutDuration, 0.05f, 0.1f);
            cachedLevelEntranceFadeComplete ??= StopAndResetLevelEntranceAudio;

            levelEntranceSoundSequence = DOTween.Sequence()
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
            if (settleDelay > 0f)
                levelEntranceSoundSequence.AppendInterval(settleDelay);
            levelEntranceSoundSequence
                .Append(levelEntranceAudioSource.DOFade(0f, fadeDuration).SetEase(Ease.Linear))
                .OnComplete(cachedLevelEntranceFadeComplete);
        }

        private void LoadLevelEntranceClip()
        {
            if (levelEntranceAudioClip != null &&
                levelEntranceAudioClip.loadState == AudioDataLoadState.Unloaded)
                levelEntranceAudioClip.LoadAudioData();
        }

        private void CancelLevelEntranceSound(bool stopAudio)
        {
            levelEntranceSoundSequence?.Kill();
            levelEntranceSoundSequence = null;
            if (stopAudio)
                StopAndResetLevelEntranceAudio();
        }

        private void StopAndResetLevelEntranceAudio()
        {
            if (levelEntranceAudioSource != null)
            {
                if (levelEntranceAudioSource.isPlaying)
                    levelEntranceAudioSource.Stop();
                levelEntranceAudioSource.volume = levelEntranceAudioVolume * SoundFeedbackRuntime.SoundVolume;
            }
            levelEntranceSoundSequence = null;
        }

        private int CompareEntrancePiecesBottomToTop(PuzzlePiece a, PuzzlePiece b)
        {
            GridCoordinate keyA = entranceSortKeyByPieceId[a.GetInstanceID()];
            GridCoordinate keyB = entranceSortKeyByPieceId[b.GetInstanceID()];
            int yCompare = keyA.Y.CompareTo(keyB.Y);
            if (yCompare != 0)
                return yCompare;

            int xCompare = keyA.X.CompareTo(keyB.X);
            if (xCompare != 0)
                return xCompare;

            return a.SourcePieceId.CompareTo(b.SourcePieceId);
        }

        public void NotifyPieceDestroyed(PuzzlePiece destroyedPiece, bool wakeGravity = true)
        {
            if (!IsLevelRunning || destroyedPiece == null)
                return;

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            if (destroyedPiece.IsMapExitCountersCommitted)
            {
                AdvanceIceCountersForDestruction(destroyedPiece, pieces);
                keyLockCoordinator.NotifyPieceDestroyed(destroyedPiece, pieces);
                ropeScissorCoordinator.NotifyPieceDestroyed(destroyedPiece, pieces);
                idleHintCoordinator.NotifyBoardStateChanged(this);
                if (wakeGravity)
                    PuzzleDragController.WakeUpGravity();
                return;
            }

            // A bomb's contract is stricter than ordinary piece removal: it
            // must enter a shredder or be explicitly defused by a hammer.
            // Defusal preserves the piece's grid footprint. Falling off the
            // board or another destruction path cannot silently satisfy its
            // objective.
            if (destroyedPiece.IsBomb && !destroyedPiece.IsBombDefused && !destroyedPiece.IsBeingShredded)
            {
                Debug.Log($"[BombBlock] '{destroyedPiece.name}' was removed without entering a shredder.", destroyedPiece);
                BoardOutcome hazardOutcome = BoardOutcomeResolver.Evaluate(
                    BoardSnapshot,
                    revealAreaCoordinator != null && revealAreaCoordinator.HasPendingRevealContent,
                    undefusedBombRemoved: true,
                    bombExpired: false,
                    hasTimeLimit: false,
                    timeRemaining: TimeRemaining,
                    areVisualBodiesSettled: true);
                if (hazardOutcome.ShouldFailLevel)
                    FailLevel();
            }

            bool isOffBoardShredderFeed = destroyedPiece.IsBeingShredded &&
                                           TryGetPieceModel(destroyedPiece, out PieceModel model) &&
                                           model.State == PieceState.Shredding &&
                                           !model.IsOnBoard;

            // Legacy feeds retain their grid footprint until their cutter
            // frontier releases it. Freefall pieces were deliberately cleared
            // at the handoff line and therefore only report progress here;
            // reserving them again would create a ghost grid obstruction.
            bool keepsGridReservation = destroyedPiece.IsBeingShredded && !isOffBoardShredderFeed;
            if (keepsGridReservation)
                TryReservePieceInGrid(destroyedPiece, PieceState.Shredding);
            else
                TryClearPieceFromGrid(destroyedPiece, PieceState.Shredding);
            if (destroyedPiece.IsBeingShredded)
                BlockShredded?.Invoke(destroyedPiece.SourcePieceId);
            // The wakeup below (when requested) also covers a thawed section.
            frozenShredderCoordinator.NotifyPieceDestroyed(wakeGravityOnThaw: false);
            AdvanceIceCountersForDestruction(destroyedPiece, pieces);

            keyLockCoordinator.NotifyPieceDestroyed(destroyedPiece, pieces);
            ropeScissorCoordinator.NotifyPieceDestroyed(destroyedPiece, pieces);
            idleHintCoordinator.NotifyBoardStateChanged(this);
            EvaluateBoardOutcomeAfterStateChange();
            if (wakeGravity)
                PuzzleDragController.WakeUpGravity();
        }

        private void AdvanceIceCountersForDestruction(
            PuzzlePiece destroyedPiece,
            IReadOnlyList<PuzzlePiece> pieces)
        {
            DestroyedPieceCount++;
            for (int i = 0; i < pieces.Count; i++)
            {
                // Only ice depends on the count. A refresh rebuilds the whole
                // presentation of a piece, so the others are left alone.
                PuzzlePiece piece = pieces[i];
                if (piece != null && piece != destroyedPiece && piece.IsFrozen)
                    piece.RefreshFreezeState(DestroyedPieceCount);
            }
        }

        /// <summary>
        /// True once the Key with this authored Piece Id has been destroyed.
        /// A Lock spawned afterwards (for example from a Box) starts open.
        /// </summary>
        public bool IsKeyConsumed(string keyPieceId)
        {
            return keyLockCoordinator.IsKeyConsumed(keyPieceId);
        }

        /// <summary>Reports a still-locked Lock that the Rocket has taken off the board.</summary>
        public void NotifyLockCarriedAway(PuzzlePiece lockPiece)
        {
            keyLockCoordinator.NotifyLockCarriedAway(lockPiece, PuzzlePiece.ActivePieces);
        }

        /// <summary>Opens a Lock hit by the Hammer and consumes its Key.</summary>
        public bool TryBreakLockWithHammer(PuzzlePiece lockPiece)
        {
            return keyLockCoordinator.TryBreakLockWithHammer(lockPiece, PuzzlePiece.ActivePieces);
        }

        /// <summary>
        /// True once the Scissor with this authored Piece Id has been consumed
        /// (destroyed, or its rope cut by the Hammer). A Rope spawned
        /// afterwards starts with that rope already cut.
        /// </summary>
        public bool IsScissorConsumed(string scissorPieceId)
        {
            return ropeScissorCoordinator.IsScissorConsumed(scissorPieceId);
        }

        /// <summary>Cuts every remaining rope of a Rope hit by the Hammer and consumes their Scissors.</summary>
        public bool TryBreakRopeWithHammer(PuzzlePiece ropePiece)
        {
            return ropeScissorCoordinator.TryBreakRopeWithHammer(ropePiece, PuzzlePiece.ActivePieces);
        }

        /// <summary>Reports a still-locked Rope that has been taken off the board.</summary>
        public void NotifyRopeCarriedAway(PuzzlePiece ropePiece)
        {
            ropeScissorCoordinator.NotifyRopeCarriedAway(ropePiece, PuzzlePiece.ActivePieces);
        }

        /// <summary>
        /// Forwards a completed hammer removal after the board has committed
        /// the piece destruction. The reveal coordinator remains the sole
        /// owner of Box counter state.
        /// </summary>
        public void NotifyPieceHammerDestroyed(int pieceId)
        {
            revealAreaCoordinator?.NotifyPieceHammerDestroyed(pieceId);
        }

        public void AddTime(float seconds)
        {
            if (seconds > 0f && TimeLimit > 0f)
            {
                TimeRemaining += seconds;
            }
        }

        /// <summary>
        /// Restores a board that failed solely because its countdown reached
        /// zero. The board authorizes only one recovery per level and owns
        /// both the state transition and timer mutation.
        /// </summary>
        public bool TryResumeAfterTimerExpiry(float seconds)
        {
            if (!BoardOutcomeResolver.CanResumeAfterTimerExpiry(
                    TimeLimit,
                    boardFailed,
                    boardCleared,
                    GameState,
                    WasTimerExpiryFailure,
                    TimeRemaining,
                    seconds))
            {
                Debug.LogWarning("[Timer] Continue was rejected because the board is not awaiting a timer-expiry recovery.", this);
                return false;
            }

            boardFailed = false;
            WasTimerExpiryFailure = false;
            finalShredderOutcomeLocked = false;
            logicalWinLocked = false;
            timerPauseOwners.Clear();
            timerFreezeOwners.Clear();
            TimeLimit = Mathf.Max(TimeLimit, seconds);
            TimeRemaining = seconds;

            if (TryTransitionGameState(GameState.Playing))
            {
                timerExpiryContinueCount++;
                idleHintCoordinator.ClearAndDisarm();
                return true;
            }

            boardFailed = true;
            WasTimerExpiryFailure = true;
            TimeRemaining = 0f;
            return false;
        }

        /// <summary>
        /// Adds an owner-specific timer pause. Multiple systems may pause the
        /// timer safely; it resumes only after every owner releases its pause.
        /// </summary>
        public bool TryPauseTimer(object owner)
        {
            if (owner == null || !IsTimerActive || TimeRemaining <= 0f)
                return false;

            bool wasPaused = IsTimerPaused;
            bool added = timerPauseOwners.Add(owner);
            if (!wasPaused && IsTimerPaused)
                NotifyBombUrgencyPausedChanged(true);
            return added;
        }

        /// <summary>
        /// Like <see cref="TryPauseTimer"/>, but play goes on: <see cref="IsPlayPaused"/> stays
        /// as it is. Released by <see cref="ResumeTimer"/>.
        /// </summary>
        public bool TryFreezeTimer(object owner)
        {
            if (!TryPauseTimer(owner))
                return false;

            timerFreezeOwners.Add(owner);
            return true;
        }

        /// <summary>
        /// Releases only the pause belonging to the supplied owner.
        /// </summary>
        public void ResumeTimer(object owner)
        {
            if (owner == null)
                return;

            bool wasPaused = IsTimerPaused;
            timerFreezeOwners.Remove(owner);
            if (timerPauseOwners.Remove(owner) && wasPaused && !IsTimerPaused)
                NotifyBombUrgencyPausedChanged(false);
        }

        /// <summary>
        /// Atomically hands an existing timer pause to another owner. This is
        /// used when a presentation sequence starts an effect whose gameplay
        /// component must own the remainder of the pause window.
        /// </summary>
        public bool TryTransferTimerPause(object currentOwner, object nextOwner)
        {
            if (currentOwner == null || nextOwner == null ||
                !timerPauseOwners.Contains(currentOwner))
                return false;

            timerPauseOwners.Add(nextOwner);
            timerPauseOwners.Remove(currentOwner);
            if (timerFreezeOwners.Remove(currentOwner))
                timerFreezeOwners.Add(nextOwner);
            return true;
        }

        public void SetRemovalHeight(float height)
        {
            removalHeight = height;
        }

        public void EnableSequentialLevels()
        {
            sequentialLevelsEnabled = true;
        }

        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("Gravity.Board.Update");

        private void Update()
        {
            using (UpdateMarker.Auto())
                TickUpdate();
        }

        private void TickUpdate()
        {
            // LevelComplete is already committed here, so this runs before
            // the IsLevelRunning guard below.
            if (winPanelRevealPending)
                TryRevealPendingWinPanel();

            // The scene-authored board exists before the selected level has
            // supplied its snapshot and pooled pieces. Keep it inert during
            // Initialize so an empty runtime list is not treated as a win.
            if (!IsLevelRunning)
                return;

            if (entranceInputLockActive && Time.time >= entranceUnlockTime)
            {
                entranceInputLockActive = false;
                EntranceInputLockChanged?.Invoke(false);
                if (GameState == GameState.Ready && !IsTimerStarted)
                    idleHintCoordinator.ArmAndReset();
                if (tutorialResumeAfterEntrance)
                {
                    tutorialResumeAfterEntrance = false;
                    boosterFirstUseTutorial?.ResumePending(boosterRewardConfigs);
                }
            }

            idleHintCoordinator.Tick(this, cachedEntranceTweenConfig, Time.deltaTime);
            TickExitedFootprints();

            if (IsTimerActive && !IsTimerPaused)
            {
                TimeRemaining = Mathf.Max(0f, TimeRemaining - Time.deltaTime);
            }

            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            // Bombs share the board timer's owner-scoped pause contract. This
            // keeps their remaining-time presentation and expiry aligned with
            // a Freeze Timer booster's authoritative pause window.
            if (IsTimerStarted && !boardCleared && !boardFailed && !IsTimerPaused)
            {
                bombElapsedSeconds += Time.deltaTime;
                if (UpdateBombTimers(pieces))
                    return;
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                PuzzlePiece piece = pieces[i];
                if (piece == null)
                    continue;

                // A shredder feed owns its own completion and pooled release.
                // The generic off-board cleanup must not race that coroutine.
                if (piece.IsShredderInteractionLocked)
                    continue;

                if (piece.transform.position.y < removalHeight)
                {
                    piece.ReportDestroyed();
                    piece.ReleaseInstance();
                }
            }

            if (!boardCleared && !boardFailed)
            {
                EvaluateBoardOutcome(pieces, allowTimerExpiryCheck: true);
            }
        }

        private void EvaluateBoardOutcomeAfterStateChange()
        {
            if (!IsLevelRunning || boardCleared || boardFailed)
                return;

            EvaluateBoardOutcome(PuzzlePiece.ActivePieces, allowTimerExpiryCheck: false);
        }

        private void EvaluateBoardOutcome(IReadOnlyList<PuzzlePiece> pieces, bool allowTimerExpiryCheck)
        {
            bool revealPending = revealAreaCoordinator != null &&
                                 revealAreaCoordinator.HasPendingRevealContent;
            bool checkTimerExpiry = allowTimerExpiryCheck && TimeLimit > 0f && TimeRemaining <= 0f;
            bool allSettled = checkTimerExpiry && ArePhysicsBodiesSettled(pieces);

            BoardOutcome outcome = BoardOutcomeResolver.Evaluate(
                BoardSnapshot,
                revealPending,
                undefusedBombRemoved: false,
                bombExpired: false,
                hasTimeLimit: checkTimerExpiry,
                timeRemaining: TimeRemaining,
                areVisualBodiesSettled: allSettled,
                outcomeLockedForShredder: finalShredderOutcomeLocked || logicalWinLocked);

            if (outcome.IsLogicallyWon && !logicalWinLocked)
                logicalWinLocked = true;

            if (outcome.ShouldCompleteLevel)
            {
                CompleteLevel();
                return;
            }

            if (outcome.ShouldFailLevel && outcome.FailureReason == BoardFailureReason.TimeExpired)
            {
                FailLevel(
                    wasTimerExpiry: true,
                    resultRevealDelay: cachedEntranceTweenConfig != null
                        ? cachedEntranceTweenConfig.TimeExpiredHoldSeconds
                        : 0f);
            }
        }

        private static bool ArePhysicsBodiesSettled(IReadOnlyList<PuzzlePiece> pieces)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                PuzzlePiece piece = pieces[i];
                if (piece == null)
                    continue;

                if (piece.Body != null &&
                    (piece.Body.velocity.sqrMagnitude > 0.01f || Mathf.Abs(piece.Body.angularVelocity) > 1f))
                {
                    return false;
                }
            }

            return true;
        }

        private void CompleteLevel()
        {
            LevelProgressManager progress = LevelProgressManager.Instance;
            // Completion starts only after the final shredder feed has
            // fully released its pooled piece. Shredding is an active
            // lifecycle state: its feed still owns renderer clipping,
            // progress scheduling, audio and the Despawn transition.
            // The progress bar's flights and fill are presentation only;
            // they finish alongside the win panel instead of gating it.
            progress?.CompleteForBoardClear();
            boardCleared = true;
            idleHintCoordinator.ClearAndDisarm();
            StopAllBombUrgencyPresentations();
            AwardLevelCoinReward();
            if (UsesWinFlow)
            {
                levelRewardReceipt = playerMeta.CompleteLevel(
                    GravityLevelRuntime.CurrentLevelNumber,
                    awardedCoinReward,
                    progress != null ? progress.TotalAuthoredBlockUnits : 0);
                playerLives?.TryGrantStreakReward(levelRewardReceipt.Streak);
            }
            TryTransitionGameState(GameState.LevelComplete);
            winPanelRevealPending = true;
            winPanelEarliestReveal = Time.unscaledTime + (progress != null ? progress.CompletionHoldSeconds : 0f);
            winPanelRevealDeadline = Time.unscaledTime + (progress != null ? progress.CompletionRevealMaxDelay : 0f);
            TryRevealPendingWinPanel();

            OnLevelCleared?.Invoke();
            LevelCleared?.Invoke();
            BoosterEconomyRuntime.Current.ProcessFirstTimeLevelCompletion(GravityLevelRuntime.CurrentLevelNumber);
            GravityLevelRuntime.SaveCompletedLevelProgression();
            HapticFeedbackRuntime.LevelCompleted();

            if (ActiveWinPanel != null)
            {
                // The panel owns the player's next-level decision.
            }
            else if (!string.IsNullOrEmpty(winSceneName))
            {
                StartCoroutine(LoadWinScene(winSceneName));
            }
            else if (sequentialLevelsEnabled && GravityLevelRuntime.HasNextLevel)
            {
                StartCoroutine(LoadNextLevel());
            }
            else
            {
                StartCoroutine(EnterResultAfterDelay());
            }
        }

        /// <summary>
        /// True when <paramref name="piece"/> is the only piece not yet despawned
        /// and no reveal content is pending, i.e. finishing it clears the board.
        /// Read-only query for presentation (the shredder's final-blow flash).
        /// </summary>
        public bool IsFinalRemainingPiece(PuzzlePiece piece)
        {
            if (BoardSnapshot == null || !TryGetPieceModel(piece, out PieceModel pieceModel))
                return false;

            bool revealPending = revealAreaCoordinator != null && revealAreaCoordinator.HasPendingRevealContent;
            return BoardOutcomeResolver.IsFinalRemainingPiece(BoardSnapshot, pieceModel.Id, revealPending);
        }

        /// <summary>
        /// Pieces still on the board, not counting those already on their way
        /// into the shredder. Read-only query for presentation.
        /// </summary>
        public int PiecesOnBoardCount => BoardOutcomeResolver.CountPiecesOnBoard(BoardSnapshot);

        public bool HasPendingRevealContent =>
            revealAreaCoordinator != null && revealAreaCoordinator.HasPendingRevealContent;

        private bool HasRemainingBoardPieces()
        {
            return BoardOutcomeResolver.HasRemainingDespawnablePieces(BoardSnapshot);
        }

        private bool IsPieceInBoxOrElevator(PuzzlePiece piece)
        {
            if (piece == null || revealAreaCoordinator == null)
                return false;

            if (!TryGetPieceModel(piece, out PieceModel model))
                return false;

            return revealAreaCoordinator.IsPieceInBox(model) ||
                   revealAreaCoordinator.IsPieceInElevator(model);
        }

        private bool UpdateBombTimers(IReadOnlyList<PuzzlePiece> pieces)
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < pieces.Count; i++)
            {
                PuzzlePiece piece = pieces[i];
                if (piece == null || !piece.IsBomb || piece.IsBombDefused ||
                    piece.IsShredderInteractionLocked)
                    continue;

                bool isPaused = piece.IsFrozen || IsPieceInBoxOrElevator(piece);
                if (isPaused)
                {
                    piece.SyncFrozenBombElapsed(bombElapsedSeconds);
                    continue;
                }

                piece.TickBombTimer(dt);
                if (piece.BombRemainingSeconds > 0f)
                    continue;

                Debug.Log($"[BombBlock] '{piece.name}' was not shredded before its timer expired.", piece);
                BoardOutcome bombOutcome = BoardOutcomeResolver.Evaluate(
                    BoardSnapshot,
                    revealAreaCoordinator != null && revealAreaCoordinator.HasPendingRevealContent,
                    undefusedBombRemoved: false,
                    bombExpired: true,
                    hasTimeLimit: false,
                    timeRemaining: TimeRemaining,
                    areVisualBodiesSettled: true);
                if (bombOutcome.ShouldFailLevel)
                    FailLevel(resultRevealDelay: PlayBombExplosion(piece));
                return true;
            }

            return false;
        }

        private float PlayBombExplosion(PuzzlePiece bomb)
        {
            if (bombExplosionPresentation == null)
                return 0f;

            Vector3 burstCenter = bomb.TryGetBombVisualImpactPoint(out Vector2 iconCenter)
                ? (Vector3)iconCenter
                : bomb.CollisionBounds.center;
            return bombExplosionPresentation.Play(
                bomb.transform,
                burstCenter,
                bomb.VisualColor,
                bomb.HideForBombExplosion);
        }

        private static void NotifyBombUrgencyPausedChanged(bool paused)
        {
            SoundFeedbackRuntime.SetBombFuseBurningPaused(paused);
            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int i = 0; i < pieces.Count; i++)
            {
                PuzzlePiece piece = pieces[i];
                if (piece != null && piece.IsBomb && !piece.IsBombDefused)
                    piece.SetBombUrgencyPaused(paused);
            }
        }

        private static void StopAllBombUrgencyPresentations()
        {
            SoundFeedbackRuntime.ClearAllBombFuseBurning();
            IReadOnlyList<PuzzlePiece> pieces = PuzzlePiece.ActivePieces;
            for (int i = 0; i < pieces.Count; i++)
            {
                PuzzlePiece piece = pieces[i];
                if (piece != null && piece.IsBomb)
                    piece.StopBombUrgencyPresentation();
            }
        }

        private void FailLevel(bool wasTimerExpiry = false, float resultRevealDelay = 0f)
        {
            if (boardFailed || boardCleared)
                return;

            boardFailed = true;
            idleHintCoordinator.ClearAndDisarm();
            StopAllBombUrgencyPresentations();
            failResultRevealTime = Time.unscaledTime + Mathf.Max(0f, resultRevealDelay);
            WasTimerExpiryFailure = wasTimerExpiry;
            TryTransitionGameState(GameState.Result);
            Debug.Log("LEVEL FAILED!");
            LevelFailed?.Invoke();
            HapticFeedbackRuntime.LevelFailed();
        }

        private void PlayLevelClearParticleEffects()
        {
            PlayParticleEffect(levelClearParticleEffectA);
            PlayParticleEffect(levelClearParticleEffectB);
            PlayParticleEffect(levelClearParticleEffectC);
            PlayParticleEffect(levelClearParticleEffectD);
            PlayParticleEffect(levelClearParticleEffectE);
            PlayParticleEffect(levelClearParticleEffectF);
            PlayParticleEffect(levelClearParticleEffectG);
        }

        /// <summary>
        /// Opens the win presentation once the final progress presentation has
        /// finished, or when its configured maximum wait has elapsed, but never
        /// before the cleared board has been in view for its hold time.
        /// </summary>
        private void TryRevealPendingWinPanel()
        {
            if (Time.unscaledTime < winPanelEarliestReveal)
                return;

            LevelProgressManager progress = LevelProgressManager.Instance;
            bool presentationFinished = progress == null || progress.IsCompletionPresentationFinished;
            if (!presentationFinished && Time.unscaledTime < winPanelRevealDeadline)
                return;

            winPanelRevealPending = false;
            ShowWinPanel();
            PlayLevelClearParticleEffects();
        }

        /// <summary>
        /// Draws the win panel and confetti once behind the loading screen, so
        /// their first-draw cost does not stall the frame the level is won in.
        /// </summary>
        public void WarmUpWinPresentation()
        {
            // The level decides which buttons the panel shows.
            RefreshWinPanelActionButtonsLayout();
            StartCoroutine(winPresentationWarmUp.Run());
        }

        private void ShowWinPanel()
        {
            winPresentationWarmUp.Finish();
            SoundFeedbackRuntime.SetMusicQuiet(MusicQuietReason.WinScreens, true);
            if (UsesWinFlow)
            {
                bool offersDouble = GravityLevelRuntime.IsX2RewardActiveForCurrentLevel && rewardedAds.IsAvailable;
                winFlow.Open(levelRewardReceipt, offersDouble, offersLives: playerLives != null);
                PlayWinFanfare();
                return;
            }

            if (winPanel == null)
                return;

            bool hasNextLevel = GravityLevelRuntime.HasNextLevel;
            if (nextLevelButton != null)
                nextLevelButton.interactable = true;

            if (nextLevelButtonLabel != null)
            {
                nextLevelButtonLabel.text = hasNextLevel
                    ? $"LEVEL {GravityLevelRuntime.CurrentLevelNumber + 1}"
                    : "COMPLETE";
            }

            if (winPanelCoinAmountText != null)
                winPanelCoinAmountText.text = GravityLevelRuntime.CurrentLevelCoinAmount.ToString();

            if (completedLevelText != null)
                completedLevelText.SetText("Level {0} Completed!", GravityLevelRuntime.CurrentLevelNumber);

            RefreshWinPanelActionButtonsLayout();
            winPanel.SetActive(true);
            PlayWinFanfare();
            PresentWinReward();
        }

        private void PresentWinReward()
        {
            RestartWinParticleEffects();
            if (winCoinRewardPresentation != null && !CollectsRewardOnHome)
                winCoinRewardPresentation.RaiseHudAboveOverlay();
        }

        // The services arrive from the composition root; without them the previous
        // panel stays in charge.
        private bool UsesWinFlow =>
            playerMeta != null && rewardedAds != null && winFlow != null && winFlow.IsEnabled;

        private bool OpensHomeAfterWin => UsesWinFlow && !string.IsNullOrEmpty(winFlow.HomeSceneName);

        private bool CollectsRewardOnHome => OpensHomeAfterWin && winFlow.CollectsRewardsOnHome;

        private GameObject ActiveWinPanel => UsesWinFlow ? winFlow.gameObject : winPanel;

        /// <summary>Supplied by the scene composition root before the level starts.</summary>
        public void ConfigureWinFlow(IPlayerMetaService metaService, IRewardedAdService adService)
        {
            playerMeta = metaService;
            rewardedAds = adService;
        }

        /// <summary>Supplied by the scene composition root; without it attempts cost nothing.</summary>
        public void ConfigureLives(IPlayerLivesService livesService)
        {
            playerLives = livesService;
        }

        /// <summary>
        /// The player starts the level over. Before the first move nothing was tried
        /// yet, so the level still counts as a first try.
        /// </summary>
        public void RecordRetry()
        {
            RecordLostAttempt();
            if (UsesWinFlow && IsTimerStarted)
                playerMeta.RecordRetry(GravityLevelRuntime.CurrentLevelNumber);
        }

        /// <summary>Whether giving up now costs a life.</summary>
        private bool IsLifeAtStake => playerLives != null && IsTimerStarted && !isAttemptLost && !isAttemptFree;

        /// <summary>
        /// The attempt is over without a win. It costs one life, once, unless it began while
        /// lives were unlimited or the player never moved a piece.
        /// </summary>
        public void RecordLostAttempt()
        {
            if (!IsLifeAtStake)
                return;

            isAttemptLost = true;
            playerLives.LoseLife();
        }

        private void DoubleLevelRewardFromWinFlow()
        {
            rewardedAds.Show(HandleDoubleRewardAdClosed);
        }

        private void HandleDoubleRewardAdClosed(bool isRewardEarned)
        {
            if (!isRewardEarned)
            {
                winFlow.ReturnToReward(canDouble: true);
                return;
            }

            int previousBalance = GravityLevelRuntime.CurrentPlayerCoinAmount - awardedCoinReward;
            GravityLevelRuntime.AwardPlayerCoins(awardedCoinReward);
            awardedCoinReward *= 2;
            playerMeta.UpdateUnshownCoinReward(awardedCoinReward);
            if (winCoinRewardPresentation != null)
                winCoinRewardPresentation.HoldHudAt(previousBalance);
            winFlow.ShowDoubledCoins(awardedCoinReward);
            LoadNextLevelFromWinPanel(CollectsRewardOnHome ? winFlow.DoubledCoinsHold : 0f);
        }

        /// <summary>Rolls the HUD coin counter down after a spend. False when nothing presents it.</summary>
        public bool TryPresentCoinSpend(int previousBalance, int newBalance)
        {
            return winCoinRewardPresentation != null &&
                   winCoinRewardPresentation.TryRollHud(previousBalance, newBalance);
        }

        private int awardedCoinReward;

        /// <summary>
        /// Credits the level reward once, at board clear, so leaving the win
        /// panel early can never lose it. The HUD is held at the old balance
        /// until the claim flies the coins in.
        /// </summary>
        private void AwardLevelCoinReward()
        {
            awardedCoinReward = GravityLevelRuntime.CurrentLevelCoinAmount;
            int previousBalance = GravityLevelRuntime.CurrentPlayerCoinAmount;
            GravityLevelRuntime.AwardPlayerCoins(awardedCoinReward);
            if (winCoinRewardPresentation != null && awardedCoinReward > 0)
                winCoinRewardPresentation.HoldHudAt(previousBalance);
        }

        private void CacheWinPanelLayoutReferences()
        {
            if (winPanelX2Button == null && winPanel != null)
            {
                Transform x2Transform = winPanel.transform.Find("x2_add_btn");
                if (x2Transform != null)
                    winPanelX2Button = x2Transform.gameObject;
            }

            if (nextLevelButton != null && !hasNextLevelButtonDefaultAnchoredPos)
            {
                nextLevelButtonRect = nextLevelButton.transform as RectTransform;
                if (nextLevelButtonRect != null)
                {
                    nextLevelButtonDefaultAnchoredPos = nextLevelButtonRect.anchoredPosition;
                    hasNextLevelButtonDefaultAnchoredPos = true;
                }
            }
        }

        private void RefreshWinPanelActionButtonsLayout()
        {
            if (winPanelX2Button == null || !hasNextLevelButtonDefaultAnchoredPos)
                CacheWinPanelLayoutReferences();

            bool showX2Button = GravityLevelRuntime.IsX2RewardActiveForCurrentLevel;
            if (winPanelX2Button != null && winPanelX2Button.activeSelf != showX2Button)
                winPanelX2Button.SetActive(showX2Button);

            if (nextLevelButtonRect != null && hasNextLevelButtonDefaultAnchoredPos)
            {
                float targetX = showX2Button ? nextLevelButtonDefaultAnchoredPos.x : 0f;
                nextLevelButtonRect.anchoredPosition = new Vector2(
                    targetX,
                    nextLevelButtonDefaultAnchoredPos.y);
            }
        }

        private void PlayWinFanfare()
        {
            SoundFeedbackRuntime.LevelCompleted(winFanfareAudioClip);
        }

        private bool nextLevelTransitionPending;

        private void LoadNextLevelFromWinPanel()
        {
            LoadNextLevelFromWinPanel(holdSeconds: 0f);
        }

        private void LoadNextLevelFromWinPanel(float holdSeconds)
        {
            if (nextLevelTransitionPending)
                return;

            nextLevelTransitionPending = true;
            if (nextLevelButton != null)
                nextLevelButton.interactable = false;

            StartCoroutine(ExecuteNextLevelFromWinPanel(holdSeconds));
        }

        private IEnumerator ExecuteNextLevelFromWinPanel(float holdSeconds)
        {
            // Give a crisp, brief window (0.12s) so the button's click feedback
            // completes naturally rather than killing tweens abruptly on frame 0.
            yield return new WaitForSecondsRealtime(0.12f + holdSeconds);

            // The reward is already credited; the claim only waits, on time,
            // for the symbolic coins to reach the HUD counter. With Home behind
            // the rewards the coins are collected there instead.
            if (CollectsRewardOnHome)
                awardedCoinReward = 0;
            else if (winCoinRewardPresentation != null && awardedCoinReward > 0)
            {
                int balance = GravityLevelRuntime.CurrentPlayerCoinAmount;
                float claimDuration = winCoinRewardPresentation.PlayClaim(
                    balance - awardedCoinReward, balance, UsesWinFlow ? winFlow.CoinSource : null);
                awardedCoinReward = 0;
                if (claimDuration > 0f)
                    yield return new WaitForSecondsRealtime(claimDuration);
            }

            if (TryQueueBoosterRewardForCompletedLevel())
            {
                GameObject openWinPanel = ActiveWinPanel;
                if (openWinPanel != null)
                    openWinPanel.SetActive(false);
                if (winVfx != null)
                    winVfx.SetActive(false);
            }

            LoadNextLevelAfterWinPanel();
            nextLevelTransitionPending = false;
        }

        private bool TryQueueBoosterRewardForCompletedLevel()
        {
            if (boosterRewardConfigs == null || !GravityLevelRuntime.HasNextLevel)
                return false;

            int completedLevel = GravityLevelRuntime.CurrentLevelNumber;
            for (int index = 0; index < boosterRewardConfigs.Length; index++)
            {
                BoosterRewardConfig config = boosterRewardConfigs[index];
                if (config == null)
                    continue;

                int unlockLevel = BoosterFirstUseTutorialCoordinator.Supports(config.BoosterType)
                    ? BoosterEconomyRuntime.Current.GetUnlockLevel(config.BoosterType)
                    : config.PresentationLevel;
                if (unlockLevel != completedLevel + 1)
                    continue;

                if (!BoosterFirstUseTutorialCoordinator.Supports(config.BoosterType) &&
                    BoosterRewardUnlockState.HasBeenPresented(config))
                {
                    continue;
                }

                GravityLevelRuntime.QueueBoosterReward(config);
                return true;
            }

            return false;
        }

        /// <summary>Shows a queued unlock after the destination level is ready.</summary>
        public void ShowQueuedBoosterReward()
        {
            int currentLevel = ResolveCurrentLevelNumber();
            BoosterEconomyRuntime.Current.EnsureInitialUnlockGrantsForLevel(currentLevel);

            if (newBoosterPanel != null && newBoosterPanel.ShowMilestoneFeatureForLevel(currentLevel, this))
            {
                // The milestone panel already introduces this level's feature;
                // consume the queued reward so it does not resurface on the
                // following level start.
                GravityLevelRuntime.TryTakeQueuedBoosterReward(out _);
                awaitingBoosterRewardDismissal = true;
                return;
            }

            if (newBoosterPanel != null &&
                GravityLevelRuntime.TryTakeQueuedBoosterReward(out BoosterRewardConfig rewardConfig))
            {
                awaitingBoosterRewardDismissal = true;
                pendingBoosterRewardConfig = rewardConfig;

                int grant = rewardConfig.GrantAmount > 0 ? rewardConfig.GrantAmount : 1;
                if (BoosterInventoryRuntime.Current.GetCount(rewardConfig.BoosterType) < grant)
                {
                    BoosterInventoryRuntime.Current.Grant(rewardConfig.BoosterType, grant - BoosterInventoryRuntime.Current.GetCount(rewardConfig.BoosterType));
                }

                newBoosterPanel.Show(rewardConfig);
                return;
            }

            boosterFirstUseTutorial?.ResumePending(boosterRewardConfigs);
        }

        private void HandleNewBoosterPanelContinued()
        {
            awaitingBoosterRewardDismissal = false;
            if (GameState == GameState.Ready && !IsTimerStarted)
                idleHintCoordinator.ArmAndReset();

            // Boosters reject taps during the entrance lock; the first-use
            // lesson starts once the pieces have landed.
            if (IsEntranceInputLocked)
            {
                tutorialResumeAfterEntrance = true;
                return;
            }

            boosterFirstUseTutorial?.ResumePending(boosterRewardConfigs);
        }

        private void HandleNewBoosterPanelDismissed()
        {
            awaitingBoosterRewardDismissal = false;
            TweenConfig deferredConfig = deferredEntranceTweenConfig;
            if (deferredConfig != null)
                BeginLevelEntrance(deferredConfig);
        }

        private int ResolveCurrentLevelNumber()
        {
            // Campaign milestones follow the authoritative 1-based LevelSequence
            // order rather than digits parsed from level asset filenames (e.g.
            // Level 16 uses L15, Level 11 uses L10, and Level 26 uses ide4).
            return GravityLevelRuntime.CurrentLevelNumber;
        }

        private void ClaimQueuedBoosterReward(BoosterRewardConfig claimedConfig)
        {
            if (!awaitingBoosterRewardDismissal || claimedConfig == null ||
                claimedConfig != pendingBoosterRewardConfig)
                return;

            awaitingBoosterRewardDismissal = false;
            boosterFirstUseTutorial?.BeginClaim(pendingBoosterRewardConfig);
            pendingBoosterRewardConfig = null;
        }

        private void LoadNextLevelAfterWinPanel()
        {
            if (!GravityLevelRuntime.TryAdvanceToNextLevel())
            {
                Debug.Log("[LevelSequence] No next level is available.", this);
                nextLevelTransitionPending = false;
                if (nextLevelButton != null)
                    nextLevelButton.interactable = true;
                if (UsesWinFlow)
                    winFlow.ReturnToReward(canDouble: false);
                return;
            }

            SplashSceneLoader.LoadViaSplash(
                OpensHomeAfterWin ? winFlow.HomeSceneName : SceneManager.GetActiveScene().name);
        }

        /// <summary>
        /// Steps the campaign for build verification without clearing the board.
        /// Stepping forward processes first-clear booster economy rewards for the
        /// skipped level so full-campaign booster progression can be verified
        /// without double-granting replays.
        /// </summary>
        public bool TryStepLevelForDebug(GravityLevelRuntime.LevelStep step)
        {
            if (nextLevelTransitionPending || !GravityLevelRuntime.HasNextLevel)
                return false;

            if (step == GravityLevelRuntime.LevelStep.Next)
            {
                BoosterEconomyRuntime.Current.ProcessFirstTimeLevelCompletion(
                    GravityLevelRuntime.CurrentLevelNumber);
            }

            nextLevelTransitionPending = true;
            idleHintCoordinator.ClearAndDisarm();
            TryTransitionGameState(GameState.Result);

            if (!GravityLevelRuntime.TryStepLevel(step))
            {
                nextLevelTransitionPending = false;
                return false;
            }

            Scene activeScene = SceneManager.GetActiveScene();
            SplashSceneLoader.LoadViaSplash(activeScene.name);
            return true;
        }

        /// <summary>
        /// Test control: opens the given 1-based level. Skipped levels grant no
        /// booster rewards.
        /// </summary>
        public bool TryJumpToLevelForDebug(int levelNumber)
        {
            if (nextLevelTransitionPending || !GravityLevelRuntime.TryJumpToLevel(levelNumber))
                return false;

            nextLevelTransitionPending = true;
            idleHintCoordinator.ClearAndDisarm();
            TryTransitionGameState(GameState.Result);

            SplashSceneLoader.LoadViaSplash(SceneManager.GetActiveScene().name);
            return true;
        }

        private static void PlayParticleEffect(ParticleSystem particleEffect)
        {
            if (particleEffect == null)
                return;

            particleEffect.gameObject.SetActive(true);
            particleEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particleEffect.Play(true);
        }

        private void RestartWinParticleEffects()
        {
            if (winVfx == null)
                return;

            winVfx.SetActive(true);
            SoundFeedbackRuntime.ConfettiBurst();
            if (winVfxParticleSystems == null)
                return;

            for (int index = 0; index < winVfxParticleSystems.Length; index++)
                PlayParticleEffect(winVfxParticleSystems[index]);
        }

        private static void StopParticleEffects(ParticleSystem[] particleEffects)
        {
            if (particleEffects == null)
                return;

            for (int index = 0; index < particleEffects.Length; index++)
            {
                ParticleSystem particleEffect = particleEffects[index];
                if (particleEffect != null)
                    particleEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private IEnumerator LoadWinScene(string sceneName)
        {
            yield return new WaitForSecondsRealtime(NextLevelDelay);
            TryTransitionGameState(GameState.Result);
            GravityLevelRuntime.TryAdvanceToNextLevel();
            SceneManager.LoadScene(sceneName);
        }

        private IEnumerator LoadNextLevel()
        {
            yield return new WaitForSecondsRealtime(NextLevelDelay);
            TryTransitionGameState(GameState.Result);

            if (!GravityLevelRuntime.TryAdvanceToNextLevel())
                yield break;

            Scene activeScene = SceneManager.GetActiveScene();
            SplashSceneLoader.LoadViaSplash(activeScene.name);
        }

        private IEnumerator EnterResultAfterDelay()
        {
            yield return new WaitForSecondsRealtime(NextLevelDelay);
            TryTransitionGameState(GameState.Result);
        }

        private bool TryTransitionGameState(GameState nextState)
        {
            if (GameState == nextState)
                return true;

            GameState previousState = GameState;
            if (gameStateMachine.TryTransition(nextState))
            {
                GameStateChanged?.Invoke(previousState, nextState);
                return true;
            }

            Debug.LogWarning(
                $"[GameState] Rejected transition: {previousState} -> {nextState}.",
                this);
            return false;
        }

    }
}
