using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Units.Fsm
{
    // One definition serves three enemies; the per-unit graph is in EnemyFsmDefinition.Context.cs and each
    // pattern's own rules are in EnemyFsmDefinition.Shield/Surveillance/Drone.cs.
    [CreateAssetMenu(menuName = "Action Platformer/Units/FSM/Enemy Pattern")]
    public sealed partial class EnemyFsmDefinition : FsmDefinition
    {
        [SerializeField] private EnemyPattern pattern;
        [Header("Common")]
        [SerializeField, Min(.1f)] private float detectionRange = 4.4f;
        [SerializeField, Min(0)] private int damage = 14;
        [SerializeField, Min(.01f)] private float firstPreparation = 1.2f;
        [SerializeField, Min(.01f)] private float preparation = .85f;
        [SerializeField, Min(0)] private float recovery = 1.2f;
        [SerializeField, Min(0)] private float deathDuration = .6f;
        [Tooltip("2026-12-08 spec: any hit that deals damage stuns a living unit this long; another hit restarts it.")]
        [SerializeField, Min(0)] private float stunDuration = .6f;
        [Header("Shield (never walks; turns only when a telegraph starts)")]
        [SerializeField] private ShieldAttack shieldAttack;
        [Tooltip("Wait after the player is recognized before a telegraph may start.")]
        [SerializeField, Min(0)] private float recognitionDelay = .2f;
        [Tooltip("Shortest time from one telegraph's start to the next.")]
        [SerializeField, Min(0)] private float attackInterval = 5f;
        [SerializeField, Min(.01f)] private float detectionHeight = 2.8f;
        [Tooltip("Largest height difference at which a telegraph may start.")]
        [SerializeField, Min(.01f)] private float approachHeight = 1.4f;
        [Tooltip("Rush: speed and length of the straight path fixed at the telegraph; terrain and ledges shorten it.")]
        [SerializeField, Min(.01f)] private float dashSpeed = 18.9f;
        [SerializeField, Min(.01f)] private float dashMaxDistance = 5.5f;
        [Tooltip("Strike: the player must be this close horizontally (center to center) for the telegraph to start.")]
        [SerializeField, Min(.01f)] private float strikeTriggerDistance = 2.9f;
        [Tooltip("Strike: reach of the single hit, forward from the body's front edge.")]
        [SerializeField, Min(.01f)] private float strikeReach = 2.3f;
        [SerializeField, Min(.01f)] private float strikeDuration = .12f;
        [Tooltip("Half-width of the column over the body counted as directly above/below; attacks from there or behind pass.")]
        [SerializeField, Min(0)] private float guardDirectBand = .5f;
        [Header("Ranged")]
        [SerializeField, Min(.1f)] private float idleTurnInterval = 3f;
        [SerializeField, Min(.01f)] private float idleTurnDuration = .5f;
        [SerializeField, Min(.01f)] private float scanDuration = 1f;
        [SerializeField, Min(0)] private float lockDuration = .4f;
        [SerializeField, Min(.01f)] private float beamLength = 22f;
        [SerializeField, Min(.01f)] private float beamWidth = .16f;
        [SerializeField, Min(.01f)] private float beamDisplayDuration = .16f;
        [Header("Drone")]
        [SerializeField, Min(0)] private float cruiseRadius = 1.4f;
        [SerializeField, Min(0)] private float cruiseAmplitude = .32f;
        [SerializeField, Min(.01f)] private float horizontalSpeed = 1.6f;
        [SerializeField, Min(.01f)] private float verticalSpeed = 2f;
        [SerializeField, Min(.01f)] private float verticalAttackDistance = 2f;
        [SerializeField, Min(0)] private int verticalDamage = 10;
        [SerializeField, Min(.01f)] private float verticalBeamWidth = .28f;
        public EnemyPattern Pattern => pattern;
        public int Damage => damage;
        public int VerticalDamage => verticalDamage;
        public float BeamWidth => beamWidth;
        public float VerticalBeamWidth => verticalBeamWidth;
        public float BeamLength => beamLength;
        public float BeamDisplayDuration => beamDisplayDuration;
        public float DeathDuration => deathDuration;
        public ShieldAttack ShieldAttack => shieldAttack;
        public float GuardDirectBand => guardDirectBand;
        public float StrikeReach => strikeReach;
        public float DashMaxDistance => dashMaxDistance;
        public float LockDuration => lockDuration;
        // What the pattern means for combat and presentation, so callers do not compare the pattern itself.
        public bool HasShield => pattern == EnemyPattern.Shield;
        public bool FiresFromMuzzle => pattern == EnemyPattern.Surveillance;
        public bool LeansOnHit => pattern == EnemyPattern.Drone;
        public float AimLockDuration => HasShield ? 0f : lockDuration;
        public bool TryValidate(out string error)
        {
            float[] positive = { detectionRange, firstPreparation, preparation, detectionHeight, approachHeight,
                dashSpeed, dashMaxDistance, strikeTriggerDistance, strikeReach, strikeDuration, scanDuration, beamLength, beamWidth, beamDisplayDuration,
                horizontalSpeed, verticalSpeed, verticalAttackDistance, verticalBeamWidth, idleTurnInterval, idleTurnDuration };
            float[] nonnegative = { recovery, deathDuration, recognitionDelay, attackInterval, guardDirectBand, lockDuration, cruiseRadius, cruiseAmplitude };
            foreach (float value in positive) if (!(value > 0f) || float.IsInfinity(value)) { error = "Enemy speeds, ranges and preparation durations must be positive and finite."; return false; }
            foreach (float value in nonnegative) if (!(value >= 0f) || float.IsInfinity(value)) { error = "Enemy durations and amplitudes must be nonnegative and finite."; return false; }
            if (!System.Enum.IsDefined(typeof(EnemyPattern), pattern) || !System.Enum.IsDefined(typeof(ShieldAttack), shieldAttack) ||
                damage < 0 || verticalDamage < 0 || approachHeight > detectionHeight || strikeTriggerDistance > detectionRange ||
                (pattern == EnemyPattern.Drone && (lockDuration > preparation || lockDuration > firstPreparation)))
            { error = "Invalid enemy pattern, damage, shield ranges or lock duration."; return false; }
            error = null; return true;
        }
        protected override IFsmState CreateInitialState(Unit owner)
        {
            if (!TryValidate(out string error)) throw new System.InvalidOperationException(error);
            if (!owner.TryGetComponent<EnemyCombat2D>(out var combat) || !owner.TryGetComponent<UnitHealth>(out var health))
                throw new System.InvalidOperationException("Enemy pattern requires EnemyCombat2D and UnitHealth.");
            var ground = owner.GetComponent<GroundMovement2D>(); var flying = owner.GetComponent<FlyingMovement2D>();
            if ((pattern == EnemyPattern.Shield && ground == null) || (pattern == EnemyPattern.Drone && flying == null))
                throw new System.InvalidOperationException("Enemy pattern is missing its movement feature.");
            return new Context(owner, combat, health, ground, flying, this).Idle;
        }
    }
}
