using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ActionPlatformer.Player
{
    [RequireComponent(typeof(PlayerInput), typeof(Rigidbody2D), typeof(CapsuleCollider2D))]
    public sealed class PlayerUnit : Unit, IPlayerActionState, IUnitRepositionState, IUnitViewSource, ICharacterMotionState, IUnitHitAbsorber
    {
        [SerializeField] private PlayerTuning tuning;
        [SerializeField] private LayerMask groundMask = 1;
        [SerializeField] private PlayerVisual visual;
        [SerializeField] private GlitchTuning glitchTuning;
        [SerializeField] private ShieldTuning shieldTuning;
        [SerializeField] private StrongStrikeTuning strongTuning;
        [SerializeField] private GrabTuning grabTuning;
        [SerializeField] private PlayerCombatTuning combatTuning;
        [SerializeField] private Camera aimCamera;
        [Tooltip("Optional camera overlay material for player damage flashes and vignette.")]
        [SerializeField] private Material damageScreenMaterial;
        [SerializeField] private bool reducedMotion;
        public bool ReducedMotion => reducedMotion;
        private readonly System.Collections.Generic.Queue<UnitDamageResult> pendingDamageFeedback =
            new System.Collections.Generic.Queue<UnitDamageResult>();
        private double hitVisualStartedAt = double.NegativeInfinity;
        private UnitDamageResult visualDamage;
        [Tooltip("Time to display Die before deactivating the player. UnitHealth Deactivate On Death must be off.")]
        [SerializeField, Min(0f)] private float deathDuration = 0.7f;
        private double deathStartedAt = double.NegativeInfinity;
        private PlayerInputReader inputReader;
        private IPlayerInputSource input;
        private readonly InputBuffer jumpBuffer = new InputBuffer();
        private float horizontalInput;
        private bool jumpHeld;
        private double lastGroundedAt = double.NegativeInfinity;
        private bool jumpGraceAvailable;
        // Attack recoil: queued on the hit's physics step, applied from the next one (after the hit stop),
        // its speed falling linearly to zero over the duration.
        private bool recoilQueued;
        private float queuedRecoilVelocity, queuedRecoilDuration;
        private float recoilVelocity, recoilDuration, recoilRemaining;
        // Damage knockback reuses the recoil step (no jump-hold gravity cut) and starts with a small hop.
        private bool recoilIsKnockback, knockbackHopPending;
        // Real-time protection after a hit; see PlayerCombatTuning.DamageInvulnerability.
        private float invulnerableRemaining;
        private bool pendingJumpRelease;
        private bool pendingGlitch, pendingAttack, pendingCancel, pendingShield, pendingGrab, pendingThrow;
        private Vector2 throwAim, holdAim;
        // Set while the world is stopped (pause, not a hit stop): a button let go meanwhile ends the charge.
        private bool chargeSuspended;
        // A charged release waits for the first step that allows a new attack.
        private bool strongBuffered;
        private Vector2 strongAim;
        private Vector2 chargeAim;
        private uint strongCount;
        private readonly System.Collections.Generic.List<UnitHealth> struckByStrong = new System.Collections.Generic.List<UnitHealth>(8);
        private GlitchRequest glitchRequest;
        // A Shift press while a swing cannot be left yet (windup, active, slam descent): the latest one is kept,
        // with the target and direction aimed at the press, and runs once the attack allows repositioning.
        private bool bufferedGlitch;
        private GlitchRequest bufferedGlitchRequest;
        private UnitHealth health;
        private uint observedDamage;
        private float facing = 1f;
        private UnitHealth lockOnTarget;
        private bool hasAim;
        private Vector2 aimScreenPosition;
        private const float AimFacingDeadZone = 0.1f;
        private int controlLocks;
        private System.IDisposable transferLock;
        private Vector2 transferOrigin;
        public bool IsScriptedTransferring => transferLock != null;
        public bool IsControlLocked => controlLocks > 0;
        public bool HasLockOn => lockOnTarget != null;
        public UnitHealth LockOnTarget => lockOnTarget;
        public Bounds LockOnBounds => lockOnTarget != null && UnitPhysics2D.Body(lockOnTarget) != null ? UnitPhysics2D.Body(lockOnTarget).bounds : default;
        // Relinquish external camera control before applying a new damage presentation.
        public event System.Action ControlInterrupted;
        // Local observers may react to the same input; normal combat glitch selection stays here.
        public event System.Action GlitchPressed;
        public System.IDisposable AcquireControlLock() => AcquireControlLock(false);
        private System.IDisposable AcquireControlLock(bool preserveGlitchCooldown)
        {
            if (controlLocks++ == 0) { lockOnTarget = null; ClearActions(preserveGlitchCooldown); Motor?.StopHorizontal(); }
            return new ControlLock(this);
        }

        public bool BeginScriptedTransfer()
        {
            if (!isActiveAndEnabled || Motor == null || health == null || !health.IsAlive || IsControlLocked) return false;
            transferLock = AcquireControlLock(true);
            visual?.ResetActions();
            transferOrigin = Motor.Position;
            Motor.BeginTransfer();
            visual?.PresentTransferSound();
            unchecked { RepositionVersion++; }
            return true;
        }

        public void SetScriptedTransferPosition(Vector2 position)
        {
            if (IsScriptedTransferring && float.IsFinite(position.x) && float.IsFinite(position.y))
                Motor.Relocate(position, Vector2.zero);
        }

        public void EndScriptedTransfer(bool completed = false)
        {
            if (transferLock == null) return;
            if (!completed) Motor?.Relocate(transferOrigin, Vector2.zero);
            Motor?.EndTransfer();
            transferLock.Dispose();
            transferLock = null;
        }

        public void PresentTransferSpark(Vector2 point) => visual?.PresentTransferSpark(point);
        private sealed class ControlLock : System.IDisposable
        {
            private PlayerUnit owner;
            public ControlLock(PlayerUnit owner) { this.owner = owner; }
            public void Dispose()
            {
                if (owner == null) return;
                owner.controlLocks--;
                owner.ClearJumpState();
                owner.pendingGlitch = owner.pendingAttack = owner.pendingCancel = owner.bufferedGlitch = owner.pendingGrab = false;
                owner.pendingThrow = false;
                owner = null;
            }
        }

        public uint RepositionVersion { get; private set; }
        public CharacterMotor2D Motor { get; private set; }
        public Vector2 Velocity => Motor == null ? Vector2.zero : Motor.Velocity;
        public bool IsGrounded => Motor != null && Motor.IsGrounded;
        public PlayerGlitch Glitch { get; private set; }
        public PlayerShield Shield { get; private set; }
        public PlayerCharge Charge { get; private set; }
        public PlayerGrab Grab { get; private set; }
        private bool IsHoldingEnemy => Grab != null && Grab.IsHolding;
        public PlayerCombat Combat { get; private set; }
        public PlayerImpactFeedback Feedback { get; private set; }
        public GlitchPreview GlitchPreview { get; private set; }
        public bool IsUnderground => Glitch != null && Glitch.IsUnderground;
        public bool CanEmerge => Glitch != null && Glitch.CanEmerge;
        public Vector2 UndergroundPosition => Glitch == null ? Vector2.zero : Glitch.UndergroundPosition;
        public Vector2 GroundMarkerPosition => Glitch == null ? Vector2.zero : Glitch.GroundMarkerPosition;
        public float Facing => Combat != null && Combat.IsAttacking ? Combat.Facing : facing;
        public PlayerAttackPhase AttackPhase => Combat == null ? PlayerAttackPhase.Ready : Combat.Phase;
        public PlayerAttackPresentation AttackPresentation => Combat == null ? default : Combat.GetPresentation(Time.timeAsDouble);
        public PlayerGlitchPresentation GlitchPresentation => Glitch == null ? default : Glitch.Presentation;
        public Bounds AttackBounds => Combat == null ? default : Combat.AttackBounds;
        public PlayerShockwave Shockwave => Combat == null ? default : Combat.GetShockwave(Time.timeAsDouble);
        public Camera AimCamera => aimCamera;
        Camera IUnitViewSource.View => aimCamera;
        public float GlitchMaxDistance => glitchTuning != null ? glitchTuning.MaxDistance : 0f;
        // Shared combo progress for the HUD: executed strikes in the live chain and the strike count of a full combo.
        public int ComboCount => Combat == null ? 0 : Combat.ComboCount(Time.timeAsDouble);
        public int ComboLength => Combat == null ? 0 : Combat.ComboLength;
        // Called by the stage when a kill clears the current enemy group.
        public void PresentFinalBlow() { if (isActiveAndEnabled) Feedback?.PlayFinalBlow(Time.unscaledTimeAsDouble); }
        public void SetAimCamera(Camera camera)
        {
            aimCamera = camera;
            Feedback?.SetCamera(camera);
            Glitch?.SetView(camera);
        }
        public PlayerReactionPresentation ReactionPresentation
        {
            get
            {
                if (!isActiveAndEnabled || health == null) return default;
                bool dying = !health.IsAlive;
                bool invulnerable = !dying && invulnerableRemaining > 0f;
                float duration = dying ? Mathf.Max(0f, deathDuration) : .12f;
                double started = dying ? deathStartedAt : hitVisualStartedAt;
                double elapsed = (dying ? Time.timeAsDouble : Time.unscaledTimeAsDouble) - started;
                if (!dying && (duration <= 0f || elapsed >= duration)) return new PlayerReactionPresentation { Invulnerable = invulnerable };
                return new PlayerReactionPresentation { Kind = dying ? PlayerReaction.Die : PlayerReaction.Hit,
                    Version = health.DamageVersion, HasDirection = visualDamage.HasDirection, Direction = visualDamage.Direction,
                    Progress = double.IsNegativeInfinity(started) ? 0f :
                        duration > 0f ? Mathf.Clamp01((float)(elapsed / duration)) : 1f, Invulnerable = invulnerable };
            }
        }

        private readonly System.Collections.Generic.List<Collider2D> burstOverlaps = new System.Collections.Generic.List<Collider2D>(16);
        private readonly System.Collections.Generic.List<RaycastHit2D> burstRays = new System.Collections.Generic.List<RaycastHit2D>(16);

        // A hit the raised shield takes: no damage, the same protection a hit grants, and a burst next physics step.
        bool IUnitHitAbsorber.TryAbsorb(Vector2 direction)
        {
            if (Shield == null || !isActiveAndEnabled || !Shield.Absorb(Time.timeAsDouble)) return false;
            if (combatTuning != null && combatTuning.DamageInvulnerability > 0f)
            {
                invulnerableRemaining = combatTuning.DamageInvulnerability;
                health.SetInvulnerable(true);
            }
            return true;
        }

        private void UpdateCharge(PlayerCommand command)
        {
            if (Charge == null) return;
            if (Time.timeScale <= 0f && (Feedback == null || !Feedback.IsHitStopped))
            {
                chargeSuspended = true;
                return;
            }
            if (chargeSuspended && !command.AttackHeld) Charge.Cancel();
            chargeSuspended = false;
            if (IsControlLocked || IsUnderground)
            {
                Charge.Cancel();
                return;
            }
            double now = Time.timeAsDouble;
            if (command.AttackPressed) Charge.Press(now);
            Charge.Hold(command.AttackHeld, now);
            if (Charge.IsCharging(now)) chargeAim = AimDirection(command);
            if (!Charge.ConsumeRelease()) return;
            strongBuffered = true;
            strongAim = AimDirection(command);
        }

        public ChargePresentation ChargePresentation
        {
            get
            {
                double now = Time.timeAsDouble;
                if (Charge == null || !Charge.IsCharging(now)) return default;
                return new ChargePresentation { Active = true, Ready = Charge.IsReady(now), Progress = Charge.Progress(now),
                    Direction = chargeAim };
            }
        }

        public Vector2 StrongDirection => Combat != null ? Combat.StrongDirection : default;

        public HoldPresentation HoldPresentation =>
            IsHoldingEnemy ? new HoldPresentation { Holding = true, Direction = holdAim } : default;

        // From the body center toward the cursor; without a cursor, straight ahead.
        private Vector2 AimDirection(PlayerCommand command)
        {
            var ahead = new Vector2(Facing, 0f);
            if (!command.HasAim || aimCamera == null) return ahead;
            Ray ray = Feedback != null ? Feedback.ScreenPointToRay(command.AimScreenPosition) :
                aimCamera.ScreenPointToRay(command.AimScreenPosition);
            var plane = new Plane(Vector3.forward, new Vector3(0f, 0f, transform.position.z));
            if (!plane.Raycast(ray, out float distance)) return ahead;
            Vector2 offset = (Vector2)ray.GetPoint(distance) - BodyCenter;
            return offset.sqrMagnitude > .01f ? offset.normalized : ahead;
        }

        // F picks up an enemy, or puts down the held one; attack throws it.
        private void StepGrab(double now)
        {
            bool press = pendingGrab, throwPress = pendingThrow;
            pendingGrab = pendingThrow = false;
            if (Grab == null) return;
            if (Grab.IsHolding)
            {
                if (throwPress)
                {
                    if (Mathf.Abs(throwAim.x) > .05f) facing = Mathf.Sign(throwAim.x);
                    Grab.Throw(BodyCenter, throwAim, PresentBurstHit);
                }
                else if (press) Grab.PutDown(BodyCenter, facing);
                return;
            }
            if (!press) return;
            // Not while attacking, underground, or with the shield up.
            if (IsUnderground || IsControlLocked || (Combat != null && Combat.IsAttacking) ||
                (Shield != null && Shield.Phase == ShieldPhase.Active)) return;
            if (!Grab.TryGrab(BodyCenter, facing, now)) return;
            // Only walking and jumping while holding: drop anything queued.
            lockOnTarget = null;
            Charge?.Cancel();
            strongBuffered = false;
            Combat?.ClearBufferedAttack();
            pendingAttack = pendingGlitch = bufferedGlitch = false;
        }

        // The held enemy goes where the player will be after this physics step.
        private void CarryHeld()
        {
            if (IsUnderground) Grab?.Release();
            if (Grab == null || Motor == null || ReferenceEquals(Grab.Held, null)) return;
            Grab.Carry(BodyCenter, facing, Time.timeAsDouble, Motor.Velocity * Time.fixedDeltaTime);
        }

        private void PerformStrongStrike(Vector2 direction)
        {
            unchecked { strongCount++; }
            float speed = strongTuning.LaunchSpeed;
            // Unless aimed down, a little lift so ground enemies fly.
            var velocity = new Vector2(direction.x * speed,
                direction.y > -.3f ? Mathf.Max(direction.y * speed, strongTuning.LaunchLift) : direction.y * speed);
            int hits = PlayerLaunchStrike.Execute(this, BodyCenter, strongTuning.Radius, strongTuning.Damage,
                strongTuning.TargetMask, strongTuning.ObstacleMask, _ => velocity, strongTuning.LaunchMaxDuration,
                0x40000000u | strongCount, Combat.Facing, burstOverlaps, burstRays, PresentBurstHit, struckByStrong);
            if (hits > 0) Feedback?.Play(new PlayerImpact(direction, PlayerImpactStrength.Heavy), Time.unscaledTimeAsDouble, false);
            // A short chase: glitches to the struck enemies ignore the distance limit.
            if (struckByStrong.Count > 0) Glitch?.ExemptRange(struckByStrong, Time.timeAsDouble + strongTuning.ChaseWindow);
        }

        private void StepShield(double now)
        {
            bool pressed = pendingShield;
            pendingShield = false;
            if (Shield == null) return;
            if (pressed) Shield.TryPress(now, health.IsAlive && !IsControlLocked && !IsUnderground);
            Shield.Tick(now);
            if (Shield.ConsumeBurst()) Burst();
        }

        private uint executedBursts;
        private Vector2 lastBurstCenter;

        public ShieldPresentation ShieldPresentation => Shield == null ? default : new ShieldPresentation
        {
            Active = Shield.Phase == ShieldPhase.Active, Remaining01 = Shield.Remaining01(Time.timeAsDouble),
            BurstVersion = executedBursts, BurstCenter = lastBurstCenter, BurstRadius = shieldTuning.BurstRadius
        };

        private void Burst()
        {
            lastBurstCenter = BodyCenter;
            unchecked { executedBursts++; }
            int hits = ShieldBurst.Execute(this, BodyCenter, facing, shieldTuning, burstOverlaps, burstRays, PresentBurstHit);
            if (hits > 0) Feedback?.Play(new PlayerImpact(Vector2.up, PlayerImpactStrength.Heavy), Time.unscaledTimeAsDouble, false);
        }

        // Burst hits and wall kills reuse the attack hit effects; a kill adds its own hit stop.
        private void PresentBurstHit(PlayerHitPresentation hit)
        {
            if (!this || !isActiveAndEnabled) return;
            visual?.PresentHit(hit);
            Feedback?.PlayHit(hit, Time.unscaledTimeAsDouble);
            if (hit.Killed) Feedback?.Play(new PlayerImpact(hit.Direction, PlayerImpactStrength.Heavy, true), Time.unscaledTimeAsDouble, false);
        }

        protected override bool TryInitializeUnit()
        {
            if (tuning == null) { Debug.LogError("Player tuning is missing.", this); return false; }
            Motor = new CharacterMotor2D(GetComponent<Rigidbody2D>(), GetComponent<CapsuleCollider2D>(), tuning, groundMask);
            inputReader = new PlayerInputReader(GetComponent<PlayerInput>());
            input = inputReader;
            TryGetComponent(out health);
            // Movement, combat and repositioning can be configured independently.
            if (glitchTuning != null || combatTuning != null)
            {
                if (health == null || (glitchTuning != null && !glitchTuning.TryValidate()) ||
                    (combatTuning != null && !combatTuning.TryValidate()))
                { Debug.LogError("Configured player actions need valid tuning and UnitHealth.", this); return false; }
                var body = GetComponent<CapsuleCollider2D>();
                if (glitchTuning != null) { Glitch = new PlayerGlitch(this, health, Motor, body, glitchTuning); Glitch.SetView(aimCamera); }
                if (combatTuning != null)
                    Combat = new PlayerCombat(this, body, combatTuning,
                        combatTuning.EnableCombo ? new SequentialComboRule(combatTuning.ComboLength, combatTuning.RetainComboOnTargetChange) : null,
                        combatTuning.EnablePositionAttacks ? new PositionAttackSelector(combatTuning) : null,
                        combatTuning.EnableHitReactions ? new GroundHitReaction(combatTuning) : null);
            }
            if (shieldTuning != null)
            {
                if (health == null || !shieldTuning.TryValidate()) { Debug.LogError("The shield needs valid tuning and UnitHealth.", this); return false; }
                Shield = new PlayerShield(shieldTuning);
            }
            if (grabTuning != null)
            {
                if (health == null || !grabTuning.TryValidate()) { Debug.LogError("Grabbing needs valid tuning and UnitHealth.", this); return false; }
                Grab = new PlayerGrab(this, GetComponent<CapsuleCollider2D>(), grabTuning);
            }
            if (strongTuning != null && Combat != null)
            {
                if (!strongTuning.TryValidate()) { Debug.LogError("The strong strike needs valid tuning.", this); return false; }
                Charge = new PlayerCharge(strongTuning);
            }
            if (combatTuning != null) Feedback = new PlayerImpactFeedback(combatTuning, aimCamera, damageScreenMaterial);
            if (health != null) health.DamageApplied += OnDamageApplied;
            SetReducedMotion(reducedMotion);
            if (visual != null) visual.Initialize(Motor, this);
            return true;
        }

        public void SetInputSource(IPlayerInputSource source) => input = source ?? inputReader;

        public void SetReducedMotion(bool value)
        {
            reducedMotion = value;
            if (Feedback != null) Feedback.ReducedMotion = value;
            if (visual != null) visual.SetReducedMotion(value);
        }

        private void OnDamageApplied(UnitDamageResult result)
        {
            if (!isActiveAndEnabled || result.HealthLost <= 0) return;
            pendingDamageFeedback.Enqueue(result);
            // Protection starts with the hit itself, so a second enemy blow in the same step is already ignored.
            if (health.IsAlive && combatTuning != null && combatTuning.DamageInvulnerability > 0f)
            {
                invulnerableRemaining = combatTuning.DamageInvulnerability;
                health.SetInvulnerable(true);
            }
        }

        // Real time, so the hit's own slow motion is part of it; a stopped world (pause, cutscene, hit stop) is not.
        private void TickInvulnerability()
        {
            if (invulnerableRemaining <= 0f || Time.timeScale <= 0f) return;
            invulnerableRemaining -= Time.unscaledDeltaTime;
            if (invulnerableRemaining <= 0f) ClearInvulnerability();
        }

        private void ClearInvulnerability()
        {
            invulnerableRemaining = 0f;
            if (health != null) health.SetInvulnerable(false);
        }

        // An enemy hit pushes the player away from its source with a small hop; damage without a source does not.
        private void StartKnockback(UnitDamageResult damage)
        {
            if (combatTuning == null || !damage.HasDirection || damage.HealthLost <= 0) return;
            float speed = combatTuning.DamageKnockbackSpeed, duration = combatTuning.DamageKnockbackDuration;
            if (speed <= 0f || duration <= 0f) return;
            // A blow from straight above or below still pushes, away from where the player faces.
            float side = Mathf.Abs(damage.Direction.x) > .01f ? Mathf.Sign(damage.Direction.x) : -facing;
            recoilQueued = false;
            recoilIsKnockback = true;
            recoilVelocity = side * speed;
            recoilDuration = recoilRemaining = duration;
            knockbackHopPending = true;
        }

        private void PresentDamage()
        {
            while (pendingDamageFeedback.Count > 0)
            {
                visualDamage = pendingDamageFeedback.Dequeue();
                // A light hit shows the damage screen and sound but no hit pose or freeze; the action goes on.
                if (visualDamage.Light && !visualDamage.Killed)
                {
                    Feedback?.PlayLightDamage(visualDamage.Direction, Time.unscaledTimeAsDouble);
                    visual?.NotifyDamage();
                    continue;
                }
                hitVisualStartedAt = Time.unscaledTimeAsDouble;
                Feedback?.PlayDamage(visualDamage.Direction, Time.unscaledTimeAsDouble);
                visual?.NotifyDamage();
            }
        }

        protected override void OnUnitUpdate()
        {
            if (Feedback != null && Feedback.ReducedMotion != reducedMotion) SetReducedMotion(reducedMotion);
            Feedback?.Tick(Time.unscaledTimeAsDouble);
            TickInvulnerability();
            if (!UpdateReactions(Time.timeAsDouble)) return;
            if (IsScriptedTransferring) return;
            PlayerCommand command = IsControlLocked ? default : input.Sample();
            if (command.GlitchPressed) GlitchPressed?.Invoke();
            GlitchPreview = default;
            SetMovementInput(command.Move.x, command.JumpHeld);
            hasAim = command.HasAim;
            aimScreenPosition = command.AimScreenPosition;
            // Locomotion owns idle facing; the cursor is consulted only when an attack can start.
            if ((Combat == null || !Combat.IsAttacking) && Mathf.Abs(command.Move.x) > 0.01f)
                facing = Mathf.Sign(command.Move.x);
            // A glitch lock-on wins over movement and the cursor: the player keeps facing the target (backpedaling).
            ApplyLockOn();
            if (IsUnderground)
            {
                if (command.JumpPressed) pendingCancel = true;
            }
            else
            {
                if (Combat == null || !Combat.BlocksMovement(Motor.IsGrounded))
                {
                    if (command.JumpPressed) RequestJump();
                }
                // Releasing an existing jump still cuts its height during an air swing.
                if (command.JumpReleased && (Combat == null || !Combat.BlocksMovement(Motor.IsGrounded)))
                    RequestJumpRelease();
                if ((command.HasAim || command.GlitchPressed) && Glitch != null && aimCamera != null && !IsHoldingEnemy)
                {
                    Ray ray = Feedback != null ? Feedback.ScreenPointToRay(command.AimScreenPosition) :
                        aimCamera.ScreenPointToRay(command.AimScreenPosition);
                    var plane = new Plane(Vector3.forward, new Vector3(0f, 0f, transform.position.z));
                    if (plane.Raycast(ray, out float distance))
                    {
                        var selection = pendingGlitch ? glitchRequest : Glitch.Select(ray.GetPoint(distance));
                        var preview = Glitch.Preview(selection, Time.timeAsDouble);
                        if (preview.CanExecute && (!CanReposition(Time.timeAsDouble) || health.DamageVersion != observedDamage))
                        { preview.CanExecute = false; preview.Reason = GlitchBlockReason.Busy; }
                        // Not a barrier: a usable glitch out of or into an active domain is marked lethal and still runs.
                        if (preview.CanExecute && GlitchHazards.Count > 0)
                            preview.Lethal = GlitchHazards.Contains(BodyCenter) || GlitchHazards.Contains(preview.Bounds.center);
                        GlitchPreview = preview;
                        if (command.GlitchPressed && !pendingGlitch && CanReposition(Time.timeAsDouble))
                        {
                            glitchRequest = selection;
                            pendingGlitch = true;
                            bufferedGlitch = false;
                        }
                        // Pressed mid-swing: kept like the attack follow-up (Attack Buffer Time 0 turns both off).
                        else if (command.GlitchPressed && !pendingGlitch && Combat != null && Combat.IsAttacking &&
                            combatTuning.AttackBufferTime > 0f && health.DamageVersion == observedDamage)
                        {
                            bufferedGlitchRequest = selection;
                            bufferedGlitch = true;
                        }
                    }
                }
            }
            if (command.GrabPressed) pendingGrab = true;
            // While holding an enemy only walking, jumping and throwing work.
            if (IsHoldingEnemy)
            {
                Charge?.Cancel();
                holdAim = AimDirection(command);
                if (command.AttackPressed) { pendingThrow = true; throwAim = holdAim; }
                return;
            }
            if (command.ShieldPressed) pendingShield = true;
            UpdateCharge(command);
            // A glitch in this physics step changes the attack's position. Validate the attack after it executes.
            if (command.AttackPressed && !pendingAttack && (Combat != null || IsUnderground))
            {
                pendingAttack = true;
                // A press during a swing is its single follow-up; underground it becomes the emergence.
                Combat?.BufferAttack(Time.timeAsDouble);
            }
        }

        private bool CanReposition(double now) => Combat == null || Combat.CanReposition(now);
        private Vector2 BodyCenter => GetComponent<CapsuleCollider2D>().bounds.center;

        // A glitch started or ended inside an active domain kills outright; invulnerability and remaining health do not matter.
        private void DieInGlitchHazard()
        {
            pendingGlitch = pendingAttack = pendingCancel = bufferedGlitch = false;
            glitchRequest = default;
            Combat?.ClearBufferedAttack();
            if (health != null && health.IsAlive) health.ApplyDamage(health.CurrentHealth);
        }

        // Lock-on is set by a successful glitch and ends when the target is gone or farther than the tuned distance.
        private void BeginLockOn(UnitHealth target)
        {
            lockOnTarget = glitchTuning != null && glitchTuning.LockOnBreakDistance > 0f && UnitPhysics2D.IsAvailable(target) ? target : null;
        }

        private bool ApplyLockOn()
        {
            if (lockOnTarget == null) return false;
            var body = UnitPhysics2D.Body(lockOnTarget);
            if (!UnitPhysics2D.IsAvailable(lockOnTarget) || body == null || glitchTuning == null ||
                Vector2.Distance(BodyCenter, body.bounds.center) > glitchTuning.LockOnBreakDistance)
            {
                lockOnTarget = null;
                return false;
            }
            float delta = body.bounds.center.x - Motor.Position.x;
            if (Mathf.Abs(delta) > 0.01f) facing = Mathf.Sign(delta);
            return true;
        }

        private bool RefreshAimFacing()
        {
            if (ApplyLockOn()) return true;
            if (!hasAim || aimCamera == null || !float.IsFinite(aimScreenPosition.x) || !float.IsFinite(aimScreenPosition.y))
                return false;
            Ray ray = Feedback != null ? Feedback.ScreenPointToRay(aimScreenPosition) : aimCamera.ScreenPointToRay(aimScreenPosition);
            var plane = new Plane(Vector3.forward, new Vector3(0f, 0f, transform.position.z));
            if (!plane.Raycast(ray, out float distance)) return false;
            float delta = ray.GetPoint(distance).x - Motor.Position.x;
            if (Mathf.Abs(delta) > AimFacingDeadZone) facing = Mathf.Sign(delta);
            return true;
        }

        private void SetMovementInput(float horizontal, bool holdingJump)
        {
            horizontalInput = horizontal;
            jumpHeld = holdingJump;
        }

        private void RequestJump() => jumpBuffer.Push(Time.timeAsDouble);
        private void RequestJumpRelease() => pendingJumpRelease = true;

        private void FixedUpdate()
        {
            StepPhysics();
            CarryHeld();
        }

        private void StepPhysics()
        {
            if (Motor == null || tuning == null) return;
            double now = Time.timeAsDouble;
            if (!UpdateReactions(now))
            {
                Shield?.Cancel(now);
                Charge?.Cancel();
                pendingShield = false;
                ClearRecoil();
                if (isActiveAndEnabled)
                {
                    Motor.RefreshContacts();
                    Motor.StopHorizontal();
                    Motor.Simulate(0f, false, Time.fixedDeltaTime);
                }
                return;
            }
            if (IsScriptedTransferring) return;
            StepShield(now);
            StepGrab(now);
            if (recoilQueued)
            {
                recoilQueued = false;
                recoilIsKnockback = false;
                recoilVelocity = queuedRecoilVelocity;
                recoilDuration = recoilRemaining = queuedRecoilDuration;
            }
            if (knockbackHopPending)
            {
                knockbackHopPending = false;
                // Leaving the ground first keeps the push from being cut at the edge it starts beside.
                if (combatTuning.DamageKnockbackLift > 0f) Motor.SetVerticalVelocity(combatTuning.DamageKnockbackLift);
            }
            if (!IsUnderground) Motor.RefreshContacts();
            bool wasUnderground = IsUnderground;
            Glitch?.Tick(now);
            bool relocated = false;
            if (wasUnderground)
            {
                if (pendingCancel) Glitch.CancelUnderground();
                else if (IsUnderground)
                {
                    Glitch.MoveUnderground(horizontalInput, Time.fixedDeltaTime);
                    // Burrowing never shortens a swing's recovery, but it keeps running here so the emergence
                    // waits only for Ready. A press kept during it emerges once Ready.
                    Combat?.Tick(now);
                    bool emerge = pendingAttack;
                    if (Combat != null && Combat.ConsumeBufferedAttack(now)) emerge = true;
                    // An emergence is a glitch too: from the burrow marker to the surface, checked at both points.
                    if (emerge && (Combat == null || Combat.CanAttack(now)) && GlitchHazards.Count > 0 &&
                        GlitchHazards.Contains(Glitch.GroundMarkerPosition) && Glitch.WouldEmerge())
                    {
                        Glitch.CancelUnderground();
                        DieInGlitchHazard();
                        return;
                    }
                    if (emerge && (Combat == null || Combat.CanAttack(now)) && Glitch.TryEmerge())
                    {
                        unchecked { RepositionVersion++; }
                        relocated = true;
                        ClearRecoil();
                        FaceArrival();
                        Motor.RefreshContacts();
                        // Arriving inside a field kills before the emergence attack can reach its owner.
                        if (GlitchHazards.Count > 0 && GlitchHazards.Contains(Glitch.Presentation.To)) { DieInGlitchHazard(); return; }
                        Combat?.ExtendCombo(now);
                        if (Combat != null) RefreshAimFacing();
                        Combat?.TryAttack(Glitch.ArrivalTarget, facing, true, now, Motor.IsGrounded);
                    }
                }
                // Leaving by cancel, timeout or a failed emergence drops the follow-up meant to emerge.
                if (!IsUnderground && !relocated) Combat?.ClearBufferedAttack();
                ClearJumpState();
            }
            else
            {
                if (bufferedGlitch && !pendingGlitch && CanReposition(now))
                {
                    // The kept press runs now; the glitch re-checks the target and space exactly as a fresh press would.
                    glitchRequest = bufferedGlitchRequest;
                    pendingGlitch = true;
                    bufferedGlitch = false;
                }
                else if (bufferedGlitch && (Combat == null || !Combat.IsAttacking)) bufferedGlitch = false;
                // Active domains: a glitch that would run is checked at its start (no movement at all) and at its arrival
                // (before any kept attack). Only the two points count, never the path.
                if (pendingGlitch && Glitch != null && CanReposition(now) && GlitchHazards.Count > 0 &&
                    GlitchHazards.Contains(BodyCenter) && Glitch.Preview(glitchRequest, now).CanExecute)
                {
                    DieInGlitchHazard();
                    return;
                }
                if (pendingGlitch && Glitch != null && CanReposition(now) && Glitch.TryExecute(glitchRequest, now))
                {
                    // Repositioning never shortens the attack interval; a follow-up waits for Ready.
                    unchecked { RepositionVersion++; }
                    Combat?.ExtendCombo(now);
                    relocated = true;
                    ClearRecoil();
                    ClearJumpState();
                    FaceArrival();
                    if (GlitchHazards.Count > 0 && GlitchHazards.Contains(Glitch.Presentation.To)) { DieInGlitchHazard(); return; }
                }
                if (pendingAttack && !IsUnderground && Combat != null && Combat.CanAttack(now))
                {
                    Motor.RefreshContacts();
                    RefreshAimFacing();
                    Combat?.TryAttack(Glitch?.ArrivalTarget, facing, false, now, Motor.IsGrounded);
                }
            }
            // A press that arrived with a burrowing glitch is the next step's emergence request.
            pendingAttack = pendingAttack && !wasUnderground && IsUnderground;
            pendingGlitch = pendingCancel = false;
            glitchRequest = default;
            // Burrowing drops a charge or a released strike; nothing fires after coming back up.
            if (IsUnderground) { strongBuffered = false; Charge?.Cancel(); return; }
            bool wasDescending = Combat != null && Combat.IsDescending;
            if (Combat != null && Combat.Tick(now))
            {
                Motor.SetVerticalVelocity(Combat.LaunchSpeed);
                relocated = true;
            }
            if (Combat != null && Combat.ConsumeStrong(out var strikeDirection)) PerformStrongStrike(strikeDirection);
            if (strongBuffered && Combat != null && Combat.CanAttack(now))
            {
                strongBuffered = false;
                Motor.RefreshContacts();
                if (Combat.TryStrongAttack(strongAim, strongTuning, now, Motor.IsGrounded, facing)) facing = Combat.Facing;
            }
            if (Combat != null && Combat.ConsumeBufferedAttack(now))
            {
                Motor.RefreshContacts();
                RefreshAimFacing();
                Combat.TryAttack(Glitch?.ArrivalTarget, facing, false, now, Motor.IsGrounded);
            }
            ApplyImpactFeedback();
            if (Combat != null && Combat.ConsumeRecoil(out float recoil, out float recoilTime))
            {
                recoilQueued = true;
                queuedRecoilVelocity = recoil;
                queuedRecoilDuration = recoilTime;
            }
            bool movementLocked = Combat != null && Combat.BlocksMovement(Motor.IsGrounded);
            if (movementLocked)
            {
                // Attack-time jump presses must not escape into the first free physics step.
                jumpBuffer.Clear();
                jumpGraceAvailable = false;
                lastGroundedAt = double.NegativeInfinity;
            }
            if (movementLocked)
            {
                pendingJumpRelease = false;
                Motor.StopHorizontal();
            }
            if (Combat != null && Combat.IsPreparingSlam)
            {
                ClearJumpState();
                ClearRecoil();
                Motor.Hover();
                return;
            }
            if (Combat != null && Combat.IsDescending)
            {
                ClearJumpState();
                ClearRecoil();
                if (Motor.SimulateSlam(Combat.SlamSpeed, Time.fixedDeltaTime, out var impact))
                    Combat.LandSlam(impact, now);
                ApplyImpactFeedback();
                return;
            }
            if (wasDescending) Motor.StopSlam();
            if (relocated) { Motor.RefreshContacts(); return; }
            Motor.RefreshContacts();
            if (recoilRemaining > 0f && ApplyRecoil()) return;
            if (movementLocked)
            {
                // Keep gravity and attack-owned vertical motion, but suppress locomotion throughout Recovery.
                Motor.Simulate(0f, jumpHeld, Time.fixedDeltaTime);
                return;
            }
            if (Motor.IsGrounded) { lastGroundedAt = now; jumpGraceAvailable = true; }
            if (jumpGraceAvailable && now - lastGroundedAt <= tuning.CoyoteTime &&
                jumpBuffer.TryConsume(now, tuning.InputBufferTime))
            {
                Motor.Jump();
                jumpGraceAvailable = false;
            }
            if (pendingJumpRelease) { Motor.CutJump(); pendingJumpRelease = false; }
            Motor.Simulate(horizontalInput, jumpHeld, Time.fixedDeltaTime);
        }

        private void LateUpdate() => Feedback?.LateTick(Time.unscaledTimeAsDouble);

        private void ApplyImpactFeedback()
        {
            if (Combat != null && Combat.ConsumeImpact(out var impact))
                Feedback?.Play(impact, Time.unscaledTimeAsDouble, false);
            while (Combat != null && Combat.ConsumeHit(out var hit))
            {
                visual?.PresentHit(hit);
                Feedback?.PlayHit(hit, Time.unscaledTimeAsDouble);
            }
        }

        private bool UpdateReactions(double now)
        {
            if (health == null) return true;
            if (observedDamage != health.DamageVersion || (!health.IsAlive && double.IsNegativeInfinity(deathStartedAt)))
            {
                EndScriptedTransfer();
                ControlInterrupted?.Invoke();
            }
            if (!health.IsAlive)
            {
                if (double.IsNegativeInfinity(deathStartedAt))
                {
                    ClearInvulnerability();
                    ClearActions();
                    Motor.StopSlam();
                    deathStartedAt = now;
                    if (observedDamage != health.DamageVersion)
                    {
                        observedDamage = health.DamageVersion;
                        PresentDamage();
                    }
                }
                if (now >= deathStartedAt + Mathf.Max(0f, deathDuration)) gameObject.SetActive(false);
                return false;
            }
            if (observedDamage != health.DamageVersion)
            {
                observedDamage = health.DamageVersion;
                // Any hit, light ones included, drops a held enemy.
                Grab?.Release();
                pendingThrow = false;
                // A light hit (straight/shotgun shot) keeps the attack, combo, walking and jumping; only the next glitch waits.
                if (health.LastDamage.Light)
                {
                    PresentDamage();
                    Glitch?.BlockFor(now, combatTuning != null ? combatTuning.LightHitGlitchDelay : .2f);
                    return true;
                }
                if (Combat != null && (Combat.IsDescending || Combat.IsPreparingSlam)) Motor.StopSlam();
                Combat?.Interrupt(now);
                Charge?.Cancel();
                strongBuffered = false;
                Feedback?.Reset();
                PresentDamage();
                Glitch?.CancelUnderground();
                pendingGlitch = pendingAttack = pendingCancel = bufferedGlitch = false;
                StartKnockback(health.LastDamage);
            }
            return true;
        }

        protected override void OnUnitDisabled()
        {
            EndScriptedTransfer();
            lockOnTarget = null;
            Motor?.ClearDroppedPlatforms();
            ControlInterrupted?.Invoke();
            ClearActions();
            ClearInvulnerability();
            Feedback?.Dispose();
            hitVisualStartedAt = double.NegativeInfinity;
            pendingDamageFeedback.Clear();
            if (health != null) observedDamage = health.DamageVersion;
            if (visual != null) visual.ResetActions();
        }

        private void ClearActions(bool preserveGlitchCooldown = false)
        {
            Feedback?.Reset();
            GlitchPreview = default;
            if (preserveGlitchCooldown) Glitch?.CancelUnderground();
            else Glitch?.Reset();
            if (Combat != null && (Combat.IsDescending || Combat.IsPreparingSlam)) Motor?.StopSlam();
            Combat?.Reset();
            pendingGlitch = pendingAttack = pendingCancel = bufferedGlitch = pendingShield = pendingGrab = pendingThrow = false;
            Grab?.Release();
            glitchRequest = bufferedGlitchRequest = default;
            Shield?.Cancel(Time.timeAsDouble);
            Charge?.Cancel();
            strongBuffered = false;
            ClearJumpState();
            ClearRecoil();
            horizontalInput = 0f;
            jumpHeld = false;
            hasAim = false;
            aimScreenPosition = Vector2.zero;
        }

        private void OnDestroy()
        {
            if (health != null) health.DamageApplied -= OnDamageApplied;
            Feedback?.Dispose();
        }

        private void FaceArrival()
        {
            if (Glitch != null && Glitch.ArrivalTarget != null)
            {
                float delta = Glitch.ArrivalTarget.transform.position.x - Motor.Position.x;
                if (Mathf.Abs(delta) > 0.01f) facing = Mathf.Sign(delta);
                BeginLockOn(Glitch.ArrivalTarget);
            }
        }

        // One recoil step replaces locomotion. On the ground it ends at a platform edge rather than carrying the player off.
        private bool ApplyRecoil()
        {
            float step = Time.fixedDeltaTime;
            float velocity = recoilVelocity * Mathf.Clamp01(recoilRemaining / recoilDuration);
            recoilRemaining -= step;
            if (Motor.IsGrounded && !Motor.HasGroundAhead(velocity, Mathf.Abs(velocity) * step)) { ClearRecoil(); return false; }
            Motor.SimulateRecoil(velocity, !recoilIsKnockback && jumpHeld, step);
            return true;
        }

        private void ClearRecoil()
        {
            recoilQueued = false;
            recoilIsKnockback = knockbackHopPending = false;
            recoilRemaining = 0f;
        }

        private void ClearJumpState()
        {
            jumpBuffer.Clear();
            pendingJumpRelease = false;
            jumpGraceAvailable = false;
            lastGroundedAt = double.NegativeInfinity;
        }
    }
}
