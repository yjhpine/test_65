using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // When a target joins the attack's struck set: on any processed contact (an invulnerable contact uses up the hit),
    // or only when damage was really dealt (contact while invulnerable leaves the hit for later).
    public enum StruckRule { OnContact, OnRealHit }

    // The presentation direction handed to ApplyDirectedDamage: toward the target's body center, or toward the center of
    // the collider the attack overlapped (which can be another collider of the same unit, such as the player's foot box).
    public enum HitDirection { FromOriginToBody, FromOriginToOverlap }

    // Deals one attack's damage to the Player-kind units in an overlap result the caller filled.
    public sealed class PlayerHitter
    {
        private readonly int obstacleMask;
        private readonly List<RaycastHit2D> rays = new List<RaycastHit2D>(16);
        // Units already handled in the current call: a unit with several colliders counts once per call.
        private readonly HashSet<UnitHealth> handled = new HashSet<UnitHealth>();

        public PlayerHitter(int obstacleMask) { this.obstacleMask = obstacleMask; }

        // For each overlapped collider's unit: skipped unless it is a hittable Player not in struck (struck may be null),
        // and, when requireSight, unless origin sees the body's closest point. The body is needed only for sight or a
        // body direction. Returns the number of units processed (damage applied, whatever its result).
        public int Damage(List<Collider2D> overlaps, int amount, Vector2 origin, ISet<UnitHealth> struck,
            StruckRule rule, HitDirection direction, bool requireSight, SightRule sight, bool light = false)
        {
            int count = 0;
            handled.Clear();
            foreach (var collider in overlaps)
            {
                var target = collider.GetComponentInParent<UnitHealth>();
                if (!UnitPhysics2D.IsHittable(target, UnitKind.Player) || (struck != null && struck.Contains(target)) || !handled.Add(target)) continue;
                Collider2D body = null;
                if (requireSight || direction == HitDirection.FromOriginToBody)
                {
                    body = UnitPhysics2D.Body(target);
                    if (body == null || (requireSight && !UnitPhysics2D.HasSight(origin, body.ClosestPoint(origin), obstacleMask, rays, sight))) continue;
                }
                if (rule == StruckRule.OnContact) struck?.Add(target);
                Vector2 toward = (Vector2)(direction == HitDirection.FromOriginToBody ? body.bounds.center : collider.bounds.center) - origin;
                if (target.ApplyDirectedDamage(amount, toward, light) > 0 && rule == StruckRule.OnRealHit) struck?.Add(target);
                count++;
            }
            return count;
        }
    }
}
