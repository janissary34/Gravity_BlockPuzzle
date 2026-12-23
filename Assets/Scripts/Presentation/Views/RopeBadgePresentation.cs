using System;
using DG.Tweening;
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.VFX;
using GravityPuzzle.Infrastructure.Services;
using UnityEngine;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Presentation-only owner of a piece's Scissor icon, of a Rope piece's
    /// straight rope bands, and of any number of concurrent Scissor flights
    /// into those bands. Renderers are borrowed from the owning piece's pooled
    /// presentation slots and fully reset before they are returned. The owning
    /// piece decides the Scissor/Rope gameplay state; this class only reports
    /// when a flight has arrived (ADR-006 / ADR-007 arrival contract).
    /// </summary>
    public sealed class RopeBadgePresentation
    {
        private readonly Transform slotRoot;
        private readonly BandEntry[] bands;
        private readonly FlightEntry[] flights;
        private SpriteRenderer scissorBadgeRenderer;
        private Sequence scissorBreakSequence;
        private readonly TweenCallback scissorBreakCompleted;
        private Vector3 lastScissorWorldPosition;
        private bool hasScissorPosition;
        private Action<string> arrivalHandler;
        private IUnlockBurstVfx flightTrail;

        public RopeBadgePresentation(Transform slotRoot, int capacity)
        {
            this.slotRoot = slotRoot;
            int size = Mathf.Max(1, capacity);
            bands = new BandEntry[size];
            flights = new FlightEntry[size];
            for (int index = 0; index < size; index++)
            {
                bands[index] = new BandEntry(this);
                flights[index] = new FlightEntry(this);
            }

            scissorBreakCompleted = ReleaseScissorBadgeAfterBreak;
        }

        /// <summary>Supplies the trail drawn behind a flying Scissor; null flies without one.</summary>
        public void SetFlightTrail(IUnlockBurstVfx trail)
        {
            flightTrail = trail;
        }

        public bool HasScissorBadge => scissorBadgeRenderer != null;

        public void SetSortingOrder(int sortingOrder)
        {
            if (scissorBadgeRenderer != null)
                scissorBadgeRenderer.sortingOrder = sortingOrder;
            for (int index = 0; index < bands.Length; index++)
            {
                if (bands[index].Renderer != null)
                    bands[index].Renderer.sortingOrder = sortingOrder;
                if (bands[index].Companion != null)
                    bands[index].Companion.sortingOrder = sortingOrder;
                if (bands[index].FrontCompanion != null)
                    bands[index].FrontCompanion.sortingOrder = sortingOrder + 1;
                if (flights[index].Renderer != null)
                    flights[index].Renderer.sortingOrder = sortingOrder;
                if (flights[index].FrontRenderer != null)
                    flights[index].FrontRenderer.sortingOrder = sortingOrder + 1;
            }
        }

        public bool Owns(SpriteRenderer renderer)
        {
            if (renderer == null)
                return false;
            if (renderer == scissorBadgeRenderer)
                return true;

            for (int index = 0; index < bands.Length; index++)
            {
                if (renderer == bands[index].Renderer || renderer == bands[index].Companion ||
                    renderer == bands[index].FrontCompanion ||
                    renderer == flights[index].Renderer || renderer == flights[index].FrontRenderer)
                    return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- Scissor icon

        public void ShowScissorBadge(
            SpriteRenderer slot,
            Transform owner,
            Sprite sprite,
            Material material,
            Color color,
            Vector3 worldPosition,
            Vector3 localScale,
            int sortingLayerId,
            int sortingOrder)
        {
            ClearScissorBadge();
            if (slot == null || owner == null || sprite == null)
                return;

            ConfigureSlot(slot, owner, sprite, material, color, sortingLayerId, sortingOrder, "Scissor Badge");
            slot.transform.position = worldPosition;
            slot.transform.localScale = localScale;
            scissorBadgeRenderer = slot;
            lastScissorWorldPosition = worldPosition;
            hasScissorPosition = true;
        }

        /// <summary>
        /// Returns the live Scissor icon centre, or its last centre after it was
        /// cleared, so a Scissor destroyed by its final Hammer hit can still fly.
        /// </summary>
        public bool TryGetScissorBadgeWorldPosition(out Vector3 position)
        {
            if (scissorBadgeRenderer != null)
                lastScissorWorldPosition = scissorBadgeRenderer.transform.position;

            position = lastScissorWorldPosition;
            return hasScissorPosition;
        }

        public void ClearScissorBadge()
        {
            KillSequence(ref scissorBreakSequence);
            if (scissorBadgeRenderer != null)
                lastScissorWorldPosition = scissorBadgeRenderer.transform.position;
            Release(ref scissorBadgeRenderer);
        }

        /// <summary>Grows and fades the Scissor icon, then returns its renderer.</summary>
        public void PlayScissorBadgeBreak(TweenConfig config, Transform owner)
        {
            KillSequence(ref scissorBreakSequence);
            if (scissorBadgeRenderer == null)
                return;
            if (config == null || owner == null)
            {
                ClearScissorBadge();
                return;
            }

            scissorBreakSequence = DOTween.Sequence();
            AppendBreak(scissorBreakSequence, scissorBadgeRenderer, config);
            scissorBreakSequence
                .OnComplete(scissorBreakCompleted)
                .SetLink(owner.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        // ---------------------------------------------------------------- Rope bands

        public bool HasBand(string scissorId)
        {
            return FindBand(scissorId) >= 0;
        }

        public void ShowBand(
            string scissorId,
            SpriteRenderer slot,
            Transform owner,
            Sprite sprite,
            Material material,
            Color color,
            Vector3 worldCenter,
            Vector2 worldSize,
            int sortingLayerId,
            int sortingOrder)
        {
            if (string.IsNullOrEmpty(scissorId) || slot == null || owner == null || sprite == null ||
                HasBand(scissorId))
                return;

            int freeIndex = FindBand(null);
            if (freeIndex < 0)
                return;

            ConfigureSlot(slot, owner, sprite, material, color, sortingLayerId, sortingOrder, "Rope Band");
            slot.transform.position = worldCenter;
            Vector3 ownerScale = owner.lossyScale;
            float scaleX = Mathf.Max(Mathf.Abs(ownerScale.x), .0001f);
            float scaleY = Mathf.Max(Mathf.Abs(ownerScale.y), .0001f);
            Vector2 spriteSize = sprite.bounds.size;
            if (sprite.border.sqrMagnitude > 0f)
            {
                slot.drawMode = SpriteDrawMode.Sliced;
                slot.size = new Vector2(worldSize.x / scaleX, worldSize.y / scaleY);
                slot.transform.localScale = Vector3.one;
            }
            else if (spriteSize.x > 0f && spriteSize.y > 0f)
            {
                slot.transform.localScale = new Vector3(
                    worldSize.x / (spriteSize.x * scaleX),
                    worldSize.y / (spriteSize.y * scaleY),
                    1f);
            }

            BandEntry band = bands[freeIndex];
            band.ScissorId = scissorId;
            band.Renderer = slot;
        }

        public bool TryGetBandLocalPosition(string scissorId, out Vector3 localPosition)
        {
            int index = FindBand(scissorId);
            if (index < 0 || bands[index].Renderer == null)
            {
                localPosition = default;
                return false;
            }

            localPosition = bands[index].Renderer.transform.localPosition;
            return true;
        }

        /// <summary>Centre of every visible band, used for the Hammer strike presentation.</summary>
        public bool TryGetBandsWorldCenter(out Vector3 center)
        {
            center = default;
            int count = 0;
            for (int index = 0; index < bands.Length; index++)
            {
                BandEntry band = bands[index];
                if (band.ScissorId == null || band.Renderer == null || band.BreakSequence != null)
                    continue;

                center += band.Renderer.transform.position;
                count++;
            }

            if (count == 0)
                return false;

            center /= count;
            return true;
        }

        /// <summary>Returns the world-space ends of a visible rope band.</summary>
        public bool TryGetBandWorldEnds(string scissorId, out Vector2 left, out Vector2 right)
        {
            left = right = default;
            int index = FindBand(scissorId);
            if (index < 0 || bands[index].Renderer == null || !bands[index].Renderer.enabled)
                return false;

            Bounds bounds = bands[index].Renderer.bounds;
            left = new Vector2(bounds.min.x, bounds.center.y);
            right = new Vector2(bounds.max.x, bounds.center.y);
            return true;
        }

        /// <summary>
        /// Snaps the band cut by <paramref name="scissorId"/> (and an arrived
        /// Scissor resting on it) and returns their renderers when done. Other
        /// bands keep their place.
        /// </summary>
        public void PlayBandCut(string scissorId, TweenConfig config, Transform owner)
        {
            int index = FindBand(scissorId);
            if (index < 0)
                return;

            BandEntry band = bands[index];
            KillSequence(ref band.BreakSequence);
            if (config == null || owner == null)
            {
                band.Release();
                return;
            }

            band.BreakSequence = DOTween.Sequence();
            AppendBreak(band.BreakSequence, band.Renderer, config);
            AppendBreak(band.BreakSequence, band.Companion, config);
            AppendFade(band.BreakSequence, band.FrontCompanion, config);
            band.BreakSequence
                .OnComplete(band.BreakCompleted)
                .SetLink(owner.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
        }

        /// <summary>
        /// Removes the static Scissor icon and every band (for a presentation
        /// rebuild or while frozen). Flights keep running and land on the
        /// band rebuilt for their Scissor.
        /// </summary>
        public void ClearStatic()
        {
            ClearScissorBadge();
            for (int index = 0; index < bands.Length; index++)
                bands[index].Release();
        }

        // ---------------------------------------------------------------- Scissor flights

        /// <summary>
        /// Plays a Scissor jumping from <paramref name="worldStart"/> onto the
        /// band of <paramref name="scissorId"/>. With a front blade it then
        /// opens and snips shut around the rope; otherwise the whole icon
        /// turns. <paramref name="onArrived"/> receives that id only when the
        /// snip completes; a kill (pool return or Clear) never reports an
        /// arrival. Several flights may run at once. Returns false when
        /// nothing can be played.
        /// </summary>
        public bool PlayScissorArrival(
            string scissorId,
            SpriteRenderer slot,
            SpriteRenderer frontSlot,
            Transform owner,
            Sprite backSprite,
            Sprite frontSprite,
            Material material,
            Color color,
            Vector3 worldStart,
            Vector3 localScale,
            TweenConfig config,
            Action<string> onArrived)
        {
            int bandIndex = FindBand(scissorId);
            if (slot == null || owner == null || backSprite == null || config == null ||
                bandIndex < 0 || bands[bandIndex].Renderer == null || FindFlight(scissorId) >= 0)
                return false;

            int flightIndex = FindFlight(null);
            if (flightIndex < 0)
                return false;

            SpriteRenderer bandRenderer = bands[bandIndex].Renderer;
            ConfigureSlot(
                slot,
                owner,
                backSprite,
                material,
                color,
                bandRenderer.sortingLayerID,
                bandRenderer.sortingOrder + 2,
                "Scissor Flight");

            // The flight runs in the Rope's local space so it still lands on a
            // Rope that moves meanwhile. Blade sprites pivot on their crossing,
            // so the blades close exactly on the rope.
            Vector3 localTarget = bandRenderer.transform.localPosition;
            localTarget.z -= .01f;
            Vector3 localStart = owner.InverseTransformPoint(worldStart);
            localStart.z = localTarget.z;
            slot.transform.localPosition = localStart;
            slot.transform.localScale = localScale;

            // The front blade rides on the back blade, so one jump moves both.
            bool snips = frontSlot != null && frontSprite != null && frontSlot != slot;
            if (snips)
            {
                ConfigureSlot(
                    frontSlot,
                    slot.transform,
                    frontSprite,
                    material,
                    color,
                    bandRenderer.sortingLayerID,
                    bandRenderer.sortingOrder + 3,
                    "Scissor Flight Front");
                frontSlot.transform.localPosition = new Vector3(0f, 0f, -.001f);
                frontSlot.transform.localScale = Vector3.one;
            }

            arrivalHandler = onArrived;
            FlightEntry flight = flights[flightIndex];
            flight.ScissorId = scissorId;
            flight.Renderer = slot;
            flight.LastTrailPosition = slot.transform.position;
            flight.FrontRenderer = snips ? frontSlot : null;
            float ownerScale = Mathf.Max(Mathf.Abs(owner.lossyScale.y), .0001f);
            Sequence sequence = DOTween.Sequence()
                .Append(slot.transform
                    .DOLocalJump(localTarget, config.KeyFlightArcHeight / ownerScale, 1, config.KeyFlightDuration)
                    .SetEase(config.KeyFlightEase));
            if (snips)
                AppendSnip(sequence, slot.transform, frontSlot.transform, config);
            else
                sequence.AppendCallback(playScissorCutSound).Append(slot.transform.DOLocalRotate(
                    new Vector3(0f, 0f, config.KeyTurnAngle),
                    config.KeyTurnDuration,
                    RotateMode.LocalAxisAdd));

            flight.Sequence = sequence
                .OnUpdate(flight.Updated)
                .OnComplete(flight.Completed)
                .SetLink(owner.gameObject, LinkBehaviour.KillOnDisable)
                .SetAutoKill(true);
            return true;
        }

        private static readonly TweenCallback playScissorCutSound = SoundFeedbackRuntime.ScissorCut;

        /// <summary>
        /// Opens the blades a little wider, then closes them. The back blade
        /// turns counter-clockwise to close; the front blade rides on it, so it
        /// turns clockwise by twice the angle to end mirrored.
        /// </summary>
        private static void AppendSnip(Sequence sequence, Transform back, Transform front, TweenConfig config)
        {
            float open = config.ScissorSnipOpenAngle;
            float close = config.ScissorSnipCloseAngle;
            sequence.Append(back
                .DOLocalRotate(new Vector3(0f, 0f, -open), config.ScissorSnipOpenDuration, RotateMode.LocalAxisAdd)
                .SetEase(Ease.OutQuad));
            sequence.Join(front
                .DOLocalRotate(new Vector3(0f, 0f, 2f * open), config.ScissorSnipOpenDuration, RotateMode.LocalAxisAdd)
                .SetEase(Ease.OutQuad));
            sequence.AppendCallback(playScissorCutSound);
            sequence.Append(back
                .DOLocalRotate(new Vector3(0f, 0f, open + close), config.ScissorSnipCloseDuration, RotateMode.LocalAxisAdd)
                .SetEase(config.ScissorSnipEase));
            sequence.Join(front
                .DOLocalRotate(new Vector3(0f, 0f, -2f * (open + close)), config.ScissorSnipCloseDuration, RotateMode.LocalAxisAdd)
                .SetEase(config.ScissorSnipEase));
        }

        public void ClearFlights()
        {
            for (int index = 0; index < flights.Length; index++)
                flights[index].Release();
        }

        public void Clear()
        {
            ClearFlights();
            ClearStatic();
            KillSequence(ref scissorBreakSequence);
            hasScissorPosition = false;
            arrivalHandler = null;
        }

        // ---------------------------------------------------------------- Internals

        private void HandleFlightCompleted(FlightEntry flight)
        {
            string scissorId = flight.ScissorId;
            SpriteRenderer renderer = flight.Renderer;
            SpriteRenderer frontRenderer = flight.FrontRenderer;
            flight.Sequence = null;
            flight.ScissorId = null;
            flight.Renderer = null;
            flight.FrontRenderer = null;

            // The arrived Scissor rests on its band so both snap together.
            int bandIndex = FindBand(scissorId);
            if (bandIndex >= 0 && bands[bandIndex].Companion == null)
            {
                bands[bandIndex].Companion = renderer;
                bands[bandIndex].FrontCompanion = frontRenderer;
            }
            else
            {
                // The front blade is parented to the back blade: return it first.
                Release(ref frontRenderer);
                Release(ref renderer);
            }

            arrivalHandler?.Invoke(scissorId);
        }

        private void ReleaseScissorBadgeAfterBreak()
        {
            scissorBreakSequence = null;
            Release(ref scissorBadgeRenderer);
        }

        private int FindBand(string scissorId)
        {
            for (int index = 0; index < bands.Length; index++)
            {
                if (string.Equals(bands[index].ScissorId, scissorId, StringComparison.Ordinal))
                    return index;
            }

            return -1;
        }

        private int FindFlight(string scissorId)
        {
            for (int index = 0; index < flights.Length; index++)
            {
                if (string.Equals(flights[index].ScissorId, scissorId, StringComparison.Ordinal))
                    return index;
            }

            return -1;
        }

        private static void AppendBreak(Sequence sequence, SpriteRenderer renderer, TweenConfig config)
        {
            if (renderer == null)
                return;

            Transform target = renderer.transform;
            sequence.Join(target
                .DOScale(target.localScale * config.LockBreakScale, config.LockBreakDuration)
                .SetEase(config.LockBreakEase));
            sequence.Join(renderer
                .DOFade(0f, config.LockBreakDuration)
                .SetEase(config.LockBreakEase));
        }

        private static void AppendFade(Sequence sequence, SpriteRenderer renderer, TweenConfig config)
        {
            if (renderer == null)
                return;

            sequence.Join(renderer
                .DOFade(0f, config.LockBreakDuration)
                .SetEase(config.LockBreakEase));
        }

        private static void ConfigureSlot(
            SpriteRenderer slot,
            Transform owner,
            Sprite sprite,
            Material material,
            Color color,
            int sortingLayerId,
            int sortingOrder,
            string objectName)
        {
            slot.transform.SetParent(owner, false);
            slot.transform.localRotation = Quaternion.identity;
            slot.gameObject.name = objectName;
            slot.sprite = sprite;
            if (material != null)
                slot.sharedMaterial = material;
            slot.SetPropertyBlock(null);
            slot.color = color;
            slot.flipX = false;
            slot.flipY = false;
            slot.drawMode = SpriteDrawMode.Simple;
            slot.maskInteraction = SpriteMaskInteraction.None;
            slot.sortingLayerID = sortingLayerId;
            slot.sortingOrder = sortingOrder;
            slot.enabled = true;
        }

        private void Release(ref SpriteRenderer renderer)
        {
            if (renderer == null)
                return;

            DOTween.Kill(renderer);
            DOTween.Kill(renderer.transform);
            renderer.enabled = false;
            renderer.sprite = null;
            renderer.color = Color.white;
            renderer.sharedMaterial = null;
            renderer.SetPropertyBlock(null);
            renderer.drawMode = SpriteDrawMode.Simple;
            renderer.transform.SetParent(slotRoot, false);
            renderer.transform.localPosition = Vector3.zero;
            renderer.transform.localRotation = Quaternion.identity;
            renderer.transform.localScale = Vector3.one;
            renderer = null;
        }

        private static void KillSequence(ref Sequence sequence)
        {
            if (sequence == null)
                return;

            sequence.Kill();
            sequence = null;
        }

        /// <summary>One rope band slot. Its break callback is allocated once.</summary>
        private sealed class BandEntry
        {
            private readonly RopeBadgePresentation owner;
            public readonly TweenCallback BreakCompleted;
            public string ScissorId;
            public SpriteRenderer Renderer;
            public SpriteRenderer Companion;
            public SpriteRenderer FrontCompanion;
            public Sequence BreakSequence;

            public BandEntry(RopeBadgePresentation owner)
            {
                this.owner = owner;
                BreakCompleted = HandleBreakCompleted;
            }

            public void Release()
            {
                KillSequence(ref BreakSequence);
                owner.Release(ref Renderer);
                owner.Release(ref FrontCompanion);
                owner.Release(ref Companion);
                ScissorId = null;
            }

            private void HandleBreakCompleted()
            {
                BreakSequence = null;
                Release();
            }
        }

        /// <summary>One concurrent Scissor flight slot. Its callbacks are allocated once.</summary>
        private sealed class FlightEntry
        {
            private readonly RopeBadgePresentation owner;
            public readonly TweenCallback Completed;
            public readonly TweenCallback Updated;
            public Vector2 LastTrailPosition;
            public string ScissorId;
            public SpriteRenderer Renderer;
            public SpriteRenderer FrontRenderer;
            public Sequence Sequence;

            public FlightEntry(RopeBadgePresentation owner)
            {
                this.owner = owner;
                Completed = HandleCompleted;
                Updated = EmitTrail;
            }

            private void EmitTrail()
            {
                if (owner.flightTrail == null || Renderer == null)
                    return;

                LastTrailPosition = owner.flightTrail.EmitFlightTrail(
                    LastTrailPosition,
                    Renderer.transform.position,
                    Renderer.color,
                    Renderer.sortingOrder - 1);
            }

            public void Release()
            {
                KillSequence(ref Sequence);
                owner.Release(ref FrontRenderer);
                owner.Release(ref Renderer);
                ScissorId = null;
            }

            private void HandleCompleted()
            {
                owner.HandleFlightCompleted(this);
            }
        }
    }
}
