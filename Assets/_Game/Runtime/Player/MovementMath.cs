using UnityEngine;

namespace ActionPlatformer.Player
{
    public static class MovementMath
    {
        public static float JumpSpeed(float height, float gravity)
        {
            return Mathf.Sqrt(2f * Mathf.Max(0f, height) * Mathf.Max(0f, gravity));
        }

        // A wall jump toward the cursor (2026-12-03, user: 벽에서 점프 시 마우스 방향으로). awaySide is the side away from
        // the wall (±1). It goes along the aim, but never into the wall (that part is dropped, so aiming into the wall
        // goes along it; straight into it, up), never sideways faster than sideSpeed nor up or down faster than
        // jumpSpeed. The plain kick (away at sideSpeed, up at jumpSpeed) is the one aim that reaches both limits.
        public static Vector2 AimedWallKick(Vector2 aim, float awaySide, float sideSpeed, float jumpSpeed)
        {
            if (aim.x * awaySide < 0f) aim.x = 0f;
            if (aim.sqrMagnitude < 1e-8f) return new Vector2(0f, jumpSpeed);
            aim.Normalize();
            float scale = float.PositiveInfinity;
            if (Mathf.Abs(aim.x) > 1e-6f) scale = Mathf.Min(scale, sideSpeed / Mathf.Abs(aim.x));
            if (Mathf.Abs(aim.y) > 1e-6f) scale = Mathf.Min(scale, jumpSpeed / Mathf.Abs(aim.y));
            return aim * scale;
        }

        public static float HorizontalSpeed(float current, float input, bool grounded,
            PlayerTuning tuning, float deltaTime)
        {
            float target = Mathf.Clamp(input, -1f, 1f) * tuning.RunSpeed;
            float acceleration = grounded
                ? (Mathf.Abs(input) < 0.01f ? tuning.GroundBraking : tuning.GroundAcceleration)
                : (Mathf.Abs(input) < 0.01f ? tuning.AirBraking : tuning.AirAcceleration);

            return Mathf.MoveTowards(current, target, acceleration * deltaTime);
        }
    }

    /// <summary>A press survives render/physics timing differences and is consumed at most once.</summary>
    public sealed class InputBuffer
    {
        private double pressedAt = double.NegativeInfinity;
        public void Push(double now) => pressedAt = now;
        public void Clear() => pressedAt = double.NegativeInfinity;
        public bool IsPending(double now, double window) => now >= pressedAt && now - pressedAt <= window;
        public bool TryConsume(double now, double window)
        {
            bool pending = IsPending(now, window);
            Clear();
            return pending;
        }
    }
}
