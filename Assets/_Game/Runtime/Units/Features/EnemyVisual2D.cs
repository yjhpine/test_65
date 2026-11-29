using UnityEngine;
using ActionPlatformer.Presentation;
using ActionPlatformer.Units.Fsm;

namespace ActionPlatformer.Units.Features
{
    [DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer), typeof(Animator))]
    public sealed class EnemyVisual2D : MonoBehaviour
    {
        [SerializeField] private EnemyCombat2D stateSource;
        [SerializeField] private bool spriteFacesRight = true;
        private VfxManager effects;
        private SfxManager audio;
        private EffectOwnerHandle effectOwner,audioOwner;
        public EnemyVfxProfile EffectsProfile => vfxProfile;
        public EffectOwnerHandle EffectOwner => effectOwner;
        public VfxManager Effects => effects;
        [SerializeField] private ActionPlatformer.Presentation.EnemyVfxProfile vfxProfile;
        [SerializeField] private ActionPlatformer.Presentation.EnemySfxProfile sfxProfile;
        [Tooltip("Shared red danger zone stretched over the coming attack (Data/Presentation/AttackZone).")]
        [SerializeField] private AttackZoneProfile attackZone;
        private readonly AttackZoneOwner zone = new AttackZoneOwner();
        public Transform AttackZoneRoot => zone.SessionRoot;
        private float preparationSeen;
        private SpriteRenderer spriteRenderer;
        private Animator animator;
        private UnitHealth health;
        private Rigidbody2D body;
        private uint damageVersion, blockVersion, shotVersion;
        private float blockUntil, shotUntil;
        private string animationName;
        private Color originalColor;
        private SurveillanceTurretVisual turretVisual;
        private ShieldSoldierVisual shieldVisual;
        private EnemyLaserVisual laserVisual;
        private Vector2 shotEmitter;
        private bool shotVertical;
        private Quaternion restingRotation;
        private static readonly int ActionTimeHash = Animator.StringToHash("ActionTime");
        private HitLean hitLean = HitLean.Idle;
        // The drone's visual recoil after a hit: leans away from the blow and eases back in 0.12 s of unscaled time.
        private struct HitLean
        {
            public static HitLean Idle => new HitLean { at = double.NegativeInfinity };
            private double at; private float lean;
            public void Hit(float direction) { at = Time.unscaledTimeAsDouble; lean = direction; }
            public Quaternion Rotation(Quaternion resting, bool dead)
            {
                float recoil = dead ? 0f : Mathf.Clamp01(1f - (float)(Time.unscaledTimeAsDouble - at) / .12f);
                return resting * Quaternion.Euler(0, 0, lean * 8f * recoil * recoil);
            }
        }
        private float Urgency(IEnemyActionState state, EnemyFsmDefinition settings) =>
            TelegraphUrgency.Ramp(state.Phase == EnemyPhase.Preparing, state.Elapsed, state.Progress, settings.AimLockDuration, ref preparationSeen);
        private void Awake()
        {
            spriteRenderer = GetComponent<SpriteRenderer>(); animator = GetComponent<Animator>();
            health = stateSource.GetComponent<UnitHealth>(); body = stateSource.GetComponent<Rigidbody2D>();
            originalColor = spriteRenderer.color;
            restingRotation = transform.localRotation;
            turretVisual = GetComponent<SurveillanceTurretVisual>();
            if (turretVisual != null) turretVisual.Initialize(spriteRenderer, animator);
            shieldVisual = GetComponent<ShieldSoldierVisual>();
            if (shieldVisual != null) shieldVisual.Initialize(animator, health.DamageVersion, stateSource.BlockVersion);
            laserVisual = GetComponent<EnemyLaserVisual>();
            if (laserVisual != null) laserVisual.Initialize(spriteRenderer);
            EnsureEffects();
        }
        private void EnsureEffects()
        {
            if(effects==null || !effects.IsValid(effectOwner)) {
                effects=EffectsRuntime.Vfx;
                if(effects!=null)effectOwner=effects.RegisterOwner(transform,vfxProfile,spriteRenderer);
            }
            if(audio==null || !audio.IsValid(audioOwner)) {
                audio=EffectsRuntime.Sfx;
                if(audio!=null)audioOwner=audio.RegisterOwner(transform,sfxProfile);
            }
            zone.Ensure(transform,attackZone,spriteRenderer);
        }
        private void LateUpdate()
        {
            EnsureEffects();
            var state = stateSource.State; var settings = stateSource.Settings;
            if (state == null || settings == null || !stateSource.isActiveAndEnabled || !health.Owner.isActiveAndEnabled) { Hide(); return; }
            bool dead = !health.IsAlive || state.Phase == EnemyPhase.Death;
            if (damageVersion != health.DamageVersion)
            {
                damageVersion = health.DamageVersion;
                if (settings.LeansOnHit)
                    hitLean.Hit(health.LastDamage.HasDirection && Mathf.Abs(health.LastDamage.Direction.x) > .01f
                        ? -Mathf.Sign(health.LastDamage.Direction.x) : -state.Facing);
            }
            // Visual recoil only: leave the body, FSM and firing animation/timing untouched.
            if (settings.LeansOnHit) transform.localRotation = hitLean.Rotation(restingRotation, dead);
            if (blockVersion != stateSource.BlockVersion) { blockVersion = stateSource.BlockVersion; blockUntil = Time.time + .12f; }
            if (shotVersion != stateSource.ShotVersion)
            {
                shotVersion = stateSource.ShotVersion; shotUntil = Time.time + settings.BeamDisplayDuration;
                audio?.PlayShot(audioOwner);
                shotEmitter = stateSource.Center; shotVertical = state.Vertical;
            }
            // Shield art is drawn for each side (the shield shows its back when facing right), so it is never mirrored.
            spriteRenderer.flipX = shieldVisual == null && (state.Facing > 0f) != spriteFacesRight;
            Color color = originalColor; // UnitDamageFlash owns the short, unscaled hit brightness.
            // The shield art has no death frames: its still pose fades out over the death delay.
            if (shieldVisual != null && state.Phase == EnemyPhase.Death)
                color.a *= 1f - (settings.DeathDuration <= 0f ? 1f : Mathf.Clamp01(state.Elapsed / settings.DeathDuration));
            spriteRenderer.color = color;
            string desired = dead ? "Death" : state.Phase == EnemyPhase.Dash || Time.time < shotUntil ? "Attack" :
                state.Phase == EnemyPhase.Idle && body.linearVelocity.sqrMagnitude > .04f ? "Run" : "Idle";
            float actionTime = dead ? (settings.DeathDuration <= 0f ? 1f : state.Elapsed / settings.DeathDuration) :
                state.Phase == EnemyPhase.Dash ? state.Progress : 1f - (shotUntil - Time.time) / settings.BeamDisplayDuration;
            if (turretVisual != null && settings.Pattern == EnemyPattern.Surveillance)
                turretVisual.Render(state, Time.time < shotUntil, dead, actionTime,
                    stateSource.LastShot.End - stateSource.LastShot.Start);
            else if (shieldVisual != null && settings.Pattern == EnemyPattern.Shield)
                shieldVisual.Render(state, dead, actionTime, body.linearVelocity.sqrMagnitude > .04f,
                    stateSource.Target != null || state.Phase != EnemyPhase.Idle, health.DamageVersion, stateSource.BlockVersion);
            else
            {
                if (desired != animationName) { animationName = desired; animator.Play(desired, 0, 0f); }
                animator.SetFloat(ActionTimeHash, Mathf.Clamp01(actionTime));
            }
            Hide(); if (dead) return;
            Vector2 center = stateSource.Center;
            if (settings.HasShield)
            {
                bool warning = state.Phase == EnemyPhase.Preparing || state.Phase == EnemyPhase.Dash || state.Phase == EnemyPhase.Strike;
                // No shield bar while it is down (launched/slammed).
                if (stateSource.Guarding)
                    Draw(EnemyEffectShape.Shield, center + Vector2.right * state.Facing * .58f, new Vector2(.09f, 1.5f), 0,
                        Time.time < blockUntil ? Color.white : warning ? Color.Lerp(Color.cyan, new Color(1f,.35f,.05f), state.Progress) : new Color(.12f,.6f,1f,.8f));
                // The danger zone covers what is coming: the strike reach or the fixed rush path.
                if (state.Phase == EnemyPhase.Preparing)
                {
                    stateSource.ShieldAttackArea(state.Facing, out var area, out var size);
                    zone.Show(area, size, 0f, Urgency(state, settings));
                }
            }
            if (settings.Pattern == EnemyPattern.Surveillance && state.Phase == EnemyPhase.Preparing)
                Draw(EnemyEffectShape.Scan, center + new Vector2(-.5f + state.Progress * .5f, .82f), new Vector2(Mathf.Max(.015f,state.Progress), .07f), 0, Color.yellow);
            if (Time.time < shotUntil)
            {
                if (laserVisual == null || !laserVisual.ShowShot(stateSource.LastShot, shotEmitter, shotVertical, actionTime))
                    DrawBeam(stateSource.LastShot, new Color(1f,.85f,.25f));
            }
            else if (!settings.HasShield && (state.Phase == EnemyPhase.Preparing || state.Phase == EnemyPhase.Locked))
            {
                var preview = stateSource.CalculateBeam(state.Aim, state.Vertical);
                bool locked = state.Phase == EnemyPhase.Locked;
                // The danger zone is the beam's own strip (same EnemyBeam the hit uses), so it ends where the beam is clipped.
                zone.Show(preview.Center, new Vector2(preview.Length, preview.Width), preview.AngleDegrees, Urgency(state, settings));
                laserVisual?.ShowCharge(preview, stateSource.Center, state.Vertical, locked ? 1 : state.Progress);
            }
        }
        private void DrawBeam(EnemyBeam value, Color color)
        {
            Draw(EnemyEffectShape.Beam, value.Center, new Vector2(value.Length, value.Width), value.AngleDegrees, color);
        }
        private void Draw(EnemyEffectShape shape,Vector2 position,Vector2 size,float angle,Color color)
            => effects?.SubmitShape(effectOwner,shape,position,size,angle,color);
        private void Hide() { effects?.HideEnemy(effectOwner); zone.Hide(); }
        private void OnDisable()
        {
            audio?.ReleaseOwner(audioOwner); audioOwner=default;
            hitLean = HitLean.Idle;
            transform.localRotation = restingRotation;
            Hide(); effects?.ReleaseOwner(effectOwner); effectOwner=default; blockUntil = shotUntil = 0f; animationName = null;
            zone.Release(); preparationSeen = 0f;
            if (stateSource != null) { blockVersion = stateSource.BlockVersion; shotVersion = stateSource.ShotVersion; }
            if (health != null) damageVersion = health.DamageVersion;
            if (shieldVisual != null) shieldVisual.ResetPresentation(damageVersion, blockVersion);
            if (spriteRenderer != null) { spriteRenderer.color = originalColor; spriteRenderer.flipX = shieldVisual == null && !spriteFacesRight; }
        }
    }
}
