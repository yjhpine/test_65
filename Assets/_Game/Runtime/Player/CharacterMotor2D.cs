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

        public void Jump()
        {
            body.linearVelocity = new Vector2(Velocity.x, tuning.JumpSpeed);
            IsGrounded = false;
            jumpTakeoffY = body.position.y;
            jumpRising = true;
            releasePending = false;
        }

        // Letting go of jump cuts the rise. A jump still tops out at MinJumpHeight (12-01, user: 최소 4 최대 6): a release
        // whose cut would stop short of it waits, rising as if held, until a lower speed with the released gravity tops
        // out exactly there.
        public void CutJump()
        {
            if (Velocity.y <= 0f) { EndJumpRise(); return; }
            float cut = Velocity.y * tuning.JumpCutMultiplier;
            if (jumpRising && tuning.MinJumpHeight > 0f && ApexAfter(cut) < tuning.MinJumpHeight)
            {
                releasePending = true;
                TrimToMinimum();
                return;
            }
            SetRise(cut);
        }

        // Rising with jump let go pulls harder than rising with it held.
        private const float ReleasedRiseGravity = 1.6f;
        private float jumpTakeoffY;
        private bool jumpRising, releasePending;
        private float ApexAfter(float speed) =>
            body.position.y - jumpTakeoffY + speed * speed / (2f * tuning.RiseGravity * ReleasedRiseGravity);

        private bool TrimToMinimum()
        {
            float left = Mathf.Max(0f, tuning.MinJumpHeight - (body.position.y - jumpTakeoffY));
            float speed = Mathf.Sqrt(2f * tuning.RiseGravity * ReleasedRiseGravity * left);
            if (speed > Velocity.y) return false;
            SetRise(speed);
            return true;
        }

        private void SetRise(float speed)
        {
            EndJumpRise();
            body.linearVelocity = new Vector2(Velocity.x, Mathf.Min(Velocity.y, speed));
        }

        private void EndJumpRise() => jumpRising = releasePending = false;

        public void Simulate(float horizontal, bool jumpHeld, float deltaTime)
        {
            if (IsHeld) return;
            Step(MovementMath.HorizontalSpeed(Velocity.x, horizontal, IsGrounded, tuning, deltaTime), jumpHeld, deltaTime);
        }

        // Attack recoil: the given horizontal speed replaces locomotion for this step; gravity and grounding are unchanged.
        public void SimulateRecoil(float horizontalVelocity, bool jumpHeld, float deltaTime)
        {
            if (IsHeld) return;
            Step(horizontalVelocity, jumpHeld, deltaTime);
        }

        private void Step(float horizontalVelocity, bool jumpHeld, float deltaTime)
        {
            if (Velocity.y <= 0f) EndJumpRise();
            // An early release short of the minimum height keeps rising as if held until it can be trimmed.
            else if (releasePending) jumpHeld = !TrimToMinimum();
            Vector2 velocity = new Vector2(horizontalVelocity, Velocity.y);
            float gravity = velocity.y > 0f ? tuning.RiseGravity : tuning.FallGravity;
            if (velocity.y > 0f && !jumpHeld) gravity *= ReleasedRiseGravity;
            velocity.y = IsGrounded ? -2f : Mathf.Max(velocity.y - gravity * deltaTime, -tuning.MaxFallSpeed);
            body.linearVelocity = velocity;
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
            EndJumpRise();
        }

        public void StopHorizontal()
        {
            body.linearVelocity = new Vector2(0f, Velocity.y);
        }

        public void SetVerticalVelocity(float velocity)
        {
            body.linearVelocity = new Vector2(Velocity.x, velocity);
            IsGrounded = false;
            EndJumpRise();
        }

        public void Hover()
        {
            body.linearVelocity = Vector2.zero;
            IsGrounded = false;
            EndJumpRise();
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
            return false;
        }

        public void StopSlam()
        {
            body.linearVelocity = Vector2.zero;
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
            EndJumpRise();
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
        }
    }
}
