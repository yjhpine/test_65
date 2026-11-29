using System;
using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // A launching blow shared by the shield burst and the charged strike: damages monsters in the radius that have a solid
    // sight line, launches the survivors, and kills a launched one outright when it strikes a wall, ceiling or monster.
    public static class PlayerLaunchStrike
    {
        // velocityFor gets the direction from the center to the target (facing when they coincide). Returns how many
        // were hit; struckAlive, when given, receives the hit targets still alive.
        public static int Execute(Unit owner, Vector2 center, float radius, int damage, int targetMask, int obstacleMask,
            Func<Vector2, Vector2> velocityFor, float maxDuration, uint presentationVersion, float facing,
            List<Collider2D> overlaps, List<RaycastHit2D> rays, Action<PlayerHitPresentation> present,
            List<UnitHealth> struckAlive = null)
        {
            Physics2D.OverlapCircle(center, radius, UnitPhysics2D.Filter(targetMask), overlaps);
            struckAlive?.Clear();
            var struck = new HashSet<UnitHealth>();
            int count = 0;
            for (int i = 0; i < overlaps.Count; i++)
            {
                var target = overlaps[i].GetComponentInParent<UnitHealth>();
                if (!UnitPhysics2D.IsHittable(target, UnitKind.Monster) || target.Owner == owner || !struck.Add(target)) continue;
                var body = UnitPhysics2D.Body(target);
                if (body == null) continue;
                Vector2 point = body.ClosestPoint(center);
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
                mover.Launch(velocityFor(direction), maxDuration, CrushOnImpact(target, direction, presentationVersion, present));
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

        // The wall, ceiling and monster kill every launch shares.
        public static Action<LaunchImpact> CrushOnImpact(UnitHealth victim, Vector2 direction, uint version,
            Action<PlayerHitPresentation> present) => impact => Crush(victim, impact, direction, version, present);

        private static void Crush(UnitHealth victim, LaunchImpact impact, Vector2 direction, uint version,
            Action<PlayerHitPresentation> present)
        {
            if (victim == null || !victim.IsAlive) return;
            int before = victim.CurrentHealth;
            int dealt = victim.ApplyDamage(before);
            if (dealt > 0) present?.Invoke(new PlayerHitPresentation(version, PlayerAttack.Shockwave, victim, impact.Point,
                direction, dealt, before - victim.CurrentHealth, !victim.IsAlive));
        }
    }
}
