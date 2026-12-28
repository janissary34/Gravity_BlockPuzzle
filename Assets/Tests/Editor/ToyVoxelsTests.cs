using System.Collections.Generic;
using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class ToyVoxelsTests
    {
        private static readonly Color32 Red = new Color32(230, 40, 40, 255);
        private static readonly Color32 Blue = new Color32(40, 40, 230, 255);

        [Test]
        public void Layers_LieSideBySide_FromFrontToBack()
        {
            // Two layers of two by two; the lower row comes first.
            ToyVoxels toy = ToyVoxels.FromLayers("Test", 2, 4, new[]
            {
                Red, default, Blue, default,
                default, default, default, Red
            });

            Assert.That(new[] { toy.Width, toy.Height, toy.Depth }, Is.EqualTo(new[] { 2, 2, 2 }));
            AssertBlock(toy, 0, 0, 0, Red);
            AssertBlock(toy, 0, 0, 1, Blue);
            AssertBlock(toy, 1, 1, 1, Red);
            Assert.That(toy.TryGet(1, 1, 0, out _), Is.False);
            Assert.That(toy.TryGet(2, 0, 0, out _), Is.False, "Beside a layer is not the next layer.");
            Assert.That(toy.TryGet(0, -1, 0, out _), Is.False);
        }

        [Test]
        public void Layers_ThatDoNotFit_AreRefused()
        {
            Assert.That(() => ToyVoxels.FromLayers("Test", 2, 3, new Color32[3]), Throws.ArgumentException);
        }

        [Test]
        public void Mesh_HasOnlyOutsideFaces_ThatFaceOutwards()
        {
            var mesh = new Mesh();
            try
            {
                ToyMeshBuilder.Fill(mesh, ToyVoxels.FromLayers("Test", 2, 2, new[] { Red, Red }));

                // Two joined blocks show ten of their twelve sides.
                Assert.That(mesh.vertexCount, Is.EqualTo(10 * 4));
                Assert.That(mesh.bounds.center, Is.EqualTo(Vector3.zero));
                Assert.That(mesh.bounds.size, Is.EqualTo(new Vector3(2f, 1f, 1f)));
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                int[] triangles = mesh.triangles;
                for (int index = 0; index < triangles.Length; index += 3)
                {
                    Vector3 a = vertices[triangles[index]];
                    Vector3 facing = Vector3.Cross(
                        vertices[triangles[index + 1]] - a, vertices[triangles[index + 2]] - a);
                    Assert.That(Vector3.Dot(facing, normals[triangles[index]]), Is.GreaterThan(0f));
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Catalog_EverySolidToyLooksLikeItsPictureFromTheFront()
        {
            BuildStructureCatalog shipped = LoadShipped();
            for (int index = 0; index < shipped.Count; index++)
            {
                BuildPlan plan = shipped.CreatePlan(index);
                ToyVoxels toy = shipped.CreateSolid(index);
                var picture = new Dictionary<Vector2Int, Color32>();
                foreach (BuildBlock block in plan.Blocks)
                    picture.Add(new Vector2Int(block.X, block.Y), block.Color);

                Assert.That(toy.Height, Is.EqualTo(plan.Height), plan.Name);
                for (int y = 0; y < toy.Height; y++)
                for (int x = 0; x < toy.Width; x++)
                {
                    bool isInPicture = picture.TryGetValue(new Vector2Int(x, y), out Color32 expected);
                    Assert.That(TryGetFront(toy, x, y, out Color32 front), Is.EqualTo(isInPicture), $"{plan.Name} {x}, {y}");
                    Assert.That(front, Is.EqualTo(expected), $"{plan.Name} {x}, {y}");
                }
            }
        }

        [Test]
        public void Catalog_FillsOneShelfAfterTheOther()
        {
            BuildStructureCatalog shipped = LoadShipped();
            var shelves = new List<ToyCategory>();
            for (int index = 0; index < shipped.Count; index++)
            {
                ToyCategory category = shipped.GetCategory(index);
                if (shelves.Count == 0 || shelves[shelves.Count - 1] != category)
                    shelves.Add(category);
            }

            Assert.That(shelves, Is.EqualTo((ToyCategory[])System.Enum.GetValues(typeof(ToyCategory))));
        }

        private static BuildStructureCatalog LoadShipped()
        {
            return AssetDatabase.LoadAssetAtPath<BuildStructureCatalog>("Assets/Config/BuildStructureCatalog.asset");
        }

        private static bool TryGetFront(ToyVoxels toy, int x, int y, out Color32 color)
        {
            for (int z = 0; z < toy.Depth; z++)
            {
                if (toy.TryGet(x, y, z, out color))
                    return true;
            }

            color = default;
            return false;
        }

        private static void AssertBlock(ToyVoxels toy, int x, int y, int z, Color32 expected)
        {
            Assert.That(toy.TryGet(x, y, z, out Color32 color), Is.True);
            Assert.That(color, Is.EqualTo(expected));
        }
    }
}
