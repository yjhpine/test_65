using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // The jump spec (2026-12-02, GLITCH 점프 조작 기준): top 4, top 6 ahead and landing 10 ahead at run 15,
    // let go on take-off = 1, half gravity in the top 0.25 while held.
    public sealed class JumpArcTests
    {
        private static JumpArc Spec => JumpArc.Solve(4f, 0.4f, 10f / 15f, 1f, 0.25f, 0.5f);

        [Test] public void SolvesTheSpecJump()
        {
            var arc = Spec;
            Assert.That(arc.RiseGravity, Is.EqualTo(67.40f).Within(0.05f));
            Assert.That(arc.TakeoffSpeed, Is.EqualTo(22.855f).Within(0.01f));
            Assert.That(arc.FallGravity, Is.EqualTo(151.65f).Within(0.1f));
            Assert.That(arc.ReleaseGravity, Is.EqualTo(261.2f).Within(0.3f));
            Assert.That(arc.BandEntrySpeed, Is.EqualTo(Mathf.Sqrt(67.40f * 0.25f)).Within(0.01f));
        }

        [Test] public void TheHeldArcHasTheSpecTimesAndStaysAFifthOfASecondInTheBand()
        {
            var arc = Spec;
            float bandGravity = arc.RiseGravity * arc.ApexGravityScale;
            float rise = (arc.TakeoffSpeed - arc.BandEntrySpeed) / arc.RiseGravity + arc.BandEntrySpeed / bandGravity;
            float bandDown = Mathf.Sqrt(2f * arc.ApexBand / (arc.FallGravity * arc.ApexGravityScale));
            float entry = arc.FallGravity * arc.ApexGravityScale * bandDown;
            float rest = (-entry + Mathf.Sqrt(entry * entry + 2f * arc.FallGravity * (arc.Height - arc.ApexBand))) / arc.FallGravity;
            Assert.That(rise, Is.EqualTo(0.4f).Within(0.001f));
            Assert.That(rise + bandDown + rest, Is.EqualTo(10f / 15f).Within(0.001f));
            Assert.That(arc.BandEntrySpeed / bandGravity + bandDown, Is.EqualTo(0.20f).Within(0.01f));
        }

        [Test] public void ReleasingAtATenthOfASecondTopsOutAt2_45AndLandsAt0_34()
        {
            Spec.ReleasedArc(0.1f, out float top, out float lands);
            Assert.That(top, Is.EqualTo(2.45f).Within(0.01f));
            Assert.That(lands, Is.EqualTo(0.34f).Within(0.005f));
            Spec.ReleasedArc(0f, out float tap, out _);
            Assert.That(tap, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test] public void TheAuthoredTuningSolvesToTheSpec()
        {
            var tuning = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerTuning>("Assets/_Game/Data/PlayerTuning.asset");
            var serialized = new UnityEditor.SerializedObject(tuning);
            Assert.That(tuning.RunSpeed, Is.EqualTo(15f));
            foreach (var (field, value) in new (string, float)[] { ("jumpHeight", 4f), ("jumpApexDistance", 6f), ("jumpDistance", 10f),
                ("tapJumpHeight", 1f), ("apexBand", 0.25f), ("apexGravityScale", 0.5f) })
                Assert.That(serialized.FindProperty(field).floatValue, Is.EqualTo(value), field);
            Assert.That(tuning.Jump.TakeoffSpeed, Is.EqualTo(Spec.TakeoffSpeed).Within(0.001f));
            Assert.That(tuning.JumpSpeed, Is.EqualTo(Spec.TakeoffSpeed).Within(0.001f));
            Assert.That(tuning.FallGravity, Is.EqualTo(Spec.FallGravity).Within(0.01f));
        }

        [Test] public void OutOfRangeTargetsStillGiveAFiniteRisingArc()
        {
            foreach (var arc in new[] { JumpArc.Solve(0f, 0f, 0f, 0f, 9f, 0f), JumpArc.Solve(4f, 0.5f, 0.4f, 8f, -1f, 2f) })
            {
                foreach (float value in new[] { arc.RiseGravity, arc.TakeoffSpeed, arc.FallGravity, arc.ReleaseGravity })
                    Assert.That(float.IsFinite(value) && value > 0f, Is.True);
                Assert.That(arc.BandEntrySpeed, Is.LessThanOrEqualTo(arc.TakeoffSpeed));
            }
        }
    }
}
