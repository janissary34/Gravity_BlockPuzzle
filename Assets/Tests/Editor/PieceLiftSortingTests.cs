using System.Reflection;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class PieceLiftSortingTests
    {
        // Resting piece visuals use sorting orders 5..12; the shredder mouth
        // shade starts at 24 (Docs/Presentation.md, Visual Layering).
        private const int HighestRestingPieceOrder = 12;
        private const int ShredderMouthShadeOrder = 24;

        [Test]
        public void LiftedPiece_DrawsAboveRestingPieces_BelowShredder_AndRestoresOnDrop()
        {
            PieceLiftPresentationConfig config = ScriptableObject.CreateInstance<PieceLiftPresentationConfig>();
            Texture2D texture = new Texture2D(4, 4);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(.5f, .5f), 4f);
            GameObject root = new GameObject("LiftPiece");
            try
            {
                Transform visualRoot = new GameObject("Visual Root").transform;
                visualRoot.SetParent(root.transform, false);
                SpriteRenderer brick = CreateRenderer("Brick", visualRoot, sprite, 5);
                SpriteRenderer overlay = CreateRenderer("Overlay", visualRoot, sprite, 7);
                SpriteRenderer shadow = CreateRenderer("Lift Shadow", visualRoot, sprite, 0);
                shadow.enabled = false;

                PieceLiftView liftView = root.AddComponent<PieceLiftView>();
                SetField(liftView, "config", config);
                SetField(liftView, "visualRoot", visualRoot);
                SetField(liftView, "shadowRenderers", new[] { shadow });
                typeof(PieceLiftView).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(liftView, null);

                liftView.Lift(Vector2.zero);

                Assert.That(brick.sortingOrder, Is.GreaterThan(HighestRestingPieceOrder).And.LessThan(ShredderMouthShadeOrder));
                Assert.That(overlay.sortingOrder, Is.GreaterThan(brick.sortingOrder).And.LessThan(ShredderMouthShadeOrder),
                    "Overlay order relative to the brick must be preserved.");
                Assert.That(shadow.enabled, Is.True);
                Assert.That(shadow.sortingOrder, Is.GreaterThan(HighestRestingPieceOrder).And.LessThan(brick.sortingOrder),
                    "The lift shadow must cover resting neighbours but stay beneath the held piece.");

                liftView.Drop();

                Assert.That(brick.sortingOrder, Is.EqualTo(5));
                Assert.That(overlay.sortingOrder, Is.EqualTo(7));
                Assert.That(shadow.enabled, Is.False);

                liftView.Lift(Vector2.zero);
                liftView.ResetImmediate();
                Assert.That(brick.sortingOrder, Is.EqualTo(5), "Pool reset must restore resting sorting.");
                Assert.That(overlay.sortingOrder, Is.EqualTo(7));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(config);
            }
        }

        private static SpriteRenderer CreateRenderer(string name, Transform parent, Sprite sprite, int sortingOrder)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            return renderer;
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(target, value);
        }
    }
}
