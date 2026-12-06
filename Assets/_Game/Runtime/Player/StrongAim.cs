using UnityEngine;

namespace ActionPlatformer.Player
{
    // The pose a strong strike borrows by its aim: its own, the lift's rising cut, or the first air swing's downward cut.
    public enum StrongSwing { Level, Rising, Falling }

    // The strong strike's aim and flight (2026-12-06 강타 공중전 기획서): it aims within a limit of the horizon ahead of
    // her, and a level or upward hit flies a parabola at least so many degrees up.
    public static class StrongAim
    {
        // The aim inside limitDegrees of the horizon on her facing side, or the limit past it. Behind her (or with no aim)
        // the last angle aimed ahead, put on her current side; with none yet, straight ahead.
        public static Vector2 Clamp(Vector2 aim, float facing, float limitDegrees, Vector2 lastValid)
        {
            float side = facing < 0f ? -1f : 1f;
            if (aim.sqrMagnitude < 1e-8f || aim.x * side < 0f)
            {
                if (lastValid.sqrMagnitude < 1e-8f) return new Vector2(side, 0f);
                lastValid.Normalize();
                return new Vector2(side * Mathf.Abs(lastValid.x), lastValid.y);
            }
            float angle = Mathf.Clamp(Mathf.Atan2(aim.y, Mathf.Abs(aim.x)) * Mathf.Rad2Deg, -limitDegrees, limitDegrees) *
                Mathf.Deg2Rad;
            return new Vector2(side * Mathf.Cos(angle), Mathf.Sin(angle));
        }

        // A level or upward hit: the flight at the aimed angle, but no flatter than minDegrees. Down to SwingDegrees below
        // level still counts as level (2026-12-06, user: 25° 아래까지 수평): her middle stands above a ground enemy's, so a
        // cursor on it aims a little down, where lab.js has the two at one height. False further down (the pose's
        // StrongSwing.Falling): that strike keeps the straight launch.
        public static bool TryArc(Vector2 direction, float facing, float speed, float minDegrees, out Vector2 velocity)
        {
            velocity = default;
            float side = facing < 0f ? -1f : 1f;
            if (direction.sqrMagnitude < 1e-8f) direction = new Vector2(side, 0f);
            direction.Normalize();
            float elevation = Mathf.Atan2(direction.y, Mathf.Abs(direction.x)) * Mathf.Rad2Deg;
            if (elevation <= -SwingDegrees + 1e-3f) return false;
            float angle = Mathf.Max(minDegrees, elevation) * Mathf.Deg2Rad;
            velocity = new Vector2(side * speed * Mathf.Cos(angle), speed * Mathf.Sin(angle));
            return true;
        }

        // How far above or below level a strike must aim to borrow another swing's pose (2026-12-06, user: 강타 방향에 따른
        // 애니메이션 전환).
        public const float SwingDegrees = 25f;

        // The pose (and crescent) a strike aimed this way borrows: the lift's rising cut aimed up, the first air swing's
        // downward cut aimed down in the air; otherwise, and aimed down on the ground (no cutting below her feet), its own.
        public static StrongSwing SwingFor(Vector2 direction, bool airborne)
        {
            if (direction.sqrMagnitude < 1e-8f) return StrongSwing.Level;
            float elevation = Mathf.Asin(Mathf.Clamp(direction.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (elevation >= SwingDegrees - 1e-3f) return StrongSwing.Rising;
            if (airborne && elevation <= -SwingDegrees + 1e-3f) return StrongSwing.Falling;
            return StrongSwing.Level;
        }

        // The strike sent straight ahead after riding beside the enemy with the cursor left where it was: across at speed,
        // rising at most `rise` under `gravity`.
        public static Vector2 Return(float facing, float speed, float rise, float gravity) =>
            new Vector2((facing < 0f ? -1f : 1f) * speed, Mathf.Sqrt(2f * Mathf.Max(0f, gravity) * Mathf.Max(0f, rise)));
    }
}
