using System;
using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    public enum LaunchImpactKind { Wall = 0, Ceiling = 1, Unit = 2 }

    public readonly struct LaunchImpact
    {
        public readonly LaunchImpactKind Kind;
        public readonly Vector2 Point;
        public readonly UnitHealth Other;
        public LaunchImpact(LaunchImpactKind kind, Vector2 point, UnitHealth other) { Kind = kind; Point = point; Other = other; }
    }

    // A launch flies until it strikes a wall, a ceiling or another monster (reported once), lands, or runs out of time.
    // What a strike does is the launcher's rule, not the mover's.
    public interface ILaunchable
    {
        // False when the unit cannot be pushed (AllowForcedMovement off, dead or disabled).
        bool Launch(Vector2 velocity, float maxDuration, Action<LaunchImpact> onImpact);
        // gravity > 0 (2026-12-06 강타 공중전): a parabola under that gravity alone, the unit's own gravity off meanwhile,
        // its horizontal speed fixed. 0 is the plain launch above.
        bool Launch(Vector2 velocity, float maxDuration, Action<LaunchImpact> onImpact, float gravity);
        bool IsLaunched { get; }
        // The flight's velocity now (zero when not launched) and its own gravity (0 when it is not a parabola).
        Vector2 LaunchVelocity { get; }
        float LaunchGravity { get; }
        // Held still in the air with its flight and time left kept; false when not launched. Resume flies on from there.
        bool SuspendLaunch();
        void ResumeLaunch();
    }
}
