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
        [Tooltip("Where the held enemy is carried, from the player's body center (x toward the facing side). 12-01 night " +
            "(user): (0.8, 1.1), resting on the raised fist of the holding pose.")]
        [SerializeField] private Vector2 holdOffset = new Vector2(.8f, 1.1f);
        [Header("Throw")]
        [Tooltip("Seconds from the click to the enemy leaving the hand: the throw pose's wind-up behind the head " +
            "(12-01 night, user: 0.12초 뒤 놓기 때). Facing and aim are fixed at the click.")]
        [SerializeField, Min(0f)] private float throwDelay = .12f;
        [Tooltip("Where the held enemy sits during that wind-up, from the body center (x toward the throw's side): on the " +
            "fist swung behind the head (12-01 night, user; fist about (-0.69, 0.55) in the throw pose's first frame).")]
        [SerializeField] private Vector2 throwWindupHold = new Vector2(-.69f, 1.05f);
        [Tooltip("Where the thrown enemy leaves from: the open hand thrust forward at shoulder height (the pose's second frame).")]
        [SerializeField] private Vector2 throwRelease = new Vector2(.85f, .03f);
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
        [Tooltip("Speed along a wall or ceiling while hanging on it (climbing a wall, either way on a ceiling).")]
        [SerializeField, Min(0f)] private float surfaceCrawlSpeed = 7.5f;
        [Tooltip("Speed down a wall while hanging on it: twice the crawl (2026-12-03, user: 벽 내려가기 속도 2배로).")]
        [SerializeField, Min(0f)] private float wallSlideSpeed = 15f;
        [Tooltip("Seconds of the vault over the top of a wall, after rising to the corner at the crawl speed: the drawn " +
            "one-hand ledge vault, 80+80+120+160 ms (2026-12-03, user: 벽 끝에서 타고 " +
            "올라가기, B 짧게 넘어가기).")]
        [SerializeField, Min(0.01f)] private float wallMantleTime = .44f;

        public float Reach => reach;
        public float HoldDuration => holdDuration;
        public Vector2 HoldOffset => holdOffset;
        public float ThrowDelay => throwDelay;
        public Vector2 ThrowWindupHold => throwWindupHold;
        public Vector2 ThrowRelease => throwRelease;
        public int ThrowDamage => throwDamage;
        public float ThrowSpeed => throwSpeed;
        public float ThrowLift => throwLift;
        public float LaunchMaxDuration => launchMaxDuration;
        public LayerMask TargetMask => targetMask;
        public LayerMask ObstacleMask => obstacleMask;
        public float SurfaceAimRadius => surfaceAimRadius;
        public float SurfaceCrawlSpeed => surfaceCrawlSpeed;
        public float WallSlideSpeed => wallSlideSpeed;
        public float WallMantleTime => wallMantleTime;

        public bool TryValidate() => reach > 0f && holdDuration > 0f && throwDelay >= 0f && throwDamage >= 0 &&
            throwSpeed >= 0f && throwLift >= 0f && launchMaxDuration > 0f && surfaceAimRadius > 0f && surfaceCrawlSpeed >= 0f &&
            wallSlideSpeed >= 0f && wallMantleTime > 0f;
    }
}
