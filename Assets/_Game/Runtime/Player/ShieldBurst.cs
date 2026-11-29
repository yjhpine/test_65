using System;
using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // The shield's explosion: damages monsters nearby, flings those that can be pushed, and kills a flung one outright
    // when it strikes a wall, a ceiling or another monster.
    public static class ShieldBurst
    {
        // Damages and launches monsters within the radius that have a solid sight line; returns how many were hit.
        public static int Execute(Unit owner, Vector2 center, float facing, ShieldTuning tuning,
            List<Collider2D> overlaps, List<RaycastHit2D> rays, Action<PlayerHitPresentation> present)
        {
            Physics2D.OverlapCircle(center, tuning.BurstRadius, UnitPhysics2D.Filter(tuning.TargetMask), overlaps);
            // Kept apart from attack versions so the hit effects treat each burst as its own swing.
            uint version = 0x80000000u | ((owner as PlayerUnit)?.Shield?.BurstVersion ?? 0u);
            var struck = new HashSet<UnitHealth>();
            int count = 0;
            for (int i = 0; i < overlaps.Count; i++)
            {
                var target = overlaps[i].GetComponentInParent<UnitHealth>();
                if (!UnitPhysics2D.IsHittable(target, UnitKind.Monster) || !struck.Add(target)) continue;
                var body = UnitPhysics2D.Body(target);
                if (body == null) continue;
                Vector2 point = body.ClosestPoint(center);
                if (!UnitPhysics2D.HasSolidSight(center, point, tuning.ObstacleMask, rays)) continue;
                Vector2 outward = (Vector2)body.bounds.center - center;
                Vector2 direction = outward.sqrMagnitude > .0001f ? outward.normalized : new Vector2(facing, 0f);
                uint blocks = target.GuardBlockVersion;
                int before = target.CurrentHealth;
                // A positioned, interrupting hit: front shields still block it.
                int dealt = target.ApplyDamage(tuning.BurstDamage, GuardSource(target, body, center), false, true);
                if (target.GuardBlockVersion != blocks || (dealt <= 0 && tuning.BurstDamage > 0)) continue;
                count++;
                present?.Invoke(new PlayerHitPresentation(version, PlayerAttack.Shockwave, target, point, direction,
                    dealt, before - target.CurrentHealth, !target.IsAlive));
                if (!target.IsAlive || !target.TryGetComponent<ILaunchable>(out var mover)) continue;
                var velocity = new Vector2(direction.x * tuning.LaunchSpeed,
                    Mathf.Max(direction.y * tuning.LaunchSpeed, tuning.LaunchLift));
                UnitHealth victim = target;
                Vector2 pushed = direction;
                mover.Launch(velocity, tuning.LaunchMaxDuration, impact => Crush(victim, impact, pushed, version, present));
            }
            return count;
        }

        // A soldier mid-rush still holds its shield toward the player, even once their bodies overlap at the contact.
        private static Vector2 GuardSource(UnitHealth target, Collider2D body, Vector2 center)
        {
            if (!target.TryGetComponent<EnemyCombat2D>(out var rusher) || rusher.State == null || rusher.State.Phase != EnemyPhase.Dash ||
                (center.x - rusher.Center.x) * rusher.Facing <= -body.bounds.extents.x) return center;
            return new Vector2(rusher.Center.x + rusher.Facing * (body.bounds.extents.x + 1f), center.y);
        }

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
