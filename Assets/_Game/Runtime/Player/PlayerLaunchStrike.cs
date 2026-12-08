using System;
using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // A launching blow shared by the shield burst and the charged strike: damages monsters in the radius that have a solid
    // sight line, launches the survivors, and kills a launched one outright when it strikes another monster.
    public static class PlayerLaunchStrike
    {
        // A reach beside the radius: the inside of an ellipse's sweep in front (the charged strike's crescent, 2026-11-30).
        // Angles are on the ellipse with y up and x toward the facing (0 = ahead, 90 = up); the sweep runs from From down
        // to To round the front.
        public struct CrescentReach
        {
            public Vector2 Center;
            public Vector2 Radii;
            public float From, To;
            public float Facing;
            // A leaning ellipse (the slam's blade, 12-02): every unit above the center moves this far back, away from
            // the facing. 0 = upright.
            public float Lean;

            // A body is inside when its point nearest the ellipse's center is. With a lean, the body's bounds are taken
            // into the upright ellipse's space (each row shifted forward by Lean per unit up): its row nearest the
            // center, then that row's point nearest the center. That point is part of the body, so a hit is never a
            // body outside the blade; with no lean it is the same nearest point as before.
            public bool Contains(Collider2D body)
            {
                if (!(Radii.x > 0f) || !(Radii.y > 0f)) return false;
                float side = Facing < 0f ? -1f : 1f;
                Vector2 offset;
                if (Lean == 0f)
                {
                    offset = body.ClosestPoint(Center) - Center;
                    offset.x *= side;
                }
                else
                {
                    Bounds bounds = body.bounds;
                    float up = Mathf.Clamp(Center.y, bounds.min.y, bounds.max.y) - Center.y;
                    float a = (bounds.min.x - Center.x) * side + up * Lean, b = (bounds.max.x - Center.x) * side + up * Lean;
                    offset = new Vector2(Mathf.Clamp(0f, Mathf.Min(a, b), Mathf.Max(a, b)), up);
                }
                var local = new Vector2(offset.x / Radii.x, offset.y / Radii.y);
                if (local.sqrMagnitude > 1f + 1e-4f) return false;
                if (local.sqrMagnitude < 1e-8f) return true;
                float angle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
                return angle <= From && angle >= To;
            }
        }

        // velocityFor gets the direction from the center to the target (facing when they coincide). Returns how many
        // were hit; struckAlive, when given, receives the hit targets still alive. With a crescent, monsters inside it are
        // struck too, besides those in the radius. gravity > 0 flies them a parabola under it (ILaunchable).
        public static int Execute(Unit owner, Vector2 center, float radius, int damage, int targetMask, int obstacleMask,
            Func<Vector2, Vector2> velocityFor, float maxDuration, uint presentationVersion, float facing,
            List<Collider2D> overlaps, List<RaycastHit2D> rays, Action<PlayerHitPresentation> present,
            List<UnitHealth> struckAlive = null, CrescentReach? crescent = null, float gravity = 0f)
        {
            float gather = crescent.HasValue
                ? Mathf.Max(radius, Vector2.Distance(center, crescent.Value.Center) + Mathf.Max(crescent.Value.Radii.x, crescent.Value.Radii.y))
                : radius;
            Physics2D.OverlapCircle(center, gather, UnitPhysics2D.Filter(targetMask), overlaps);
            struckAlive?.Clear();
            var struck = new HashSet<UnitHealth>();
            int count = 0;
            for (int i = 0; i < overlaps.Count; i++)
            {
                var target = overlaps[i].GetComponentInParent<UnitHealth>();
                if (!UnitPhysics2D.IsHittable(target, UnitKind.Monster) || target.Owner == owner || struck.Contains(target)) continue;
                var body = UnitPhysics2D.Body(target);
                if (body == null) continue;
                Vector2 point = body.ClosestPoint(center);
                // Gathered wider for the crescent: keep only those in the radius (none when it is 0) or inside the crescent.
                bool inRadius = radius > 0f && (point - center).magnitude <= radius + 1e-4f;
                if (crescent.HasValue && !inRadius && !crescent.Value.Contains(body)) continue;
                struck.Add(target);
                if (!UnitPhysics2D.HasSolidSight(center, point, obstacleMask, rays)) continue;
                Vector2 outward = (Vector2)body.bounds.center - center;
                Vector2 direction = outward.sqrMagnitude > .0001f ? outward.normalized : new Vector2(facing, 0f);
                uint blocks = target.GuardBlockVersion;
                int before = target.CurrentHealth;
                // A positioned, interrupting hit: front shields still block it.
                int dealt = target.ApplyDamage(damage, GuardSource(target, body, center), false, true);
                if (target.GuardBlockVersion != blocks || (dealt <= 0 && damage > 0)) continue;
                count++;
                present?.Invoke(new PlayerHitPresentation(presentationVersion, PlayerAttack.Shockwave, target, point, direction,
                    dealt, before - target.CurrentHealth, !target.IsAlive));
                if (!target.IsAlive) continue;
                struckAlive?.Add(target);
                if (!target.TryGetComponent<ILaunchable>(out var mover)) continue;
                mover.Launch(velocityFor(direction), maxDuration, CrushOnImpact(target, direction, presentationVersion, present), gravity);
            }
            return count;
        }

        // A soldier mid-rush still holds its shield toward the player, even once their bodies overlap at the contact.
        public static Vector2 GuardSource(UnitHealth target, Collider2D body, Vector2 center)
        {
            if (!target.TryGetComponent<EnemyCombat2D>(out var rusher) || rusher.State == null || rusher.State.Phase != EnemyPhase.Dash ||
                (center.x - rusher.Center.x) * rusher.Facing <= -body.bounds.extents.x) return center;
            return new Vector2(rusher.Center.x + rusher.Facing * (body.bounds.extents.x + 1f), center.y);
        }

        // The monster kill every launch shares. A wall or a ceiling only ends the flight (12-08, the spec leaves it open):
        // the mover has already stopped it, and it falls from there.
        public static Action<LaunchImpact> CrushOnImpact(UnitHealth victim, Vector2 direction, uint version,
            Action<PlayerHitPresentation> present) => impact => Crush(victim, impact, direction, version, present);

        private static void Crush(UnitHealth victim, LaunchImpact impact, Vector2 direction, uint version,
            Action<PlayerHitPresentation> present)
        {
            if (impact.Kind != LaunchImpactKind.Unit || victim == null || !victim.IsAlive) return;
            int before = victim.CurrentHealth;
            int dealt = victim.ApplyDamage(before);
            if (dealt > 0) present?.Invoke(new PlayerHitPresentation(version, PlayerAttack.Shockwave, victim, impact.Point,
                direction, dealt, before - victim.CurrentHealth, !victim.IsAlive));
        }
    }
}
