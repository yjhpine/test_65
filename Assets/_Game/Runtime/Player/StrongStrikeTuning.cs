using UnityEngine;

namespace ActionPlatformer.Player
{
    // Hold attack after a swing to charge; releasing a full charge launches nearby enemies toward the cursor.
    [CreateAssetMenu(menuName = "Action Platformer/Strong Strike Tuning")]
    public sealed class StrongStrikeTuning : ScriptableObject
    {
        [Header("Charge")]
        [Tooltip("Seconds attack must be held, from the press, before releasing performs the strike.")]
        [SerializeField, Min(0.01f)] private float chargeTime = .3f;
        [Tooltip("Seconds held before the charge shows, so ordinary taps and combo clicks never charge.")]
        [SerializeField, Min(0f)] private float indicatorDelay = .12f;
        [Tooltip("Seconds held after which the strike goes off by itself.")]
        [SerializeField, Min(0.01f)] private float maxChargeTime = 1f;
        [Header("Strike")]
        [SerializeField, Min(0.1f)] private float radius = 2.4f;
        [SerializeField, Min(1)] private int damage = 20;
        [SerializeField, Min(0f)] private float launchSpeed = 22f;
        [Tooltip("Smallest upward speed unless aimed downward, so ground enemies fly.")]
        [SerializeField, Min(0f)] private float launchLift = 8f;
        [SerializeField, Min(0.01f)] private float launchMaxDuration = 1.2f;
        [Header("Timing")]
        [SerializeField, Min(0f)] private float windup = .1f;
        [SerializeField, Min(0.01f)] private float activeDuration = .06f;
        [SerializeField, Min(0f)] private float recovery = .2f;
        [Header("Chase")]
        [Tooltip("Seconds after a strike during which a glitch to the struck enemies ignores the distance limit.")]
        [SerializeField, Min(0f)] private float chaseWindow = 1f;
        [SerializeField] private LayerMask targetMask = 4;
        [SerializeField] private LayerMask obstacleMask = 1;

        public float ChargeTime => chargeTime;
        public float IndicatorDelay => indicatorDelay;
        public float MaxChargeTime => maxChargeTime;
        public float Radius => radius;
        public int Damage => damage;
        public float LaunchSpeed => launchSpeed;
        public float LaunchLift => launchLift;
        public float LaunchMaxDuration => launchMaxDuration;
        public float Windup => windup;
        public float ActiveDuration => activeDuration;
        public float Recovery => recovery;
        public float ChaseWindow => chaseWindow;
        public LayerMask TargetMask => targetMask;
        public LayerMask ObstacleMask => obstacleMask;

        public bool TryValidate() => chargeTime > 0f && indicatorDelay >= 0f && indicatorDelay <= chargeTime &&
            maxChargeTime >= chargeTime && radius > 0f &&
            damage >= 1 && launchSpeed >= 0f && launchLift >= 0f && launchMaxDuration > 0f && windup >= 0f &&
            activeDuration > 0f && recovery >= 0f && chaseWindow >= 0f;
    }
}
