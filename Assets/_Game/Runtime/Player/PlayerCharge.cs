using UnityEngine;

namespace ActionPlatformer.Player
{
    // What a press of attack turned into: let go before the charge is ready = the slash; after = the strong strike;
    // held to the maximum = the strong strike by itself.
    public enum ChargeRelease { None = 0, Slash = 1, Strong = 2 }

    // How long attack has been held, and what the press turned into.
    public sealed class PlayerCharge
    {
        private readonly StrongStrikeTuning tuning;
        private double pressedAt = double.NaN;
        private ChargeRelease release;

        public PlayerCharge(StrongStrikeTuning tuning) { this.tuning = tuning; }

        public uint ReleaseVersion { get; private set; }
        public bool IsCounting => !double.IsNaN(pressedAt);
        // The charge shows sooner in the air (2026-12-06 animation spec: the sword is drawn from 0.09 s up there).
        private float ShowsAfter(bool airborne) => airborne ? tuning.AirIndicatorDelay : tuning.IndicatorDelay;
        public bool IsCharging(double now, bool airborne = false) => IsCounting && now - pressedAt >= ShowsAfter(airborne);
        public bool IsReady(double now) => IsCounting && now - pressedAt >= tuning.ChargeTime - 1e-6;
        public float Progress(double now) => IsCounting ? Mathf.Clamp01((float)((now - pressedAt) / tuning.ChargeTime)) : 0f;
        // From the moment the charge shows (0) to the moment it is ready (1).
        public float Gather(double now, bool airborne = false)
        {
            if (!IsCounting) return 0f;
            float delay = ShowsAfter(airborne), span = tuning.ChargeTime - delay;
            return span <= 1e-6f ? (IsReady(now) ? 1f : 0f) : Mathf.Clamp01((float)((now - pressedAt - delay) / span));
        }

        public void Press(double now) => pressedAt = now;

        public void Hold(bool held, double now)
        {
            if (!IsCounting) return;
            if (held)
            {
                if (now - pressedAt >= tuning.MaxChargeTime - 1e-6) Finish(ChargeRelease.Strong);
                return;
            }
            Finish(IsReady(now) ? ChargeRelease.Strong : ChargeRelease.Slash);
        }

        private void Finish(ChargeRelease kind)
        {
            release = kind;
            if (kind == ChargeRelease.Strong) unchecked { ReleaseVersion++; }
            pressedAt = double.NaN;
        }

        public ChargeRelease ConsumeRelease()
        {
            var pending = release;
            release = ChargeRelease.None;
            return pending;
        }

        public void Cancel()
        {
            pressedAt = double.NaN;
            release = ChargeRelease.None;
        }
    }
}
