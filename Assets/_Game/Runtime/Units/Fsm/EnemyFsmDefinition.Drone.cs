using UnityEngine;

namespace ActionPlatformer.Units.Fsm
{
    public sealed partial class EnemyFsmDefinition
    {
        // Flying drone: tracks through its whole preparation, whose last lockDuration is the shared Locked state;
        // a nearby player (horizontally) gets the vertical lightning, a distant one the aimed shot.
        private sealed class DroneRules : BeamRules
        {
            public DroneRules(Context context) : base(context) { }
            public override IFsmState TickIdle(float deltaTime)
            {
                if (!c.Combat.RefreshTarget(S.detectionRange, float.PositiveInfinity, 0f))
                {
                    c.Ground?.Stop();
                    return null;
                }
                return c.Prepare;
            }
            public override void EnterPreparing()
            {
                c.Duration = c.First ? S.firstPreparation : S.preparation;
                c.Duration = Mathf.Max(0f, c.Duration - S.lockDuration);
                c.Vertical = Mathf.Abs(c.Combat.TargetCenter.x - c.Combat.Center.x) < S.verticalAttackDistance;
            }
            public override IFsmState TickPreparing()
            {
                c.Track();
                return null;
            }
            public override void TickRecovery() { }
        }
    }
}
