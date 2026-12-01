namespace ActionPlatformer.Units.Fsm
{
    public sealed partial class EnemyFsmDefinition
    {
        // Surveillance turret: watches the half-plane it faces and half-turns between watches; a successful
        // player reposition restarts its scan; the locked shot is fired by the shared Locked state.
        private sealed class SurveillanceRules : BeamRules
        {
            public SurveillanceRules(Context context) : base(context) { }
            public override IFsmState TickIdle(float deltaTime)
            {
                if (!c.Combat.RefreshTarget(S.detectionRange, float.PositiveInfinity, c.Facing))
                {
                    c.Ground?.Stop();
                    return c.Elapsed >= S.idleTurnInterval ? c.Turn : null;
                }
                return c.Prepare;
            }
            public override void EnterPreparing()
            {
                c.Duration = S.scanDuration;
                c.Vertical = false;
            }
            public override IFsmState TickPreparing()
            {
                if (!c.Combat.ValidTarget(c.Combat.Target, S.detectionRange)) return c.Idle;
                uint version = c.Combat.TargetReposition;
                if (version != c.ObservedReposition) { c.ObservedReposition = version; c.Elapsed = 0f; }
                c.Track();
                return null;
            }
            // The turret holds its shot pose through the beam, then tracks during its existing cooldown.
            public override void TickRecovery()
            {
                if (c.Elapsed >= S.beamDisplayDuration && c.Combat.ValidTarget(c.Combat.Target, S.detectionRange)) c.Track();
            }
        }
    }
}
