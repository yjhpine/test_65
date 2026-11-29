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
        bool IsLaunched { get; }
    }
}
