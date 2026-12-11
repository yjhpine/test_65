using UnityEngine;

namespace ActionPlatformer.Player
{
    [CreateAssetMenu(menuName = "Action Platformer/Player Combat Tuning")]
    public sealed class PlayerCombatTuning : ScriptableObject
    {
        [Header("Optional links (applied when the player initializes)")]
        [SerializeField] private bool enableCombo = true;
        [SerializeField] private bool enablePositionAttacks = true;
        [SerializeField] private bool enableHitReactions = true;
        [SerializeField, Min(1)] private int comboLength = 3;
        [SerializeField] private bool retainComboOnTargetChange = true;
        [Header("Attack timing and shape")]
        [SerializeField, Min(0f)] private float windup = 0.12f;
        [SerializeField, Min(0.01f)] private float activeDuration = 0.06f;
        [SerializeField, Min(0f)] private float recovery = 0.18f;
        [SerializeField, Min(0.01f)] private float comboWindow = 1f;
        [SerializeField, Min(0.01f)] private float reach = 1.2f;
        [SerializeField, Min(0.01f)] private float width = 1.6f;
        [Header("Light hit knockback (non-finisher side attacks)")]
        [SerializeField, Min(0f)] private float lightKnockbackSpeed = 3f;
        [SerializeField, Min(0.01f)] private float lightKnockbackDeceleration = 30f;
        [Header("Finisher knockback")]
        [Tooltip("Initial horizontal speed on a combo finisher hit.")]
        [SerializeField, Min(0f)] private float knockbackSpeed = 12f;
        [Tooltip("Horizontal speed lost per second during knockback. Higher values stop sooner.")]
        [SerializeField, Min(0.01f)] private float knockbackDeceleration = 18f;
        [SerializeField, Min(0f)] private float launchSpeed = 10f;
        [Header("Combo finisher (strong third hit)")]
        [Tooltip("Damage multiplier of the combo's finishing strike, whatever attack kind it is.")]
        [SerializeField, Min(1f)] private float finisherDamageMultiplier = 2f;
        [Tooltip("Launch speed multiplier of a finishing lift, applied to both the player and its target.")]
        [SerializeField, Min(1f)] private float finisherLaunchMultiplier = 1.5f;
        [Header("Air slam")]
        [SerializeField, Min(0f)] private float slamHoverDuration = 0.5f;
        [SerializeField, Min(0.01f)] private float slamSpeed = 36f;
        [SerializeField, Min(0.01f)] private float slamKnockdownSpeed = 36f;
        [SerializeField, Min(0.01f)] private float shockwaveRadius = 2f;
        [SerializeField, Min(0.01f)] private float shockwaveDuration = 0.22f;
        [SerializeField, Min(0.01f)] private float slamTimeout = 3f;
        [Header("Air attack hop")]
        [Tooltip("An air swing hops her up and forward at 45 degrees, then she falls on (2026-12-11, user: 잠깐 멈추는 대신 " +
            "위로 살짝 뛰어오르며 진행 방향으로; replaces the 0.05 s hold of 11-30/12-01). How many swings may hop before she " +
            "lands again (hanging renews them too), so clicking cannot carry her up for ever. 0 turns it off.")]
        [SerializeField, Min(0)] private int airHopAttacks = 3;
        [Tooltip("The hop's speed up and forward, each (45 degrees). 8 rises about 0.47 under the 67.4 rise gravity. " +
            "Already rising or moving faster that way keeps the faster speed. 0 turns the hop off.")]
        [SerializeField, Min(0f)] private float airHopSpeed = 8f;
        [Tooltip("Seconds the forward speed holds before the stick steers again (the wall jump's lock is 0.15).")]
        [SerializeField, Min(0f)] private float airHopTime = .15f;
        [Header("Ground attack step (0 distance turns each off)")]
        [Tooltip("Every ground side swing (each hit of the combo) steps this far forward (2026-12-01, anim session: 11px at " +
            "24 PPU). It starts fast and eases out, so most of it is covered by the time the swing hits. Walls, living enemies " +
            "ahead and platform edges stop it. Air swings never step.")]
        [SerializeField, Min(0f)] private float sideStepDistance = .45f;
        [Tooltip("Seconds the side swing's step takes. 0 = the swing's windup + active time.")]
        [SerializeField, Min(0f)] private float sideStepTime;
        [Tooltip("A strong strike begun on the ground steps this far forward (18px at 24 PPU), the same way.")]
        [SerializeField, Min(0f)] private float strongStepDistance = .75f;
        [Tooltip("Seconds the strong strike's step takes. 0 = the strike's windup + active time.")]
        [SerializeField, Min(0f)] private float strongStepTime;
        // Ground swing reach (2026-12-02, user: 공격 범위도 검기에 맞게, then 빨강(상자)은 지워줘): each ground swing strikes
        // the monsters inside the slash it draws (hero-slash-ground1/2/3-arc), and no box: the outer ellipse of the crescent,
        // over the angles it sweeps, like the strong strike's crescent. Body-centre relative, facing right (mirrored with the facing);
        // angles from +x, counterclockwise, the sweep from `from` down to `to`. The finisher's spin is a full ring.
        [System.Serializable]
        public struct SwingSweep
        {
            public Vector2 center;
            public Vector2 radii;
            public float from;
            public float to;
            [Tooltip("Lean of the slash: every unit above its centre moves this far back (toward behind her); 0 = upright.")]
            public float lean;
            public bool On => radii.x > 0f && radii.y > 0f;
        }
        [Header("Ground swing reach: the drawn slash (radii 0 turns one off)")]
        [Tooltip("Off: the ground swings strike their box instead of their drawn slash (tests pin the old reach this way).")]
        [SerializeField] private bool swingSweeps = true;
        [Tooltip("First swing: the crescent from over her head down her front (ground1 arc).")]
        [SerializeField] private SwingSweep firstSwingSweep = new SwingSweep { center = new Vector2(.177f, .283f), radii = new Vector2(2.667f, 1.173f), from = 122f, to = -95f };
        [Tooltip("Second swing: the crescent from low behind her, under and up her front (ground2 arc).")]
        [SerializeField] private SwingSweep secondSwingSweep = new SwingSweep { center = new Vector2(.177f, .033f), radii = new Vector2(2.667f, 1.173f), from = 95f, to = -122f };
        [Tooltip("The finisher's spin: the whole ring round her at hip height (ground3 arc), behind her too.")]
        [SerializeField] private SwingSweep spinSweep = new SwingSweep { center = new Vector2(.021f, -.092f), radii = new Vector2(3.333f, .667f), from = 180f, to = -180f };
        // The other sword swings (12-02, user: 판정도 맞추기), their crescents' outer ellipses over the angles drawn. Air swings
        // 1 and 3 draw ground 1's crescent and use its sweep. Air swings replace their box like the ground ones; the lift,
        // the emergence and the slam's landing add theirs to it (their box is what reaches the monster above or below them
        // that picked them). The slam strikes its landing crescent when it lands.
        [Tooltip("Second air swing: from low behind her, under, up her front and over her head (air2 arc).")]
        [SerializeField] private SwingSweep airSecondSweep = new SwingSweep { center = new Vector2(.063f, .304f), radii = new Vector2(2.667f, 1.173f), from = 130f, to = -150f };
        [Tooltip("Lift (user sketch, 12-02): a tall arch round her, from her front at hip height over her head to her back " +
            "(lift arc), besides its box above. The emergence swings the same motion and strikes the same arch (12-02).")]
        [SerializeField] private SwingSweep liftSweep = new SwingSweep { center = new Vector2(.063f, -.383f), radii = new Vector2(.875f, 2.625f), from = 180f, to = 0f };
        [Tooltip("The slam's landing (user sketch, 12-02; then lined up with the landing pose's sword, user: 내려찍기 검기 칼에 " +
            "맞춰줘): a very tall blade shooting up out of the sword from its tip on the floor (slam arc, centre x 70 = 0.19 " +
            "ahead of her centre), leaning back along the sword's 10-degree tilt (lean tan 10), struck when she lands.")]
        [SerializeField] private SwingSweep slamSweep = new SwingSweep { center = new Vector2(.1875f, -.8f), radii = new Vector2(1f, 4.65f), from = 95f, to = 0f, lean = .176f };
        [SerializeField, Min(0f)] private float emergenceSpeed = 10f;
        [SerializeField, Min(0.01f)] private float forcedDuration = 0.35f;
        [SerializeField, Min(0f)] private float hitStun = 0.25f;
        [Header("Player damage response (0 disables each part)")]
        [Tooltip("Enemy hits are ignored this long after the player loses health. Real time, so the hit's slow motion counts; a stopped world (pause, cutscene) does not. The sprite blinks meanwhile.")]
        [SerializeField, Min(0f)] private float damageInvulnerability = 1.5f;
        [Tooltip("An enemy hit pushes the player away from its source: starting speed, falling linearly to zero over the duration (game time). Damage without a source does not push.")]
        [SerializeField, Min(0f)] private float damageKnockbackSpeed = 10f;
        [SerializeField, Min(0f)] private float damageKnockbackDuration = .25f;
        [Tooltip("Upward speed of the small hop that starts the knockback.")]
        [SerializeField, Min(0f)] private float damageKnockbackLift = 7f;
        [Tooltip("A light hit (straight/shotgun shot) keeps the attack, combo and movement; only the next glitch waits this long (game time).")]
        [SerializeField, Min(0f)] private float lightHitGlitchDelay = .2f;
        [Header("Attack recoil (a landed basic swing pushes the player back; 0 disables)")]
        [Tooltip("Starting speed away from the struck side; it falls linearly to zero over the duration. 12-01 (anim session, " +
            "with the forward step): off for the plain hits, half for the finisher.")]
        [SerializeField, Min(0f)] private float recoilSpeed;
        [SerializeField, Min(0f)] private float recoilDuration = .1f;
        [SerializeField, Min(0f)] private float finisherRecoilSpeed = 3.5f;
        [SerializeField, Min(0f)] private float finisherRecoilDuration = .1f;
        [SerializeField, Range(0f, 1f)] private float airRecoilMultiplier = .6f;
        [Header("Attack input buffer")]
        [SerializeField, Min(0f)] private float attackBufferTime = 0.1f;
        [Header("Impact feedback (0 disables each effect)")]
        [SerializeField, Min(0f)] private float hitStopDuration = 0.035f;
        [SerializeField, Min(0f)] private float heavyHitStopDuration = 0.055f;
        [SerializeField, Min(0f)] private float slamHitStopDuration = 0.08f;
        [Tooltip("The strong strike's stop: 12 frames at 60 fps (2026-12-06 강타 공중전 기획서).")]
        [SerializeField, Min(0f)] private float strongHitStopDuration = .2f;
        [Tooltip("Normal hit movement in reference-screen pixels (1120 x 660). Capped at 4.")]
        [SerializeField, Min(0f)] private float shakeAmplitude = 1.5f;
        [Tooltip("Lift/emergence movement in reference-screen pixels; finishers do not boost camera motion.")]
        [SerializeField, Min(0f)] private float heavyShakeAmplitude = 2f;
        [SerializeField, Min(0f)] private float slamShakeAmplitude = 3f;
        [SerializeField, Min(0f)] private float shakeDuration = 0.06f;
        [Tooltip("Oscillation of the slam, shockwave and kill shakes; other hits stay a single directional kick.")]
        [SerializeField, Min(0.01f)] private float shakeFrequency = 22f;
        [Tooltip("Extra hit stop when the swing kills a target. Added only to an enabled hit stop.")]
        [SerializeField, Min(0f)] private float killHitStopBonus = .04f;
        [Tooltip("Slow motion after the hit stop of the blow that clears a room's last enemy.")]
        [SerializeField, Range(.01f, 1f)] private float finalBlowSlowTimeScale = .3f;
        [SerializeField, Min(0f)] private float finalBlowSlowDuration = .2f;
        [SerializeField, Min(0f)] private float finalBlowSlowRecovery = .15f;
        [Tooltip("Glitch screen tear when the combo's strong strike lands. Off in reduced motion.")]
        [SerializeField, Min(0f)] private float finisherGlitchDuration = .1f;
        [Header("Player damage feedback (0 disables each effect)")]
        [Tooltip("Game speed while the hit holds: 0 stops the world for the duration, then it eases back over the recovery.")]
        [SerializeField, Range(0f, 1f)] private float damageSlowTimeScale = .2f;
        [SerializeField, Min(0f)] private float damageSlowDuration = .15f;
        [SerializeField, Min(0f)] private float damageSlowRecovery = .1f;
        [Tooltip("Player damage movement in reference-screen pixels; zero direction never invents an axis.")]
        [SerializeField, Min(0f)] private float damageShakeAmplitude = 4f;
        [SerializeField, Min(0f)] private float damageShakeDuration = .12f;
        [SerializeField, HideInInspector, Range(0f, .2f)] private float damageZoom;
        [SerializeField, Min(0f)] private float damageZoomDuration = .18f;
        [SerializeField, HideInInspector, Range(0f, 1f)] private float damageFlashOpacity;
        [SerializeField, Min(0f)] private float damageFlashDuration = .065f;
        [SerializeField, Range(0f, .12f)] private float damageVignetteOpacity = .12f;
        [SerializeField, Range(0f, .16f)] private float damageScreenDuration = .16f;
        [SerializeField] private LayerMask targetMask = 1 << 2;
        [SerializeField] private LayerMask obstacleMask = 1;
        public float Windup => windup;
        public bool EnableCombo => enableCombo;
        public bool EnablePositionAttacks => enablePositionAttacks;
        public bool EnableHitReactions => enableHitReactions;
        public int ComboLength => comboLength;
        public bool RetainComboOnTargetChange => retainComboOnTargetChange;
        public float ActiveDuration => activeDuration;
        public float Recovery => recovery;
        public float ComboWindow => comboWindow;
        public float Reach => reach;
        public float Width => width;
        public float LightKnockbackSpeed => lightKnockbackSpeed;
        public float LightKnockbackDeceleration => lightKnockbackDeceleration;
        public float KnockbackSpeed => knockbackSpeed;
        public float KnockbackDeceleration => knockbackDeceleration;
        public float LaunchSpeed => launchSpeed;
        public float FinisherDamageMultiplier => finisherDamageMultiplier;
        public float FinisherLaunchMultiplier => finisherLaunchMultiplier;
        public float SlamSpeed => slamSpeed;
        public float SlamKnockdownSpeed => slamKnockdownSpeed;
        public float SlamHoverDuration => slamHoverDuration;
        public float ShockwaveRadius => shockwaveRadius;
        public float ShockwaveDuration => shockwaveDuration;
        public float SlamTimeout => slamTimeout;
        public int AirHopAttacks => airHopAttacks;
        public float AirHopSpeed => airHopSpeed;
        public float AirHopTime => airHopTime;
        public float SideStepDistance => sideStepDistance;
        public float SideStepTime => sideStepTime;
        public float StrongStepDistance => strongStepDistance;
        public float StrongStepTime => strongStepTime;
        // The drawn slash a ground swing strikes (null: none): the finisher's spin, else the first or second swing.
        public SwingSweep? SweepFor(int strike, bool finisher) => SweepFor(PlayerAttack.Side, strike, finisher);

        // The drawn slash an attack strikes (null: none, e.g. the strong strike, which has its own crescent).
        public SwingSweep? SweepFor(PlayerAttack kind, int strike, bool finisher)
        {
            if (!swingSweeps) return null;
            bool even = strike > 0 && strike % 2 == 0;
            SwingSweep sweep;
            switch (kind)
            {
                case PlayerAttack.Side: sweep = finisher ? spinSweep : even ? secondSwingSweep : firstSwingSweep; break;
                case PlayerAttack.Air: sweep = even ? airSecondSweep : firstSwingSweep; break;
                case PlayerAttack.Lift:
                case PlayerAttack.Emergence: sweep = liftSweep; break;
                case PlayerAttack.Slam: sweep = slamSweep; break;
                default: return null;
            }
            return sweep.On ? sweep : (SwingSweep?)null;
        }

        // Ground and air swings strike only their drawn slash; the others keep their box besides it.
        public static bool SweepReplacesBox(PlayerAttack kind) => kind == PlayerAttack.Side || kind == PlayerAttack.Air;
        public float EmergenceSpeed => emergenceSpeed;
        public float ForcedDuration => forcedDuration;
        public float HitStun => hitStun;
        public float DamageInvulnerability => damageInvulnerability;
        public float DamageKnockbackSpeed => damageKnockbackSpeed;
        public float DamageKnockbackDuration => damageKnockbackDuration;
        public float DamageKnockbackLift => damageKnockbackLift;
        public float LightHitGlitchDelay => lightHitGlitchDelay;
        public float AttackBufferTime => attackBufferTime;
        public float RecoilSpeed => recoilSpeed;
        public float RecoilDuration => recoilDuration;
        public float FinisherRecoilSpeed => finisherRecoilSpeed;
        public float FinisherRecoilDuration => finisherRecoilDuration;
        public float AirRecoilMultiplier => airRecoilMultiplier;
        public float HitStopDuration => hitStopDuration;
        public float HeavyHitStopDuration => heavyHitStopDuration;
        public float SlamHitStopDuration => slamHitStopDuration;
        public float StrongHitStopDuration => strongHitStopDuration;
        public float ShakeAmplitude => shakeAmplitude;
        public float HeavyShakeAmplitude => heavyShakeAmplitude;
        public float SlamShakeAmplitude => slamShakeAmplitude;
        public float ShakeDuration => shakeDuration;
        public float ShakeFrequency => shakeFrequency;
        public float KillHitStopBonus => killHitStopBonus;
        public float FinalBlowSlowTimeScale => finalBlowSlowTimeScale;
        public float FinalBlowSlowDuration => finalBlowSlowDuration;
        public float FinalBlowSlowRecovery => finalBlowSlowRecovery;
        public float FinisherGlitchDuration => finisherGlitchDuration;
        public float DamageSlowTimeScale => damageSlowTimeScale;
        public float DamageSlowDuration => damageSlowDuration;
        public float DamageSlowRecovery => damageSlowRecovery;
        public float DamageShakeAmplitude => damageShakeAmplitude;
        public float DamageShakeDuration => damageShakeDuration;
        public float DamageZoom => damageZoom;
        public float DamageZoomDuration => damageZoomDuration;
        public float DamageFlashOpacity => damageFlashOpacity;
        public float DamageFlashDuration => damageFlashDuration;
        public float DamageVignetteOpacity => damageVignetteOpacity;
        public float DamageScreenDuration => damageScreenDuration;
        public LayerMask TargetMask => targetMask;
        public LayerMask ObstacleMask => obstacleMask;
        public bool TryValidate() => (!enableCombo || comboLength >= 1) && NonNegative(windup) && Positive(activeDuration) && NonNegative(recovery) &&
            Positive(comboWindow) && Positive(reach) && Positive(width) && NonNegative(lightKnockbackSpeed) && Positive(lightKnockbackDeceleration) &&
            NonNegative(knockbackSpeed) && Positive(knockbackDeceleration) &&
            NonNegative(launchSpeed) && Positive(finisherDamageMultiplier) && finisherDamageMultiplier >= 1f &&
            Positive(finisherLaunchMultiplier) && finisherLaunchMultiplier >= 1f && NonNegative(slamHoverDuration) && Positive(slamSpeed) && Positive(slamKnockdownSpeed) && Positive(shockwaveRadius) &&
            Positive(shockwaveDuration) && Positive(slamTimeout) && NonNegative(emergenceSpeed) &&
            Positive(forcedDuration) && NonNegative(hitStun) && NonNegative(attackBufferTime) &&
            NonNegative(damageInvulnerability) && NonNegative(damageKnockbackSpeed) && NonNegative(damageKnockbackDuration) &&
            NonNegative(damageKnockbackLift) && NonNegative(lightHitGlitchDelay) &&
            NonNegative(sideStepDistance) && NonNegative(sideStepTime) && NonNegative(strongStepDistance) && NonNegative(strongStepTime) &&
            ValidSweep(firstSwingSweep) && ValidSweep(secondSwingSweep) && ValidSweep(spinSweep) && ValidSweep(airSecondSweep) &&
            ValidSweep(liftSweep) && ValidSweep(slamSweep) &&
            NonNegative(recoilSpeed) && NonNegative(recoilDuration) && NonNegative(finisherRecoilSpeed) &&
            NonNegative(finisherRecoilDuration) && NonNegative(airRecoilMultiplier) && airRecoilMultiplier <= 1f &&
            NonNegative(hitStopDuration) && NonNegative(heavyHitStopDuration) && NonNegative(slamHitStopDuration) && NonNegative(strongHitStopDuration) &&
            NonNegative(shakeAmplitude) && NonNegative(heavyShakeAmplitude) && NonNegative(slamShakeAmplitude) &&
            NonNegative(shakeDuration) && Positive(shakeFrequency) && NonNegative(killHitStopBonus) &&
            Positive(finalBlowSlowTimeScale) && finalBlowSlowTimeScale <= 1f && NonNegative(finalBlowSlowDuration) &&
            NonNegative(finalBlowSlowRecovery) && NonNegative(finisherGlitchDuration) &&
            NonNegative(damageSlowTimeScale) && damageSlowTimeScale <= 1f &&
            NonNegative(damageSlowDuration) && NonNegative(damageSlowRecovery) && NonNegative(damageShakeAmplitude) && NonNegative(damageShakeDuration) &&
            NonNegative(damageZoom) && damageZoom <= .2f && NonNegative(damageZoomDuration) &&
            NonNegative(damageFlashOpacity) && damageFlashOpacity <= 1f && NonNegative(damageFlashDuration) &&
            NonNegative(damageVignetteOpacity) && damageVignetteOpacity <= 1f && NonNegative(damageScreenDuration);
        private static bool Positive(float value) => value > 0f && !float.IsInfinity(value);
        private static bool NonNegative(float value) => value >= 0f && !float.IsInfinity(value);
        private static bool ValidSweep(SwingSweep sweep) => NonNegative(sweep.radii.x) && NonNegative(sweep.radii.y) &&
            sweep.from >= sweep.to && !float.IsInfinity(sweep.center.x) && !float.IsInfinity(sweep.center.y) &&
            !float.IsNaN(sweep.lean) && !float.IsInfinity(sweep.lean);
    }
}
