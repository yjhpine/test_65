using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Units.Fsm
{
    // The per-unit graph shared by all three patterns. Phases that do not depend on the pattern run here;
    // the pattern's own decisions are asked from its rules object (Shield, Surveillance or Drone).
    public sealed partial class EnemyFsmDefinition
    {
        // Pattern-specific parts of the shared states. Each unit's Context holds one, chosen from the pattern.
        private interface IPatternRules
        {
            IFsmState TickIdle(float deltaTime);          // Recognition and the start of a telegraph.
            void EnterPreparing();                        // Fixes facing, duration and vertical choice.
            IFsmState TickPreparing();                    // Checked before the telegraph's clock: null = continue.
                                                          // May restart that clock (Surveillance resets Elapsed).
            IFsmState AfterPreparing();                   // The state once the telegraph is over.
            void TickRecovery();
            bool TurnsWhileTracking { get; }              // Whether Track() also turns Facing.
        }
        // The two beam patterns (Surveillance, Drone): they track while aiming and end every telegraph in the Locked
        // shot.
        private abstract class BeamRules : IPatternRules
        {
            protected readonly Context c;
            protected EnemyFsmDefinition S => c.S;
            protected BeamRules(Context context) { c = context; }
            public bool TurnsWhileTracking => true;
            public abstract IFsmState TickIdle(float deltaTime);
            public abstract void EnterPreparing();
            public abstract IFsmState TickPreparing();
            public IFsmState AfterPreparing() => c.Locked;
            public abstract void TickRecovery();
        }
        // The definition is immutable at runtime; each unit gets its own graph and action state.
        private sealed class Context : IEnemyActionState
        {
            public readonly Unit Owner; public readonly EnemyCombat2D Combat; public readonly UnitHealth Health;
            public readonly GroundMovement2D Ground; public readonly FlyingMovement2D Flying; public readonly EnemyFsmDefinition S;
            public readonly IPatternRules Rules;
            public readonly State Idle, Turn, Prepare, Locked, Dash, Recover, Death, Strike, React;
            public EnemyPhase Phase { get; set; }
            public float Elapsed { get; set; }
            public float Duration, Distance, TurnTo;
            // Shield: how long the player has been recognized in Idle, and the time since the last telegraph began.
            public float Recognized, SinceTelegraph = float.PositiveInfinity;
            public float Facing { get; set; }
            public Vector2 Aim { get; set; }
            public bool Vertical { get; set; }
            public float Progress => Duration <= 0 ? 1f : Mathf.Clamp01(Elapsed / Duration);
            public bool First = true;
            public uint ObservedReposition, ObservedDamage;
            public Vector2 PreviousCenter;
            public Context(Unit owner, EnemyCombat2D combat, UnitHealth health, GroundMovement2D ground, FlyingMovement2D flying, EnemyFsmDefinition settings)
            {
                Owner = owner; Combat = combat; Health = health; Ground = ground; Flying = flying; S = settings; Facing = combat.InitialFacing;
                ObservedDamage = health.DamageVersion;
                Rules = CreateRules(settings.pattern, this);
                Idle = new State(this, EnemyPhase.Idle); Turn = new State(this, EnemyPhase.Turning); Prepare = new State(this, EnemyPhase.Preparing);
                Locked = new State(this, EnemyPhase.Locked); Dash = new State(this, EnemyPhase.Dash); Recover = new State(this, EnemyPhase.Recovery); Death = new State(this, EnemyPhase.Death);
                Strike = new State(this, EnemyPhase.Strike); React = new State(this, EnemyPhase.Reacting);
                combat.Bind(settings, this); flying?.Configure(S.cruiseRadius, S.cruiseAmplitude, S.horizontalSpeed, S.verticalSpeed);
            }
            // CreateInitialState validates the pattern first, so the default case is never reached.
            private static IPatternRules CreateRules(EnemyPattern pattern, Context context)
            {
                switch (pattern)
                {
                    case EnemyPattern.Shield: return new ShieldRules(context);
                    case EnemyPattern.Surveillance: return new SurveillanceRules(context);
                    case EnemyPattern.Drone: return new DroneRules(context);
                    default: throw new System.InvalidOperationException("Invalid enemy pattern.");
                }
            }
            public void Stop() { Ground?.Stop(); Flying?.Cruise(false); }
            // Done being moved (launched, slammed, knocked) and, on legs, back on the ground.
            public bool Settled => Ground != null ? !Ground.IsForcedMoving && Ground.IsGrounded : Flying == null || !Flying.IsForcedMoving;
            public void Cancel() { Stop(); Ground?.CancelForcedMovement(); Flying?.CancelForcedMovement(); Combat.ClearAttack(); }
            public void Track()
            {
                if (Combat.Target == null || !Combat.Target.CanReceiveDamage) return;
                Vector2 delta = Combat.TargetCenter - Combat.AimOrigin;
                Aim = delta.sqrMagnitude > .00001f ? delta.normalized : Vector2.right * Facing;
                if (Rules.TurnsWhileTracking && Mathf.Abs(delta.x) > .01f) Facing = Mathf.Sign(delta.x);
            }
        }
        private sealed class State : IFsmState
        {
            private readonly Context c; private readonly EnemyPhase phase;
            private EnemyFsmDefinition S => c.S;
            public State(Context context, EnemyPhase value) { c = context; phase = value; }
            public void Enter()
            {
                c.Phase = phase; c.Elapsed = 0f; c.Duration = 0f; c.Stop();
                switch (phase)
                {
                    case EnemyPhase.Idle: c.Flying?.Cruise(true); break;
                    case EnemyPhase.Turning:
                        c.TurnTo = -c.Facing;
                        c.Duration = S.idleTurnDuration;
                        break;
                    case EnemyPhase.Preparing:
                        c.Track(); c.ObservedReposition = c.Combat.TargetReposition;
                        c.Rules.EnterPreparing();
                        break;
                    case EnemyPhase.Locked: c.Duration = S.lockDuration; c.First = false; break;
                    case EnemyPhase.Dash:
                        c.First = false; c.Duration = c.Distance / S.dashSpeed; c.PreviousCenter = c.Combat.Center; c.Combat.BeginDash();
                        if (c.Ground.IsGrounded && !c.Ground.IsForcedMoving) c.Ground.MoveTo(c.Ground.Position.x + c.Facing * c.Distance, S.dashSpeed);
                        break;
                    case EnemyPhase.Strike: c.First = false; c.Duration = S.strikeDuration; c.Combat.Strike(c.Facing); break;
                    case EnemyPhase.Recovery: c.Duration = S.recovery; break;
                    case EnemyPhase.Reacting: c.Combat.ClearAttack(); break;
                    case EnemyPhase.Death: c.Cancel(); c.Duration = S.deathDuration; break;
                }
            }
            public IFsmState Tick(float deltaTime)
            {
                if (!c.Health.IsAlive && phase != EnemyPhase.Death) return c.Death;
                c.SinceTelegraph += deltaTime;
                // 2026-12-08 spec (common rules): any hit that deals damage stuns a living unit; the telegraph or
                // attack in progress is dropped and not resumed. Another hit while stunned restarts the stun.
                // A shield-blocked hit deals no damage and never gets here.
                if (c.Health.DamageVersion != c.ObservedDamage)
                {
                    c.ObservedDamage = c.Health.DamageVersion;
                    if (phase == EnemyPhase.Reacting) c.Elapsed = 0f;
                    else if (phase != EnemyPhase.Death) return c.React;
                }
                c.Elapsed += deltaTime;
                switch (phase)
                {
                    case EnemyPhase.Idle:
                        return c.Rules.TickIdle(deltaTime);
                    case EnemyPhase.Turning:
                        if (c.Elapsed < c.Duration) return null;
                        c.Facing = c.TurnTo; return c.Idle;
                    case EnemyPhase.Preparing:
                        IFsmState cancelled = c.Rules.TickPreparing();
                        if (cancelled != null) return cancelled;
                        if (c.Elapsed < c.Duration) return null;
                        return c.Rules.AfterPreparing();
                    case EnemyPhase.Locked:
                        if (c.Elapsed < c.Duration) return null;
                        c.Combat.Fire(c.Aim, c.Vertical); return c.Recover;
                    case EnemyPhase.Dash:
                        // Reacting bodies cannot deal contact damage or restart their attack movement.
                        if (!c.Ground.IsForcedMoving) c.Combat.HitDashPath(c.PreviousCenter);
                        c.PreviousCenter = c.Combat.Center;
                        if (c.Ground.IsForcedMoving || !c.Ground.IsGrounded || c.Ground.IsBlocked || c.Ground.HasArrived || c.Elapsed >= c.Duration) return c.Recover;
                        return null;
                    case EnemyPhase.Strike:
                        return c.Elapsed >= c.Duration ? c.Recover : null;
                    case EnemyPhase.Reacting:
                        // Stunned until the time is up and it is done being moved; then a shield comes up again.
                        return c.Elapsed >= S.stunDuration && c.Settled ? c.Idle : null;
                    case EnemyPhase.Recovery:
                        c.Rules.TickRecovery();
                        return c.Elapsed >= c.Duration ? c.Idle : null;
                    case EnemyPhase.Death:
                        if (c.Elapsed >= c.Duration) c.Owner.gameObject.SetActive(false);
                        return null;
                }
                return null;
            }
            public void Exit()
            {
                c.Stop();
                // Picked up (the FSM is stopped): whatever it was doing ends; it starts again from waiting.
                if ((c.Ground != null && c.Ground.IsHeld) || (c.Flying != null && c.Flying.IsHeld))
                { c.Combat.ClearAttack(); c.Phase = EnemyPhase.Idle; c.Elapsed = 0f; }
                if (!c.Owner.isActiveAndEnabled)
                {
                    c.Cancel(); c.First = true; c.Facing = c.Combat.InitialFacing; c.Elapsed = 0; c.Phase = EnemyPhase.Idle;
                    c.Recognized = 0f; c.SinceTelegraph = float.PositiveInfinity;
                    c.ObservedDamage = c.Health.DamageVersion; // a hit taken just before being switched off is not a stun later
                }
            }
        }
    }
}
