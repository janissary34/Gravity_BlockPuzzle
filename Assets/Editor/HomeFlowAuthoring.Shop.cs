using System.Collections.Generic;
using System.Linq;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>The toy shop behind its Home tab, the stage of its solid toys and the celebration of a full shelf.</summary>
    internal static partial class HomeFlowAuthoring
    {
        private const string ShopConfigPath = "Assets/Config/Presentation/ToyShopConfig.asset";
        private const string ToyMaterialPath = "Assets/Art/Toys/ToyBlock.mat";
        private const string ToyViewPath = "Assets/Art/UI/Home/ToyView.renderTexture";
        private const int ToysOnBoard = 4;
        private const float ShelfWidth = 1000f;
        private const float ShelfTitleHeight = 110f;
        private const float BoardStep = 268f;
        private const float BoardHeight = 46f;
        private const float ToyCellWidth = 236f;
        private const float ToyPictureSize = 212f;
        private static readonly Vector2Int ToyViewSize = new Vector2Int(1280, 2048);
        private static readonly Color ViewerBackdropColor = new Color(.13f, .06f, .36f, 1f);
        private static readonly Color CountColor = new Color(1f, .95f, .78f, 1f);

        private static ToyShopView BuildToyShop(RectTransform canvas, BuildStructureCatalog catalog)
        {
            var config = LoadOrCreate<ToyShopConfig>(ShopConfigPath);
            RectTransform root = Child("ToyShop", canvas);
            Stretch(root);
            // A canvas of its own: the turning toy changes every frame and the rest of Home does not.
            root.gameObject.AddComponent<Canvas>();
            root.gameObject.AddComponent<GraphicRaycaster>();
            var data = new SerializedObject(root.gameObject.AddComponent<ToyShopView>());
            BuildBackdrop(root);

            RectTransform safeArea = AddTopSafeArea(root);
            BuildShelfList(safeArea, data, config, catalog.CreateShelves());
            TMP_Text title = AddText(Child("Title", safeArea), "Toy Shop", "Blue", 112f);
            Place(title.rectTransform, Top, 0f, -112f, 700f, 150f);
            Image total = AddSliced(Child("Total", safeArea), "Slider", 2.1f);
            Place(total.rectTransform, Top, 0f, -226f, 250f, 88f);
            TMP_Text totalText = AddText(Child("Value", total.rectTransform), "0/0", "Blue", 56f);
            Place(totalText.rectTransform, Center, 0f, 2f, 230f, 74f);
            Assign(data, "totalText", totalText);
            Assign(data, "closeButton", AddCloseButton(safeArea));
            Assign(data, "viewer", BuildToyViewer(root, config));
            data.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return root.GetComponent<ToyShopView>();
        }

        private static RectTransform AddTopSafeArea(RectTransform root)
        {
            RectTransform safeArea = Child("SafeArea", root);
            Stretch(safeArea);
            var fitterData = new SerializedObject(safeArea.gameObject.AddComponent<UISafeArea>());
            fitterData.FindProperty("applyBottom").boolValue = false;
            fitterData.ApplyModifiedPropertiesWithoutUndo();
            Stretch(safeArea);
            return safeArea;
        }

        private static Button AddCloseButton(RectTransform safeArea)
        {
            Image close = AddImage(Child("CloseButton", safeArea), atlas["Icon_Close_Red"], Color.white);
            Place(close.rectTransform, Top, 436f, -122f, 122f, 122f);
            return AddButton(close);
        }

        private static void BuildShelfList(
            RectTransform safeArea, SerializedObject data, ToyShopConfig config, ToyShelves shelves)
        {
            const float headerHeight = 290f;
            const float gap = 56f;
            const float endSpace = 170f;
            // Takes the drags that start between the toys.
            Image viewportImage = AddImage(Child("Shelves", safeArea), null, Color.clear);
            viewportImage.raycastTarget = true;
            RectTransform viewport = viewportImage.rectTransform;
            Stretch(viewport);
            viewport.offsetMax = new Vector2(0f, -headerHeight);
            viewport.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(0, 40);

            RectTransform content = Child("Content", viewport);
            var views = new List<Object>();
            float y = 30f;
            foreach (ToyShelf shelf in shelves.All)
            {
                int boards = BoardsFor(shelf);
                ToyShelfView view = AddShelf(content, shelf.Category.ToString(), config, boards, true);
                float height = ShelfHeight(boards);
                Place((RectTransform)view.transform, Top, 0f, -y - height * .5f, ShelfWidth, height);
                views.Add(view);
                y += height + gap;
            }

            content.anchorMin = content.anchorMax = content.pivot = Top;
            content.sizeDelta = new Vector2(ShelfWidth, y - gap + endSpace);
            content.anchoredPosition = Vector2.zero;
            ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = viewport;
            scroll.content = content;
            Assign(data, "scroll", scroll);
            AssignAll(data, "shelfViews", views);
        }

        private static int BoardsFor(ToyShelf shelf) => (shelf.Toys.Count + ToysOnBoard - 1) / ToysOnBoard;

        private static float ShelfHeight(int boards) => ShelfTitleHeight + boards * BoardStep;

        /// <summary>A shelf with room on every board. Its height is ShelfHeight.</summary>
        private static ToyShelfView AddShelf(
            RectTransform parent, string name, ToyShopConfig config, int boardCount, bool isPressable)
        {
            RectTransform root = Child(name, parent);
            root.sizeDelta = new Vector2(ShelfWidth, ShelfHeight(boardCount));
            var data = new SerializedObject(root.gameObject.AddComponent<ToyShelfView>());
            Assign(data, "config", config);
            TMP_Text title = AddText(Child("Title", root), name, "Orange", 78f);
            title.alignment = isPressable ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline;
            Place(title.rectTransform, Top, 0f, -46f, ShelfWidth - 60f, 92f);
            Assign(data, "titleText", title);
            if (isPressable)
            {
                TMP_Text count = AddText(Child("Count", root), "0/0", "BlueDark", 60f);
                count.color = CountColor;
                count.alignment = TextAlignmentOptions.MidlineRight;
                Place(count.rectTransform, Top, 0f, -46f, ShelfWidth - 60f, 92f);
                Assign(data, "countText", count);
            }

            var boards = new List<Object>();
            var cells = new List<Object>();
            for (int row = 0; row < boardCount; row++)
            {
                float floor = -ShelfTitleHeight - (row + 1) * BoardStep + BoardHeight;
                Image board = AddSliced(Child("Board " + (row + 1), root), "levelBG", 3.2f);
                Place(board.rectTransform, Top, 0f, floor - BoardHeight * .5f, ShelfWidth, BoardHeight);
                boards.Add(board.gameObject);
                for (int column = 0; column < ToysOnBoard; column++)
                    cells.Add(AddToyCell(root, row * ToysOnBoard + column, column, floor, isPressable));
            }

            AssignAll(data, "boards", boards);
            AssignAll(data, "cells", cells);
            data.ApplyModifiedPropertiesWithoutUndo();
            return root.GetComponent<ToyShelfView>();
        }

        private static ToyCellView AddToyCell(RectTransform shelf, int index, int column, float floor, bool isPressable)
        {
            float height = BoardStep - BoardHeight;
            RectTransform cell = Child("Toy " + (index + 1), shelf);
            Place(cell, Top, (column - (ToysOnBoard - 1) * .5f) * ToyCellWidth, floor + height * .5f, ToyCellWidth, height);
            // The toy stands on the board and rocks and grows from its feet.
            Image picture = AddImage(Child("Picture", cell), null, Color.white);
            Place(picture.rectTransform, Bottom, 0f, -2f, ToyPictureSize, ToyPictureSize);
            picture.rectTransform.pivot = Bottom;
            var data = new SerializedObject(cell.gameObject.AddComponent<ToyCellView>());
            Assign(data, "picture", picture);
            if (isPressable)
                Assign(data, "button", AddButton(AddImage(cell, null, Color.clear)));
            data.ApplyModifiedPropertiesWithoutUndo();
            return cell.GetComponent<ToyCellView>();
        }

        private static ToyViewerView BuildToyViewer(RectTransform shop, ToyShopConfig config)
        {
            RectTransform root = Child("Viewer", shop);
            Stretch(root);
            var data = new SerializedObject(root.gameObject.AddComponent<ToyViewerView>());
            Assign(data, "config", config);
            Assign(data, "group", root.gameObject.AddComponent<CanvasGroup>());

            Image backdrop = AddImage(Child("Backdrop", root), null, ViewerBackdropColor);
            backdrop.raycastTarget = true;
            Stretch(backdrop.rectTransform);
            Image light = AddImage(Child("Light", root), LoadSprite(ArtPath + "SoftLight.png"), BuildLightColor);
            Place(light.rectTransform, Center, 0f, 0f, 1900f, 1900f);

            RenderTexture view = LoadToyView();
            RawImage stage = Child("Stage", root).gameObject.AddComponent<RawImage>();
            stage.texture = view;
            stage.raycastTarget = false;
            float stageHeight = ReferenceResolution.y;
            Place(stage.rectTransform, Center, 0f, 0f, stageHeight * ToyViewSize.x / ToyViewSize.y, stageHeight);
            Assign(data, "stage", stage.rectTransform);

            Image dragArea = AddImage(Child("DragArea", root), null, Color.clear);
            dragArea.raycastTarget = true;
            Stretch(dragArea.rectTransform);
            ToyTurntable turntable = dragArea.gameObject.AddComponent<ToyTurntable>();
            BuildToyStage(turntable, config, view);
            Assign(data, "turntable", turntable);

            RectTransform safeArea = AddTopSafeArea(root);
            TMP_Text name = AddText(Child("Name", safeArea), "Toy", "Orange", 124f);
            Place(name.rectTransform, Top, 0f, -330f, 1040f, 160f);
            Assign(data, "nameText", name);
            TMP_Text category = AddText(Child("Category", safeArea), "Category", "Blue", 66f);
            Place(category.rectTransform, Top, 0f, -232f, 900f, 90f);
            Assign(data, "categoryText", category);
            TMP_Text hint = AddText(Child("Hint", safeArea), "Drag to turn, pinch to zoom", "BlueDark", 56f);
            hint.color = HintColor;
            Place(hint.rectTransform, Bottom, 0f, 260f, 1000f, 80f);
            Assign(data, "closeButton", AddCloseButton(safeArea));
            data.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return root.GetComponent<ToyViewerView>();
        }

        /// <summary>The camera and the solid toy it draws. Both rest until the turntable shows a toy.</summary>
        private static void BuildToyStage(ToyTurntable turntable, ToyShopConfig config, RenderTexture view)
        {
            var root = new GameObject("ToyStage");
            Camera camera = new GameObject("ToyCamera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.fieldOfView = 40f;
            camera.nearClipPlane = .5f;
            camera.allowHDR = false;
            camera.targetTexture = view;
            camera.enabled = false;
            camera.gameObject.AddComponent<UniversalAdditionalCameraData>().renderShadows = false;

            var toy = new GameObject("Toy", typeof(MeshFilter), typeof(MeshRenderer));
            toy.transform.SetParent(root.transform, false);
            MeshRenderer renderer = toy.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = LoadToyMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            toy.SetActive(false);

            var data = new SerializedObject(turntable);
            Assign(data, "config", config);
            Assign(data, "toyCamera", camera);
            Assign(data, "toy", toy.GetComponent<MeshFilter>());
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Material LoadToyMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(ToyMaterialPath);
            if (material != null)
                return material;

            material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(ToyPhotographer.ShaderPath));
            AssetDatabase.CreateAsset(material, ToyMaterialPath);
            return material;
        }

        private static RenderTexture LoadToyView()
        {
            var view = AssetDatabase.LoadAssetAtPath<RenderTexture>(ToyViewPath);
            if (view != null)
                return view;

            view = new RenderTexture(ToyViewSize.x, ToyViewSize.y, 24) { antiAliasing = 4 };
            AssetDatabase.CreateAsset(view, ToyViewPath);
            return view;
        }

        /// <summary>Lies over the build screen, which it follows.</summary>
        private static ToyShelfCelebrationView BuildShelfCelebration(
            RectTransform buildScreen, BuildStructureCatalog catalog)
        {
            var config = LoadOrCreate<ToyShopConfig>(ShopConfigPath);
            int boards = catalog.CreateShelves().All.Max(BoardsFor);
            RectTransform root = Child("ShelfCelebration", buildScreen);
            Stretch(root);
            var data = new SerializedObject(root.gameObject.AddComponent<ToyShelfCelebrationView>());
            Assign(data, "config", config);
            Assign(data, "group", root.gameObject.AddComponent<CanvasGroup>());
            BuildBackdrop(root);
            RectTransform safeArea = AddTopSafeArea(root);

            TMP_Text title = AddText(Child("Title", safeArea), "Shelf Complete!", "Green", 146f);
            Place(title.rectTransform, Top, 0f, -190f, 1080f, 190f);
            Assign(data, "title", title.rectTransform);

            SparkBurstGraphic sparks = AddSparks(
                safeArea, "Sparks", LoadSprite(ArtPath + "Spark.png"), 90, 40f, 104f, 330f);
            sparks.color = HighlightColor;
            Place(sparks.rectTransform, Top, 0f, -640f, 760f, 520f);
            Assign(data, "sparks", sparks);

            ToyShelfView full = AddShelf(safeArea, "FullShelf", config, boards, false);
            float height = ShelfHeight(boards);
            Place((RectTransform)full.transform, Top, 0f, -310f - height * .5f, ShelfWidth, height);
            Assign(data, "fullShelf", full);

            const float nextScale = .78f;
            RectTransform nextArea = Child("NextArea", safeArea);
            Place(nextArea, Bottom, 0f, 800f, ShelfWidth, 640f);
            TMP_Text nextTitle = AddText(Child("Heading", nextArea), "Coming Next", "Blue", 76f);
            Place(nextTitle.rectTransform, Top, 0f, -40f, 900f, 100f);
            ToyShelfView next = AddShelf(nextArea, "NextShelf", config, boards, false);
            Place((RectTransform)next.transform, Top, 0f, -96f - height * nextScale * .5f, ShelfWidth, height);
            next.transform.localScale = Vector3.one * nextScale;
            Assign(data, "nextArea", nextArea);
            Assign(data, "nextShelf", next);

            TMP_Text allFull = AddText(
                Child("AllFull", safeArea), "Your toy shop is complete!\nMore toys are on their way.", "Blue", 76f);
            Place(allFull.rectTransform, Bottom, 0f, 800f, 1040f, 260f);
            Assign(data, "allFullArea", allFull.rectTransform);

            RectTransform slot = Child("ContinueSlot", safeArea);
            Place(slot, Bottom, 0f, 250f, 600f, 230f);
            Image face = AddSliced(Child("ContinueButton", slot), "Button_Green_Large", .72f);
            Stretch(face.rectTransform);
            TMP_Text label = AddText(Child("Text", face.rectTransform), "Continue", "Green", 104f);
            Place(label.rectTransform, Center, 0f, 8f, 540f, 150f);
            Assign(data, "continueSlot", slot);
            Assign(data, "continueButton", AddButton(face));
            data.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return root.GetComponent<ToyShelfCelebrationView>();
        }

        /// <summary>Replaces the locked trophy tab while the shop is switched on.</summary>
        private static void BuildShopTab(RectTransform tabs, float x, BuildStructureCatalog catalog)
        {
            // The duck: a toy says more than the grey cup of the locked tab.
            // The slot carries the idle motion, because JuicyButton owns the button's own scale and turn.
            RectTransform slot = Child(ShopTabSlotName, tabs);
            Place(slot, Bottom, x, 176f, 150f, 150f);
            Image icon = AddImage(Child(ShopTabName, slot), catalog.GetThumbnail(2), Color.white);
            Stretch(icon.rectTransform);
            AddButton(icon);
            TMP_Text label = AddText(Child("Text", icon.rectTransform), "Toys", "BlueDark", 46f);
            Place(label.rectTransform, Bottom, 0f, -28f, 180f, 60f);
        }
    }
}
