using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // 2026-12-06 강타 공중전: a body flying a parabola (a strong strike's launch) leans its picture along its path, at most
    // MaxLean, turned about the body's middle. The physics root never turns; only the unit's own Visual child does, after
    // the other scripts have placed it this frame. What they write is kept: each frame the lean is taken off the picture
    // only where it is still as this left it (the hit shudder and the drone's hit lean write their own place), then put on
    // again. Straight launches stay upright, and the picture is upright again the frame the flight ends.
    [DisallowMultipleComponent, DefaultExecutionOrder(1000)]
    public sealed class LaunchTilt : MonoBehaviour
    {
        public const float MaxLean = 35f;
        [SerializeField] private Transform visual;
        [SerializeField] private Collider2D body;
        private ILaunchable flight;
        private bool placed;
        private Vector3 basePosition, placedPosition;
        private Quaternion baseRotation, placedRotation;

        // Degrees to turn the picture for a body moving at this velocity: its climb or fall against the ground, mirrored
        // when it flies left, held to ±MaxLean.
        public static float LeanFor(Vector2 velocity)
        {
            if (velocity.sqrMagnitude < 1e-6f) return 0f;
            float climb = Mathf.Atan2(velocity.y, Mathf.Abs(velocity.x)) * Mathf.Rad2Deg;
            return Mathf.Clamp(climb, -MaxLean, MaxLean) * (velocity.x < 0f ? -1f : 1f);
        }

        private void Awake()
        {
            flight = GetComponent<ILaunchable>();
            if (visual == null) visual = transform.Find("Visual");
            if (body == null)
                foreach (var candidate in GetComponents<Collider2D>())
                    if (!candidate.isTrigger) { body = candidate; break; }
        }

        private void OnDisable() { if (visual != null) TakeBack(); }

        private void LateUpdate()
        {
            if (visual == null) return;
            TakeBack();
            if (flight == null || !flight.IsLaunched || flight.LaunchGravity <= 0f) return;
            float lean = LeanFor(flight.LaunchVelocity);
            if (Mathf.Abs(lean) < 1e-3f) return;
            basePosition = visual.localPosition;
            baseRotation = visual.localRotation;
            // The body's middle in the root's space (the root is never turned), the picture turned about it.
            Vector3 pivot = body != null ? (Vector3)body.offset : basePosition;
            var turn = Quaternion.Euler(0f, 0f, lean);
            Vector3 position = pivot + turn * (basePosition - pivot);
            position.z = basePosition.z;
            visual.localPosition = placedPosition = position;
            visual.localRotation = placedRotation = turn * baseRotation;
            placed = true;
        }

        // Takes the lean off: position and turn each go back to where they were without it, unless another script has
        // written that one since (then what it wrote stays).
        private void TakeBack()
        {
            if (!placed) return;
            placed = false;
            if (visual.localPosition == placedPosition) visual.localPosition = basePosition;
            if (visual.localRotation == placedRotation) visual.localRotation = baseRotation;
        }
    }
}
