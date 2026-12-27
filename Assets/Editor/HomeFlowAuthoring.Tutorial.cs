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
            RectTransform canvas, RectTransform medallion, Transform livesPill, BuildScreenView buildScreen)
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
            RectTransform buildTexts = AddTutorialTexts(
                safeArea, "BuildTexts", Center, 690f, "Let's Build!", "Tap here to use your blocks", out _);
            RectTransform holdTexts = AddTutorialTexts(
                safeArea, "HoldTexts", Bottom, 830f, "Press and Hold!", "Your blocks fly into place", out _);
            RectTransform livesTexts = AddTutorialTexts(
                safeArea, "LivesTexts", Top, -530f, "Your Lives", "", out TMP_Text livesText);
            TMP_Text tapHint = AddText(Child("TapHint", livesTexts), "Tap to continue", "BlueDark", 56f);
            tapHint.color = HintColor;
            Place(tapHint.rectTransform, Center, 0f, -270f, 900f, 80f);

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
            if (target == null)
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
