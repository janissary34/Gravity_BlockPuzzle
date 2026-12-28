using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>The tutorial over Home and its build screen. Its hand is the one of the booster tutorial.</summary>
    internal static partial class HomeFlowAuthoring
    {
        private const string TutorialConfigPath = "Assets/Config/Presentation/HomeTutorialConfig.asset";
        private const string LevelUiPath = "Assets/MainPrefabs/UI/InGameUI.prefab";
        private const float TutorialHandScale = 1.9f;
        private const float TutorialHoldSeconds = 1f;
        private static readonly Color TutorialDarkColor = new Color(.03f, .015f, .12f, .94f);

        private static HomeTutorialView BuildTutorial(
            RectTransform canvas, RectTransform medallion, Transform livesPill, BuildScreenView buildScreen,
            BuildStructureCatalog catalog)
        {
            RectTransform root = Child("Tutorial", canvas);
            Stretch(root);
            // A canvas of its own: the hand moves every frame and the rest of Home does not.
            root.gameObject.AddComponent<Canvas>();
            root.gameObject.AddComponent<GraphicRaycaster>();
            CanvasGroup group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            SpotlightScrimGraphic scrim = Child("Dark", root).gameObject.AddComponent<SpotlightScrimGraphic>();
            Stretch(scrim.rectTransform);
            scrim.color = TutorialDarkColor;
            scrim.raycastTarget = true;

            RectTransform safeArea = Child("SafeArea", root);
            Stretch(safeArea);
            var fitterData = new SerializedObject(safeArea.gameObject.AddComponent<UISafeArea>());
            fitterData.FindProperty("applyBottom").boolValue = false;
            fitterData.ApplyModifiedPropertiesWithoutUndo();
            Stretch(safeArea);
            RectTransform storyTexts = AddStoryTexts(safeArea, catalog);
            RectTransform buildTexts = AddTutorialTexts(
                safeArea, "BuildTexts", Center, 690f, "Let's Build!", "Tap here to use your blocks", out _);
            RectTransform holdTexts = AddTutorialTexts(
                safeArea, "HoldTexts", Bottom, 830f, "Press and Hold!", "Your blocks fly into place", out _);
            RectTransform livesTexts = AddTutorialTexts(
                safeArea, "LivesTexts", Top, -530f, "Your Lives", "", out TMP_Text livesText);
            AddTapHint(livesTexts, -270f);

            TutorialHandView hand = AddTutorialHand(root);
            Transform controls = buildScreen.transform.Find("SafeArea");
            var holdButton = (RectTransform)controls.Find("BuildArea/HoldButton");
            var data = new SerializedObject(root.gameObject.AddComponent<HomeTutorialView>());
            Assign(data, "config", LoadOrCreate<HomeTutorialConfig>(TutorialConfigPath));
            Assign(data, "group", group);
            Assign(data, "scrim", scrim);
            Assign(data, "hand", hand);
            Assign(data, "livesText", livesText);
            data.FindProperty("steps").arraySize = System.Enum.GetValues(typeof(HomeTutorialStep)).Length;
            AddTutorialStep(data, HomeTutorialStep.Story, null, storyTexts, true, false, endsOnTap: true);
            AddTutorialStep(data, HomeTutorialStep.OpenBuild, medallion, buildTexts, true, true);
            AddTutorialStep(data, HomeTutorialStep.Hold, holdButton, holdTexts, true, true, TutorialHoldSeconds);
            AddTutorialStep(data, HomeTutorialStep.HoldAgain, holdButton, null, false, true, TutorialHoldSeconds);
            AddTutorialStep(
                data, HomeTutorialStep.LeaveBuild, (RectTransform)controls.Find("CloseButton"), null, false, true);
            AddTutorialStep(
                data, HomeTutorialStep.Lives, (RectTransform)livesPill, livesTexts, true, false, endsOnTap: true);
            data.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return root.GetComponent<HomeTutorialView>();
        }

        /// <summary>Three toys above the words.</summary>
        private static RectTransform AddStoryTexts(RectTransform parent, BuildStructureCatalog catalog)
        {
            RectTransform texts = AddTutorialTexts(
                parent, "StoryTexts", Center, -330f, "Your Toy Workshop",
                "The blocks you shred become toys!\nBuild them one by one\nand fill the shelves of your shop.", out _);
            // Unlike the other steps it points at nothing, so it covers what is behind it.
            Image panel = AddSliced(Child("Panel", texts), "Panel_Blue_Large", 1.6f);
            Place(panel.rectTransform, Center, 0f, 110f, 1040f, 1180f);
            panel.rectTransform.SetAsFirstSibling();
            var title = texts.Find("Title").GetComponent<TMP_Text>();
            title.fontSize = 100f;
            title.rectTransform.anchoredPosition += new Vector2(0f, 14f);
            var message = texts.Find("Message").GetComponent<TMP_Text>();
            message.fontSize = 58f;
            // Duck, train and rocket.
            var toys = new[] { 2, 14, catalog.Count - 1 };
            for (int index = 0; index < toys.Length; index++)
            {
                Image toy = AddImage(Child("Toy " + (index + 1), texts), catalog.GetThumbnail(toys[index]), Color.white);
                bool isMiddle = index == 1;
                float size = isMiddle ? 370f : 280f;
                Place(toy.rectTransform, Center, (index - 1) * 300f, 230f, size, size);
                toy.rectTransform.pivot = Bottom;
            }

            AddTapHint(texts, -390f);
            return texts;
        }

        private static void AddTapHint(RectTransform texts, float y)
        {
            TMP_Text tapHint = AddText(Child("TapHint", texts), "Tap to continue", "BlueDark", 56f);
            tapHint.color = HintColor;
            Place(tapHint.rectTransform, Center, 0f, y, 900f, 80f);
        }

        private static RectTransform AddTutorialTexts(
            RectTransform parent, string name, Vector2 anchor, float y, string title, string message,
            out TMP_Text messageText)
        {
            RectTransform texts = Child(name, parent);
            Place(texts, anchor, 0f, y, 1040f, 320f);
            TMP_Text titleText = AddText(Child("Title", texts), title, "Orange", 132f);
            Place(titleText.rectTransform, Center, 0f, 76f, 1040f, 170f);
            messageText = AddText(Child("Message", texts), message, "Blue", 66f);
            messageText.alignment = TextAlignmentOptions.Top;
            Place(messageText.rectTransform, Center, 0f, -110f, 1040f, 180f);
            return texts;
        }

        private static TutorialHandView AddTutorialHand(RectTransform root)
        {
            var levelUi = AssetDatabase.LoadAssetAtPath<GameObject>(LevelUiPath);
            TutorialHandView hand = Object.Instantiate(
                levelUi.GetComponentInChildren<TutorialHandView>(true), root, false);
            hand.name = "Hand";
            hand.transform.localScale = Vector3.one * TutorialHandScale;
            foreach (Graphic graphic in hand.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
            return hand;
        }

        private static void AddTutorialStep(
            SerializedObject view, HomeTutorialStep step, RectTransform target, RectTransform texts,
            bool isDimmed, bool isPointedAt, float pressSeconds = 0f, bool endsOnTap = false)
        {
            if (target == null && step != HomeTutorialStep.Story)
                Debug.LogError($"[UI Flow] The tutorial step {step} has nothing to show.");
            SerializedProperty data = view.FindProperty("steps").GetArrayElementAtIndex((int)step);
            data.FindPropertyRelative("target").objectReferenceValue = target;
            data.FindPropertyRelative("texts").objectReferenceValue = texts;
            data.FindPropertyRelative("isDimmed").boolValue = isDimmed;
            data.FindPropertyRelative("isPointedAt").boolValue = isPointedAt;
            data.FindPropertyRelative("pressSeconds").floatValue = pressSeconds;
            data.FindPropertyRelative("endsOnTap").boolValue = endsOnTap;
        }
    }
}
