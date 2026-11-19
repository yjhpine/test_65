using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // One enemy family's rules for finding the player. MaxHeight has no unset value: pass float.PositiveInfinity for no limit.
    public struct TargetRules
    {
        // Also require CanReceiveDamage (a burrowed player is passed over).
        public bool RequireDamageable;
        // Largest |dy| between the origin and the body center.
        public float MaxHeight;
        // Find only: when not 0, a candidate on the other side (dx * FacingFilter < 0) is skipped. IsValid ignores it.
        public float FacingFilter;
        // Find only: at an exactly equal squared distance the lower InstanceID wins; otherwise the first found stays.
        public bool TieBreakById;
        public SightRule Sight;
    }

    // Finds and validates a Player-kind target around an origin. Owns its query buffers (one per owner, never shared).
    public sealed class PlayerTargeting
    {
        private readonly int targetMask, obstacleMask;
        private readonly List<Collider2D> overlaps = new List<Collider2D>(32);
        private readonly List<RaycastHit2D> rays = new List<RaycastHit2D>(16);

        public PlayerTargeting(int targetMask, int obstacleMask) { this.targetMask = targetMask; this.obstacleMask = obstacleMask; }

        // An available Player (damageable too, if the rules say so) whose body center is within range and MaxHeight of origin, in sight.
        public bool IsValid(UnitHealth candidate, Vector2 origin, float range, in TargetRules rules)
        {
            if (!UnitPhysics2D.IsAvailable(candidate) || (rules.RequireDamageable && !candidate.CanReceiveDamage) ||
                candidate.Owner.Kind != UnitKind.Player) return false;
            var body = UnitPhysics2D.Body(candidate);
            if (body == null) return false;
            Vector2 delta = (Vector2)body.bounds.center - origin;
            return delta.sqrMagnitude <= range * range && Mathf.Abs(delta.y) <= rules.MaxHeight && HasSight(origin, body.bounds.center, rules.Sight);
        }

        // The nearest valid target in the circle (by body center), or null.
        public UnitHealth Find(Vector2 origin, float range, in TargetRules rules)
        {
            Physics2D.OverlapCircle(origin, range, UnitPhysics2D.Filter(targetMask), overlaps);
            UnitHealth best = null; float bestDistance = float.PositiveInfinity;
            foreach (var collider in overlaps)
            {
                var candidate = collider.GetComponentInParent<UnitHealth>();
                if (!IsValid(candidate, origin, range, rules)) continue;
                Vector2 delta = (Vector2)UnitPhysics2D.Body(candidate).bounds.center - origin;
                // Facing is only an acquisition filter; an acquired target can still be tracked behind.
                if (rules.FacingFilter != 0f && delta.x * rules.FacingFilter < 0f) continue;
                float distance = delta.sqrMagnitude;
                if (distance < bestDistance ||
                    (rules.TieBreakById && distance == bestDistance && best != null && candidate.GetInstanceID() < best.GetInstanceID()))
                { best = candidate; bestDistance = distance; }
            }
            return best;
        }

        public bool HasSight(Vector2 from, Vector2 to, SightRule rule) => UnitPhysics2D.HasSight(from, to, obstacleMask, rays, rule);
    }
}
