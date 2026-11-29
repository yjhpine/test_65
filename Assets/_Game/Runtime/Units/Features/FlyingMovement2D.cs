using System;
using System.Collections.Generic;
using UnityEngine;
namespace ActionPlatformer.Units.Features
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody2D), typeof(UnitHealth))]
    public sealed class FlyingMovement2D : MonoBehaviour, IForcedMovementReceiver, ILaunchable, IHoldable
    {
        [SerializeField] private LayerMask environmentMask = 1;
        [SerializeField, Min(.01f)] private float reactionGravity = 35f;
        private Rigidbody2D body;
        private Collider2D bodyCollider;
        private Unit unit;
        private UnitHealth health;
        private Vector2 home;
        private float clock, remaining, forcedX, deceleration;
        private bool knocking, cruising, following;
        private float followX, followSpeed;
        private float radius, amplitude, maxX, maxY;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[16];
        private const int UnitMask = 1 << 2;
        private readonly List<RaycastHit2D> sweepHits = new List<RaycastHit2D>(8);
        private readonly List<Collider2D> sweepOverlaps = new List<Collider2D>(8);
        private Action<LaunchImpact> onImpact;
        private float launchRemaining, launchX;
        private bool held;
        private RigidbodyType2D freeBodyType;
        public bool IsLaunched => launchRemaining > 0f;
        public bool IsHeld => held;
        // Being held counts as forced movement, so nothing that waits for it to end acts meanwhile.
        public bool IsForcedMoving => held || remaining > 0f || knocking || IsLaunched;
        public bool BeginHeld()
        {
            if (!CanReact) return false;
            CancelForcedMovement();
            held = true; freeBodyType = body.bodyType;
            body.bodyType = RigidbodyType2D.Kinematic;
            return true;
        }
        public void SetHeldPosition(Vector2 position) { if (held) { body.position = position; StopBody(); } }
        public void EndHeld()
        {
            if (!held) return;
            held = false;
            if (body != null) { body.bodyType = freeBodyType; StopBody(); }
        }
        public bool Launch(Vector2 velocity, float maxDuration, Action<LaunchImpact> impactHandler)
        {
            if (!Finite(velocity.x) || !Finite(velocity.y) || !Finite(maxDuration) || maxDuration <= 0f) throw new ArgumentOutOfRangeException(nameof(maxDuration));
            if (!CanReact) return false;
            knocking = false; remaining = 0f; launchRemaining = maxDuration; launchX = velocity.x; onImpact = impactHandler;
            body.linearVelocity = velocity;
            return true;
        }
        public Vector2 Velocity => body == null ? Vector2.zero : body.linearVelocity;
        public Vector2 Position => body == null ? (Vector2)transform.position : body.position;
        // Follow mode (the mortar): the height it was placed at, and whether it is still flying back up to it.
        public float HomeHeight => home.y;
        public bool IsReturning => following && !IsForcedMoving && Mathf.Abs(Position.y - home.y) > .05f;
        private void Awake()
        {
            body = GetComponent<Rigidbody2D>(); bodyCollider = GetComponent<Collider2D>();
            unit = GetComponent<Unit>(); health = GetComponent<UnitHealth>(); home = body.position;
            body.gravityScale = 0f;
        }
        public void Configure(float patrolRadius, float bobAmplitude, float horizontalSpeed, float verticalSpeed)
        { radius = patrolRadius; amplitude = bobAmplitude; maxX = horizontalSpeed; maxY = verticalSpeed; }
        public void Cruise(bool value) { cruising = value; if (value) following = false; if (!value && !IsForcedMoving) StopBody(); }
        // Moves only horizontally toward x at up to speed, holding (or flying back to) the placed height; speed 0 hovers in place.
        public void Follow(float x, float speed)
        {
            if (float.IsNaN(x) || float.IsInfinity(x) || !(speed >= 0f) || float.IsInfinity(speed)) throw new System.ArgumentOutOfRangeException(nameof(speed));
            following = true; cruising = false; followX = x; followSpeed = speed;
        }
        public void Hover() => Follow(Position.x, 0f);
        public void StopBody() { if (body != null) body.linearVelocity = Vector2.zero; }
        private bool CanReact => !held && isActiveAndEnabled && body != null && unit != null && unit.isActiveAndEnabled &&
            unit.Definition.AllowForcedMovement && health.CanReceiveDamage;
        public void ApplyForcedMovement(Vector2 velocity, float duration)
        {
            if (!Finite(velocity.x) || !Finite(velocity.y) || !Finite(duration) || duration <= 0f) throw new System.ArgumentOutOfRangeException(nameof(duration));
            if (!CanReact) return;
            EndLaunch(); knocking = false; remaining = duration; forcedX = velocity.x; body.linearVelocity = velocity;
        }
        public void ApplyKnockback(float speed, float braking, float lockDuration)
        {
            if (!Finite(speed) || !Finite(braking) || braking <= 0f || !Finite(lockDuration) || lockDuration < 0f)
                throw new System.ArgumentOutOfRangeException(nameof(braking));
            if (!CanReact) return;
            EndLaunch(); remaining = lockDuration; deceleration = braking; knocking = speed != 0f; forcedX = 0f;
            body.linearVelocity = new Vector2(speed, Velocity.y);
        }
        public void CancelForcedMovement() { EndLaunch(); remaining = 0f; knocking = false; forcedX = 0f; StopBody(); }
        private void EndLaunch() { launchRemaining = 0f; onImpact = null; }
        private void FixedUpdate()
        {
            if (held) { StopBody(); return; }
            if (unit == null || !unit.isActiveAndEnabled || !health.IsAlive) { CancelForcedMovement(); return; }
            float dt = Time.fixedDeltaTime; clock += dt;
            if (IsLaunched) { StepLaunch(dt); return; }
            Vector2 velocity;
            if (IsForcedMoving)
            {
                remaining = Mathf.Max(0f, remaining - dt);
                float x = knocking ? Mathf.MoveTowards(Velocity.x, 0f, deceleration * dt) : forcedX;
                velocity = new Vector2(x, Velocity.y - reactionGravity * dt);
                velocity = ClipVelocity(velocity, dt);
                if (knocking) knocking = velocity.x != 0f;
            }
            else if (following)
            {
                float vx = followSpeed <= 0f ? 0f : Mathf.Clamp((followX - Position.x) * 8f, -followSpeed, followSpeed);
                float vy = Mathf.Clamp((home.y - Position.y) * 4f, -maxY, maxY);
                velocity = ClipVelocity(new Vector2(vx, vy), dt);
            }
            else if (cruising)
            {
                Vector2 target = home + new Vector2(Mathf.Sin(clock * .65f) * radius, Mathf.Sin(clock * 1.3f) * amplitude);
                Vector2 delta = (target - Position) * 2f;
                velocity = ClipVelocity(new Vector2(Mathf.Clamp(delta.x, -maxX, maxX), Mathf.Clamp(delta.y, -maxY, maxY)), dt);
            }
            else velocity = Vector2.zero;
            body.linearVelocity = velocity;
        }
        private void StepLaunch(float dt)
        {
            var velocity = new Vector2(launchX, Velocity.y - reactionGravity * dt);
            if (LaunchSweep.Check(bodyCollider, velocity, dt, environmentMask, UnitMask, sweepHits, sweepOverlaps, out var impact, out var landed))
            {
                var handler = onImpact;
                EndLaunch(); StopBody(); handler?.Invoke(impact);
                return;
            }
            launchRemaining = Mathf.Max(0f, launchRemaining - dt);
            if (landed || !IsLaunched) { EndLaunch(); StopBody(); return; }
            body.linearVelocity = velocity;
        }
        private Vector2 ClipVelocity(Vector2 velocity, float dt)
        {
            if (bodyCollider == null || velocity.sqrMagnitude < .00001f) return velocity;
            var filter = UnitPhysics2D.Filter(environmentMask);
            // Clip each axis so a horizontal wall does not erase a launch's vertical velocity.
            for (int axis = 0; axis < 2; axis++)
            {
                float value = axis == 0 ? velocity.x : velocity.y;
                if (value == 0f) continue;
                Vector2 direction = axis == 0 ? Vector2.right * Mathf.Sign(value) : Vector2.up * Mathf.Sign(value);
                int count = bodyCollider.Cast(direction, filter, hits, Mathf.Abs(value) * dt + .02f);
                for (int i = 0; i < count; i++)
                    if (Vector2.Dot(hits[i].normal, direction) < -.5f)
                    { if (axis == 0) velocity.x = 0f; else velocity.y = 0f; break; }
            }
            return velocity;
        }
        private void OnDisable() { EndHeld(); cruising = following = false; CancelForcedMovement(); }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
