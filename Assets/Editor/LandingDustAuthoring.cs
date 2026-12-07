#if UNITY_EDITOR
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.VFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Builds the landing dust particle system in the open scene, borrows the
    /// shredder debris particle material (ShredderConfig) for it and wires it to the
    /// PuzzleDragController. Safe to run again.
    /// </summary>
    internal static class LandingDustAuthoring
    {
        private const string ConfigPath = "Assets/Config/Presentation/LandingDustConfig.asset";
        private const string ObjectName = "Landing Dust";
        private const string LogPrefix = "[Landing Dust]";

        [MenuItem("Gravity Puzzle/Presentation/Setup Landing Dust")]
        private static void Setup()
        {
            LandingDustConfig config = AssetDatabase.LoadAssetAtPath<LandingDustConfig>(ConfigPath);
            PuzzleDragController controller = FindInActiveScene<PuzzleDragController>();
            if (config == null || controller == null)
            {
                Debug.LogError($"{LogPrefix} Needs {ConfigPath} and a PuzzleDragController in the open scene.");
                return;
            }

            LandingDustParticleSystem dust = FindInActiveScene<LandingDustParticleSystem>();
            if (dust == null)
            {
                GameObject created = new GameObject(ObjectName);
                Undo.RegisterCreatedObjectUndo(created, "Create " + ObjectName);
                SceneManager.MoveGameObjectToScene(created, controller.gameObject.scene);
                dust = Undo.AddComponent<LandingDustParticleSystem>(created);
            }

            // An earlier setup added a second renderer; keep only the first.
            ParticleSystemRenderer[] renderers = dust.GetComponents<ParticleSystemRenderer>();
            for (int index = 1; index < renderers.Length; index++)
                Undo.DestroyObjectImmediate(renderers[index]);

            Transform dustTransform = dust.transform;
            dustTransform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            dustTransform.localScale = Vector3.one;

            ParticleSystem system = dust.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            // A disabled shape gives the empty system non-finite render bounds.
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = .01f;

            // The shredder debris material is assigned from ShredderConfig at runtime.
            BlockShredder shredder = FindInActiveScene<BlockShredder>();
            Material debrisMaterial = shredder != null && shredder.Config != null ? shredder.Config.DebrisMaterial : null;
            ParticleSystemRenderer dustRenderer = dust.GetComponent<ParticleSystemRenderer>();
            if (debrisMaterial != null)
                dustRenderer.sharedMaterial = debrisMaterial;
            else
                Debug.LogWarning($"{LogPrefix} No shredder debris material found; assign a particle material on '{ObjectName}'.", dust);

            SerializedObject dustObject = new SerializedObject(dust);
            dustObject.FindProperty("config").objectReferenceValue = config;
            dustObject.ApplyModifiedProperties();

            SerializedObject controllerObject = new SerializedObject(controller);
            controllerObject.FindProperty("landingDust").objectReferenceValue = dust;
            controllerObject.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(dust.gameObject.scene);
            Selection.activeGameObject = dust.gameObject;
            Debug.Log($"{LogPrefix} Wired. Save the scene (Ctrl/Cmd+S).", dust);
        }

        private static T FindInActiveScene<T>() where T : Component
        {
            GameObject[] rootObjects = SceneManager.GetActiveScene().GetRootGameObjects();
            for (int index = 0; index < rootObjects.Length; index++)
            {
                T component = rootObjects[index].GetComponentInChildren<T>(true);
                if (component != null)
                    return component;
            }

            return null;
        }
    }
}
#endif
