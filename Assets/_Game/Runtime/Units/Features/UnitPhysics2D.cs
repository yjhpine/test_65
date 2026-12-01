using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // How a sight line treats one-way platforms (colliders driven by an enabled PlatformEffector2D).
    public enum SightRule { IgnoreOneWay, BlockedByOneWay }

    public static class UnitPhysics2D
    {
        public static ContactFilter2D Filter(int mask) => new ContactFilter2D
            { useLayerMask = true, layerMask = mask, useTriggers = false };

        public static bool IsAvailable(UnitHealth target) => target != null && target.IsAlive &&
            target.isActiveAndEnabled && target.Owner != null && target.Owner.isActiveAndEnabled;

        public static Collider2D Body(UnitHealth target)
        {
            if (target == null) return null;
            var collider = target.GetComponent<Collider2D>();
            return collider != null && collider.enabled && !collider.isTrigger ? collider : null;
        }

        public static bool HasSight(Vector2 from, Vector2 to, int mask, List<RaycastHit2D> hits) =>
            Physics2D.Linecast(from, to, Filter(mask), hits) == 0;

        // A collider driven by an enabled PlatformEffector2D (a one-way platform) is not solid.
        public static bool IsSolid(Collider2D collider) => collider != null &&
            !(collider.usedByEffector && collider.TryGetComponent<PlatformEffector2D>(out var effector) && effector.enabled);

        // Sight that only solid colliders block; one-way platforms are seen through.
        public static bool HasSolidSight(Vector2 from, Vector2 to, int mask, List<RaycastHit2D> hits)
        {
            Physics2D.Linecast(from, to, Filter(mask), hits);
            foreach (var hit in hits) if (IsSolid(hit.collider)) return false;
            return true;
        }

        // HasSolidSight for IgnoreOneWay, HasSight (one-way platforms block) for BlockedByOneWay.
        public static bool HasSight(Vector2 from, Vector2 to, int mask, List<RaycastHit2D> hits, SightRule rule) =>
            rule == SightRule.IgnoreOneWay ? HasSolidSight(from, to, mask, hits) : HasSight(from, to, mask, hits);

        // The nearest solid hit distance, or max when no hit is solid.
        public static float FirstSolidDistance(List<RaycastHit2D> hits, float max)
        {
            float nearest = max;
            foreach (var hit in hits) if (IsSolid(hit.collider)) nearest = Mathf.Min(nearest, hit.distance);
            return nearest;
        }

        // The point is in front of the camera and inside its viewport (edges included). view must not be null.
        public static bool IsInViewport(Camera view, Vector2 point)
        {
            Vector3 viewport = view.WorldToViewportPoint(point);
            return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
        }

        // True when the target reports no view (or there is no target); otherwise whether the point is on its screen.
        public static bool TargetSeesPoint(UnitHealth target, Vector2 point)
        {
            if (target == null || !target.TryGetComponent<IUnitViewSource>(out var source) || source.View == null) return true;
            return IsInViewport(source.View, point);
        }

        public static Vector2 BodyCenter(UnitHealth target, Vector2 fallback)
        {
            var body = Body(target);
            return body == null ? fallback : (Vector2)body.bounds.center;
        }

        public static bool IsHittable(UnitHealth target, UnitKind kind) =>
            IsAvailable(target) && target.CanReceiveDamage && target.Owner.Kind == kind;
    }
}
