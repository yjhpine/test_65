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
        private System.Predicate<SurfaceAim> surfaceUsable;
        private Camera view;
        // The burrow's floor: a box, or a tilemap with the run of tiles the burrow lives in (floorSpan).
        private Collider2D floor;
        private Bounds floorSpan;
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

        public GlitchPreview Preview(GlitchRequest request, double now) => Evaluate(request, now, out _, out _);

        // Preview and execution share the same read-only placement checks.
        private GlitchPreview Evaluate(GlitchRequest request, double now, out Collider2D support, out Bounds supportSpan)
        {
            support = null; supportSpan = default;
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
                    GlitchUtility.TryFloor(target, tuning.ObstacleMask, hits, out support, out supportSpan))
                {
                    Vector2 marker = new Vector2(target.center.x, supportSpan.max.y);
                    preview.IsUnderground = true;
                    preview.Destination = marker + Vector2.down * tuning.UndergroundDepth;
                    preview.Bounds = new Bounds(marker, new Vector3(0.8f, 0.12f));
                    free = GlitchUtility.TryEmergence(body, motor.Position, support, supportSpan, preview.Destination, tuning, overlaps, out _);
                }
                // A block zone at either body center or on the line between them stops it where it stands.
                if (GlitchBlockZones.Blocks(body.bounds.center, preview.Bounds.center)) reason = GlitchBlockReason.Blocked;
                else if (!free) reason = GlitchBlockReason.NoSpace;
                else if (CooldownRemaining(now) > 0f) reason = GlitchBlockReason.Cooldown;
            }
            preview.Reason = reason;
            preview.CanExecute = reason == GlitchBlockReason.None;
            return preview;
        }

        // The held-enemy teleport onto a floor, wall or ceiling near the cursor, with the same range, view,
        // gate, space and cooldown rules as enemy glitches.
        // group: the colour stood on; only faces of that colour count.
        public GlitchPreview PreviewSurface(Vector2 cursor, float aimRadius, int group, double now, out SurfaceAim aim)
        {
            aim = default;
            if (IsUnderground || !UnitPhysics2D.IsAvailable(health) ||
                !SurfaceUtility.TryFind(cursor, body, motor.Position, aimRadius, tuning.Clearance, tuning.ObstacleMask, group,
                    surfaceUsable ??= candidate => SurfaceBlock(candidate.Destination) == GlitchBlockReason.None, overlaps, out aim))
                return default;
            var reason = SurfaceBlock(aim.Destination);
            if (reason == GlitchBlockReason.None && CooldownRemaining(now) > 0f) reason = GlitchBlockReason.Cooldown;
            return new GlitchPreview
            {
                Visible = true, Destination = aim.Destination, Reason = reason, CanExecute = reason == GlitchBlockReason.None,
                Bounds = new Bounds(CenterAt(aim.Destination), body.bounds.size)
            };
        }

        public bool TryExecuteSurface(Vector2 cursor, float aimRadius, int group, double now, out SurfaceAim aim)
        {
            var preview = PreviewSurface(cursor, aimRadius, group, now, out aim);
            if (!preview.CanExecute) return false;
            Vector2 from = body.bounds.center, to = preview.Bounds.center;
            motor.Relocate(aim.Destination, Vector2.zero);
            ArrivalTarget = null;
            nextUseAt = now + tuning.Cooldown;
            unchecked { SuccessVersion++; }
            Present(from, to);
            return true;
        }

        // An enemy's arrival zone: its body grown on every side by the player's size. A cursor in it aims at the enemy
        // even over terrain.
        public bool InArrivalZone(UnitHealth target, Vector2 cursor)
        {
            var targetBody = UnitPhysics2D.Body(target);
            if (targetBody == null) return false;
            Bounds zone = targetBody.bounds;
            zone.Expand(new Vector3(body.bounds.size.x * 2f, body.bounds.size.y * 2f, 0f));
            return cursor.x >= zone.min.x && cursor.x <= zone.max.x && cursor.y >= zone.min.y && cursor.y <= zone.max.y;
        }

        private Vector2 CenterAt(Vector2 destination) => destination + ((Vector2)body.bounds.center - motor.Position);

        private GlitchBlockReason SurfaceBlock(Vector2 destination)
        {
            Vector2 center = CenterAt(destination);
            if (Vector2.Distance(motor.Position, destination) > tuning.MaxDistance) return GlitchBlockReason.OutOfRange;
            if (view != null && !GlitchUtility.OnScreen(view, center)) return GlitchBlockReason.OffScreen;
            if (GlitchUtility.BarrierBetween(body.bounds.center, center, tuning.ObstacleMask, hits)) return GlitchBlockReason.GateClosed;
            if (GlitchBlockZones.Blocks(body.bounds.center, center)) return GlitchBlockReason.Blocked;
            return GlitchUtility.SpaceFree(body, motor.Position, destination, tuning.ObstacleMask, overlaps) && HasLevelBelow(center)
                ? GlitchBlockReason.None : GlitchBlockReason.NoSpace;
        }

        // Beneath the level (under a floor) there is nothing to land on: dropping from there would never end.
        private bool HasLevelBelow(Vector2 point)
        {
            int count = Physics2D.Raycast(point, Vector2.down, UnitPhysics2D.Filter(tuning.ObstacleMask), hits, Mathf.Infinity);
            for (int i = 0; i < count; i++)
            {
                var barrier = hits[i].collider.GetComponentInParent<IGlitchBarrier>();
                if (barrier == null || !barrier.BlocksGlitch(hits[i].collider)) return true;
            }
            return false;
        }

        public bool TryExecute(GlitchRequest request, double now)
        {
            var preview = Evaluate(request, now, out var support, out var supportSpan);
            if (!preview.CanExecute) return false;
            Vector2 from = body.bounds.center;
            Vector2 bodyOffset = from - motor.Position;
            if (!preview.IsUnderground) motor.Relocate(preview.Destination, Vector2.zero);
            else
            {
                floor = support;
                floorSpan = supportSpan;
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
            float minX = floorSpan.min.x + body.bounds.extents.x;
            float maxX = floorSpan.max.x - body.bounds.extents.x;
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
        private bool TryGetEmergencePoint(out Vector2 destination, bool searchNearby = false) =>
            TryGetEmergencePoint(out destination, searchNearby, out _);

        // zoneBlocked: there is room to rise, but a block zone touches the line to it.
        private bool TryGetEmergencePoint(out Vector2 destination, bool searchNearby, out bool zoneBlocked)
        {
            destination = default;
            zoneBlocked = false;
            if (!IsUnderground || !GlitchUtility.IsCandidate(owner, ArrivalTarget, tuning)) return false;
            bool free = searchNearby
                ? GlitchUtility.TryNearestEmergence(body, motor.Position, floor, floorSpan, UndergroundPosition, emergenceSearchDirection, tuning, overlaps, out destination)
                : GlitchUtility.TryEmergence(body, motor.Position, floor, floorSpan, UndergroundPosition, tuning, overlaps, out destination);
            // A closed gate between the parked body and the emergence point still blocks it, as it blocks every glitch path.
            if (!free || GlitchUtility.BarrierBetween(motor.Position, destination, tuning.ObstacleMask, hits)) return false;
            // So does a block zone, on the line from the burrow marker and on the line from where the body really waits
            // (drifting underground past a zone does not carry the emergence across it).
            Vector2 risen = destination + ((Vector2)body.bounds.center - motor.Position);
            if (GlitchBlockZones.Blocks(GroundMarkerPosition, risen) || GlitchBlockZones.Blocks(body.bounds.center, risen))
            {
                zoneBlocked = true;
                return false;
            }
            return true;
        }

        // Whether TryEmerge would succeed now (the nearby search included), without changing anything.
        public bool WouldEmerge() => TryGetEmergencePoint(out _, true);

        public bool TryEmerge()
        {
            if (!IsUnderground) return false;
            Vector2 from = GroundMarkerPosition;
            Vector2 bodyOffset = (Vector2)body.bounds.center - motor.Position;
            bool valid = TryGetEmergencePoint(out var destination, true, out bool zoneBlocked);
            // A block zone in the way: nothing happens, the burrow goes on with its marker red (as a blocked glitch stays put).
            if (!valid && zoneBlocked) return false;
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
