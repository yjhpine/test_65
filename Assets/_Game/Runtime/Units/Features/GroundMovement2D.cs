using System;
using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class GroundMovement2D : MonoBehaviour, IForcedMovementReceiver, ILaunchable, IHoldable
    {
        [SerializeField] private Collider2D bodyCollider;
        [SerializeField] private LayerMask environmentMask = 1;
        [SerializeField] private bool stopAtLedges = true;
        [Tooltip("Ordinary hits keep this unit's current action: no knockback. Launches and slams still move it.")]
        [SerializeField] private bool ignoreKnockback;
        [SerializeField, Min(0.001f)] private float arrivalTolerance = 0.02f;
        [SerializeField, Min(0.11f)] private float groundProbeDistance = 0.3f;
        private const float Skin = 0.05f;
        private const float GroundProbeHeight = 0.1f;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[8];
        private Rigidbody2D body;
        private ContactFilter2D environmentFilter;
        private float targetX;
        private float speed;
        private bool hasDestination;
        private float forcedRemaining;
        private float forcedHorizontal;
        private bool knockbackActive;
        private float knockbackDeceleration;
        // Unit bodies live on Ignore Raycast.
        private const int UnitMask = 1 << 2;
        private readonly List<RaycastHit2D> sweepHits = new List<RaycastHit2D>(8);
        private readonly List<Collider2D> sweepOverlaps = new List<Collider2D>(8);
        private Action<LaunchImpact> onImpact;
        private float launchRemaining;
        private float launchHorizontal;
        // A parabola's own vertical speed and gravity (the body's gravity is taken off meanwhile); a suspended launch
        // keeps its vertical speed here too.
        private float launchVertical;
        private float launchGravity;
        private bool launchSuspended;
        // The fixed step in which the parabola last advanced: queried within it, launchVertical is already the step's
        // end speed, so LaunchVelocity adds that step back and always reports the speed this step's move starts from.
        private double arcSteppedAt = double.NegativeInfinity;
        private bool gravityTaken;
        private float freeGravityScale;
        private bool held;
        private RigidbodyType2D freeBodyType;
        public bool IsLaunched => launchRemaining > 0f;
        public bool IsHeld => held;
        // Being held counts as forced movement, so nothing that waits for it to end acts meanwhile.
        public bool IsForcedMoving => held || forcedRemaining > 0f || knockbackActive || IsLaunched;
        public Vector2 LaunchVelocity => !IsLaunched ? Vector2.zero :
            new Vector2(launchHorizontal, launchGravity > 0f || launchSuspended ? ArcStartSpeed() : Velocity.y);
        private float ArcStartSpeed() => launchGravity > 0f && !launchSuspended && arcSteppedAt == Time.fixedTimeAsDouble
            ? launchVertical + launchGravity * Time.fixedDeltaTime : launchVertical;
        public float LaunchGravity => IsLaunched ? launchGravity : 0f;

        public bool Launch(Vector2 velocity, float maxDuration, Action<LaunchImpact> impactHandler) =>
            Launch(velocity, maxDuration, impactHandler, 0f);

        public bool Launch(Vector2 velocity, float maxDuration, Action<LaunchImpact> impactHandler, float gravity)
        {
            if (!IsFinite(velocity.x) || !IsFinite(velocity.y) || !IsFinite(maxDuration) || maxDuration <= 0f)
                throw new ArgumentOutOfRangeException(nameof(maxDuration));
            if (!IsFinite(gravity) || gravity < 0f) throw new ArgumentOutOfRangeException(nameof(gravity));
            if (!CanApplyForcedMovement() || (TryGetComponent<UnitHealth>(out var health) && !health.IsAlive)) return false;
            knockbackActive = false;
            hasDestination = false;
            forcedRemaining = 0f;
            ReleaseGravity();
            launchSuspended = false;
            launchRemaining = maxDuration;
            launchHorizontal = velocity.x;
            launchVertical = velocity.y;
            launchGravity = gravity;
            arcSteppedAt = double.NegativeInfinity;
            onImpact = impactHandler;
            if (gravity > 0f) TakeGravity();
            body.linearVelocity = gravity > 0f ? ArcStepVelocity(Time.fixedDeltaTime) : velocity;
            return true;
        }

        public bool SuspendLaunch()
        {
            if (!IsLaunched || body == null) return false;
            if (launchSuspended) return true;
            // Held from where it is: a step already advanced in this fixed step does not move it, so it is taken back.
            if (launchGravity <= 0f) launchVertical = body.linearVelocity.y;
            else launchVertical = ArcStartSpeed();
            arcSteppedAt = double.NegativeInfinity;
            TakeGravity();
            launchSuspended = true;
            body.linearVelocity = Vector2.zero;
            return true;
        }

        public void ResumeLaunch()
        {
            if (!launchSuspended) return;
            launchSuspended = false;
            if (launchGravity > 0f || body == null) return;
            ReleaseGravity();
            body.linearVelocity = new Vector2(launchHorizontal, launchVertical);
        }

        // The parabola moves each step at its average velocity over the step, so it follows the curve exactly.
        private Vector2 ArcStepVelocity(float dt) => new Vector2(launchHorizontal, launchVertical - launchGravity * dt * .5f);

        private void TakeGravity()
        {
            if (gravityTaken || body == null) return;
            freeGravityScale = body.gravityScale;
            body.gravityScale = 0f;
            gravityTaken = true;
        }

        private void ReleaseGravity()
        {
            if (!gravityTaken) return;
            gravityTaken = false;
            if (body != null) body.gravityScale = freeGravityScale;
        }

        public bool BeginHeld()
        {
            if (!CanApplyForcedMovement() || (TryGetComponent<UnitHealth>(out var health) && !health.IsAlive)) return false;
            CancelForcedMovement();
            Stop();
            held = true;
            freeBodyType = body.bodyType;
            body.linearVelocity = Vector2.zero;
            body.bodyType = RigidbodyType2D.Kinematic;
            return true;
        }

        public void SetHeldPosition(Vector2 position)
        {
            if (!held) return;
            body.position = position;
            body.linearVelocity = Vector2.zero;
        }

        public void EndHeld()
        {
            if (!held) return;
            held = false;
            if (body == null) return;
            body.bodyType = freeBodyType;
            body.linearVelocity = Vector2.zero;
        }

        public void ApplyForcedMovement(Vector2 velocity, float duration)
        {
            if (!IsFinite(velocity.x) || !IsFinite(velocity.y) || !IsFinite(duration) || duration <= 0f)
                throw new System.ArgumentOutOfRangeException(nameof(duration));
            if (!CanApplyForcedMovement()) return;
            EndLaunch();
            knockbackActive = false;
            hasDestination = false;
            forcedRemaining = duration;
            forcedHorizontal = velocity.x;
            body.linearVelocity = velocity;
        }

        public void ApplyKnockback(float horizontalSpeed, float deceleration, float controlLockDuration)
        {
            if (!IsFinite(horizontalSpeed) || !IsFinite(deceleration) || deceleration <= 0f ||
                !IsFinite(controlLockDuration) || controlLockDuration < 0f)
                throw new System.ArgumentOutOfRangeException(nameof(deceleration));
            if (ignoreKnockback || !CanApplyForcedMovement()) return;
            EndLaunch();
            hasDestination = false;
            forcedRemaining = controlLockDuration;
            forcedHorizontal = 0f;
            knockbackDeceleration = deceleration;
            knockbackActive = horizontalSpeed != 0f;
            SetHorizontalVelocity(horizontalSpeed); // One initial kick; preserve vertical physics.
        }

        private bool CanApplyForcedMovement()
        {
            if (held || !isActiveAndEnabled || body == null) return false;
            return !TryGetComponent<Unit>(out var unit) ||
                (unit.isActiveAndEnabled && unit.Definition != null && unit.Definition.AllowForcedMovement);
        }

        public void CancelForcedMovement()
        {
            if (IsForcedMoving && body != null) body.linearVelocity = Vector2.zero;
            EndLaunch();
            forcedRemaining = 0f;
            knockbackActive = false;
            forcedHorizontal = 0f;
        }

        public Vector2 Position => body == null ? (Vector2)transform.position : body.position;
        public Vector2 Velocity => body == null ? Vector2.zero : body.linearVelocity;
        public bool IsGrounded
        {
            get
            {
                if (body == null || Velocity.y > .2f) return false;
                int count = bodyCollider.Cast(Vector2.down, environmentFilter, hits, .08f);
                for (int i = 0; i < count; i++) if (hits[i].normal.y > .65f) return true;
                return false;
            }
        }
        public bool IsBlocked { get; private set; }
        public bool HasArrived => hasDestination && Mathf.Abs(targetX - Position.x) <= arrivalTolerance;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            if (bodyCollider == null) bodyCollider = GetComponent<Collider2D>();
            if (bodyCollider == null || bodyCollider.isTrigger || bodyCollider.attachedRigidbody != body)
            {
                Debug.LogError("Ground movement needs a non-trigger Collider2D attached to its Rigidbody2D.", this);
                enabled = false;
                return;
            }
            if (!IsFinite(arrivalTolerance) || arrivalTolerance <= 0f ||
                !IsFinite(groundProbeDistance) || groundProbeDistance <= GroundProbeHeight)
            {
                Debug.LogError("Ground movement needs a positive arrival tolerance and a ground probe distance greater than 0.1.", this);
                enabled = false;
                return;
            }
            environmentFilter = new ContactFilter2D { useLayerMask = true, layerMask = environmentMask, useTriggers = false };
        }

        public void MoveTo(float destinationX, float moveSpeed)
        {
            if (!IsFinite(destinationX)) throw new System.ArgumentOutOfRangeException(nameof(destinationX));
            if (!IsFinite(moveSpeed) || moveSpeed <= 0f) throw new System.ArgumentOutOfRangeException(nameof(moveSpeed));
            if (!isActiveAndEnabled) return;
            targetX = destinationX;
            speed = moveSpeed;
            IsBlocked = false;
            hasDestination = true;
        }

        public void Stop()
        {
            hasDestination = false;
            IsBlocked = false;
            if (!IsForcedMoving) SetHorizontalVelocity(0f);
        }

        private void FixedUpdate()
        {
            if (held)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }
            if (IsLaunched)
            {
                StepLaunch();
                return;
            }
            if (IsForcedMoving)
            {
                // Vertical motion always belongs to gravity/collisions. Knockback decays the actual
                // horizontal velocity, so a collision's stop is never overwritten by the original kick.
                forcedRemaining = Mathf.Max(0f, forcedRemaining - Time.fixedDeltaTime);
                if (knockbackActive)
                {
                    float horizontal = Mathf.MoveTowards(Velocity.x, 0f, knockbackDeceleration * Time.fixedDeltaTime);
                    if (horizontal != 0f && IsWallBlocked(Mathf.Sign(horizontal), Mathf.Abs(horizontal) * Time.fixedDeltaTime))
                        horizontal = 0f;
                    SetHorizontalVelocity(horizontal);
                    knockbackActive = horizontal != 0f;
                }
                else SetHorizontalVelocity(forcedHorizontal);
                return;
            }
            if (!hasDestination || HasArrived)
            {
                SetHorizontalVelocity(0f);
                return;
            }

            float remaining = targetX - body.position.x;
            float direction = Mathf.Sign(remaining);
            float step = Mathf.Min(speed * Time.fixedDeltaTime, Mathf.Abs(remaining));
            IsBlocked = IsPathBlocked(direction, step);
            SetHorizontalVelocity(IsBlocked ? 0f : direction * step / Time.fixedDeltaTime);
        }

        private void StepLaunch()
        {
            float dt = Time.fixedDeltaTime;
            // Suspended: still, with its time left kept.
            if (launchSuspended) { body.linearVelocity = Vector2.zero; return; }
            bool arc = launchGravity > 0f;
            var velocity = arc ? ArcStepVelocity(dt) : new Vector2(launchHorizontal, body.linearVelocity.y);
            if (LaunchSweep.Check(bodyCollider, velocity, dt, environmentMask, UnitMask, sweepHits, sweepOverlaps,
                out var impact, out var landed))
            {
                var handler = onImpact;
                EndLaunch();
                body.linearVelocity = Vector2.zero;
                handler?.Invoke(impact);
                return;
            }
            launchRemaining = Mathf.Max(0f, launchRemaining - dt);
            if (landed || !IsLaunched)
            {
                EndLaunch();
                SetHorizontalVelocity(0f);
                return;
            }
            if (arc) { launchVertical -= launchGravity * dt; arcSteppedAt = Time.fixedTimeAsDouble; }
            body.linearVelocity = velocity;
        }

        private void EndLaunch()
        {
            launchRemaining = 0f;
            onImpact = null;
            launchGravity = 0f;
            launchSuspended = false;
            ReleaseGravity();
        }

        private bool IsWallBlocked(float direction, float step)
        {
            int count = bodyCollider.Cast(new Vector2(direction, 0f), environmentFilter, hits, step + Skin);
            for (int i = 0; i < count; i++)
                if (hits[i].normal.x * direction < -0.5f) return true;
            return false;
        }

        private bool IsPathBlocked(float direction, float step)
        {
            if (IsWallBlocked(direction, step)) return true;
            if (!stopAtLedges) return false;

            // Report unsafe steps; the caller decides whether to wait, turn, or choose another destination.
            Bounds bounds = bodyCollider.bounds;
            var foot = new Vector2(bounds.center.x + direction * (bounds.extents.x + step + Skin), bounds.min.y + GroundProbeHeight);
            int count = Physics2D.Raycast(foot, Vector2.down, environmentFilter, hits, groundProbeDistance);
            for (int i = 0; i < count; i++)
                if (hits[i].normal.y > 0.65f) return false;
            return true;
        }

        private void SetHorizontalVelocity(float horizontal)
        {
            if (body != null) body.linearVelocity = new Vector2(horizontal, body.linearVelocity.y);
        }

        private void OnDisable() { EndHeld(); CancelForcedMovement(); Stop(); }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
