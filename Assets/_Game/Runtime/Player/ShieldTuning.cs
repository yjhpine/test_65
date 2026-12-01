using UnityEngine;

namespace ActionPlatformer.Player
{
    // The right-click shield and its burst.
    [CreateAssetMenu(menuName = "Action Platformer/Shield Tuning")]
    public sealed class ShieldTuning : ScriptableObject
    {
        [Header("Shield")]
        [Tooltip("Seconds the shield stays up before it simply goes out.")]
        [SerializeField, Min(0.01f)] private float duration = 2f;
        [Tooltip("Seconds after it goes out (burst or not) before it can be raised again.")]
        [SerializeField, Min(0f)] private float cooldown = 2f;
        [Header("Burst")]
        [SerializeField, Min(0.1f)] private float burstRadius = 2.5f;
        [SerializeField, Min(0)] private int burstDamage = 10;
        [SerializeField, Min(0f)] private float launchSpeed = 18f;
        [Tooltip("Smallest upward speed of a launch, so a ground enemy actually flies.")]
        [SerializeField, Min(0f)] private float launchLift = 8f;
        [SerializeField, Min(0.01f)] private float launchMaxDuration = 1.2f;
        [SerializeField] private LayerMask targetMask = 4;
        [SerializeField] private LayerMask obstacleMask = 1;

        public float Duration => duration;
        public float Cooldown => cooldown;
        public float BurstRadius => burstRadius;
        public int BurstDamage => burstDamage;
        public float LaunchSpeed => launchSpeed;
        public float LaunchLift => launchLift;
        public float LaunchMaxDuration => launchMaxDuration;
        public LayerMask TargetMask => targetMask;
        public LayerMask ObstacleMask => obstacleMask;

        public bool TryValidate() => duration > 0f && cooldown >= 0f && burstRadius > 0f && burstDamage >= 0 &&
            launchSpeed >= 0f && launchLift >= 0f && launchMaxDuration > 0f;
    }
}
