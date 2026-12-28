using System;
using System.Collections.Generic;
using GravityPuzzle.Gameplay.Meta;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Takes pictures of solid toys with the shader the game shows them with. It replaces the
    /// open scene with an empty one while it exists, and needs graphics.
    /// </summary>
    internal sealed class ToyPhotographer : IDisposable
    {
        internal const string ShaderPath = "Assets/Shaders/ToyBlock.shader";
        private const float FieldOfView = 24f;
        private const float Margin = 1.02f;

        private readonly List<Object> created = new List<Object>();
        private readonly Camera camera;
        private readonly Mesh mesh;
        private readonly Transform toy;
        private readonly Texture2D picture;

        internal ToyPhotographer(int size, Color backdrop)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("The Toy Block shader does not compile.");

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            mesh = Keep(new Mesh());
            picture = Keep(new Texture2D(size, size, TextureFormat.RGBA32, false));
            camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = backdrop;
            camera.fieldOfView = FieldOfView;
            camera.targetTexture = Keep(new RenderTexture(size, size, 24) { antiAliasing = 4 });
            var filter = new GameObject("Toy").AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            filter.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Keep(new Material(shader));
            toy = filter.transform;
        }

        internal static bool HasGraphics =>
            SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        internal int VertexCount => mesh.vertexCount;

        internal void Place(ToyVoxels voxels, float pitch)
        {
            ToyMeshBuilder.Fill(mesh, voxels);
            float distance = mesh.bounds.extents.magnitude * Margin / Mathf.Sin(FieldOfView * .5f * Mathf.Deg2Rad);
            camera.farClipPlane = distance * 2f;
            camera.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
            camera.transform.position = camera.transform.forward * -distance;
        }

        /// <summary>Rows from the bottom up. The next picture reuses nothing of the returned array.</summary>
        internal Color32[] Take(float yaw)
        {
            toy.rotation = Quaternion.Euler(0f, yaw, 0f);
            camera.Render();
            RenderTexture.active = camera.targetTexture;
            picture.ReadPixels(new Rect(0f, 0f, picture.width, picture.height), 0, 0);
            RenderTexture.active = null;
            return picture.GetPixels32();
        }

        public void Dispose()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (Object item in created)
                Object.DestroyImmediate(item);
        }

        private T Keep<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }
    }
}
