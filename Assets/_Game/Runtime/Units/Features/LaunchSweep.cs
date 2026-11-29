using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // What a launched body meets during its next physics step. Each axis is cast on its own, so a body resting on a
    // floor is never read as hitting a wall. One-way platforms count only as a ceiling (their underside).
    public static class LaunchSweep
    {
        private const float Skin = .05f;

        public static bool Check(Collider2D body, Vector2 velocity, float deltaTime, int environmentMask, int unitMask,
            List<RaycastHit2D> hits, List<Collider2D> overlaps, out LaunchImpact impact, out bool landed)
        {
            impact = default;
            landed = false;
            var environment = UnitPhysics2D.Filter(environmentMask);
            Vector2 travel = velocity * deltaTime;
            if (velocity.x != 0f)
            {
                var direction = new Vector2(Mathf.Sign(velocity.x), 0f);
                body.Cast(direction, environment, hits, Mathf.Abs(travel.x) + Skin);
                foreach (var hit in hits)
                    if (UnitPhysics2D.IsSolid(hit.collider) && hit.normal.x * direction.x <= -.7f)
                    {
                        impact = new LaunchImpact(LaunchImpactKind.Wall, hit.point, null);
                        return true;
                    }
            }
            if (velocity.y > 0f)
            {
                body.Cast(Vector2.up, environment, hits, travel.y + Skin);
                foreach (var hit in hits)
                    // A one-way platform is a ceiling only from below. A body already inside it from the side can report the
                    // same downward normal (the shortest way out), so the head must still be under the platform.
                    if (hit.normal.y <= -.7f && (UnitPhysics2D.IsSolid(hit.collider) || body.bounds.max.y <= hit.collider.bounds.min.y + Skin))
                    {
                        impact = new LaunchImpact(LaunchImpactKind.Ceiling, hit.point, null);
                        return true;
                    }
            }
            else
            {
                body.Cast(Vector2.down, environment, hits, -travel.y + Skin);
                foreach (var hit in hits)
                    if (hit.normal.y >= .65f && (UnitPhysics2D.IsSolid(hit.collider) || body.bounds.min.y >= hit.collider.bounds.max.y - Skin))
                    { landed = true; break; }
            }

            Bounds bounds = body.bounds;
            Physics2D.OverlapBox((Vector2)bounds.center + travel, bounds.size, 0f, UnitPhysics2D.Filter(unitMask), overlaps);
            foreach (var other in overlaps)
            {
                var health = other.GetComponentInParent<UnitHealth>();
                if (health == null || health.gameObject == body.attachedRigidbody.gameObject) continue;
                if (!UnitPhysics2D.IsAvailable(health) || health.Owner.Kind != UnitKind.Monster || UnitPhysics2D.Body(health) != other) continue;
                impact = new LaunchImpact(LaunchImpactKind.Unit, other.ClosestPoint(bounds.center), health);
                return true;
            }
            return false;
        }
    }
}
