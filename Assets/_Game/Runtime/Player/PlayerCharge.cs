using UnityEngine;

namespace ActionPlatformer.Player
{
    // How long attack has been held. Releasing a full charge requests one strong strike.
    public sealed class PlayerCharge
    {
        private readonly StrongStrikeTuning tuning;
        private double pressedAt = double.NaN;
        private bool released;

        public PlayerCharge(StrongStrikeTuning tuning) { this.tuning = tuning; }

        public uint ReleaseVersion { get; private set; }
        public bool IsCounting => !double.IsNaN(pressedAt);
        public bool IsCharging(double now) => IsCounting && now - pressedAt >= tuning.IndicatorDelay;
        public bool IsReady(double now) => IsCounting && now - pressedAt >= tuning.ChargeTime - 1e-6;
        public float Progress(double now) => IsCounting ? Mathf.Clamp01((float)((now - pressedAt) / tuning.ChargeTime)) : 0f;

        public void Press(double now) => pressedAt = now;

        // Releasing before the charge is full just ends it.
        public void Hold(bool held, double now)
        {
            if (!IsCounting || held) return;
            if (IsReady(now))
            {
                released = true;
                unchecked { ReleaseVersion++; }
            }
            pressedAt = double.NaN;
        }

        public bool ConsumeRelease()
        {
            bool pending = released;
            released = false;
            return pending;
        }

        public void Cancel()
        {
            pressedAt = double.NaN;
            released = false;
        }
    }
}
