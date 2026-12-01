using System;
using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // Picks up one nearby enemy and carries it in front of the player. Its FSM is stopped while held and
    // starts again from waiting when let go.
    public sealed class PlayerGrab
    {
        private readonly Unit owner;
        private readonly Collider2D ownerBody;
        private readonly GrabTuning tuning;
        private readonly List<Collider2D> overlaps = new List<Collider2D>(16);
        private readonly List<RaycastHit2D> rays = new List<RaycastHit2D>(16);
        private UnitHealth held;
        private IHoldable holder;
        private Collider2D heldBody;
        // From the held rigidbody's position to its body center.
        private Vector2 centerOffset;
        private double releaseAt;
        private uint throwCount;

        public PlayerGrab(Unit owner, Collider2D body, GrabTuning tuning)
        {
            this.owner = owner;
            ownerBody = body;
            this.tuning = tuning;
        }

        public UnitHealth Held => held;
        public bool IsHolding => held != null;
        // The throw is winding up: the enemy is carried on the fist behind the head until it leaves the hand.
        public bool WindingUp { get; set; }

        public bool TryGrab(Vector2 center, float facing, double now)
        {
            if (IsHolding) return false;
            var target = FindNearest(center);
            if (target == null) return false;
            var body = UnitPhysics2D.Body(target);
            Vector2 offset = (Vector2)body.bounds.center - body.attachedRigidbody.position;
            var holdable = target.GetComponent<IHoldable>();
            if (!holdable.BeginHeld()) return false;
            held = target;
            holder = holdable;
            heldBody = body;
            centerOffset = offset;
            releaseAt = now + tuning.HoldDuration;
            target.Owner.Fsm?.Stop();
            Carry(center, facing, now);
            return true;
        }

        private UnitHealth FindNearest(Vector2 center)
        {
            Physics2D.OverlapCircle(center, tuning.Reach, UnitPhysics2D.Filter(tuning.TargetMask), overlaps);
            UnitHealth best = null;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < overlaps.Count; i++)
            {
                var target = overlaps[i].GetComponentInParent<UnitHealth>();
                if (!UnitPhysics2D.IsHittable(target, UnitKind.Monster) || target.Owner == owner ||
                    !target.Owner.Definition.AllowForcedMovement || !target.TryGetComponent<IHoldable>(out _)) continue;
                var body = UnitPhysics2D.Body(target);
                if (body == null) continue;
                Vector2 point = body.ClosestPoint(center);
                float distance = (point - center).sqrMagnitude;
                if (distance >= bestDistance || !UnitPhysics2D.HasSolidSight(center, point, tuning.ObstacleMask, rays)) continue;
                // A shield soldier can only be picked up from behind (mid-rush, the same rule as the shield burst).
                if (target.TryGetComponent<EnemyCombat2D>(out var shield) &&
                    shield.BlocksGrab(PlayerLaunchStrike.GuardSource(target, body, center))) continue;
                best = target;
                bestDistance = distance;
            }
            return best;
        }

        // Follows the player (motion: where it is about to move); lets go when the time is up or the held unit is gone.
        // below: carried under the player, for hanging on a ceiling.
        public void Carry(Vector2 center, float facing, double now, Vector2 motion = default, bool below = false)
        {
            if (ReferenceEquals(held, null)) return;
            if (now >= releaseAt || !UnitPhysics2D.IsAvailable(held)) { Release(); return; }
            // Never in or beyond terrain (a closed gate), so letting go anywhere leaves it on the player's side.
            Vector2 spot = HoldPoint(center, facing, below) + motion;
            if (!IsFree(center, spot)) spot = SafeSpot(center, facing, below);
            holder.SetHeldPosition(spot - centerOffset);
        }

        // The hold point, or closer in over the player, or at the player's level.
        private Vector2 SafeSpot(Vector2 center, float facing, bool below)
        {
            float side = facing < 0f ? -1f : 1f, half = heldBody.bounds.extents.x;
            Vector2 hold = HoldPoint(center, facing, below);
            float[] over = { hold.x - center.x, side * tuning.HoldOffset.x * .5f, 0f, -side * half };
            foreach (float offset in over)
            {
                var spot = new Vector2(center.x + offset, hold.y);
                if (IsFree(center, spot)) return spot;
            }
            return FreeSpot(center, LevelWithPlayer(center), 0f, -side * half, side * half);
        }

        // A center height at the player's that keeps the held body off the floor.
        private float LevelWithPlayer(Vector2 center) =>
            Mathf.Max(center.y, ownerBody.bounds.min.y + heldBody.bounds.extents.y + .02f);

        // Lets go where it is carried (spec 2026-11-30: "그 자리에 놓는다"); the carry already keeps it out of terrain.
        public void PutDown()
        {
            if (!IsHolding) return;
            Release();
        }

        // Throws it toward the direction: damage first, then (if it lives) a launch that kills on a wall,
        // ceiling or monster. facing: the throw's side (0 = the direction's).
        public bool Throw(Vector2 center, Vector2 direction, Action<PlayerHitPresentation> present, float facing = 0f)
        {
            if (!IsHolding) return false;
            var target = held;
            if (!target.IsAlive) { Release(); return false; }
            Vector2 aim = direction.sqrMagnitude > .0001f ? direction.normalized : Vector2.right;
            // From the open hand thrust forward (12-01 night); from the player when terrain is there.
            float side = facing != 0f ? Mathf.Sign(facing) : aim.x < 0f ? -1f : 1f;
            Vector2 start = center + new Vector2(side * tuning.ThrowRelease.x, tuning.ThrowRelease.y);
            if (!IsFree(center, start))
            {
                float half = heldBody.bounds.extents.x;
                start = FreeSpot(center, LevelWithPlayer(center), 0f, -half, half);
            }
            holder.SetHeldPosition(start - centerOffset);
            Release();
            unchecked { throwCount++; }
            uint version = 0x20000000u | throwCount;
            int before = target.CurrentHealth;
            // Thrown is launched: it stops an attack, and the shield cannot block it.
            int dealt = target.ApplyDamage(tuning.ThrowDamage, center, true, true);
            if (dealt > 0) present?.Invoke(new PlayerHitPresentation(version, PlayerAttack.Shockwave, target, start, aim,
                dealt, before - target.CurrentHealth, !target.IsAlive));
            if (!target.IsAlive || !target.TryGetComponent<ILaunchable>(out var mover)) return true;
            float speed = tuning.ThrowSpeed;
            // Unless aimed down, a little lift so it clears the floor.
            var velocity = new Vector2(aim.x * speed, aim.y > -.3f ? Mathf.Max(aim.y * speed, tuning.ThrowLift) : aim.y * speed);
            mover.Launch(velocity, tuning.LaunchMaxDuration, PlayerLaunchStrike.CrushOnImpact(target, aim, version, present));
            return true;
        }

        // The first offset from the player where the held body fits and the player can see it; else the player itself.
        private Vector2 FreeSpot(Vector2 center, float y, params float[] offsets)
        {
            foreach (float offset in offsets)
            {
                var spot = new Vector2(center.x + offset, y);
                if (IsFree(center, spot)) return spot;
            }
            return new Vector2(center.x, y);
        }

        // Terrain only: one-way platforms do not block.
        private bool IsFree(Vector2 from, Vector2 spot)
        {
            if (!UnitPhysics2D.HasSolidSight(from, spot, tuning.ObstacleMask, rays)) return false;
            Physics2D.OverlapBox(spot, (Vector2)heldBody.bounds.size * .9f, 0f, UnitPhysics2D.Filter(tuning.ObstacleMask), overlaps);
            for (int i = 0; i < overlaps.Count; i++) if (UnitPhysics2D.IsSolid(overlaps[i])) return false;
            return true;
        }

        // The hold time starts over (after a surface teleport).
        public void Refresh(double now)
        {
            if (IsHolding) releaseAt = now + tuning.HoldDuration;
        }

        // Lets go where it is.
        public void Release()
        {
            if (ReferenceEquals(held, null)) return;
            var target = held;
            var holdable = holder;
            held = null;
            holder = null;
            heldBody = null;
            WindingUp = false;
            if (target == null) return;
            holdable.EndHeld();
            if (target.Owner.isActiveAndEnabled) target.Owner.Fsm?.Start();
        }

        private Vector2 HoldPoint(Vector2 center, float facing, bool below)
        {
            float side = facing < 0f ? -1f : 1f;
            if (WindingUp && !below) return center + new Vector2(side * tuning.ThrowWindupHold.x, tuning.ThrowWindupHold.y);
            return center + new Vector2(side * tuning.HoldOffset.x, below ? -tuning.HoldOffset.y : tuning.HoldOffset.y);
        }
    }
}
