using UnityEngine;

namespace ActionPlatformer.Player
{
    // The jump's gravities and take-off speed, solved from the jump spec's targets (2026-12-02, GLITCH 점프 조작 기준):
    // a held jump rises to Height in TimeToApex and lands at take-off height after AirTime; inside the top ApexBand
    // (rising and falling, while held) gravity is scaled by ApexGravityScale; letting go on take-off tops out at TapHeight.
    public readonly struct JumpArc
    {
        public readonly float Height, ApexBand, ApexGravityScale, TapHeight, TimeToApex, AirTime;
        // Held rise outside the band.
        public readonly float RiseGravity;
        public readonly float TakeoffSpeed;
        // Fall outside the band, and every fall after letting go.
        public readonly float FallGravity;
        // Rising after letting go: the speed is kept and this slows it.
        public readonly float ReleaseGravity;
        // A held rise is in the band once its speed is at most this.
        public readonly float BandEntrySpeed;

        private JumpArc(float height, float band, float scale, float tap, float timeToApex, float airTime,
            float rise, float takeoff, float fall, float release, float bandEntry)
        {
            Height = height; ApexBand = band; ApexGravityScale = scale; TapHeight = tap; TimeToApex = timeToApex; AirTime = airTime;
            RiseGravity = rise; TakeoffSpeed = takeoff; FallGravity = fall; ReleaseGravity = release; BandEntrySpeed = bandEntry;
        }

        // Out-of-range targets are pulled into range, so the arc is always finite and rises.
        public static JumpArc Solve(float height, float timeToApex, float airTime, float tapHeight, float apexBand, float apexGravityScale)
        {
            float h = Mathf.Max(0.1f, height);
            float b = Mathf.Clamp(apexBand, 0f, h * 0.9f);
            float s = Mathf.Clamp(apexGravityScale, 0.05f, 1f);
            float up = Mathf.Max(0.01f, timeToApex);
            float down = Mathf.Max(0.01f, airTime - up);
            float tap = Mathf.Clamp(tapHeight, 0.01f, h);
            // a: band entry speed per sqrt(gravity); r: take-off (or landing-entry) speed per sqrt(gravity).
            float a = Mathf.Sqrt(2f * s * b);
            float r = Mathf.Sqrt(2f * s * b + 2f * (h - b));
            // Rise: (v0 - v1) / g + v1 / (s g) = up, with v0 = r sqrt(g), v1 = a sqrt(g).
            float rootRise = (r - a + a / s) / up;
            // Fall: band time sqrt(2b / s) / sqrt(G), then h - b from a sqrt(G) at G; the two sum to down.
            float rootFall = (r - a + Mathf.Sqrt(2f * b / s)) / down;
            float rise = rootRise * rootRise, takeoff = r * rootRise;
            return new JumpArc(h, b, s, tap, up, up + down, rise, takeoff, rootFall * rootFall,
                takeoff * takeoff / (2f * tap), a * rootRise);
        }

        // Continuous-time arc of a jump let go `heldFor` seconds after take-off (0 = on take-off): its top above
        // take-off and when it lands back at take-off height. Used to check the spec's examples.
        public void ReleasedArc(float heldFor, out float top, out float landsAt)
        {
            float bandStart = (TakeoffSpeed - BandEntrySpeed) / RiseGravity;
            float t = Mathf.Max(0f, heldFor), y, v;
            if (t <= bandStart) { v = TakeoffSpeed - RiseGravity * t; y = (TakeoffSpeed + v) * 0.5f * t; }
            else
            {
                float bandGravity = RiseGravity * ApexGravityScale, inBand = Mathf.Min(t - bandStart, BandEntrySpeed / bandGravity);
                v = BandEntrySpeed - bandGravity * inBand;
                y = Height - ApexBand + (BandEntrySpeed + v) * 0.5f * inBand;
                t = bandStart + inBand;
            }
            float rest = v / ReleaseGravity;
            top = y + v * v / (2f * ReleaseGravity);
            landsAt = t + rest + Mathf.Sqrt(2f * top / FallGravity);
        }
    }
}
