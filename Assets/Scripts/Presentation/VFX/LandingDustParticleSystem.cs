using GravityPuzzle.Config;
using UnityEngine;

namespace GravityPuzzle.Presentation.VFX
{
    /// <summary>
    /// One shared world-space particle system for landing dust: small puffs
    /// that spread outward along a landed piece's bottom edge, or around an
    /// opening Box or Elevator, and fade. It is
    /// presentation only and emits on request; nothing is spawned per landing.
    /// </summary>
    // ParticleSystem adds its own renderer; requiring the renderer too adds a
    // second, broken one with non-finite bounds.
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class LandingDustParticleSystem : MonoBehaviour
    {
        [SerializeField] private LandingDustConfig config;

        private ParticleSystem dustSystem;

        public LandingDustConfig Config => config;

        private void Awake()
        {
            dustSystem = GetComponent<ParticleSystem>();
            Configure(GetComponent<ParticleSystemRenderer>());
        }

        /// <summary>Puffs along the edge from <paramref name="left"/> to <paramref name="right"/>, pushed outward from its centre.</summary>
        public void EmitLanding(Vector2 left, Vector2 right)
        {
            if (dustSystem == null || config == null)
                return;

            float width = Mathf.Max(0f, right.x - left.x);
            float inset = Mathf.Min(width * .15f, .12f);
            Vector2 emitLeft = new Vector2(left.x + inset, left.y);
            Vector2 emitRight = new Vector2(right.x - inset, right.y);
            float emitWidth = Mathf.Max(0f, emitRight.x - emitLeft.x);
            float centerX = (emitLeft.x + emitRight.x) * .5f;
            int alongEdge = Mathf.RoundToInt(width * config.ParticlesPerUnit);
            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams
            {
                startColor = config.Color,
                startLifetime = config.Lifetime
            };

            for (int index = 0; index < config.ParticlesPerCorner; index++)
            {
                EmitPuff(ref emit, emitLeft, -1f);
                EmitPuff(ref emit, emitRight, 1f);
            }

            for (int index = 0; index < alongEdge; index++)
            {
                float x = Random.Range(emitLeft.x, emitRight.x);
                float side = x < centerX ? -1f : 1f;
                // Puffs nearer the ends move faster, like air pushed out from under the piece.
                float reach = emitWidth > 0f ? Mathf.Abs(x - centerX) / (emitWidth * .5f) : 1f;
                EmitPuff(ref emit, new Vector2(x, emitLeft.y), side * Mathf.Lerp(.35f, 1f, reach));
            }
        }

        /// <summary>Puffs pushed out from the sides and bottom of an opening Box or Elevator.</summary>
        public void EmitAreaOpening(Rect area)
        {
            if (dustSystem == null || config == null)
                return;

            EmitLanding(area.min, new Vector2(area.xMax, area.yMin));
            int perSide = Mathf.RoundToInt(area.height * config.OpeningParticlesPerUnit);
            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams
            {
                startColor = config.Color,
                startLifetime = config.Lifetime
            };
            for (int index = 0; index < perSide; index++)
            {
                EmitPuff(ref emit, new Vector2(area.xMin, Random.Range(area.yMin, area.yMax)), -1f);
                EmitPuff(ref emit, new Vector2(area.xMax, Random.Range(area.yMin, area.yMax)), 1f);
            }
        }

        private void EmitPuff(ref ParticleSystem.EmitParams emit, Vector2 position, float outward)
        {
            emit.position = new Vector3(position.x, position.y, 0f);
            emit.velocity = new Vector3(
                outward * config.OutwardSpeed * Random.Range(.7f, 1f),
                Random.Range(config.UpwardSpeed.x, config.UpwardSpeed.y),
                0f);
            emit.startSize = Random.Range(config.Size.x, config.Size.y);
            dustSystem.Emit(emit, 1);
        }

        private void Configure(ParticleSystemRenderer dustRenderer)
        {
            if (dustSystem == null || config == null)
            {
                Debug.LogWarning($"[LandingDust] '{name}' needs a LandingDustConfig.", this);
                return;
            }

            ParticleSystem.MainModule main = dustSystem.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = config.Capacity;
            main.gravityModifier = 0f;
            main.startSpeed = 0f;

            ParticleSystem.EmissionModule emission = dustSystem.emission;
            emission.enabled = false;
            // Emit positions are explicit, but a disabled shape leaves an empty
            // system with non-finite render bounds, which URP sorting asserts on.
            ParticleSystem.ShapeModule shape = dustSystem.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = .01f;

            ParticleSystem.LimitVelocityOverLifetimeModule limit = dustSystem.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.drag = config.Drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = dustSystem.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .6f, 1f, 1.4f));

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = dustSystem.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.7f, .4f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = fade;

            if (dustRenderer != null)
            {
                dustRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                dustRenderer.sortingOrder = config.SortingOrder;
            }

            dustSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            // The board centre is always inside the camera view.
            PrewarmedParticleEffect.WarmUpRendering(dustSystem, Vector3.zero);
        }
    }
}
