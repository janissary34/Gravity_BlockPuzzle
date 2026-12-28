using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Presentation.Views;
using NUnit.Framework;
using UnityEngine;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class ToyVoxelsTests
    {
        private static readonly Color32 Red = new Color32(230, 40, 40, 255);
        private static readonly Color32 Blue = new Color32(40, 40, 230, 255);

        [Test]
        public void Flat_RepeatsThePictureInEveryLayer()
        {
            ToyVoxels toy = ToyVoxels.Create(Plan(2, Red, default, Blue, Red), ToyForm.Flat, 3);

            Assert.That(toy.Depth, Is.EqualTo(3));
            for (int z = 0; z < toy.Depth; z++)
            {
                Assert.That(toy.TryGet(0, 0, z, out Color32 color), Is.True);
                Assert.That(color, Is.EqualTo(Red));
                Assert.That(toy.TryGet(1, 0, z, out _), Is.False);
                Assert.That(toy.TryGet(0, 1, z, out color), Is.True);
                Assert.That(color, Is.EqualTo(Blue));
            }
        }

        [Test]
        public void Round_ShowsThePictureFromTheFrontAndFromTheSide()
        {
            ToyVoxels toy = ToyVoxels.Create(Plan(5, Blue, Red, Red, Red, Blue), ToyForm.Round, 0);

            Assert.That(toy.Depth, Is.EqualTo(5));
            for (int place = 0; place < 5; place++)
            {
                Color32 expected = place == 0 || place == 4 ? Blue : Red;
                Assert.That(toy.TryGet(place, 0, 2, out Color32 front), Is.True);
                Assert.That(front, Is.EqualTo(expected));
                Assert.That(toy.TryGet(2, 0, place, out Color32 side), Is.True);
                Assert.That(side, Is.EqualTo(expected));
            }

            Assert.That(toy.TryGet(0, 0, 0, out _), Is.False, "A round toy has no corners.");
        }

        [Test]
        public void Mesh_HasOnlyOutsideFaces_ThatFaceOutwards()
        {
            var mesh = new Mesh();
            try
            {
                ToyMeshBuilder.Fill(mesh, ToyVoxels.Create(Plan(2, Red, Red), ToyForm.Flat, 1));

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

        private static BuildPlan Plan(int width, params Color32[] pixels)
        {
            return BuildPlan.FromPixels("Test", 0, width, pixels);
        }
    }
}
