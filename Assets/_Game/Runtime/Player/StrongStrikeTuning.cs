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
        [Tooltip("The same in the air: the sword is drawn sooner there (2026-12-06 animation spec: 0.09 s).")]
        [SerializeField, Min(0f)] private float airIndicatorDelay = .09f;
        [Tooltip("Seconds held after which the strike goes off by itself.")]
        [SerializeField, Min(0.01f)] private float maxChargeTime = 1f;
        [Header("Strike")]
        [Tooltip("A circle round her body center that is struck too, behind her included. 0 = none: only the crescent " +
            "strikes (2026-12-03, user: 파란 원을 제거). Needs the crescent when 0.")]
        [SerializeField, Min(0f)] private float radius = 0f;
        [SerializeField, Min(1)] private int damage = 20;
        [SerializeField, Min(0f)] private float launchSpeed = 22f;
        [Tooltip("Smallest upward speed unless aimed downward, so ground enemies fly.")]
        [SerializeField, Min(0f)] private float launchLift = 8f;
        [SerializeField, Min(0.01f)] private float launchMaxDuration = 1.2f;
        [Header("Crescent reach")]
        [Tooltip("Besides the radius, enemies inside the long crescent's sweep are struck (2026-11-30, user: 검기 쪽 판정 늘려). " +
            "An ellipse around this point, in units from her body center with x toward her facing. Matches the outer edge of " +
            "Tools/PixelFx hero-slash-strong.")]
        [SerializeField] private Vector2 crescentCenter = new Vector2(.35f, .53f);
        [Tooltip("The ellipse's horizontal and vertical radius. Zero turns the crescent reach off.")]
        [SerializeField] private Vector2 crescentRadii = new Vector2(5.33f, 2.35f);
        [Tooltip("The sweep, in degrees on the ellipse (0 ahead, 90 up): from over her head round the front down to this.")]
        [SerializeField] private float crescentFrom = 122f;
        [SerializeField] private float crescentTo = -95f;
        [Header("Timing")]
        [SerializeField, Min(0f)] private float windup = .1f;
        [SerializeField, Min(0.01f)] private float activeDuration = .06f;
        [Tooltip("Follow-through after the strike; in the air she holds her height through it, then falls (2026-12-06 강타 공중전 기획서: 0.25 s).")]
        [SerializeField, Min(0f)] private float recovery = .25f;
        [Header("Aim and flight (2026-12-06 강타 공중전 기획서, 47.5 px per unit)")]
        [Tooltip("Degrees above and below the horizon ahead of her the strike can aim; behind her keeps the last angle.")]
        [SerializeField, Range(0f, 90f)] private float aimLimit = 60f;
        // 12-06 (user: 날라가는 거리 1.5배, 속도도 조금 더 빠르게): the spec's 448 px/s and 564.48 px/s^2 became 1.2 times the
        // speed under 0.96 times the gravity, the same parabola 1.5 times as large (in the air 1.25 times as long).
        [Tooltip("A level or upward hit flies a parabola at this speed (448 px/s in the spec, 1.2 times since 12-06).")]
        [SerializeField, Min(0f)] private float arcSpeed = 448f * 1.2f / 47.5f;
        [Tooltip("The parabola's gravity, shared by her when she rides beside it (564.48 px/s^2 in the spec, 0.96 times since 12-06).")]
        [SerializeField, Min(0f)] private float arcGravity = 564.48f * .96f / 47.5f;
        [Tooltip("The flattest such a hit flies, in degrees above level.")]
        [SerializeField, Range(0f, 90f)] private float arcMinAngle = 35f;
        [Tooltip("Safety limit on a parabola that never lands.")]
        [SerializeField, Min(0.01f)] private float arcMaxDuration = 4f;
        [Tooltip("Struck again from beside it with the cursor left where it was: straight ahead at this speed (290 px/s)...")]
        [SerializeField, Min(0f)] private float returnSpeed = 290f / 47.5f;
        [Tooltip("...rising at most this much (72 px)...")]
        [SerializeField, Min(0f)] private float returnRise = 72f / 47.5f;
        [Tooltip("...and less near the top of the view: never above this far under it (48 px).")]
        [SerializeField, Min(0f)] private float returnTopMargin = 48f / 47.5f;
        [Tooltip("The cursor counts as left where it was within this many pixels at a 660 px high screen (scaled with the screen).")]
        [SerializeField, Min(0f)] private float returnAimPixels = 12f;
        [Tooltip("Shift pressed as she launches an enemy off the ground waits until it has risen this far, or half its peak (17 px).")]
        [SerializeField, Min(0f)] private float liftOffClearance = 17f / 47.5f;
        [Header("Chase")]
        [Tooltip("Seconds after a strike during which a glitch to the struck enemies ignores the distance limit.")]
        [SerializeField, Min(0f)] private float chaseWindow = 1f;
        [SerializeField] private LayerMask targetMask = 4;
        [SerializeField] private LayerMask obstacleMask = 1;

        public float ChargeTime => chargeTime;
        public float IndicatorDelay => indicatorDelay;
        public float AirIndicatorDelay => airIndicatorDelay;
        public float MaxChargeTime => maxChargeTime;
        public float Radius => radius;
        public int Damage => damage;
        public float LaunchSpeed => launchSpeed;
        public float LaunchLift => launchLift;
        public float LaunchMaxDuration => launchMaxDuration;
        public Vector2 CrescentCenter => crescentCenter;
        public Vector2 CrescentRadii => crescentRadii;
        public float CrescentFrom => crescentFrom;
        public float CrescentTo => crescentTo;
        public bool HasCrescent => crescentRadii.x > 0f && crescentRadii.y > 0f;
        public float Windup => windup;
        public float ActiveDuration => activeDuration;
        public float Recovery => recovery;
        public float ChaseWindow => chaseWindow;
        public float AimLimit => aimLimit;
        public float ArcSpeed => arcSpeed;
        public float ArcGravity => arcGravity;
        public float ArcMinAngle => arcMinAngle;
        public float ArcMaxDuration => arcMaxDuration;
        public float ReturnSpeed => returnSpeed;
        public float ReturnRise => returnRise;
        public float ReturnTopMargin => returnTopMargin;
        public float ReturnAimPixels => returnAimPixels;
        public float LiftOffClearance => liftOffClearance;
        public LayerMask TargetMask => targetMask;
        public LayerMask ObstacleMask => obstacleMask;

        public bool TryValidate() => chargeTime > 0f && indicatorDelay >= 0f && indicatorDelay <= chargeTime &&
            airIndicatorDelay >= 0f && airIndicatorDelay <= chargeTime &&
            maxChargeTime >= chargeTime && radius >= 0f && (radius > 0f || HasCrescent) &&
            damage >= 1 && launchSpeed >= 0f && launchLift >= 0f && launchMaxDuration > 0f && windup >= 0f &&
            activeDuration > 0f && recovery >= 0f && chaseWindow >= 0f &&
            aimLimit >= 0f && aimLimit <= 90f && arcSpeed >= 0f && arcGravity > 0f && arcMinAngle >= 0f && arcMinAngle <= 90f &&
            arcMaxDuration > 0f && returnSpeed >= 0f && returnRise >= 0f && returnTopMargin >= 0f && returnAimPixels >= 0f &&
            liftOffClearance >= 0f &&
            crescentRadii.x >= 0f && crescentRadii.y >= 0f && crescentFrom >= crescentTo;
    }
}
