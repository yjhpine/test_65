using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // The chase after a strong strike (2026-12-06 강타 공중전 기획서): for a short while Shift goes to the struck enemy
    // without aiming at it, beside it on the side it flies toward, or above or below it with up or down held.
    public sealed class PlayerPursuit
    {
        private readonly float liftOffClearance;
        private UnitHealth target;
        private double until = double.NegativeInfinity;
        private float liftOffY = float.NegativeInfinity;
        // Struck onto a parabola: the chase ends when it lands.
        private bool arcAtHit;
        // Where the cursor was on screen at the hit (none: no cursor then).
        private bool hitAimed;
        private Vector2 hitCursor;
        // The ride (lab.js flightCarry): the enemy whose flight she took on, the side she arrived on and where the cursor
        // was then. It outlasts her air charge's hold; landing, a heavy hit, a lift or slam, a strong strike that lands and
        // any new arrival end it.
        private UnitHealth ridePartner;
        private GlitchDirection rideSide;
        private Vector2 rideCursor;

        public PlayerPursuit(float liftOffClearance) { this.liftOffClearance = Mathf.Max(0f, liftOffClearance); }

        // startY: the struck body's bottom when struck; apex: how far its flight rises (0 when it does not). aimed and
        // screenCursor: the cursor on screen at the hit.
        public void Begin(UnitHealth struck, float startY, float apex, double chaseUntil, bool aimed, Vector2 screenCursor)
        {
            target = struck;
            until = chaseUntil;
            liftOffY = startY + Mathf.Min(liftOffClearance, Mathf.Max(0f, apex) * .5f);
            arcAtHit = OnArc(struck);
            hitAimed = aimed;
            hitCursor = screenCursor;
        }

        public void Clear() => target = null;

        // The struck enemy while it is alive and the window lasts, and, struck onto a parabola, until that lands; null
        // otherwise (12-06 final audit: lab.js 73-76 chases any power-struck enemy for the second, 115 forgets the chase
        // when its arc lands). A straight launch or an enemy that does not move stays the target for the second.
        public UnitHealth Target(double now)
        {
            if (target != null && (now > until || !UnitPhysics2D.IsAvailable(target) || (arcAtHit && !OnArc(target))))
                target = null;
            return target;
        }

        // Alive and flying a parabola (held still by her air charge counts: its flight is kept).
        public static bool OnArc(UnitHealth unit) => unit != null && UnitPhysics2D.IsAvailable(unit) &&
            unit.TryGetComponent<ILaunchable>(out var flight) && flight.IsLaunched && flight.LaunchGravity > 0f;

        // The cursor counts for the chase only once moved more than pixels on screen since the hit (12-06 spec audit,
        // lab.js REAIM_PIXELS): left where it was, the Shift goes ahead of the flight whatever is under it.
        public bool Reaimed(bool aimed, Vector2 screenCursor, float pixels) =>
            hitAimed && aimed && (screenCursor - hitCursor).sqrMagnitude > pixels * pixels;

        // From the floor a Shift waits while she still stands and it rises short of min(clearance, half its rise) off
        // where it was struck, so she does not appear on the floor beside it.
        public bool WaitsForLiftOff(Bounds targetBody, Vector2 targetVelocity, bool playerGrounded) =>
            playerGrounded && targetVelocity.y > 0f && targetBody.min.y < liftOffY;

        // Up or down held: above or below. Otherwise ahead of its flight; barely moving, the side nearer her.
        public static GlitchDirection Side(Vector2 targetVelocity, Vector2 move, Vector2 playerPosition, Vector2 targetCenter)
        {
            if (move.y > .5f) return GlitchDirection.Up;
            if (move.y < -.5f) return GlitchDirection.Down;
            if (Mathf.Abs(targetVelocity.x) >= .1f) return targetVelocity.x > 0f ? GlitchDirection.Right : GlitchDirection.Left;
            return playerPosition.x < targetCenter.x ? GlitchDirection.Left : GlitchDirection.Right;
        }

        public void Rode(UnitHealth partner, GlitchDirection side, Vector2 screenCursor)
        {
            ridePartner = partner;
            rideSide = side;
            rideCursor = screenCursor;
        }

        public UnitHealth RidePartner => ridePartner;

        // Riding beside it (not on top): a strike from there with the cursor kept still sends it straight ahead (the
        // forward return), while it still flies its parabola.
        public bool RidesBeside => ridePartner != null && (rideSide == GlitchDirection.Left || rideSide == GlitchDirection.Right);

        public bool KeptRideAim(Vector2 screenCursor, float pixels) =>
            RidesBeside && (screenCursor - rideCursor).sqrMagnitude <= pixels * pixels;

        public void ForgetRide() => ridePartner = null;
    }
}
