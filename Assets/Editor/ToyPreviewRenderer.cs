using System;
using System.Collections.Generic;
using System.IO;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Renders the toys solid and from several sides into Logs/ToyPreviews, to judge a new
    /// picture without playing. One image per toy; nothing in the project changes.
    /// </summary>
    internal static class ToyPreviewRenderer
    {
        private readonly struct Sample
        {
            public readonly string Picture;
            public readonly ToyForm Form;
            public readonly int Thickness;

            public Sample(string picture, ToyForm form, int thickness)
            {
                Picture = picture;
                Form = form;
                Thickness = thickness;
            }
        }

        private const string PictureFolder = "Assets/Art/Toys/";
        private const string OutputFolder = "Logs/ToyPreviews/";
        private const int ViewSize = 512;
        private const float FieldOfView = 24f;
        private const float Pitch = 16f;
        private const float Margin = 1.08f;
        private static readonly float[] Yaws = { 0f, 35f, 90f, 215f };
        private static readonly Color Backdrop = new Color(.24f, .12f, .62f, 1f);

        private static readonly Sample[] Samples =
        {
            new Sample("01_SpinningTop", ToyForm.Round, 0),
            new Sample("02_FireTruck", ToyForm.Flat, 8),
            new Sample("03_WindUpRobot", ToyForm.Flat, 5)
        };

        [MenuItem("Gravity Puzzle/Art/Render Toy Previews")]
        private static void RenderFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Render();
            EditorUtility.RevealInFinder(OutputFolder);
        }

        /// <summary>Batch-mode entry point. Needs graphics, so run it without -nographics.</summary>
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(OutputFolder);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/ToyBlock.shader");
            if (shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("The Toy Block shader does not compile.");

            var created = new List<Object>();
            try
            {
                var material = new Material(shader);
                created.Add(material);
                var target = new RenderTexture(ViewSize, ViewSize, 24) { antiAliasing = 4 };
                created.Add(target);
                Camera camera = new GameObject("Camera").AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Backdrop;
                camera.fieldOfView = FieldOfView;
                camera.targetTexture = target;
                var filter = new GameObject("Toy").AddComponent<MeshFilter>();
                filter.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
                foreach (Sample sample in Samples)
                    RenderSample(sample, camera, filter, created);
            }
            finally
            {
                RenderTexture.active = null;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                foreach (Object item in created)
                    Object.DestroyImmediate(item);
            }
        }

        private static void RenderSample(Sample sample, Camera camera, MeshFilter filter, List<Object> created)
        {
            string path = PictureFolder + sample.Picture + ".png";
            BuildStructureAuthoring.Import(path);
            var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            BuildPlan plan = BuildPlan.FromPixels(sample.Picture, 0, picture.width, picture.GetPixels32());
            var mesh = new Mesh();
            created.Add(mesh);
            ToyMeshBuilder.Fill(mesh, ToyVoxels.Create(plan, sample.Form, sample.Thickness));
            filter.sharedMesh = mesh;

            var image = new Texture2D(ViewSize * Yaws.Length, ViewSize, TextureFormat.RGB24, false);
            created.Add(image);
            float distance = mesh.bounds.extents.magnitude * Margin / Mathf.Sin(FieldOfView * .5f * Mathf.Deg2Rad);
            camera.farClipPlane = distance * 2f;
            camera.transform.rotation = Quaternion.Euler(Pitch, 0f, 0f);
            camera.transform.position = camera.transform.forward * -distance;
            for (int view = 0; view < Yaws.Length; view++)
            {
                filter.transform.rotation = Quaternion.Euler(0f, Yaws[view], 0f);
                camera.Render();
                RenderTexture.active = camera.targetTexture;
                image.ReadPixels(new Rect(0f, 0f, ViewSize, ViewSize), view * ViewSize, 0);
            }

            File.WriteAllBytes(OutputFolder + sample.Picture + ".png", image.EncodeToPNG());
            Debug.Log($"[Toys] {sample.Picture}: {plan.Blocks.Count} blocks, {mesh.vertexCount} vertices.");
        }
    }
}
