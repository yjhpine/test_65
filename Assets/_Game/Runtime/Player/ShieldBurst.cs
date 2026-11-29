using System;
using System.Collections.Generic;
using ActionPlatformer.Units;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // The shield's explosion: a launching blow outward from the player.
    public static class ShieldBurst
    {
        // Damages and launches monsters within the radius that have a solid sight line; returns how many were hit.
        public static int Execute(Unit owner, Vector2 center, float facing, ShieldTuning tuning,
            List<Collider2D> overlaps, List<RaycastHit2D> rays, Action<PlayerHitPresentation> present)
        {
            // Kept apart from attack versions so the hit effects treat each burst as its own swing.
            uint version = 0x80000000u | ((owner as PlayerUnit)?.Shield?.BurstVersion ?? 0u);
            return PlayerLaunchStrike.Execute(owner, center, tuning.BurstRadius, tuning.BurstDamage, tuning.TargetMask,
                tuning.ObstacleMask, direction => new Vector2(direction.x * tuning.LaunchSpeed,
                    Mathf.Max(direction.y * tuning.LaunchSpeed, tuning.LaunchLift)),
                tuning.LaunchMaxDuration, version, facing, overlaps, rays, present);
        }
    }
}
