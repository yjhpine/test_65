using ActionPlatformer.Environment;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ActionPlatformer.Player
{
    [RequireComponent(typeof(PlayerInput), typeof(Rigidbody2D), typeof(CapsuleCollider2D))]
    public sealed class PlayerUnit : Unit, IPlayerActionState, IUnitRepositionState, IUnitViewSource, ICharacterMotionState, IUnitHitAbsorber,
        IGlitchJammable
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
        // The hit pose's length in game time; inside the damage slow motion it lasts about 0.3 s on screen.
        private const float HitVisualDuration = .12f;
        private UnitDamageResult visualDamage;
        [Tooltip("Time to display Die before deactivating the player. UnitHealth Deactivate On Death must be off.")]
        [SerializeField, Min(0f)] private float deathDuration = 0.7f;
        private double deathStartedAt = double.NegativeInfinity;
        private PlayerInputReader inputReader;
        private IPlayerInputSource input;
        private readonly InputBuffer jumpBuffer = new InputBuffer();
        private float horizontalInput, verticalInput;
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
        private double grabbedAt = double.NegativeInfinity, thrownAt = double.NegativeInfinity;
        private uint throwVersion;
        // A click winds up the throw first (the pose's swing behind the head); the enemy leaves the hand after it.
        private bool throwWindingUp;
        private double throwLeavesAt;
        // A Shift press while holding: the cursor point a surface is searched around.
        private bool pendingSurface;
        private Vector2 surfaceCursor;
        // Space while hanging on a ceiling.
        private bool pendingDrop;
        // Space while hanging on a wall (2026-12-02, user: 벽에 붙었을때 스페이스로 점프): it lets go and is queued, then jumps
        // where a normal jump does (after contacts are refreshed, so a wall that reaches the floor does not swallow it). The
        // kick's sideways speed then holds for WallJumpLock, ignoring the stick.
        // With a cursor it kicks toward it (12-03, user: 벽에서 점프 시 마우스 방향으로; MovementMath.AimedWallKick), aimed
        // when Space is pressed; without one, the plain kick away from the wall.
        private bool pendingWallJump, wallJumpQueued, wallKickAimed;
        private Vector2 wallKickAim, wallKick;
        private float wallKickRemaining;
        public bool IsWallKicking => wallJumpQueued || wallKickRemaining > 0f;
        // Set while the world is stopped (pause, not a hit stop): a button let go meanwhile ends the charge.
        private bool chargeSuspended;
        // The charge's clock: real time, so a hit stop never changes what a press becomes, but stopped while the game
        // is paused (2026-12-06 강타 공중전 기획서: 입력은 실제 시간으로 받는다).
        private double chargeClock;
        public double ChargeClock => chargeClock;
        // A charged release waits for the first step that allows a new attack.
        private bool strongBuffered;
        private Vector2 strongAim;
        private Vector2 chargeAim;
        private bool chargeShowing;
        private uint strongCount;
        private readonly System.Collections.Generic.List<UnitHealth> struckByStrong = new System.Collections.Generic.List<UnitHealth>(8);
        private GlitchRequest glitchRequest;
        // A Shift press while a swing cannot be left yet (windup, active, slam descent): the latest one is kept,
        // with the target and direction aimed at the press, and runs once the attack allows repositioning.
        private bool bufferedGlitch;
        private GlitchRequest bufferedGlitchRequest;
        // The chase after a strong strike (2026-12-06): which requests are chases, and one waiting for the struck enemy
        // to leave the floor (kept across steps until it runs or is dropped).
        private bool glitchIsPursuit, bufferedGlitchIsPursuit, waitingPursuit;
        // A Shift pressed with the strong strike's release or in its windup (12-06 spec audit): kept with where the cursor
        // and the keys were, its target chosen once the strike has struck or missed.
        private bool bufferedGlitchAwaitsStrike;
        private Vector2 awaitCursor, awaitMove;
        // The enemy she has just glitched to, until her next swing or glitch (12-06 spec audit: lab.js clears its arrival
        // when a swing starts or she is hurt): the one her air charge holds with her.
        private UnitHealth arrivalTarget;
        private uint arrivalAttack, arrivalGlitch;
        private GlitchRequest waitingPursuitRequest;
        // The air charge (2026-12-06): the enemy held still with her while a ready charge holds her height, and whether
        // the coming strike is the forward return (the cursor left where it was since she arrived beside a chased flight).
        private ILaunchable heldPartner;
        private bool strongReturn;
        // The flight she rides (BeginRide) and whose enemy it is: the ride ends with it.
        private ILaunchable rideFlight;
        private UnitHealth rideTarget;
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
                owner.pendingGlitch = owner.pendingAttack = owner.pendingCancel = owner.bufferedGlitch = owner.waitingPursuit = owner.pendingGrab = false;
                owner.pendingThrow = owner.pendingSurface = owner.pendingDrop = owner.pendingWallJump = false;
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
        public PlayerPursuit Pursuit { get; private set; }
        public PlayerGrab Grab { get; private set; }
        private bool IsHoldingEnemy => Grab != null && Grab.IsHolding;
        public PlayerCling Cling { get; private set; }
        private bool IsClinging => Cling != null && Cling.IsClinging;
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
        // A jam shot: teleporting (enemy, terrain, burrow, chase) locked for a while; walking, jumping and attacking stay.
        public bool IsJammed => Time.timeAsDouble < jammedUntil;
        public ClingPresentation ClingPresentation => IsClinging
            ? new ClingPresentation { Clinging = true, Normal = Cling.Normal, Motion = Cling.LastMove,
                Vaulting = Cling.IsVaulting, VaultProgress = Cling.VaultProgress, Ledge = Cling.Ledge } : default;
        public void Jam(float seconds)
        {
            if (!(seconds > 0f) || float.IsInfinity(seconds) || Glitch == null) return;
            double now = Time.timeAsDouble;
            jammedUntil = System.Math.Max(jammedUntil, now + seconds);
            Glitch.BlockFor(now, seconds);
        }
        private double jammedUntil = double.NegativeInfinity;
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
                float duration = dying ? Mathf.Max(0f, deathDuration) : HitVisualDuration;
                double started = dying ? deathStartedAt : hitVisualStartedAt;
                double elapsed = Time.timeAsDouble - started;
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
            // Capped like game time (maximumDeltaTime), so one long frame never fires the strike by itself.
            chargeClock += Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
            if (chargeSuspended && !command.AttackHeld) Charge.Cancel();
            chargeSuspended = false;
            if (IsControlLocked || IsUnderground)
            {
                Charge.Cancel();
                return;
            }
            double now = chargeClock;
            if (command.AttackPressed)
            {
                Charge.Press(now);
                // A tap pressed over an enemy keeps the slam it would be (12-06 spec audit).
                Combat?.NoteSlamPress(facing, Motor.IsGrounded);
            }
            Charge.Hold(command.AttackHeld, now);
            // 2026-12-06 강타 공중전 기획서: when the charge shows she turns to the cursor's side, as every attack does at its
            // start; the aim stays within the limit of the horizon ahead of her, and behind her keeps the last angle.
            bool showing = Charge.IsCharging(now, !Motor.IsGrounded);
            if (showing && !chargeShowing) { RefreshAimFacing(); chargeAim = default; }
            chargeShowing = showing;
            if (showing) chargeAim = KeptReturnAim(command) ? new Vector2(facing < 0f ? -1f : 1f, 0f) : StrongAimFor(command);
            switch (Charge.ConsumeRelease())
            {
                // A short press is the slash, started (or kept as the follow-up) when it is let go.
                case ChargeRelease.Slash:
                    if (!pendingAttack && Combat != null) { pendingAttack = true; Combat.BufferAttack(Time.timeAsDouble); }
                    break;
                case ChargeRelease.Strong:
                    strongBuffered = true;
                    strongReturn = KeptReturnAim(command);
                    strongAim = strongReturn ? new Vector2(facing < 0f ? -1f : 1f, 0f) : StrongAimFor(command);
                    break;
            }
        }

        // Riding beside a chased flight in the air while it still flies its parabola (12-06 spec audit, lab.js), a cursor
        // left where it was when she arrived (within ReaimPixels) or no cursor at all keeps the strike straight ahead: the
        // return.
        private bool KeptReturnAim(PlayerCommand command)
        {
            if (Pursuit == null || Motor == null || Motor.IsGrounded) return false;
            if (!Pursuit.RidesBeside || !PlayerPursuit.OnArc(Pursuit.RidePartner)) return false;
            if (!command.HasAim) return true;
            return Pursuit.KeptRideAim(command.AimScreenPosition, ReaimPixels);
        }

        public ChargePresentation ChargePresentation
        {
            get
            {
                double now = chargeClock;
                bool airborne = Motor != null && !Motor.IsGrounded;
                if (Charge == null || !Charge.IsCharging(now, airborne)) return default;
                return new ChargePresentation { Active = true, Ready = Charge.IsReady(now), Progress = Charge.Progress(now),
                    Direction = chargeAim, Gather = Charge.Gather(now, airborne) };
            }
        }

        public Vector2 StrongDirection => Combat != null ? Combat.StrongDirection : default;

        private Vector2 StrongAimFor(PlayerCommand command) => StrongAim.Clamp(
            TryAimDirection(command, out Vector2 aim) ? aim : Vector2.zero, facing, strongTuning.AimLimit, chargeAim);

        public HoldPresentation HoldPresentation => new HoldPresentation
        {
            Holding = IsHoldingEnemy, Direction = IsHoldingEnemy ? holdAim : default,
            GrabbedAt = grabbedAt, ThrowVersion = throwVersion, ThrownAt = thrownAt
        };

        // From the body center toward the cursor; without a cursor, straight ahead.
        private Vector2 AimDirection(PlayerCommand command) =>
            TryAimDirection(command, out Vector2 direction) ? direction : new Vector2(Facing, 0f);

        // From the body center toward the cursor; false without a cursor or with it on her middle.
        private bool TryAimDirection(PlayerCommand command, out Vector2 direction)
        {
            direction = default;
            if (!command.HasAim || aimCamera == null) return false;
            Ray ray = Feedback != null ? Feedback.ScreenPointToRay(command.AimScreenPosition) :
                aimCamera.ScreenPointToRay(command.AimScreenPosition);
            var plane = new Plane(Vector3.forward, new Vector3(0f, 0f, transform.position.z));
            if (!plane.Raycast(ray, out float distance)) return false;
            Vector2 offset = (Vector2)ray.GetPoint(distance) - BodyCenter;
            if (offset.sqrMagnitude <= .01f) return false;
            direction = offset.normalized;
            return true;
        }

        // F picks up an enemy, or puts down the held one; attack throws it.
        private void StepGrab(double now)
        {
            bool press = pendingGrab, throwPress = pendingThrow;
            pendingGrab = pendingThrow = false;
            if (Grab == null) return;
            if (Grab.IsHolding)
            {
                if (throwPress && !throwWindingUp)
                {
                    if (Mathf.Abs(throwAim.x) > .05f) facing = Mathf.Sign(throwAim.x);
                    throwWindingUp = true;
                    Grab.WindingUp = true;   // on the fist behind the head until it leaves the hand
                    throwLeavesAt = now + (grabTuning != null ? grabTuning.ThrowDelay : 0f);
                    unchecked { throwVersion++; }
                    thrownAt = now;
                }
                if (throwWindingUp)
                {
                    if (now < throwLeavesAt - 1e-6) return;
                    throwWindingUp = false;
                    Grab.Throw(BodyCenter, throwAim, PresentBurstHit, facing);
                }
                else if (press) Grab.PutDown();
                return;
            }
            throwWindingUp = false;
            if (!press) return;
            // Not while attacking, underground, or with the shield up.
            if (IsUnderground || IsControlLocked || (Combat != null && Combat.IsAttacking) ||
                (Shield != null && Shield.Phase == ShieldPhase.Active)) return;
            if (!Grab.TryGrab(BodyCenter, facing, now)) return;
            grabbedAt = now;
            // Only walking and jumping while holding: drop anything queued.
            lockOnTarget = null;
            Charge?.Cancel();
            strongBuffered = false;
            Combat?.ClearBufferedAttack();
            pendingAttack = pendingGlitch = bufferedGlitch = waitingPursuit = false;
        }

        // A held enemy goes along to a floor, wall or ceiling near the cursor. True when the player moved.
        private bool StepSurfaceTeleport(double now)
        {
            if (!pendingSurface) return false;
            pendingSurface = false;
            if (Glitch == null || grabTuning == null || IsUnderground || !CanReposition(now) ||
                !Glitch.PreviewSurface(surfaceCursor, grabTuning.SurfaceAimRadius, StandingGroup, now, out _).CanExecute) return false;
            // Active domains are checked at the start (no movement) and at the arrival, as for enemy glitches.
            if (GlitchHazards.Count > 0 && GlitchHazards.Contains(BodyCenter)) { DieInGlitchHazard(); return false; }
            if (!Glitch.TryExecuteSurface(surfaceCursor, grabTuning.SurfaceAimRadius, StandingGroup, now, out var aim)) return false;
            Pursuit?.ForgetRide();
            Cling.End();
            pendingDrop = pendingWallJump = false;   // a Space pressed for the old hang does not act on the new one
            lockOnTarget = null;
            // A wall or ceiling is hung on, facing out from a wall; a floor is just stood on.
            if (aim.Normal != Vector2.up)
            {
                if (aim.Normal.x != 0f) facing = Mathf.Sign(aim.Normal.x);
                Cling.Begin(aim, GetComponent<CapsuleCollider2D>(), TerrainMask);
                // A follow-up or strong strike kept from before the hang would fire on letting go: drop them.
                Combat?.ClearBufferedAttack();
                strongBuffered = false;
            }
            unchecked { RepositionVersion++; }
            Combat?.ExtendCombo(now);
            ClearRecoil();
            ClearJumpState();
            Grab.Refresh(now);
            if (GlitchHazards.Count > 0 && GlitchHazards.Contains(Glitch.Presentation.To)) DieInGlitchHazard();
            return true;
        }

        // The held enemy goes where the player will be after this physics step.
        private void CarryHeld()
        {
            if (IsUnderground) Grab?.Release();
            if (Grab == null || Motor == null || ReferenceEquals(Grab.Held, null)) return;
            // A crawl along a wall or ceiling moves her during the step too (it glides), not by velocity.
            Vector2 crawl = IsClinging ? Cling.LastStep : Vector2.zero;
            Grab.Carry(BodyCenter, facing, Time.timeAsDouble, Motor.Velocity * Time.fixedDeltaTime + crawl,
                IsClinging && Cling.Normal == Vector2.down);
        }

        // Up and down on a wall, left and right on a ceiling (turning that way).
        private void CrawlAlongSurface()
        {
            if (grabTuning == null || glitchTuning == null) return;
            var body = GetComponent<CapsuleCollider2D>();
            // Climbing over a wall's top (12-03): glide on until there, then let go standing on it.
            if (Cling.IsMantling)
            {
                if (Cling.StepMantle(Time.fixedDeltaTime)) { LetGoOfSurface(); Motor.RefreshContacts(); }
                return;
            }
            bool ceiling = Cling.Normal == Vector2.down;
            float input = ceiling ? horizontalInput : verticalInput;
            if (ceiling && Mathf.Abs(horizontalInput) > .01f) facing = Mathf.Sign(horizontalInput);
            // Down a wall is faster than the climb (12-03, user: 벽 내려가기 속도 2배로).
            float speed = !ceiling && input < 0f ? grabTuning.WallSlideSpeed : grabTuning.SurfaceCrawlSpeed;
            Cling.Crawl(input, speed, glitchTuning.Clearance, Time.fixedDeltaTime, body, glitchTuning.ObstacleMask);
            if (ceiling || Cling.LastMove != 0f) return;
            // At the top end of a wall, holding up climbs over onto its top when there is room, facing the way she goes
            // (12-03, user: 벽 끝에 도달하면 타고 올라가거나 바닥에 내려가는 기능, B 짧게 넘어가기).
            // Not during a throw's wind-up: it keeps the facing it was aimed with.
            if (input > .5f && !throwWindingUp &&
                Cling.TryMantle(body, glitchTuning.Clearance, grabTuning.SurfaceCrawlSpeed, grabTuning.WallMantleTime,
                    glitchTuning.ObstacleMask))
            {
                facing = -Mathf.Sign(Cling.Normal.x);
                // Its first step goes with this one, so the sprint runs straight into it (no still hang in between).
                Cling.StepMantle(Time.fixedDeltaTime);
            }
            // At the bottom end, holding down lets go: onto the floor there, or falling where there is none.
            else if (input < -.5f) LetGoOfSurface();
        }

        // Lets go of the surface; a jump pressed while hanging never carries into a jump.
        private void LetGoOfSurface()
        {
            if (!IsClinging) return;
            Cling.End();
            ClearJumpState();
        }

        // Space on a wall: lets go and queues the kick away from it. A swing that locks movement swallows the press (as a
        // jump on the ground is), so she stays on the wall.
        private void KickOffWall()
        {
            if (!IsClinging || Cling.Normal.x == 0f) return;
            if (Combat != null && Combat.BlocksMovement(false)) return;
            float side = Mathf.Sign(Cling.Normal.x);
            LetGoOfSurface();
            wallKick = wallKickAimed
                ? MovementMath.AimedWallKick(wallKickAim, side, tuning.WallJumpSpeed, tuning.JumpSpeed)
                : new Vector2(side * tuning.WallJumpSpeed, tuning.JumpSpeed);
            // Facing the way it goes (straight up or down along the wall, still away from it).
            facing = Mathf.Abs(wallKick.x) > .01f ? Mathf.Sign(wallKick.x) : side;
            wallJumpQueued = true;
        }

        // Ends an air swing's hop too: whatever ends a kick's held speed ends the hop's.
        private void ClearWallKick()
        {
            wallJumpQueued = false;
            wallKickRemaining = airHopRemaining = 0f;
        }

        private void PerformStrongStrike(Vector2 direction)
        {
            unchecked { strongCount++; }
            // 2026-12-06 강타 공중전: a level or upward strike flies them a parabola at least 35° up under its own gravity;
            // aimed down, the straight launch as before (a little lift unless steeply down).
            Vector2 velocity;
            float gravity = 0f, flight = strongTuning.LaunchMaxDuration;
            if (StrongAim.TryArc(direction, Combat.Facing, strongTuning.ArcSpeed, strongTuning.ArcMinAngle, out var arc))
            {
                velocity = arc;
                gravity = strongTuning.ArcGravity;
                flight = strongTuning.ArcMaxDuration;
            }
            else
            {
                float speed = strongTuning.LaunchSpeed;
                velocity = new Vector2(direction.x * speed,
                    direction.y > -.3f ? Mathf.Max(direction.y * speed, strongTuning.LaunchLift) : direction.y * speed);
            }
            // The return goes to the one she rides beside, when it still flies its parabola as the strike lands.
            var returnPartner = strongReturn && Pursuit != null && Pursuit.RidesBeside && PlayerPursuit.OnArc(Pursuit.RidePartner)
                ? Pursuit.RidePartner : null;
            // Everything the long crescent sweeps over in front (and in the radius round her, when it is not 0; 0 since 12-03).
            Vector2 center = BodyCenter;
            float side = Combat.Facing < 0f ? -1f : 1f;
            PlayerLaunchStrike.CrescentReach? crescent = StrongCrescent(center, side);
            int hits = PlayerLaunchStrike.Execute(this, center, strongTuning.Radius, strongTuning.Damage,
                strongTuning.TargetMask, strongTuning.ObstacleMask, _ => velocity, flight,
                0x40000000u | strongCount, Combat.Facing, burstOverlaps, burstRays, PresentBurstHit, struckByStrong, crescent, gravity);
            if (hits > 0) Feedback?.Play(new PlayerImpact(direction, PlayerImpactStrength.Strong), Time.unscaledTimeAsDouble, false);
            // A short chase: glitches to the struck enemies ignore the distance limit.
            if (struckByStrong.Count > 0) Glitch?.ExemptRange(struckByStrong, Time.timeAsDouble + strongTuning.ChaseWindow);
            ReleasePartner();
            // A strike that lands ends the ride (lab.js pushEnemy).
            if (hits > 0) Pursuit?.ForgetRide();
            if (returnPartner != null) ReturnStraightAhead(side, returnPartner);
            strongReturn = false;
            BeginPursuit(center);
        }

        // The forward return (2026-12-06 강타 공중전): the enemy she rides beside, struck with the cursor left where it was,
        // flies straight ahead of her at ReturnSpeed, rising ReturnRise at most, less near the top of the view (its margin).
        private void ReturnStraightAhead(float side, UnitHealth target)
        {
            if (target == null || !struckByStrong.Contains(target) || !target.TryGetComponent<ILaunchable>(out var flight)) return;
            var targetBody = UnitPhysics2D.Body(target);
            if (targetBody == null) return;
            float rise = strongTuning.ReturnRise;
            if (aimCamera != null && aimCamera.orthographic)
            {
                float top = aimCamera.transform.position.y + aimCamera.orthographicSize - strongTuning.ReturnTopMargin;
                rise = Mathf.Clamp(top - targetBody.bounds.center.y, 0f, strongTuning.ReturnRise);
            }
            flight.Launch(StrongAim.Return(side, strongTuning.ReturnSpeed, rise, strongTuning.ArcGravity), strongTuning.ArcMaxDuration,
                PlayerLaunchStrike.CrushOnImpact(target, new Vector2(side, 0f), 0x40000000u | strongCount, PresentBurstHit),
                strongTuning.ArcGravity);
        }

        // Riding the flight (2026-12-06 강타 공중전): arriving in the air beside the chased enemy, or on top of any enemy
        // flying a parabola, she takes on its velocity and gravity once; from then each flies on its own. Below it, or
        // standing, she does not.
        private void BeginRide(GlitchRequest request, bool chase)
        {
            if (IsUnderground || request.Target == null || !request.Target.TryGetComponent<ILaunchable>(out var flight) ||
                !flight.IsLaunched || flight.LaunchGravity <= 0f) return;
            bool beside = request.Direction == GlitchDirection.Left || request.Direction == GlitchDirection.Right;
            if (!(chase && beside) && request.Direction != GlitchDirection.Up) return;
            Motor.RefreshContacts();
            if (Motor.IsGrounded) return;
            Motor.BeginCarry(flight.LaunchVelocity, flight.LaunchGravity);
            if (!Motor.IsCarried) return;
            rideFlight = flight;
            rideTarget = request.Target;
            Pursuit?.Rode(request.Target, request.Direction, aimScreenPosition);
        }

        // The ride lasts while its partner flies its parabola (12-06 final review): once that flight is over (crushed,
        // landed, out of time) or the partner is dead or gone, she falls on her own gravity from this step on. A partner held
        // still by her air charge is still in flight.
        private void KeepRideWithItsPartner()
        {
            if (!Motor.IsCarried) { rideFlight = null; rideTarget = null; return; }
            bool flying = rideFlight is MonoBehaviour mover && mover != null && mover.isActiveAndEnabled &&
                rideFlight.IsLaunched && rideFlight.LaunchGravity > 0f && UnitPhysics2D.IsAvailable(rideTarget);
            if (flying) return;
            Motor.EndCarry();
            rideFlight = null;
            rideTarget = null;
        }

        // The chase (2026-12-06 강타 공중전): of those struck and still alive, the one nearest her, one flying a parabola
        // before one that is not (12-06 final audit: an unmoved boss nearer than a flying pig does not take the chase from
        // it); the rest just fly.
        private void BeginPursuit(Vector2 center)
        {
            if (Pursuit == null) return;
            UnitHealth nearest = null;
            Collider2D nearestBody = null;
            float best = float.PositiveInfinity;
            bool bestOnArc = false;
            for (int i = 0; i < struckByStrong.Count; i++)
            {
                var struckBody = UnitPhysics2D.Body(struckByStrong[i]);
                if (struckBody == null) continue;
                bool onArc = PlayerPursuit.OnArc(struckByStrong[i]);
                float distance = ((Vector2)struckBody.bounds.center - center).sqrMagnitude;
                if (bestOnArc && !onArc) continue;
                if (onArc == bestOnArc && distance >= best) continue;
                best = distance;
                bestOnArc = onArc;
                nearest = struckByStrong[i];
                nearestBody = struckBody;
            }
            if (nearest == null) { Pursuit.Clear(); return; }
            // How high its parabola rises (none for the straight launch).
            float apex = 0f;
            if (nearest.TryGetComponent<ILaunchable>(out var flight) && flight.IsLaunched && flight.LaunchGravity > 0f)
                apex = Mathf.Max(0f, flight.LaunchVelocity.y) * Mathf.Max(0f, flight.LaunchVelocity.y) / (2f * flight.LaunchGravity);
            Pursuit.Begin(nearest, nearestBody.bounds.min.y, apex, Time.timeAsDouble + strongTuning.ChaseWindow, hasAim,
                aimScreenPosition);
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
            Cling = new PlayerCling(Motor);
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
                Pursuit = new PlayerPursuit(strongTuning.LiftOffClearance);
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
                // On game time (12-01, user: 히트 애니메이션이 슬로우모션으로 나온 다음 풀리게): the hit pose plays through the
                // damage slow motion at its pace.
                hitVisualStartedAt = Time.timeAsDouble;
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
            verticalInput = command.Move.y;
            hasAim = command.HasAim;
            aimScreenPosition = command.AimScreenPosition;
            // Locomotion owns idle facing; the cursor is consulted only when an attack can start.
            // A wall kick keeps facing away from the wall while its sideways speed holds.
            if (!IsClinging && !IsWallKicking && !throwWindingUp && (Combat == null || !Combat.IsAttacking) &&
                Mathf.Abs(command.Move.x) > 0.01f)
                facing = Mathf.Sign(command.Move.x);
            // A glitch lock-on wins over movement and the cursor: the player keeps facing the target (backpedaling).
            ApplyLockOn();
            // The colour hung on is current before the aim below reads it (a box may have been recoloured since the step).
            if (IsClinging) Cling.Refresh(GetComponent<CapsuleCollider2D>(), TerrainMask);
            if (IsUnderground)
            {
                if (command.JumpPressed) pendingCancel = true;
            }
            else
            {
                // Space kicks off a wall (12-02; there is no plain letting go of a wall) and lets go of a ceiling, the
                // ceiling even during an attack that locks movement.
                if (IsClinging && command.JumpPressed)
                {
                    if (Cling.Normal.x == 0f) pendingDrop = true;
                    else { pendingWallJump = true; wallKickAimed = TryAimDirection(command, out wallKickAim); }
                }
                else if (command.JumpPressed && (Combat == null || !Combat.BlocksMovement(Motor.IsGrounded))) RequestJump();
                // Releasing an existing jump still cuts its height during an air swing.
                if (command.JumpReleased && (Combat == null || !Combat.BlocksMovement(Motor.IsGrounded)))
                    RequestJumpRelease();
                if ((command.HasAim || command.GlitchPressed) && Glitch != null && aimCamera != null && !IsHoldingEnemy &&
                    TryCursor(command, out Vector2 cursor))
                {
                    bool pursuing = pendingGlitch && glitchIsPursuit, chasing = false;
                    var selection = pendingGlitch ? glitchRequest :
                        ChooseGlitch(cursor, command.HasAim, command.AimScreenPosition, command.Move, out pursuing, out chasing);
                    // A Shift pressed with the strong strike's release or in its windup waits for the strike (12-06 spec
                    // audit: "강타 명중과 동시에 Shift"): struck, it is the chase; missed, the cursor's target; after the strike
                    // either way.
                    bool awaitStrike = command.GlitchPressed && !pendingGlitch && StrongStrikeComing(command) &&
                        combatTuning != null && combatTuning.AttackBufferTime > 0f && health.DamageVersion == observedDamage;
                    if (awaitStrike)
                    {
                        bufferedGlitch = bufferedGlitchAwaitsStrike = true;
                        bufferedGlitchIsPursuit = waitingPursuit = false;
                        bufferedGlitchRequest = selection;
                        awaitCursor = cursor;
                        awaitMove = command.Move;
                    }
                    // Enemies win where they are aimed at (their arrival zone). Elsewhere a terrain face of the
                    // standing colour near the cursor is the target when it is usable, or when the aim-assisted
                    // enemy is missing or unusable too; otherwise the enemy. Never while a chase is on.
                    bool terrain = false;
                    if (!pendingGlitch && !pursuing && !chasing && !awaitStrike &&
                        (selection.Target == null || !Glitch.InArrivalZone(selection.Target, cursor)))
                    {
                        var surface = RawSurfacePreview(cursor);
                        terrain = surface.Visible && (surface.CanExecute || selection.Target == null ||
                            !Glitch.Preview(selection, Time.timeAsDouble).CanExecute);
                        if (terrain) TakeSurface(command, cursor, surface);
                    }
                    if (!terrain)
                    {
                        var preview = Glitch.Preview(selection, Time.timeAsDouble);
                        bool free = pursuing ? CanChase(Time.timeAsDouble) : CanReposition(Time.timeAsDouble);
                        if (preview.CanExecute && (!free || health.DamageVersion != observedDamage))
                        { preview.CanExecute = false; preview.Reason = GlitchBlockReason.Busy; }
                        if (preview.Reason == GlitchBlockReason.Cooldown && IsJammed) preview.Reason = GlitchBlockReason.Jammed;
                        // Not a barrier: a usable glitch out of or into an active domain is marked lethal and still runs.
                        if (preview.CanExecute && GlitchHazards.Count > 0)
                            preview.Lethal = GlitchHazards.Contains(BodyCenter) || GlitchHazards.Contains(preview.Bounds.center);
                        GlitchPreview = preview;
                        if (!awaitStrike && command.GlitchPressed && !pendingGlitch && free)
                        {
                            glitchRequest = selection;
                            glitchIsPursuit = pursuing;
                            pendingGlitch = true;
                            bufferedGlitch = waitingPursuit = bufferedGlitchAwaitsStrike = false;
                        }
                        // Pressed mid-swing: kept like the attack follow-up (Attack Buffer Time 0 turns both off).
                        else if (!awaitStrike && command.GlitchPressed && !pendingGlitch && Combat != null && Combat.IsAttacking &&
                            combatTuning.AttackBufferTime > 0f && health.DamageVersion == observedDamage)
                        {
                            bufferedGlitchIsPursuit = pursuing;
                            waitingPursuit = bufferedGlitchAwaitsStrike = false;
                            bufferedGlitchRequest = selection;
                            bufferedGlitch = true;
                        }
                    }
                }
            }
            // While holding, Shift aims at a floor, wall or ceiling only.
            if (IsHoldingEnemy && !IsUnderground && (command.HasAim || command.GlitchPressed) && Glitch != null && aimCamera != null &&
                TryCursor(command, out Vector2 heldCursor))
            {
                var surface = RawSurfacePreview(heldCursor);
                if (surface.Visible) TakeSurface(command, heldCursor, surface);
            }
            if (command.GrabPressed) pendingGrab = true;
            // While holding an enemy only walking, jumping and throwing work.
            if (IsHoldingEnemy)
            {
                Charge?.Cancel();
                holdAim = AimDirection(command);
                // A click during the wind-up does not re-aim the throw already on its way.
                if (command.AttackPressed && !throwWindingUp) { pendingThrow = true; throwAim = holdAim; }
                return;
            }
            if (command.ShieldPressed) pendingShield = true;
            UpdateCharge(command);
            // A glitch in this physics step changes the attack's position. Validate the attack after it executes.
            // With the strong strike, a press only starts the count (UpdateCharge decides on release); underground it
            // is the emergence at once.
            if (command.AttackPressed && !pendingAttack && (Combat != null || IsUnderground) && (Charge == null || IsUnderground))
            {
                pendingAttack = true;
                // A press during a swing is its single follow-up; underground it becomes the emergence.
                Combat?.BufferAttack(Time.timeAsDouble);
            }
        }

        private bool TryCursor(PlayerCommand command, out Vector2 cursor)
        {
            cursor = default;
            Ray ray = Feedback != null ? Feedback.ScreenPointToRay(command.AimScreenPosition) :
                aimCamera.ScreenPointToRay(command.AimScreenPosition);
            var plane = new Plane(Vector3.forward, new Vector3(0f, 0f, transform.position.z));
            if (!plane.Raycast(ray, out float distance)) return false;
            cursor = ray.GetPoint(distance);
            return true;
        }

        // The face near the cursor as the glitch rules see it (range, view, gate, space, cooldown), before this
        // player's own state (busy, hurt). Not visible when no face of the standing colour is near.
        private GlitchPreview RawSurfacePreview(Vector2 cursor) => grabTuning == null ? default :
            Glitch.PreviewSurface(cursor, grabTuning.SurfaceAimRadius, StandingGroup, Time.timeAsDouble, out _);

        private void TakeSurface(PlayerCommand command, Vector2 cursor, GlitchPreview preview)
        {
            if (preview.CanExecute && (!CanReposition(Time.timeAsDouble) || health.DamageVersion != observedDamage))
            { preview.CanExecute = false; preview.Reason = GlitchBlockReason.Busy; }
            if (preview.Reason == GlitchBlockReason.Cooldown && IsJammed) preview.Reason = GlitchBlockReason.Jammed;
            if (preview.CanExecute && GlitchHazards.Count > 0)
                preview.Lethal = GlitchHazards.Contains(BodyCenter) || GlitchHazards.Contains(preview.Bounds.center);
            preview.Terrain = true;
            GlitchPreview = preview;
            if (!command.GlitchPressed) return;
            pendingSurface = true;
            surfaceCursor = cursor;
            bufferedGlitch = waitingPursuit = false;   // the newer press replaces a kept enemy glitch
        }

        private bool CanReposition(double now) => Combat == null || Combat.CanReposition(now);
        // The chase may also leave during the strong strike's active frames, once it has struck (12-06 spec audit).
        private bool CanChase(double now) => Combat == null || Combat.CanChase(now);

        // The Shift's target: the enemy (or none) under the cursor. For a moment after a strong strike the struck enemy is
        // the target without aiming (12-06 spec audits, lab.js choice 145-152 and core/targeting.js combatApproachChoice
        // 82-95 without terrain):
        // - a cursor moved since the hit onto another enemy's arrival zone takes the Shift there (the plan's call);
        // - on its parabola: the side up or down picks, else the face under a cursor moved since the hit, else ahead of its
        //   flight; taken when free, or always with a side held;
        // - otherwise never the terrain: another enemy near the cursor, else the chased one, up or down held as asked, or on
        //   the first free of the face under the cursor, its near side, left, right, above, below (none free: near).
        // chasing: a chase was on, so terrain under the cursor does not take the Shift.
        private GlitchRequest ChooseGlitch(Vector2 cursor, bool aimed, Vector2 screenCursor, Vector2 move, out bool pursuing,
            out bool chasing)
        {
            var selection = Glitch.Select(cursor);
            pursuing = chasing = false;
            var chased = Pursuit?.Target(Time.timeAsDouble);
            var chasedBody = chased != null ? UnitPhysics2D.Body(chased) : null;
            if (chasedBody == null) return selection;
            chasing = true;
            bool pointed = selection.Target != null && Pursuit.Reaimed(aimed, screenCursor, ReaimPixels) &&
                Glitch.InArrivalZone(selection.Target, cursor);
            if (pointed && selection.Target != chased) return selection;
            bool held = Mathf.Abs(move.y) > .5f;
            var preferred = move.y > 0f ? GlitchDirection.Up : GlitchDirection.Down;
            Vector2 center = chasedBody.bounds.center;
            if (PlayerPursuit.OnArc(chased))
            {
                Vector2 flight = chased.TryGetComponent<ILaunchable>(out var mover) ? mover.LaunchVelocity : Vector2.zero;
                var side = held ? preferred : pointed ? selection.Direction :
                    PlayerPursuit.Side(flight, Vector2.zero, Motor.Position, center);
                if (held || CanChaseTo(chased, side)) { pursuing = true; return Chase(chased, side); }
            }
            if (selection.Target != null && selection.Target != chased) return selection;
            pursuing = true;
            if (held) return Chase(chased, preferred);
            var near = center.x >= Motor.Position.x ? GlitchDirection.Left : GlitchDirection.Right;
            if (selection.Target == chased && CanChaseTo(chased, selection.Direction)) return Chase(chased, selection.Direction);
            if (CanChaseTo(chased, near)) return Chase(chased, near);
            for (var side = GlitchDirection.Left; side <= GlitchDirection.Down; side++)
                if (side != near && CanChaseTo(chased, side)) return Chase(chased, side);
            return Chase(chased, near);
        }

        private static GlitchRequest Chase(UnitHealth target, GlitchDirection side) =>
            new GlitchRequest { Target = target, Direction = side };
        private bool CanChaseTo(UnitHealth target, GlitchDirection side) =>
            Glitch.Preview(Chase(target, side), Time.timeAsDouble).CanExecute;

        // The screen distance (ReturnAimPixels at a 660-pixel-high screen, scaled to this one) past which the cursor
        // counts as aimed anew.
        private float ReaimPixels => strongTuning.ReturnAimPixels * Mathf.Max(1, Screen.height) / 660f;

        // The strong strike is on its way: a full charge let go this frame, or released and waiting to start or winding up.
        private bool StrongStrikeComing(PlayerCommand command) => StrongStrikeUnderway ||
            (Charge != null && Charge.IsReady(chargeClock) && !command.AttackHeld);
        private bool StrongStrikeUnderway => strongBuffered ||
            (Combat != null && Combat.Attack == PlayerAttack.Strong && Combat.Phase == PlayerAttackPhase.Windup);

        // A Shift kept for the strike: its target chosen now, as a fresh press with the cursor and keys it had. Its cursor
        // aimed the strike, so it never counts as moved since the hit (12-06 final audit: lab.js lets go and strikes at one
        // instant; moving the mouse in the windup is not a new aim).
        private void ResolveAwaitedGlitch()
        {
            bufferedGlitchAwaitsStrike = false;
            if (!bufferedGlitch) return;
            if (Glitch == null) { bufferedGlitch = false; return; }
            bufferedGlitchRequest = ChooseGlitch(awaitCursor, false, default, awaitMove, out bufferedGlitchIsPursuit, out _);
        }
        // The colour under the feet, or of the wall or ceiling hung on. In the air (12-08: the terrain teleport works there
        // too) it is the last one stood on or hung on, so a jump does not open faces of other colours; -1 before any.
        private int StandingGroup
        {
            get
            {
                int group = IsClinging ? Cling.Group : Motor != null && Motor.Ground != null ? GroundGroup() : -1;
                if (group >= 0) lastStandingGroup = group;
                return lastStandingGroup;
            }
        }
        private int lastStandingGroup = -1;
        // The terrain a hang reads along its face (the glitch's obstacles; Default without glitch tuning).
        private int TerrainMask => glitchTuning != null ? glitchTuning.ObstacleMask : 1;

        // The type under the feet: the ground collider's, or on a tilemap the tile under the middle of the feet
        // (else under either edge, when the middle is over a gap).
        private int GroundGroup()
        {
            var ground = Motor.Ground;
            Bounds feet = GetComponent<CapsuleCollider2D>().bounds;
            float y = feet.min.y - .05f;
            int group = TerrainLink.GroupAt(ground, new Vector2(feet.center.x, y));
            if (group < 0) group = TerrainLink.GroupAt(ground, new Vector2(feet.min.x + .05f, y));
            if (group < 0) group = TerrainLink.GroupAt(ground, new Vector2(feet.max.x - .05f, y));
            return group;
        }
        private Vector2 BodyCenter => GetComponent<CapsuleCollider2D>().bounds.center;

        // A glitch started or ended inside an active domain kills outright; invulnerability and remaining health do not matter.
        private void DieInGlitchHazard()
        {
            pendingGlitch = pendingAttack = pendingCancel = bufferedGlitch = waitingPursuit = false;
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
            // An attack keeps the way it turned once it ends (12-02, user: 방향 유지): the lift, the slam and the emergence
            // turn toward their target, so she stays facing it after (side and air swings already keep their start).
            if (Combat != null && Combat.IsAttacking) facing = Combat.Facing;
            CarryHeld();
            _ = StandingGroup;   // keeps the last colour stood on for a teleport from the air
        }

        private void StepPhysics()
        {
            if (Motor == null || tuning == null) return;
            double now = Time.timeAsDouble;
            KeepRideWithItsPartner();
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
            // Climbing over a wall's top takes no input until she stands on it (12-03): nothing is kept for after.
            // Before the shield and grab steps, which read their presses themselves.
            if (IsClinging && Cling.IsMantling)
            {
                pendingDrop = pendingWallJump = pendingAttack = pendingGlitch = bufferedGlitch = waitingPursuit = false;
                pendingSurface = pendingThrow = pendingGrab = pendingShield = strongBuffered = false;
                Charge?.Cancel();
            }
            StepShield(now);
            StepGrab(now);
            Cling?.Check(GetComponent<CapsuleCollider2D>(), TerrainMask);
            bool teleported = StepSurfaceTeleport(now);
            if (health != null && !health.IsAlive) return;
            if (pendingDrop) { pendingDrop = false; LetGoOfSurface(); }
            if (pendingWallJump) { pendingWallJump = false; KickOffWall(); }
            // With empty hands, attacking or a usable enemy glitch lets go first.
            if (IsClinging && !IsHoldingEnemy && (pendingAttack || strongBuffered ||
                (pendingGlitch && Glitch != null && (glitchIsPursuit ? CanChase(now) : CanReposition(now)) &&
                 Glitch.Preview(glitchRequest, now).CanExecute)))
                LetGoOfSurface();
            if (recoilQueued)
            {
                recoilQueued = false;
                stepping = false;   // the hit's push back takes over from the forward step
                ClearWallKick();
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
            if (!IsUnderground && !IsClinging) Motor.RefreshContacts();
            bool wasUnderground = IsUnderground;
            Glitch?.Tick(now);
            bool relocated = teleported;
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
                // A Shift kept for a strong strike that will not come after all (it was dropped) goes as a plain press.
                if (bufferedGlitch && bufferedGlitchAwaitsStrike && !StrongStrikeUnderway) ResolveAwaitedGlitch();
                if (bufferedGlitch && !bufferedGlitchAwaitsStrike && !pendingGlitch &&
                    (bufferedGlitchIsPursuit ? CanChase(now) : CanReposition(now)))
                {
                    // The kept press runs now; the glitch re-checks the target and space exactly as a fresh press would.
                    glitchRequest = bufferedGlitchRequest;
                    glitchIsPursuit = bufferedGlitchIsPursuit;
                    pendingGlitch = true;
                    bufferedGlitch = false;
                }
                else if (bufferedGlitch && !bufferedGlitchAwaitsStrike && (Combat == null || !Combat.IsAttacking))
                    bufferedGlitch = false;
                if (waitingPursuit && !pendingGlitch)
                {
                    glitchRequest = waitingPursuitRequest;
                    glitchIsPursuit = true;
                    pendingGlitch = true;
                }
                waitingPursuit = false;
                // A chase whose enemy died or whose moment passed is dropped; one pressed while it is still rising off the
                // floor beside her waits for it.
                if (pendingGlitch && glitchIsPursuit && Glitch != null)
                {
                    var chased = Pursuit?.Target(now);
                    var chasedBody = chased != null ? UnitPhysics2D.Body(chased) : null;
                    if (chasedBody == null || chased != glitchRequest.Target) pendingGlitch = false;
                    else if (CanChase(now) && Pursuit.WaitsForLiftOff(chasedBody.bounds,
                        chased.TryGetComponent<ILaunchable>(out var flight) ? flight.LaunchVelocity : Vector2.zero, Motor.IsGrounded))
                    {
                        waitingPursuit = true;
                        waitingPursuitRequest = glitchRequest;
                        pendingGlitch = false;
                    }
                }
                // Active domains: a glitch that would run is checked at its start (no movement at all) and at its arrival
                // (before any kept attack). Only the two points count, never the path.
                bool glitchFree = glitchIsPursuit ? CanChase(now) : CanReposition(now);
                if (pendingGlitch && Glitch != null && glitchFree && GlitchHazards.Count > 0 &&
                    GlitchHazards.Contains(BodyCenter) && Glitch.Preview(glitchRequest, now).CanExecute)
                {
                    DieInGlitchHazard();
                    return;
                }
                if (pendingGlitch && Glitch != null && glitchFree && Glitch.TryExecute(glitchRequest, now))
                {
                    // Repositioning never shortens the attack interval; a follow-up waits for Ready. The chase after a
                    // strong strike is the exception: it ends the strike's follow-through.
                    if (glitchIsPursuit) Combat?.SkipRecovery();
                    // A new arrival ends the ride before (BeginRide may start the next).
                    Pursuit?.ForgetRide();
                    NoteArrival();
                    unchecked { RepositionVersion++; }
                    Combat?.ExtendCombo(now);
                    relocated = true;
                    airHops = 0;   // a glitch renews the air swings that hop
                    ClearRecoil();
                    ClearJumpState();
                    FaceArrival();
                    if (GlitchHazards.Count > 0 && GlitchHazards.Contains(Glitch.Presentation.To)) { DieInGlitchHazard(); return; }
                    BeginRide(glitchRequest, glitchIsPursuit);
                }
                if (pendingAttack && !IsUnderground && Combat != null && Combat.CanAttack(now))
                {
                    Motor.RefreshContacts();
                    RefreshAimFacing();
                    Combat?.TryAttack(Glitch?.ArrivalTarget, facing, false, now, Motor.IsGrounded);
                }
            }
            // A press that arrived with a burrowing glitch is the next step's emergence request; so is a click still
            // held short of the strong strike (it would have been the slash).
            if (!wasUnderground && IsUnderground && Charge != null && Charge.IsCounting && !Charge.IsReady(chargeClock)) pendingAttack = true;
            pendingAttack = pendingAttack && !wasUnderground && IsUnderground;
            pendingGlitch = pendingCancel = glitchIsPursuit = false;
            glitchRequest = default;
            // Burrowing drops a charge or a released strike; nothing fires after coming back up.
            if (IsUnderground) { strongBuffered = false; Charge?.Cancel(); return; }
            // Hanging: no locomotion, jumping or recoil until it lets go.
            if (IsClinging)
            {
                // A swing begun before the hang still runs to Ready (no launch or recoil while hanging).
                if (Combat != null) { Combat.Tick(now); Combat.ConsumeRecoil(out _, out _); }
                airHops = 0;
                ApplyImpactFeedback();
                CrawlAlongSurface(); ClearJumpState(); ClearRecoil(); return;
            }
            bool wasDescending = Combat != null && Combat.IsDescending;
            if (Combat != null && Combat.Tick(now))
            {
                Motor.SetVerticalVelocity(Combat.LaunchSpeed);
                relocated = true;
                Pursuit?.ForgetRide();   // a lift carries her up on her own (lab.js comboLaunch)
            }
            if (Combat != null && Combat.ConsumeStrong(out var strikeDirection))
            {
                PerformStrongStrike(strikeDirection);
                // A Shift kept for this strike takes its target now: the chase when it struck (12-06 spec audit).
                if (bufferedGlitch && bufferedGlitchAwaitsStrike) ResolveAwaitedGlitch();
            }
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
            // No push back while riding an enemy's flight (2026-12-06): the flight carries on through the hit.
            if (Combat != null && Combat.ConsumeRecoil(out float recoil, out float recoilTime) && !Motor.IsCarried)
            {
                recoilQueued = true;
                queuedRecoilVelocity = recoil;
                queuedRecoilDuration = recoilTime;
            }
            BeginStep(now);
            bool movementLocked = Combat != null && Combat.BlocksMovement(Motor.IsGrounded);
            if (movementLocked)
            {
                // Attack-time jump presses must not escape into the first free physics step.
                jumpBuffer.Clear();
                ClearWallKick();
                jumpGraceAvailable = false;
                lastGroundedAt = double.NegativeInfinity;
            }
            if (movementLocked)
            {
                pendingJumpRelease = false;
                Motor.StopHorizontal();
            }
            // A slam ends the ride (lab.js).
            if (Combat != null && (Combat.IsPreparingSlam || Combat.IsDescending)) Pursuit?.ForgetRide();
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
            if (relocated) { ClearWallKick(); Motor.RefreshContacts(); return; }
            Motor.RefreshContacts();
            if (Motor.IsGrounded) { airHops = 0; Pursuit?.ForgetRide(); }
            // A ready charge in the air holds her height, and the enemy she came to when it is within the strike, until
            // the strike is over (2026-12-06 강타 공중전); a hit's knockback still wins.
            if (!recoilIsKnockback && HoldsHeightForStrong(now))
            {
                HoldPartner();
                ClearJumpState();
                ClearRecoil();
                Motor.Hover();
                return;
            }
            ReleasePartner();
            // An air swing hops her up and forward (a hit's knockback still wins). Riding an enemy's flight, it does not:
            // the two fly on.
            if (!recoilIsKnockback && !Motor.IsCarried && StartsAirHop(now, out float hopSide)) BeginAirHop(hopSide);
            if (recoilRemaining > 0f && ApplyRecoil()) return;
            if (movementLocked)
            {
                // Keep gravity and attack-owned vertical motion, but suppress locomotion throughout Recovery;
                // only the swing's own forward step moves her.
                float step = StepVelocity(now);
                if (step != 0f) Motor.SimulateRecoil(step, false, Time.fixedDeltaTime);
                else Motor.Simulate(0f, jumpHeld, Time.fixedDeltaTime);
                return;
            }
            if (Motor.IsGrounded) { lastGroundedAt = now; jumpGraceAvailable = true; wallKickRemaining = airHopRemaining = 0f; }
            if (wallJumpQueued)
            {
                wallJumpQueued = false;
                Motor.Jump(wallKick);
                wallKickRemaining = tuning.WallJumpLock;
                jumpGraceAvailable = false;
                jumpBuffer.Clear();
            }
            else if (jumpGraceAvailable && now - lastGroundedAt <= tuning.CoyoteTime &&
                jumpBuffer.TryConsume(now, tuning.InputBufferTime))
            {
                Motor.Jump();
                jumpGraceAvailable = false;
            }
            if (pendingJumpRelease) { Motor.CutJump(); pendingJumpRelease = false; }
            if (wallKickRemaining > 0f)
            {
                // The kick's sideways speed replaces the stick; gravity and the jump's held/let-go height still apply.
                wallKickRemaining -= Time.fixedDeltaTime;
                Motor.SimulateRecoil(wallKick.x, jumpHeld, Time.fixedDeltaTime);
                return;
            }
            if (airHopRemaining > 0f)
            {
                airHopRemaining -= Time.fixedDeltaTime;
                Motor.SimulateRecoil(airHopVelocity, jumpHeld, Time.fixedDeltaTime);
                return;
            }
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
            if (Combat != null && Combat.ConsumeBlock()) visual?.PresentBlock();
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
                pendingThrow = pendingSurface = false;
                // Any hit, light ones included, drops off a surface (before any knockback).
                LetGoOfSurface();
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
                // Hurt, she forgets the arrival and the ride (lab.js).
                arrivalTarget = null;
                Pursuit?.ForgetRide();
                Feedback?.Reset();
                PresentDamage();
                Glitch?.CancelUnderground();
                ClearWallKick();
                pendingGlitch = pendingAttack = pendingCancel = bufferedGlitch = waitingPursuit = false;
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
            else { Glitch?.Reset(); jammedUntil = double.NegativeInfinity; }
            if (Combat != null && (Combat.IsDescending || Combat.IsPreparingSlam)) Motor?.StopSlam();
            Combat?.Reset();
            pendingGlitch = pendingAttack = pendingCancel = bufferedGlitch = waitingPursuit = pendingShield = pendingGrab = pendingThrow = pendingSurface = pendingDrop = pendingWallJump = false;
            Cling?.End();
            Grab?.Release();
            throwWindingUp = false;
            glitchRequest = bufferedGlitchRequest = default;
            Shield?.Cancel(Time.timeAsDouble);
            Charge?.Cancel();
            Pursuit?.Clear();
            Pursuit?.ForgetRide();
            arrivalTarget = null;
            ReleasePartner();
            Motor?.EndCarry();
            rideFlight = null;
            rideTarget = null;
            strongBuffered = strongReturn = false;
            ClearJumpState();
            ClearRecoil();
            horizontalInput = verticalInput = 0f;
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

        // Air attack hop (2026-12-11, user: 잠깐 멈추는 대신 위로 살짝 뛰어오르며 진행 방향으로, 45도로 약간 가속; replaces the
        // 0.05 s hold of 11-30/12-01): a new air swing sends her up and forward at AirHopSpeed each, the forward speed held
        // for AirHopTime. Each takes one of the hops she has until she lands (or hangs); past them, the swing just falls.
        private int airHops;
        private uint hopAttackVersion;
        private float airHopRemaining, airHopVelocity;

        // In the air: from the charge's ready moment (or a strong strike waiting to start) through the strike's windup,
        // hit and follow-through.
        private bool HoldsHeightForStrong(double now)
        {
            if (Charge == null || Motor.IsGrounded || IsClinging || IsUnderground) return false;
            if (Charge.IsReady(chargeClock) || strongBuffered) return true;
            return Combat != null && Combat.IsAttacking && Combat.Attack == PlayerAttack.Strong && Combat.GetPresentation(now).Airborne;
        }

        // The enemy she has just glitched to, or else rides with (12-06 spec audit, lab.js airborneChargePartner), when
        // it flies a parabola within the strike, is held with her once the charge is ready.
        private void HoldPartner()
        {
            if (heldPartner != null || !(Charge.IsReady(chargeClock) || strongBuffered)) return;
            var target = FreshArrival ?? Pursuit?.RidePartner;
            if (target == null || !UnitPhysics2D.IsAvailable(target) || !target.TryGetComponent<ILaunchable>(out var flight) ||
                !flight.IsLaunched || flight.LaunchGravity <= 0f) return;
            var targetBody = UnitPhysics2D.Body(target);
            if (targetBody == null || !InStrongReach(targetBody)) return;
            if (flight.SuspendLaunch()) heldPartner = flight;
        }

        private UnitHealth FreshArrival => arrivalTarget != null && Glitch != null && Glitch.ArrivalTarget == arrivalTarget &&
            Glitch.SuccessVersion == arrivalGlitch && (Combat == null || Combat.AttackVersion == arrivalAttack) ? arrivalTarget : null;

        private void NoteArrival()
        {
            arrivalTarget = Glitch?.ArrivalTarget;
            arrivalGlitch = Glitch?.SuccessVersion ?? 0;
            arrivalAttack = Combat?.AttackVersion ?? 0;
        }

        // Missed or let go: it flies on along its own parabola. Struck, it already took its new flight (Resume does nothing).
        private void ReleasePartner()
        {
            if (heldPartner == null) return;
            if (heldPartner is MonoBehaviour alive && alive != null) heldPartner.ResumeLaunch();
            heldPartner = null;
        }

        private bool InStrongReach(Collider2D target)
        {
            Vector2 center = BodyCenter;
            if (strongTuning.Radius > 0f && Vector2.Distance(target.ClosestPoint(center), center) <= strongTuning.Radius) return true;
            var crescent = StrongCrescent(center, facing < 0f ? -1f : 1f);
            return crescent.HasValue && crescent.Value.Contains(target);
        }

        private PlayerLaunchStrike.CrescentReach? StrongCrescent(Vector2 center, float side) => strongTuning.HasCrescent
            ? new PlayerLaunchStrike.CrescentReach
            {
                Center = center + new Vector2(strongTuning.CrescentCenter.x * side, strongTuning.CrescentCenter.y),
                Radii = strongTuning.CrescentRadii, From = strongTuning.CrescentFrom, To = strongTuning.CrescentTo, Facing = side
            }
            : (PlayerLaunchStrike.CrescentReach?)null;

        // The first step of a new air swing that still has a hop. side: the way she is steering, else the swing's way.
        private bool StartsAirHop(double now, out float side)
        {
            side = 0f;
            if (Combat == null || combatTuning == null || !Combat.IsAttacking || Motor.IsGrounded) return false;
            var attack = Combat.GetPresentation(now);
            // An air strong strike holds by its own rule (HoldsHeightForStrong) and uses none of these.
            if (attack.Kind != PlayerAttack.Air || attack.Version == hopAttackVersion) return false;
            hopAttackVersion = attack.Version;
            if (airHops >= combatTuning.AirHopAttacks || combatTuning.AirHopSpeed <= 0f) return false;
            airHops++;
            side = Mathf.Abs(horizontalInput) > .01f ? Mathf.Sign(horizontalInput) : Combat.Facing;
            return true;
        }

        private void BeginAirHop(float side)
        {
            float speed = combatTuning.AirHopSpeed;
            ClearJumpState();
            ClearRecoil();
            airHopVelocity = side * Mathf.Max(speed, side * Motor.Velocity.x);
            airHopRemaining = combatTuning.AirHopTime;
            if (Motor.Velocity.y < speed) Motor.SetVerticalVelocity(speed);
        }

        // Ground attack step (2026-12-01, anim session: 지상 공격에 앞으로 내딛기): each ground side swing, and a strong
        // strike begun on the ground, steps forward over its windup + active time, fast at first and easing out so most of
        // it is covered by the time the swing hits. Walls stop it physically; a living enemy ahead and a platform edge end
        // it. Air attacks never step.
        private const float StepEasePower = 4f;
        private uint stepAttackVersion;
        private bool stepping;
        private double stepStartedAt;
        private float stepDuration, stepDistance, stepDirection, stepCovered;
        private readonly System.Collections.Generic.List<Collider2D> stepHits = new System.Collections.Generic.List<Collider2D>(16);

        private void BeginStep(double now)
        {
            if (Combat == null || combatTuning == null || !Combat.IsAttacking) { stepping = false; return; }
            var attack = Combat.GetPresentation(now);
            if (attack.Version == stepAttackVersion) return;
            stepAttackVersion = attack.Version;
            stepping = false;
            if (attack.Airborne || !Motor.IsGrounded) return;
            float distance, time;
            if (attack.Kind == PlayerAttack.Side)
            {
                distance = combatTuning.SideStepDistance;
                time = combatTuning.SideStepTime > 0f ? combatTuning.SideStepTime : combatTuning.Windup + combatTuning.ActiveDuration;
            }
            else if (attack.Kind == PlayerAttack.Strong && strongTuning != null)
            {
                distance = combatTuning.StrongStepDistance;
                time = combatTuning.StrongStepTime > 0f ? combatTuning.StrongStepTime : strongTuning.Windup + strongTuning.ActiveDuration;
            }
            else return;
            if (distance <= 0f) return;
            stepping = true;
            stepStartedAt = attack.StartedAt;
            stepDuration = time;
            stepDistance = distance;
            stepDirection = Combat.Facing;
            stepCovered = 0f;
        }

        // This physics step's share of the eased step, as a horizontal speed (0 when nothing is left or it is blocked).
        private float StepVelocity(double now)
        {
            if (!stepping) return 0f;
            if (Combat == null || !Combat.IsAttacking || Combat.GetPresentation(now).Version != stepAttackVersion || !Motor.IsGrounded)
            {
                stepping = false;
                return 0f;
            }
            float dt = Time.fixedDeltaTime;
            float u = stepDuration > 0f ? Mathf.Clamp01((float)((now + dt - stepStartedAt) / stepDuration)) : 1f;
            float covered = 1f - Mathf.Pow(1f - u, StepEasePower);
            float delta = (covered - stepCovered) * stepDistance;
            stepCovered = covered;
            if (u >= 1f) stepping = false;
            if (delta <= 0f) return 0f;
            float room = StepRoom(delta);
            if (room < delta) { stepping = false; delta = room; }
            if (delta <= 0f || !Motor.HasGroundAhead(stepDirection, delta)) { stepping = false; return 0f; }
            return stepDirection * delta / dt;
        }

        // How far she can step before touching a living enemy ahead; one she already overlaps from behind stops it at once.
        private float StepRoom(float distance)
        {
            var bounds = GetComponent<CapsuleCollider2D>().bounds;
            var area = new Vector2(bounds.size.x + distance, bounds.size.y * .9f);
            var center = new Vector2(bounds.center.x + stepDirection * distance * .5f, bounds.center.y);
            Physics2D.OverlapBox(center, area, 0f, UnitPhysics2D.Filter(combatTuning.TargetMask), stepHits);
            float room = distance;
            for (int i = 0; i < stepHits.Count; i++)
            {
                var other = stepHits[i];
                if (other.isTrigger) continue;
                var target = other.GetComponentInParent<UnitHealth>();
                if (target == null || target.Owner == this || !target.IsAlive || target.Owner.Kind != UnitKind.Monster) continue;
                var enemy = other.bounds;
                float gap = stepDirection > 0f ? enemy.min.x - bounds.max.x : bounds.min.x - enemy.max.x;
                if (gap < 0f)
                {
                    if ((enemy.center.x - bounds.center.x) * stepDirection > 0f) return 0f;
                    continue;
                }
                room = Mathf.Min(room, gap);
            }
            return room;
        }

        // Also ends a wall kick: whatever stops or replaces her motion (a hover, a slam, a hang, a reset) ends it too.
        private void ClearRecoil()
        {
            ClearWallKick();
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
