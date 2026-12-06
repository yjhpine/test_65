using UnityEngine;

namespace ActionPlatformer.Player
{
    public interface ICharacterMotionState
    {
        Vector2 Velocity { get; }
        bool IsGrounded { get; }
    }

    public sealed class CharacterMotor2D : ICharacterMotionState
    {
        // Only a flat floor under the feet counts: a rounded capsule resting on a corner is not support, so the body falls off at once.
        private const float MinGroundNormalY = 0.9f;
        private const float OneWayTopTolerance = 0.05f;
        // Feet sunk deeper than this into a one-way platform are not "on" it: the body drops through instead of being pushed up.
        private const float SinkTolerance = 0.15f;
        private readonly PlayerTuning tuning;
        private readonly Rigidbody2D body;
        private readonly Collider2D bodyCollider;
        private readonly ContactFilter2D groundFilter;
        private readonly RaycastHit2D[] groundHits = new RaycastHit2D[8];
        private readonly RaycastHit2D[] probeHits = new RaycastHit2D[4];
        private readonly Collider2D[] attached = new Collider2D[8];
        private readonly Collider2D[] overlaps = new Collider2D[8];
        private readonly System.Collections.Generic.List<Collider2D> droppedThrough = new System.Collections.Generic.List<Collider2D>();
        private RigidbodyType2D savedBodyType;
        private bool savedSimulated;
        public bool IsTransferring { get; private set; }
        public bool IsHeld { get; private set; }

        public Vector2 Velocity => body.linearVelocity;
        public Vector2 Position => body.position;
        public bool IsGrounded { get; private set; }
        // The collider stood on, while grounded.
        public Collider2D Ground => IsGrounded ? groundCollider : null;
        private Collider2D groundCollider;

        public CharacterMotor2D(Rigidbody2D body, Collider2D bodyCollider, PlayerTuning tuning, LayerMask groundMask)
        {
            if (body == null) throw new System.ArgumentNullException(nameof(body));
            if (bodyCollider == null) throw new System.ArgumentNullException(nameof(bodyCollider));
            if (tuning == null) throw new System.ArgumentNullException(nameof(tuning));
            if (bodyCollider.attachedRigidbody != body)
                throw new System.ArgumentException("The collider must belong to the supplied Rigidbody2D.", nameof(bodyCollider));
            this.body = body;
            this.bodyCollider = bodyCollider;
            this.tuning = tuning;
            groundFilter = new ContactFilter2D { useLayerMask = true, layerMask = groundMask, useTriggers = false };
        }

        public void RefreshContacts()
        {
            IsGrounded = false;
            ReleaseDroppedPlatforms();
            DropThroughSunkPlatforms();
            if (Velocity.y > 0.2f) return;
            // The whole body casts, so a flat foot collider (if present) is what meets the floor.
            int count = body.Cast(Vector2.down, groundFilter, groundHits, 0.075f);
            float footY = FootY();
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.normal.y <= MinGroundNormalY) continue;
                // A one-way platform only supports feet that are on top of it; feet sunk into it (mid-jump) are not standing.
                if (hit.collider.usedByEffector && footY < hit.collider.bounds.max.y - OneWayTopTolerance) continue;
                IsGrounded = true;
                groundCollider = hit.collider;
                break;
            }
        }

        // Jump (2026-12-02, GLITCH 점프 조작 기준; values solved in PlayerTuning.Jump). A held jump rises at RiseGravity, at
        // half of it once its speed is down to the band's entry speed (its top ApexBand), and falls back through that band at
        // half FallGravity while still held. Letting go while rising keeps the speed and slows it at ReleaseGravity; letting
        // go past the top falls at FallGravity. Rising that is not a jump (a launch, a knockback lift) rises at RiseGravity
        // whatever the button does.
        private enum JumpPhase { None, HeldRise, ReleasedRise, HeldFall }
        private JumpPhase jumpPhase;
        private float apexY;
        // Speed still to lose to reach the end of the last step: the body moves at each step's mean vertical speed, so
        // its position at every step matches the continuous arc (a plain step lost about 0.23 of a 4-unit jump).
        private float pendingDrop;

        public void Jump() => Jump(Velocity.x);

        // A jump that also sets the sideways speed (a wall jump's kick).
        public void Jump(float horizontalVelocity) => Jump(new Vector2(horizontalVelocity, tuning.JumpSpeed));

        // A jump at a given velocity (a wall jump toward the cursor, 2026-12-03): rising, it is a held jump (letting go
        // cuts it like any jump); level or downward, a plain fall from that speed.
        public void Jump(Vector2 velocity)
        {
            body.linearVelocity = velocity;
            IsGrounded = false;
            jumpPhase = velocity.y > 0f ? JumpPhase.HeldRise : JumpPhase.None;
            pendingDrop = 0f;
        }

        public void CutJump()
        {
            if (jumpPhase == JumpPhase.HeldRise) jumpPhase = JumpPhase.ReleasedRise;
            else if (jumpPhase == JumpPhase.HeldFall) jumpPhase = JumpPhase.None;
        }

        // Any velocity set from outside starts a plain (non-jump) motion from that exact speed. It ends a ride too.
        private void EndJump()
        {
            jumpPhase = JumpPhase.None;
            pendingDrop = 0f;
            IsCarried = false;
        }

        // Riding an enemy's parabola (2026-12-06 강타 공중전): its velocity at the start of this physics step and its
        // gravity, up and down alike, with no jump phases; she keeps her sideways speed (no air braking), and the stick does
        // not move her (12-06, user: 공중에서 대상 글리치 후 따라갈 때 이동 막자).
        // The ride counts as this step's motion (she moves at the step's mean speed now), so call it in place of a
        // Simulate for this step. Landing, a jump, any velocity or position set from outside, a hover, a hang, a push
        // (SimulateRecoil) and EndCarry end it.
        public bool IsCarried { get; private set; }
        private float carryGravity;

        public void BeginCarry(Vector2 velocity, float gravity)
        {
            if (!(gravity > 0f) || float.IsInfinity(gravity) || !float.IsFinite(velocity.x) || !float.IsFinite(velocity.y)) return;
            EndJump();
            IsGrounded = false;
            float half = gravity * Time.fixedDeltaTime * .5f;
            body.linearVelocity = new Vector2(velocity.x, velocity.y - half);
            pendingDrop = half;
            carryGravity = gravity;
            IsCarried = true;
        }

        public void EndCarry() => IsCarried = false;

        public void Simulate(float horizontal, bool jumpHeld, float deltaTime)
        {
            if (IsHeld) return;
            float speed = IsCarried ? Velocity.x
                : MovementMath.HorizontalSpeed(Velocity.x, horizontal, IsGrounded, tuning, deltaTime);
            Step(speed, jumpHeld, deltaTime);
        }

        // Attack recoil: the given horizontal speed replaces locomotion for this step; gravity and grounding are unchanged.
        public void SimulateRecoil(float horizontalVelocity, bool jumpHeld, float deltaTime)
        {
            if (IsHeld) return;
            IsCarried = false;
            Step(horizontalVelocity, jumpHeld, deltaTime);
        }

        private void Step(float horizontalVelocity, bool jumpHeld, float deltaTime)
        {
            var velocity = new Vector2(horizontalVelocity, -2f);
            if (IsGrounded) EndJump();
            else
            {
                float speed = Velocity.y - pendingDrop;
                float half = (IsCarried ? carryGravity : Gravity(speed, jumpHeld)) * deltaTime * 0.5f;
                velocity.y = speed - half;
                pendingDrop = half;
                // A ride keeps the enemy's arc exactly, with no fall-speed cap.
                if (!IsCarried && velocity.y < -tuning.MaxFallSpeed) { velocity.y = -tuning.MaxFallSpeed; pendingDrop = 0f; }
            }
            body.linearVelocity = velocity;
        }

        // speed: the vertical speed at the start of this step.
        private float Gravity(float speed, bool jumpHeld)
        {
            var arc = tuning.Jump;
            if (!jumpHeld) CutJump();
            if (jumpPhase == JumpPhase.HeldRise && speed <= 0f)
            {
                jumpPhase = JumpPhase.HeldFall;
                apexY = body.position.y;
            }
            if (jumpPhase == JumpPhase.ReleasedRise && speed <= 0f) jumpPhase = JumpPhase.None;
            switch (jumpPhase)
            {
                case JumpPhase.HeldRise:
                    return speed <= arc.BandEntrySpeed ? arc.RiseGravity * arc.ApexGravityScale : arc.RiseGravity;
                case JumpPhase.ReleasedRise:
                    return arc.ReleaseGravity;
                case JumpPhase.HeldFall:
                    return apexY - body.position.y < arc.ApexBand ? arc.FallGravity * arc.ApexGravityScale : arc.FallGravity;
                default:
                    return speed > 0f ? arc.RiseGravity : arc.FallGravity;
            }
        }

        // Whether floor stays under the body a little past its center after moving `distance` along `direction`.
        public bool HasGroundAhead(float direction, float distance)
        {
            var bounds = bodyCollider.bounds;
            var origin = new Vector2(bounds.center.x + Mathf.Sign(direction) * (Mathf.Abs(distance) + .1f), bounds.min.y + .1f);
            int count = Physics2D.Raycast(origin, Vector2.down, groundFilter, probeHits, .25f);
            for (int i = 0; i < count; i++)
                if (probeHits[i].normal.y > .65f) return true;
            return false;
        }

        // Overlapping a one-way platform with feet well below its top: ignore it so the body falls through at once.
        private void DropThroughSunkPlatforms()
        {
            if (Velocity.y > 0.2f) return;
            int count = body.Overlap(groundFilter, overlaps);
            float footY = FootY();
            for (int i = 0; i < count; i++)
            {
                var platform = overlaps[i];
                if (!platform.usedByEffector || droppedThrough.Contains(platform)) continue;
                if (platform.bounds.max.y - footY <= SinkTolerance) continue;
                SetIgnored(platform, true);
                droppedThrough.Add(platform);
            }
        }

        // Collision returns once the body has fully left the platform (fell below it or was lifted above it).
        private void ReleaseDroppedPlatforms()
        {
            for (int i = droppedThrough.Count - 1; i >= 0; i--)
            {
                var platform = droppedThrough[i];
                if (platform == null) { droppedThrough.RemoveAt(i); continue; }
                if (OverlapsBody(platform)) continue;
                SetIgnored(platform, false);
                droppedThrough.RemoveAt(i);
            }
        }

        private bool OverlapsBody(Collider2D platform)
        {
            int count = body.GetAttachedColliders(attached);
            for (int i = 0; i < count; i++)
                if (attached[i].bounds.Intersects(platform.bounds)) return true;
            return false;
        }

        private void SetIgnored(Collider2D platform, bool ignored)
        {
            int count = body.GetAttachedColliders(attached);
            for (int i = 0; i < count; i++) Physics2D.IgnoreCollision(attached[i], platform, ignored);
        }

        public void ClearDroppedPlatforms()
        {
            for (int i = droppedThrough.Count - 1; i >= 0; i--)
                if (droppedThrough[i] != null) SetIgnored(droppedThrough[i], false);
            droppedThrough.Clear();
        }

        // The lowest point of the whole body (feet included), for placing her on a surface.
        public float LowestY => FootY();

        // Lowest point of the whole body, so a thin foot collider counts as the feet.
        private float FootY()
        {
            int count = body.GetAttachedColliders(attached);
            float lowest = bodyCollider.bounds.min.y;
            for (int i = 0; i < count; i++)
                if (!attached[i].isTrigger) lowest = Mathf.Min(lowest, attached[i].bounds.min.y);
            return lowest;
        }

        public void Teleport(Vector2 position)
        {
            Relocate(position, Vector2.zero);
        }

        public void Relocate(Vector2 position, Vector2 velocity)
        {
            ClearDroppedPlatforms();
            body.position = position;
            // Unsimulated bodies do not publish their physics pose to the Transform/camera.
            if (IsTransferring) body.transform.position = new Vector3(position.x, position.y, body.transform.position.z);
            body.linearVelocity = velocity;
            IsGrounded = false;
            EndJump();
        }

        // Moves a held body to position through the coming physics step (MovePosition), so the drawn body glides there
        // between steps as a velocity move does instead of jumping (12-03, user: 벽 내려가기가 끊기는 기분). Position and
        // colliders change during the step, not now; a Relocate before the step cancels it.
        public void Glide(Vector2 position)
        {
            if (!IsHeld || !body.simulated) { Relocate(position, Vector2.zero); return; }
            ClearDroppedPlatforms();
            body.MovePosition(position);
        }

        public void StopHorizontal()
        {
            body.linearVelocity = new Vector2(0f, Velocity.y);
        }

        public void SetVerticalVelocity(float velocity)
        {
            body.linearVelocity = new Vector2(Velocity.x, velocity);
            IsGrounded = false;
            EndJump();
        }

        public void Hover()
        {
            body.linearVelocity = Vector2.zero;
            IsGrounded = false;
            EndJump();
        }

        // Sweep the entire body through this step so a fast descent cannot skip a thin platform.
        public bool SimulateSlam(float speed, float deltaTime, out Vector2 impact)
        {
            impact = default;
            if (IsHeld) return false;
            float travel = speed * deltaTime;
            int count = body.Cast(Vector2.down, groundFilter, groundHits, travel + 0.02f);
            int nearest = -1;
            for (int i = 0; i < count; i++)
                if (groundHits[i].normal.y > 0.65f &&
                    (nearest < 0 || groundHits[i].distance < groundHits[nearest].distance)) nearest = i;
            if (nearest >= 0)
            {
                var floor = groundHits[nearest];
                Relocate(Position + Vector2.down * Mathf.Max(0f, floor.distance - 0.01f), Vector2.zero);
                IsGrounded = true;
                groundCollider = floor.collider;
                impact = floor.point;
                return true;
            }
            body.linearVelocity = Vector2.down * speed;
            IsGrounded = false;
            EndJump();
            return false;
        }

        public void StopSlam()
        {
            body.linearVelocity = Vector2.zero;
            EndJump();
            RefreshContacts();
        }

        public void Hold()
        {
            if (IsHeld) return;
            savedBodyType = body.bodyType;
            body.linearVelocity = Vector2.zero;
            body.bodyType = RigidbodyType2D.Kinematic;
            IsHeld = true;
            IsGrounded = false;
            EndJump();
        }

        public void BeginTransfer()
        {
            if (IsTransferring) return;
            Hold();
            savedSimulated = body.simulated;
            body.simulated = false;
            IsTransferring = true;
        }

        public void EndTransfer()
        {
            if (!IsTransferring) return;
            Vector2 position = body.position;
            body.simulated = savedSimulated;
            IsTransferring = false;
            Release();
            body.position = position;
            body.transform.position = new Vector3(position.x, position.y, body.transform.position.z);
            Physics2D.SyncTransforms();
            RefreshContacts();
        }

        public void Release()
        {
            if (!IsHeld) return;
            body.bodyType = savedBodyType;
            body.linearVelocity = Vector2.zero;
            IsHeld = false;
            IsGrounded = false;
            EndJump();
        }
    }
}
