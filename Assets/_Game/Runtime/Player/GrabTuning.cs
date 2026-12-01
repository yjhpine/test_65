using UnityEngine;

namespace ActionPlatformer.Player
{
    // F picks up a nearby enemy; it is carried in front of the player, put down, or thrown with attack.
    [CreateAssetMenu(menuName = "Action Platformer/Grab Tuning")]
    public sealed class GrabTuning : ScriptableObject
    {
        [Header("Pick up")]
        [Tooltip("From the player's body center to the closest point of the enemy.")]
        [SerializeField, Min(0.1f)] private float reach = 1.6f;
        [Tooltip("Seconds before a held enemy is let go.")]
        [SerializeField, Min(0.1f)] private float holdDuration = 3f;
        [Tooltip("Where the held enemy is carried, from the player's body center (x toward the facing side).")]
        [SerializeField] private Vector2 holdOffset = new Vector2(.7f, .9f);
        [Header("Throw")]
        [SerializeField, Min(0)] private int throwDamage = 10;
        [SerializeField, Min(0f)] private float throwSpeed = 22f;
        [Tooltip("Smallest upward speed unless aimed downward, so it clears the floor.")]
        [SerializeField, Min(0f)] private float throwLift = 8f;
        [SerializeField, Min(0.01f)] private float launchMaxDuration = 1.2f;
        [SerializeField] private LayerMask targetMask = 4;
        [SerializeField] private LayerMask obstacleMask = 1;
        [Header("Surface teleport")]
        [Tooltip("How near the cursor a floor, wall or ceiling face must be for Shift while holding.")]
        [SerializeField, Min(0.1f)] private float surfaceAimRadius = 1.5f;
        [Tooltip("Speed along a wall or ceiling while hanging on it.")]
        [SerializeField, Min(0f)] private float surfaceCrawlSpeed = 7.5f;

        public float Reach => reach;
        public float HoldDuration => holdDuration;
        public Vector2 HoldOffset => holdOffset;
        public int ThrowDamage => throwDamage;
        public float ThrowSpeed => throwSpeed;
        public float ThrowLift => throwLift;
        public float LaunchMaxDuration => launchMaxDuration;
        public LayerMask TargetMask => targetMask;
        public LayerMask ObstacleMask => obstacleMask;
        public float SurfaceAimRadius => surfaceAimRadius;
        public float SurfaceCrawlSpeed => surfaceCrawlSpeed;

        public bool TryValidate() => reach > 0f && holdDuration > 0f && throwDamage >= 0 &&
            throwSpeed >= 0f && throwLift >= 0f && launchMaxDuration > 0f && surfaceAimRadius > 0f && surfaceCrawlSpeed >= 0f;
    }
}
