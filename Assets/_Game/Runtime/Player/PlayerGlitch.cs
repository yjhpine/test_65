using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    public sealed class PlayerGlitch
    {
        private readonly Unit owner;
        private readonly UnitHealth health;
        private readonly CharacterMotor2D motor;
        private readonly CapsuleCollider2D body;
        private readonly GlitchTuning tuning;
        private readonly List<Collider2D> overlaps = new List<Collider2D>(32);
        private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(8);
        private Camera view;
        private BoxCollider2D floor;
        private bool previousDamageEnabled;
        private double nextUseAt;
        private double undergroundEndsAt;
        private float emergenceSearchDirection;
        public bool IsUnderground { get; private set; }
        public bool CanEmerge { get; private set; }
        public UnitHealth ArrivalTarget { get; private set; }
        public Vector2 UndergroundPosition { get; private set; }
        public Vector2 GroundMarkerPosition { get; private set; }
        public uint SuccessVersion { get; private set; }
        public PlayerGlitchPresentation Presentation { get; private set; }
        public float CooldownRemaining(double now) => (float)System.Math.Max(0, System.Math.Max(
            tuning.Cooldown == 0f ? 0 : nextUseAt - now, blockedUntil - now));
        private double blockedUntil;
        // A light hit keeps the next glitch waiting a moment (shown as the cooldown), on top of the normal cooldown.
        public void BlockFor(double now, float seconds) { if (seconds > 0f) blockedUntil = System.Math.Max(blockedUntil, now + seconds); }

        public PlayerGlitch(Unit owner, UnitHealth health, CharacterMotor2D motor, CapsuleCollider2D body, GlitchTuning tuning)
        {
            this.owner = owner; this.health = health; this.motor = motor; this.body = body; this.tuning = tuning;
        }

        // Targets whose center is outside this camera's view are not selectable. Null skips the check.
        public void SetView(Camera camera) => view = camera;

        public GlitchRequest Select(Vector2 cursor) =>
            GlitchUtility.Select(owner, motor.Position, cursor, tuning, view, overlaps, hits, ChasingNow);

        // The struck targets ignore the distance limit until the given game time.
        public void ExemptRange(System.Collections.Generic.IReadOnlyList<UnitHealth> targets, double until)
        {
            exempt.Clear();
            for (int i = 0; i < targets.Count; i++) exempt.Add(targets[i]);
            exemptUntil = until;
        }

        private readonly System.Collections.Generic.List<UnitHealth> exempt = new System.Collections.Generic.List<UnitHealth>(8);
        private double exemptUntil = double.NegativeInfinity;
        private bool ChasingNow(UnitHealth target) => Time.timeAsDouble <= exemptUntil && exempt.Contains(target);

        public GlitchPreview Preview(GlitchRequest request, double now) => Evaluate(request, now, out _);

        // Preview and execution share the same read-only placement checks.
        private GlitchPreview Evaluate(GlitchRequest request, double now, out BoxCollider2D support)
        {
            support = null;
            if (IsUnderground || !UnitPhysics2D.IsAvailable(health) ||
                !GlitchUtility.IsCandidate(owner, request.Target, tuning)) return default;
            var reason = GlitchUtility.TargetBlock(request.Target, motor.Position, tuning, view, hits,
                target => now <= exemptUntil && exempt.Contains(target));
            var target = UnitPhysics2D.Body(request.Target).bounds;
            Vector2 destination = GlitchUtility.Placement(body.bounds, motor.Position, target, request.Direction, tuning.Clearance);
            var preview = new GlitchPreview
            {
                Visible = true,
                Destination = destination,
                Bounds = new Bounds(destination + (Vector2)body.bounds.center - motor.Position, body.bounds.size)
            };
            // An unusable target still shows its would-be arrival, explained by the reason.
            if (reason == GlitchBlockReason.None)
            {
                bool free = GlitchUtility.SpaceFree(body, motor.Position, destination,
                    tuning.ObstacleMask.value | tuning.TargetMask.value, overlaps);
                if (!free && request.Direction == GlitchDirection.Down && tuning.UndergroundEnabled &&
                    !GlitchUtility.SpaceFree(body, motor.Position, destination, tuning.ObstacleMask, overlaps) &&
                    GlitchUtility.TryFloor(target, tuning.ObstacleMask, hits, out support))
                {
                    Vector2 marker = new Vector2(target.center.x, support.bounds.max.y);
                    preview.IsUnderground = true;
                    preview.Destination = marker + Vector2.down * tuning.UndergroundDepth;
                    preview.Bounds = new Bounds(marker, new Vector3(0.8f, 0.12f));
                    free = GlitchUtility.TryEmergence(body, motor.Position, support, preview.Destination, tuning, overlaps, out _);
                }
                if (!free) reason = GlitchBlockReason.NoSpace;
                else if (CooldownRemaining(now) > 0f) reason = GlitchBlockReason.Cooldown;
            }
            preview.Reason = reason;
            preview.CanExecute = reason == GlitchBlockReason.None;
            return preview;
        }

        public bool TryExecute(GlitchRequest request, double now)
        {
            var preview = Evaluate(request, now, out var support);
            if (!preview.CanExecute) return false;
            Vector2 from = body.bounds.center;
            Vector2 bodyOffset = from - motor.Position;
            if (!preview.IsUnderground) motor.Relocate(preview.Destination, Vector2.zero);
            else
            {
                floor = support;
                GroundMarkerPosition = preview.Bounds.center;
                UndergroundPosition = preview.Destination;
                emergenceSearchDirection = body.bounds.center.x < GroundMarkerPosition.x ? -1f : 1f;
                previousDamageEnabled = health.DamageEnabled;
                health.SetDamageEnabled(false);
                motor.Hold();
                IsUnderground = true;
                CanEmerge = true;
                undergroundEndsAt = now + tuning.UndergroundDuration;
            }
            ArrivalTarget = request.Target;
            nextUseAt = now + tuning.Cooldown;
            unchecked { SuccessVersion++; }
            Present(from, IsUnderground ? GroundMarkerPosition : preview.Destination + bodyOffset);
            return true;
        }

        public void Tick(double now)
        {
            if (tuning.Cooldown == 0f) nextUseAt = 0;
            if (IsUnderground && (now >= undergroundEndsAt || !UnitPhysics2D.IsAvailable(ArrivalTarget) || floor == null))
                CancelUnderground();
        }

        public void MoveUnderground(float horizontal, float deltaTime)
        {
            if (!IsUnderground || floor == null) return;
            float minX = floor.bounds.min.x + body.bounds.extents.x;
            float maxX = floor.bounds.max.x - body.bounds.extents.x;
            if (minX <= maxX && deltaTime > 0f && !float.IsInfinity(deltaTime) &&
                !float.IsNaN(horizontal) && !float.IsInfinity(horizontal))
            {
                float x = Mathf.Clamp(GroundMarkerPosition.x + Mathf.Clamp(horizontal, -1f, 1f) *
                    tuning.UndergroundMoveSpeed * deltaTime, minX, maxX);
                if (Mathf.Abs(x - GroundMarkerPosition.x) > 0.0001f)
                    emergenceSearchDirection = Mathf.Sign(x - GroundMarkerPosition.x);
                GroundMarkerPosition = new Vector2(x, GroundMarkerPosition.y);
                UndergroundPosition = new Vector2(x, UndergroundPosition.y);
            }
            CanEmerge = TryGetEmergencePoint(out _);
        }

        // The emergence column is the marker on the burrow floor, so only a lost target cancels it; where the target moved since
        // (a boss leaping off the floor or stepping out of glitch range) does not. Range and view were judged when it was chosen.
        private bool TryGetEmergencePoint(out Vector2 destination, bool searchNearby = false)
        {
            destination = default;
            if (!IsUnderground || !GlitchUtility.IsCandidate(owner, ArrivalTarget, tuning)) return false;
            bool free = searchNearby
                ? GlitchUtility.TryNearestEmergence(body, motor.Position, floor, UndergroundPosition, emergenceSearchDirection, tuning, overlaps, out destination)
                : GlitchUtility.TryEmergence(body, motor.Position, floor, UndergroundPosition, tuning, overlaps, out destination);
            // A closed gate between the parked body and the emergence point still blocks it, as it blocks every glitch path.
            return free && !GlitchUtility.BarrierBetween(motor.Position, destination, tuning.ObstacleMask, hits);
        }

        // Whether TryEmerge would succeed now (the nearby search included), without changing anything.
        public bool WouldEmerge() => TryGetEmergencePoint(out _, true);

        public bool TryEmerge()
        {
            if (!IsUnderground) return false;
            Vector2 from = GroundMarkerPosition;
            Vector2 bodyOffset = (Vector2)body.bounds.center - motor.Position;
            bool valid = TryGetEmergencePoint(out var destination, true);
            if (valid)
            {
                float x = destination.x + body.bounds.center.x - motor.Position.x;
                GroundMarkerPosition = new Vector2(x, GroundMarkerPosition.y);
                UndergroundPosition = new Vector2(x, UndergroundPosition.y);
            }
            EndUnderground();
            if (!valid) { ArrivalTarget = null; return false; }
            motor.Relocate(destination, Vector2.zero);
            Present(from, destination + bodyOffset);
            return true;
        }

        private void Present(Vector2 from, Vector2 to)
        {
            Presentation = new PlayerGlitchPresentation { Version = unchecked(Presentation.Version + 1), From = from, To = to };
        }

        public void CancelUnderground() { EndUnderground(); ArrivalTarget = null; }

        private void EndUnderground()
        {
            if (!IsUnderground) return;
            IsUnderground = false;
            CanEmerge = false;
            floor = null;
            motor.Release();
            health.SetDamageEnabled(previousDamageEnabled);
        }

        public void Reset()
        {
            exempt.Clear();
            exemptUntil = double.NegativeInfinity;
            CancelUnderground();
            nextUseAt = 0; blockedUntil = 0;
        }
    }
}
