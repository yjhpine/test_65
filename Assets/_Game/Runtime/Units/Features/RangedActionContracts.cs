using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // The barrage, laser and domain enemies (design: Docs/superpowers/specs/2026-11-05-ranged-enemy-family-design.md).
    // Integer values are serialized in assets: never renumber, only append.
    public enum RangedAttack { Straight = 0, Shotgun = 1, Heavy = 2, Mortar = 3, SweepLaser = 4, SelfDomain = 5, FixedDomain = 6,
        // Spec 2026-11-30 ch.3: a shot that only locks teleporting, and a mail stamped where the player is.
        Interference = 7, SpamMail = 8 }
    // Append new phases at the end only.
    public enum RangedPhase { Idle = 0, Preparing = 1, Sweeping = 2, Afterimage = 3, Reacting = 4, Death = 5 }
    public interface IRangedActionState
    {
        RangedPhase Phase { get; }
        float Elapsed { get; }
        float Progress { get; }
        float Facing { get; }
        // Fixed at the telegraph's start: the aim direction and, for the mortar, the ground point under it.
        Vector2 Aim { get; }
        Vector2 LandingPoint { get; }
        // The laser's current angle (degrees, world) and the sweep's start and end.
        float SweepAngle { get; }
        float SweepFrom { get; }
        float SweepTo { get; }
    }
}
