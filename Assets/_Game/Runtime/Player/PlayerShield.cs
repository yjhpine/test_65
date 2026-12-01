using UnityEngine;

namespace ActionPlatformer.Player
{
    public enum ShieldPhase { Off = 0, Active = 1, Cooldown = 2 }

    // Shield state only. PlayerUnit decides when it may be used and performs the burst.
    public sealed class PlayerShield
    {
        private readonly ShieldTuning tuning;
        private double phaseEndsAt;
        private bool burstPending;

        public PlayerShield(ShieldTuning tuning) { this.tuning = tuning; }

        public ShieldPhase Phase { get; private set; }
        public uint BurstVersion { get; private set; }
        public float Remaining01(double now) =>
            Phase == ShieldPhase.Active ? Mathf.Clamp01((float)((phaseEndsAt - now) / tuning.Duration)) : 0f;

        // Off raises the shield; a second press while it is up bursts it.
        public bool TryPress(double now, bool canUse)
        {
            Tick(now);
            if (!canUse) return false;
            if (Phase == ShieldPhase.Active) { Burst(now); return true; }
            if (Phase != ShieldPhase.Off) return false;
            Phase = ShieldPhase.Active;
            phaseEndsAt = now + tuning.Duration;
            return true;
        }

        // A hit taken while the shield is up bursts it.
        public bool Absorb(double now)
        {
            Tick(now);
            if (Phase != ShieldPhase.Active) return false;
            Burst(now);
            return true;
        }

        public void Tick(double now)
        {
            if (Phase == ShieldPhase.Active && now >= phaseEndsAt) BeginCooldown(phaseEndsAt);
            if (Phase == ShieldPhase.Cooldown && now >= phaseEndsAt) Phase = ShieldPhase.Off;
        }

        public bool ConsumeBurst()
        {
            bool pending = burstPending;
            burstPending = false;
            return pending;
        }

        // Death, control locks and disabling put the shield out without a burst.
        public void Cancel(double now)
        {
            burstPending = false;
            if (Phase == ShieldPhase.Active) BeginCooldown(now);
        }

        private void Burst(double now)
        {
            burstPending = true;
            unchecked { BurstVersion++; }
            BeginCooldown(now);
        }

        private void BeginCooldown(double now)
        {
            Phase = ShieldPhase.Cooldown;
            phaseEndsAt = now + tuning.Cooldown;
        }
    }
}
