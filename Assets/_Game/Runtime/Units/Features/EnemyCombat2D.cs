using System.Collections.Generic;
using UnityEngine;
using ActionPlatformer.Units.Fsm;

namespace ActionPlatformer.Units.Features
{
    [DisallowMultipleComponent, RequireComponent(typeof(UnitHealth), typeof(Rigidbody2D))]
    public sealed class EnemyCombat2D : MonoBehaviour, IUnitDamageGuard
    {
        [SerializeField] private LayerMask targetMask = 4;
        [SerializeField] private LayerMask obstacleMask = 1;
        [SerializeField] private bool initiallyFacesRight;
        [Tooltip("Turret head rotation pivot, relative to the unit root. Other patterns use the body center.")]
        [SerializeField] private Vector2 aimPivotOffset;
        [SerializeField, Min(0f)] private float muzzleDistance;
        private UnitHealth health;
        private Collider2D body;
        private readonly List<Collider2D> overlaps = new List<Collider2D>(32);
        private readonly List<RaycastHit2D> rays = new List<RaycastHit2D>(16);
        private readonly HashSet<UnitHealth> struck = new HashSet<UnitHealth>();
        private PlayerTargeting targeting;
        private PlayerHitter hitter;
        public IEnemyActionState State { get; private set; }
        public EnemyFsmDefinition Settings { get; private set; }
        public UnitHealth Target { get; private set; }
        public uint BlockVersion { get; private set; }
        public uint ShotVersion { get; private set; }
        public EnemyBeam LastShot { get; private set; }
        public float InitialFacing => initiallyFacesRight ? 1f : -1f;
        // Aim, sight and shots start where the body sat before its box grew upward to cover the art (2026-12-11): the box minus its offset.
        public Vector2 Center => body == null ? (Vector2)transform.position : (Vector2)body.bounds.center - (Vector2)body.transform.TransformVector(body.offset);
        public Vector2 AimOrigin => Settings != null && Settings.FiresFromMuzzle ?
            (Vector2)transform.TransformPoint(aimPivotOffset) : Center;
        public float Facing => State == null ? InitialFacing : State.Facing;
        public bool Alive => health != null && health.IsAlive && health.Owner.isActiveAndEnabled && isActiveAndEnabled;
        private void Awake()
        {
            health = GetComponent<UnitHealth>(); body = GetComponent<Collider2D>();
            targeting = new PlayerTargeting(targetMask, obstacleMask); hitter = new PlayerHitter(obstacleMask);
        }
        // Pattern enemies: only a damageable player, seen through one-way platforms; equal distance goes to the lower InstanceID.
        private static TargetRules Rules(float height, float facing) => new TargetRules
            { RequireDamageable = true, MaxHeight = height, FacingFilter = facing, TieBreakById = true, Sight = SightRule.IgnoreOneWay };
        public void Bind(EnemyFsmDefinition settings, IEnemyActionState state) { Settings = settings; State = state; }
        public void ClearAttack() { Target = null; struck.Clear(); LastShot = default; }
        // The shield is up except while launched/slammed and recovering from it, and in death.
        public bool Guarding => State == null || (State.Phase != EnemyPhase.Reacting && State.Phase != EnemyPhase.Death);
        // Attacks from in front of the shield are blocked at any height, front diagonals included; from behind
        // or directly above/below (the attacker's center over the body column) they pass, whatever the attack kind.
        public bool BlocksDamage(Vector2 sourcePosition)
        {
            var settings = RaisedShield();
            if (settings == null || (sourcePosition.x - Center.x) * Facing <= settings.GuardDirectBand) return false;
            unchecked { BlockVersion++; }
            return true;
        }
        // Picking up needs the back side: the band that lets attacks from above through does not apply.
        public bool BlocksGrab(Vector2 sourcePosition) =>
            RaisedShield() != null && (sourcePosition.x - Center.x) * Facing >= 0f;
        private EnemyFsmDefinition RaisedShield()
        {
            var settings = Settings != null ? Settings : health.Owner.Definition.Fsm as EnemyFsmDefinition;
            return settings != null && settings.HasShield && Alive && Guarding ? settings : null;
        }
        // Recognition also needs the unit on the player's screen, when the player reports a view.
        public bool TargetSeesUs()
        {
            return UnitPhysics2D.TargetSeesPoint(Target, Center);
        }
        // The shield attack's reach: the strike box in front of the body, or the rush path ahead of it.
        public void ShieldAttackArea(float facing, out Vector2 center, out Vector2 size)
        {
            float half = body == null ? .5f : body.bounds.extents.x, height = body == null ? 1f : body.bounds.size.y;
            float length = Settings.ShieldAttack == ShieldAttack.Strike ? Settings.StrikeReach : Settings.DashMaxDistance;
            center = Center + Vector2.right * facing * (half + length * .5f);
            size = new Vector2(length, height);
        }
        // One check at the moment of the strike: the box in front, the target's own body and terrain sight.
        public void Strike(float facing)
        {
            if (!Alive) return;
            struck.Clear();
            ShieldAttackArea(facing, out var center, out var size);
            Physics2D.OverlapBox(center, size, 0f, UnitPhysics2D.Filter(targetMask), overlaps);
            HitOverlaps(Settings.Damage, Center);
        }
        public bool ValidTarget(UnitHealth candidate, float range, float height = float.PositiveInfinity) =>
            targeting.IsValid(candidate, Center, range, Rules(height, 0f));
        // Facing is only an acquisition filter; an acquired target can still be tracked behind us.
        public bool RefreshTarget(float range, float height = float.PositiveInfinity, float facing = 0f)
        {
            Target = targeting.Find(Center, range, Rules(height, facing)); return Target != null;
        }
        public Vector2 TargetCenter
        {
            get { return UnitPhysics2D.BodyCenter(Target, Center); }
        }
        public uint TargetReposition => Target != null && Target.TryGetComponent<IUnitRepositionState>(out var state) ? state.RepositionVersion : 0;
        public bool HasSight(Vector2 from, Vector2 to) => UnitPhysics2D.HasSolidSight(from, to, obstacleMask, rays);
        private Vector2 BeamEnd(Vector2 origin, Vector2 direction, float range)
        {
            Physics2D.Raycast(origin, direction, UnitPhysics2D.Filter(obstacleMask), rays, range);
            return origin + direction * UnitPhysics2D.FirstSolidDistance(rays, range);
        }
        public EnemyBeam CalculateBeam(Vector2 aim, bool vertical)
        {
            float width = vertical ? Settings.VerticalBeamWidth : Settings.BeamWidth;
            Vector2 origin = Center;
            if (vertical) return new EnemyBeam(BeamEnd(origin, Vector2.up, Settings.BeamLength), BeamEnd(origin, Vector2.down, Settings.BeamLength), width);
            Vector2 direction = aim.sqrMagnitude > .00001f ? aim.normalized : Vector2.right * Facing;
            if (Settings.FiresFromMuzzle)
            {
                origin = AimOrigin + direction * muzzleDistance;
                // A muzzle protruding through nearby terrain must not shoot through that terrain.
                if (!HasSight(AimOrigin, origin)) return new EnemyBeam(origin, origin, width);
            }
            return new EnemyBeam(origin, BeamEnd(origin, direction, Settings.BeamLength), width);
        }
        public void Fire(Vector2 aim, bool vertical)
        {
            if (!Alive) return;
            LastShot = CalculateBeam(aim, vertical); unchecked { ShotVersion++; }
            struck.Clear();
            Vector2 delta = LastShot.End - LastShot.Start;
            if (delta.sqrMagnitude <= .000001f) return;
            Physics2D.OverlapBox(LastShot.Center, new Vector2(LastShot.Length, LastShot.Width), LastShot.AngleDegrees,
                UnitPhysics2D.Filter(targetMask), overlaps);
            HitOverlaps(vertical ? Settings.VerticalDamage : Settings.Damage, Settings.FiresFromMuzzle ? LastShot.Start : Center);
        }
        public void BeginDash() => struck.Clear();
        public void HitDashPath(Vector2 previousCenter)
        {
            if (!Alive) return;
            Vector2 delta = Center - previousCenter;
            Vector2 size = body.bounds.size;
            size += new Vector2(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
            Physics2D.OverlapBox((Center + previousCenter) * .5f, size, 0f, UnitPhysics2D.Filter(targetMask), overlaps);
            HitOverlaps(Settings.Damage, Center);
        }
        // Once per attack (struck): needs terrain sight to the body's closest point, and a contact while invulnerable
        // still uses the hit up. The direction points at the body center.
        private void HitOverlaps(int amount, Vector2 origin) => hitter.Damage(overlaps, amount, origin, struck,
            StruckRule.OnContact, HitDirection.FromOriginToBody, requireSight: true, sight: SightRule.IgnoreOneWay);
        private void OnDisable() => ClearAttack();
    }
}
