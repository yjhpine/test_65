using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // 2026-12-06 강타 공중전 기획서: the strong strike aims within 60° of her facing's horizon; a level or upward hit flies
    // a parabola at least 35° up (448 px/s = 9.432 units/s at 47.5 px per unit).
    public sealed class StrongAimTests
    {
        private static void Near(Vector2 actual, Vector2 expected, string message = null)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(.002f), message);
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(.002f), message);
        }

        private static Vector2 Degrees(float degrees) =>
            new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

        [Test] public void AimInsideTheLimitIsKept()
        {
            Near(StrongAim.Clamp(Degrees(40f), 1f, 60f, Vector2.right), Degrees(40f));
            Near(StrongAim.Clamp(Degrees(-50f), 1f, 60f, Vector2.right), Degrees(-50f));
            Near(StrongAim.Clamp(new Vector2(-1f, 1f), -1f, 60f, Vector2.left), new Vector2(-1f, 1f).normalized, "facing left");
        }

        [Test] public void AimPastTheLimitStopsAtIt()
        {
            Near(StrongAim.Clamp(Degrees(80f), 1f, 60f, Vector2.right), Degrees(60f));
            Near(StrongAim.Clamp(Degrees(-89f), 1f, 60f, Vector2.right), Degrees(-60f));
            Near(StrongAim.Clamp(new Vector2(-.2f, 1f), -1f, 60f, Vector2.left), new Vector2(-Degrees(60f).x, Degrees(60f).y), "facing left");
        }

        [Test] public void AimBehindKeepsTheLastValid()
        {
            Near(StrongAim.Clamp(new Vector2(-1f, .2f), 1f, 60f, Degrees(25f)), Degrees(25f));
            Near(StrongAim.Clamp(new Vector2(1f, 0f), -1f, 60f, new Vector2(-1f, 0f)), new Vector2(-1f, 0f), "facing left, aimed right");
            Near(StrongAim.Clamp(Vector2.zero, 1f, 60f, Degrees(10f)), Degrees(10f), "no aim");
            Near(StrongAim.Clamp(new Vector2(1f, 0f), -1f, 60f, Degrees(25f)), new Vector2(-Degrees(25f).x, Degrees(25f).y),
                "turned round since: the last angle on her new side");
            Near(StrongAim.Clamp(new Vector2(-1f, 0f), 1f, 60f, Vector2.zero), Vector2.right, "nothing aimed yet: straight ahead");
        }

        [Test] public void LevelAndUpwardHitsFlyAtLeastThirtyFiveDegrees()
        {
            Assert.That(StrongAim.TryArc(Vector2.right, 1f, 9.432f, 35f, out var level), Is.True);
            Near(level, new Vector2(7.726f, 5.410f), "level aim lifts to 35°");
            Assert.That(StrongAim.TryArc(Degrees(60f), 1f, 9.432f, 35f, out var steep), Is.True);
            Near(steep, new Vector2(4.716f, 8.168f), "60° as aimed");
            Assert.That(StrongAim.TryArc(Vector2.left, -1f, 9.432f, 35f, out var left), Is.True);
            Near(left, new Vector2(-7.726f, 5.410f), "facing left");
            Assert.That(StrongAim.TryArc(Degrees(-.5f), 1f, 9.432f, 35f, out _), Is.True, "a hair below level is level");
        }

        [Test] public void DownwardHitsAreNotArcs()
        {
            Assert.That(StrongAim.TryArc(Degrees(-30f), 1f, 9.432f, 35f, out _), Is.False);
        }

        // 2026-12-06 (user: 25° 아래까지 수평): her middle stands above a ground enemy's, so a cursor on it aims a little
        // down; down to the pose's 25° (StrongSwing.Falling) it is still level and flies the 35° parabola, beyond it the
        // straight launch.
        [Test] public void AimsUpToTwentyFiveDegreesDownAreLevel()
        {
            Assert.That(StrongAim.TryArc(Degrees(-20f), 1f, 9.432f, 35f, out var low), Is.True, "20° down is level");
            Near(low, new Vector2(7.726f, 5.410f), "lifted to 35°");
            Assert.That(StrongAim.TryArc(Degrees(-25f), 1f, 9.432f, 35f, out _), Is.False, "25° down is the downward strike");
        }

        // 2026-12-06 (user: 강타 방향에 따른 애니메이션 전환): the strike borrows a pose by its aim. 25° or more up the lift's
        // rising cut, 25° or more down in the air the first air swing's downward cut, otherwise its own; on the ground a
        // downward strike keeps its own (she cannot cut below her feet).
        [Test] public void TheSwingFollowsTheAim()
        {
            Assert.That(StrongAim.SwingFor(Degrees(0f), false), Is.EqualTo(StrongSwing.Level));
            Assert.That(StrongAim.SwingFor(Degrees(24f), true), Is.EqualTo(StrongSwing.Level), "just under the line");
            Assert.That(StrongAim.SwingFor(Degrees(25f), false), Is.EqualTo(StrongSwing.Rising));
            Assert.That(StrongAim.SwingFor(Degrees(180f - 60f), true), Is.EqualTo(StrongSwing.Rising), "facing left");
            Assert.That(StrongAim.SwingFor(Degrees(-25f), true), Is.EqualTo(StrongSwing.Falling));
            Assert.That(StrongAim.SwingFor(Degrees(-24f), true), Is.EqualTo(StrongSwing.Level));
            Assert.That(StrongAim.SwingFor(Degrees(-60f), false), Is.EqualTo(StrongSwing.Level), "down on the ground");
            Assert.That(StrongAim.SwingFor(Vector2.zero, true), Is.EqualTo(StrongSwing.Level), "no aim");
        }

        [Test] public void TheReturnStrikeGoesStraightAheadAndRises()
        {
            Near(StrongAim.Return(1f, 6.105f, 1.516f, 11.884f), new Vector2(6.105f, 6.003f));
            Near(StrongAim.Return(-1f, 6.105f, 0f, 11.884f), new Vector2(-6.105f, 0f), "no room to rise");
        }
    }
}
