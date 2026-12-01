using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Units.Fsm
{
    public sealed partial class EnemyFsmDefinition
    {
        // Shield soldier (Rush) and front shield (Strike): never walks, turns only as a telegraph starts,
        // keeps the attack interval between telegraph starts, and is knocked out of any action by an interrupting hit.
        private sealed class ShieldRules : IPatternRules
        {
            private readonly Context c;
            private EnemyFsmDefinition S => c.S;
            public ShieldRules(Context context) { c = context; }
            public bool TurnsWhileTracking => false;
            // Shield units never walk after the player. A telegraph needs recognition (range, height, sight, on screen)
            // held for the recognition delay, the attack interval since the last telegraph, and a grounded stance;
            // Strike additionally needs the player within its trigger distance.
            public IFsmState TickIdle(float deltaTime)
            {
                c.Ground.Stop();
                if (!c.Combat.RefreshTarget(S.detectionRange, S.detectionHeight) || !c.Combat.TargetSeesUs()) { c.Recognized = 0f; return null; }
                c.Recognized += deltaTime;
                if (c.Recognized < S.recognitionDelay || c.SinceTelegraph < S.attackInterval || c.Ground.IsForcedMoving || !c.Ground.IsGrounded)
                    return null;
                Vector2 delta = c.Combat.TargetCenter - c.Combat.Center;
                if (Mathf.Abs(delta.y) > S.approachHeight) return null;
                if (S.shieldAttack == ShieldAttack.Strike && Mathf.Abs(delta.x) > S.strikeTriggerDistance) return null;
                return c.Prepare;
            }
            public void EnterPreparing()
            {
                c.Duration = c.First ? S.firstPreparation : S.preparation;
                c.Vertical = false;
                // The only moment a shield unit turns; direction and rush path then stay fixed to recovery.
                float dx = c.Combat.TargetCenter.x - c.Combat.Center.x;
                if (Mathf.Abs(dx) > .01f) c.Facing = Mathf.Sign(dx);
                c.SinceTelegraph = 0f;
                c.Distance = S.dashMaxDistance;
            }
            // A shield telegraph is cancelled when recognition is lost; the attack interval still counts from it.
            public IFsmState TickPreparing() =>
                !c.Combat.ValidTarget(c.Combat.Target, S.detectionRange, S.detectionHeight) || !c.Combat.TargetSeesUs() ? c.Idle : null;
            public IFsmState AfterPreparing()
            {
                if (S.shieldAttack == ShieldAttack.Strike) return c.Strike;
                return c.Ground.IsGrounded && !c.Ground.IsForcedMoving ? c.Dash : c.Recover;
            }
            // A shield unit is knocked out of any action, shield down, until it lands; the attack is not resumed.
            // A dead unit ignores it: the killing blow's own interrupt must not restart the death delay via Reacting.
            public IFsmState OnInterrupt(EnemyPhase phase) =>
                phase != EnemyPhase.Reacting && phase != EnemyPhase.Death ? c.React : null;
            public void TickRecovery() { }
        }
    }
}
