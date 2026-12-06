using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // 2026-12-06 강타 공중전 기획서 (https://glitch-heavy-air-lab.genial-loach-0094.chatgpt.site/system): the values the
    // spec fixes, converted at 47.5 px per unit.
    public sealed class HeavyAirTuningTests
    {
        private static PlayerCombatTuning Combat =>
            AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset");

        // User decision D2: the spec's hit stops, in frames at 60 fps: slash and lift 5, slam 9, strong strike 12.
        [Test] public void HitStopsFollowTheSpec()
        {
            var tuning = Combat;
            Assert.That(tuning.HitStopDuration, Is.EqualTo(5f / 60f).Within(1e-4f), "slash");
            Assert.That(tuning.HeavyHitStopDuration, Is.EqualTo(5f / 60f).Within(1e-4f), "lift, emergence, finisher");
            Assert.That(tuning.SlamHitStopDuration, Is.EqualTo(9f / 60f).Within(1e-4f), "slam");
            Assert.That(tuning.StrongHitStopDuration, Is.EqualTo(12f / 60f).Within(1e-4f), "strong strike");
            Assert.That(tuning.KillHitStopBonus, Is.EqualTo(.04f).Within(1e-6f), "the kill bonus stays");
            var defaults = ScriptableObject.CreateInstance<PlayerCombatTuning>();
            try { Assert.That(defaults.StrongHitStopDuration, Is.EqualTo(.2f).Within(1e-6f), "code default"); }
            finally { Object.DestroyImmediate(defaults); }
        }

        // The strong strike's flight (lab.js: LIFT_SPEED 448, ARC_GRAVITY 564.48, 35° minimum, AIM_DEGREES 60,
        // RETURN_SPEED 290, RETURN_RISE 72, a 48 px top margin, REAIM_PIXELS 12, CHASE_CLEARANCE 17) and its 0.25 s
        // follow-through, on the asset and as code defaults. 12-06 (user: 날라가는 거리 1.5배, 속도도 조금 더 빠르게): the
        // flight goes 1.2 times as fast under 0.96 times the gravity, so the same parabola 1.5 times as large.
        [Test] public void StrongStrikeFlightFollowsTheSpec()
        {
            var asset = AssetDatabase.LoadAssetAtPath<StrongStrikeTuning>("Assets/_Game/Data/StrongStrikeTuning.asset");
            var defaults = ScriptableObject.CreateInstance<StrongStrikeTuning>();
            try
            {
                foreach (var tuning in new[] { asset, defaults })
                {
                    Assert.That(tuning.AimLimit, Is.EqualTo(60f).Within(1e-4f));
                    Assert.That(tuning.ArcSpeed, Is.EqualTo(448f * 1.2f / 47.5f).Within(1e-3f));
                    Assert.That(tuning.ArcGravity, Is.EqualTo(564.48f * .96f / 47.5f).Within(1e-3f));
                    Assert.That(tuning.ArcMinAngle, Is.EqualTo(35f).Within(1e-4f));
                    Assert.That(tuning.ArcMaxDuration, Is.EqualTo(4f).Within(1e-4f));
                    Assert.That(tuning.ReturnSpeed, Is.EqualTo(290f / 47.5f).Within(1e-3f));
                    Assert.That(tuning.ReturnRise, Is.EqualTo(72f / 47.5f).Within(1e-3f));
                    Assert.That(tuning.ReturnTopMargin, Is.EqualTo(48f / 47.5f).Within(1e-3f));
                    Assert.That(tuning.ReturnAimPixels, Is.EqualTo(12f).Within(1e-4f));
                    Assert.That(tuning.LiftOffClearance, Is.EqualTo(17f / 47.5f).Within(1e-3f));
                    Assert.That(tuning.Recovery, Is.EqualTo(.25f).Within(1e-4f));
                    Assert.That(tuning.AirIndicatorDelay, Is.EqualTo(.09f).Within(1e-4f));
                    Assert.That(tuning.TryValidate(), Is.True);
                }
            }
            finally { Object.DestroyImmediate(defaults); }
        }
    }
}
