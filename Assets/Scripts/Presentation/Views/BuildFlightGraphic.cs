using System;
using System.Collections.Generic;
using GravityPuzzle.Config;
using UnityEngine;
using UnityEngine.UI;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Blocks on their way into a structure, drawn as one mesh over it. They land in the
    /// order they were launched. It lies on the structure's rect, so both share their local
    /// space.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BuildFlightGraphic : MaskableGraphic
    {
        private readonly struct Flight
        {
            public readonly int BlockIndex;
            public readonly float StartTime;
            public readonly Vector2 From;

            public Flight(int blockIndex, float startTime, Vector2 from)
            {
                BlockIndex = blockIndex;
                StartTime = startTime;
                From = from;
            }
        }

        private const int ExpectedFlights = 64;

        [SerializeField] private BuildScreenConfig config;
        [SerializeField] private BuildStructureGraphic structure;

        private readonly Queue<Flight> flights = new Queue<Flight>(ExpectedFlights);
        private int landedFlights;
        private float now;

        public override Texture mainTexture =>
            structure != null && structure.BrickSprite != null ? structure.BrickSprite.texture : s_WhiteTexture;

        /// <summary>A block reached its place and belongs to the structure now.</summary>
        public event Action<int> Landed;

        /// <param name="startTime">On the same clock as <see cref="Tick"/>.</param>
        /// <param name="from">Where the block starts, in local space.</param>
        public void Launch(int blockIndex, float startTime, Vector2 from)
        {
            flights.Enqueue(new Flight(blockIndex, startTime, from));
        }

        public void Clear()
        {
            flights.Clear();
            landedFlights = 0;
            SetVerticesDirty();
        }

        public void Tick(float time)
        {
            now = time;
            if (flights.Count == 0)
                return;

            int position = 0;
            int landedNow = 0;
            foreach (Flight flight in flights)
            {
                if (position++ < landedFlights)
                    continue;
                if (now < flight.StartTime + config.FlightDuration)
                    break;

                landedNow++;
                structure.ShowBuilt(flight.BlockIndex + 1);
            }

            landedFlights += landedNow;
            while (landedFlights > 0 &&
                   now >= flights.Peek().StartTime + config.FlightDuration + config.LandingPopDuration)
            {
                flights.Dequeue();
                landedFlights--;
            }

            SetVerticesDirty();
            if (landedNow > 0)
                Landed?.Invoke(landedNow);
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            if (flights.Count == 0 || structure == null || structure.BrickSprite == null)
                return;

            Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(structure.BrickSprite);
            foreach (Flight flight in flights)
                AddFlight(vertexHelper, flight, uv);
        }

        private void AddFlight(VertexHelper vertexHelper, in Flight flight, Vector4 uv)
        {
            float progress = (now - flight.StartTime) / config.FlightDuration;
            if (progress < 0f)
                return;

            float half = structure.CellSize * .5f;
            Color tint = structure.Plan.Blocks[flight.BlockIndex].Color;
            Vector2 target = structure.GetBlockCenter(flight.BlockIndex);
            if (progress >= 1f)
            {
                float left = 1f - Mathf.Clamp01(
                    (now - flight.StartTime - config.FlightDuration) / config.LandingPopDuration);
                left *= left;
                UiQuadMesh.Add(vertexHelper, target, half * (1f + config.LandingPopScale * left),
                    Color.Lerp(tint, Color.white, left * config.LandingFlash), uv);
                return;
            }

            // Leaves fast, hangs for a moment at the top and drops in.
            float side = Mathf.Sin(flight.BlockIndex * 2.4f);
            Vector2 bend = Vector2.Lerp(flight.From, target, .5f) +
                           new Vector2(side * config.FlightSpread, config.FlightRise);
            Vector2 position = Vector2.Lerp(
                Vector2.Lerp(flight.From, bend, progress), Vector2.Lerp(bend, target, progress), progress);
            float remaining = 1f - progress;
            float size = Mathf.Lerp(half, config.LaunchBlockSize * .5f, remaining) * Mathf.Min(1f, progress * 6f);
            float angle = side * config.FlightSpin * Mathf.Deg2Rad * remaining;
            UiQuadMesh.Add(vertexHelper, position,
                new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * size, tint, uv);
        }
    }
}
