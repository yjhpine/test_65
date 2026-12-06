using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    public sealed class MovementRulesTests
    {
        // Step counts for the authored tuning (run 15, ground 240/300, air 180/90 since 11-29).
        [TestCase(true, 4, 7, 3)]
        [TestCase(false, 5, 9, 9)]
        public void AuthoredMovementReachesReversesAndStopsWithinResponsiveBudget(
            bool grounded, int startSteps, int reverseSteps, int stopSteps)
        {
            var tuning = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerTuning>("Assets/_Game/Data/PlayerTuning.asset");
            float velocity = 0f;
            for (int i = 0; i < startSteps; i++)
                velocity = MovementMath.HorizontalSpeed(velocity, 1f, grounded, tuning, .02f);
            Assert.That(velocity, Is.EqualTo(tuning.RunSpeed).Within(.001f));
            for (int i = 0; i < reverseSteps; i++)
                velocity = MovementMath.HorizontalSpeed(velocity, -1f, grounded, tuning, .02f);
            Assert.That(velocity, Is.EqualTo(-tuning.RunSpeed).Within(.001f));
            for (int i = 0; i < stopSteps; i++)
                velocity = MovementMath.HorizontalSpeed(velocity, 0f, grounded, tuning, .02f);
            Assert.That(velocity, Is.Zero.Within(.001f));
        }

        [Test] public void MotorsOnlyModifyTheirInjectedPhysicsBodies()
        {
            var firstObject = new GameObject("First motor body");
            var secondObject = new GameObject("Second motor body");
            var tuning = ScriptableObject.CreateInstance<PlayerTuning>();
            try
            {
                var firstBody = firstObject.AddComponent<Rigidbody2D>();
                var secondBody = secondObject.AddComponent<Rigidbody2D>();
                var first = new CharacterMotor2D(firstBody, firstObject.AddComponent<CapsuleCollider2D>(), tuning, 1);
                var second = new CharacterMotor2D(secondBody, secondObject.AddComponent<BoxCollider2D>(), tuning, 1);

                first.Teleport(new Vector2(3f, 2f));
                first.Jump();
                Assert.That(firstBody.position, Is.EqualTo(new Vector2(3f, 2f)));
                Assert.That(firstBody.linearVelocity.y, Is.GreaterThan(0f));
                Assert.That(secondBody.position, Is.EqualTo(Vector2.zero));
                Assert.That(secondBody.linearVelocity, Is.EqualTo(Vector2.zero));

                second.Simulate(-1f, false, 0.02f);
                Assert.That(secondBody.linearVelocity.x, Is.LessThan(0f));
                Assert.That(firstBody.linearVelocity.x, Is.Zero);
                ICharacterMotionState motion = first;
                Assert.That(motion.Velocity, Is.EqualTo(firstBody.linearVelocity));
            }
            finally
            {
                Object.DestroyImmediate(firstObject);
                Object.DestroyImmediate(secondObject);
                Object.DestroyImmediate(tuning);
            }
        }

        [Test] public void BufferedPressSurvivesUntilPhysicsAndIsConsumedOnce()
        {
            var buffer = new InputBuffer(); buffer.Push(1.0);
            Assert.That(buffer.TryConsume(1.04, 0.13), Is.True);
            Assert.That(buffer.TryConsume(1.06, 0.13), Is.False);
        }
        [Test] public void ExpiredPressDoesNotFireOnALaterLanding()
        {
            var buffer = new InputBuffer(); buffer.Push(1.0);
            Assert.That(buffer.TryConsume(1.2, 0.13), Is.False);
        }
        [Test] public void ClearingInputPreventsGhostPressAfterDisable()
        {
            var buffer = new InputBuffer(); buffer.Push(1.0); buffer.Clear();
            Assert.That(buffer.IsPending(1.01, 0.13), Is.False);
        }
        [Test] public void NewPressReplacesAnExpiredPress()
        {
            var buffer = new InputBuffer(); buffer.Push(1.0); buffer.Push(2.0);
            Assert.That(buffer.TryConsume(2.02, 0.13), Is.True);
        }
        // 2026-12-02 wall jump: a kick at the authored run speed (15) whose sideways speed holds 0.15 s.
        [Test] public void WallJumpDefaultsMatchTheRunningJump()
        {
            var tuning = ScriptableObject.CreateInstance<PlayerTuning>();
            try
            {
                Assert.That(tuning.WallJumpSpeed, Is.EqualTo(15f));
                Assert.That(tuning.WallJumpLock, Is.EqualTo(.15f));
            }
            finally { Object.DestroyImmediate(tuning); }
        }

        // 2026-12-03 (user: 벽에서 점프 시 마우스 방향으로): the kick goes along the cursor, never into the wall (that part
        // is dropped: aiming into it goes along it), never sideways faster than the plain kick (15) nor up or down faster
        // than a jump; aiming at the plain kick's own angle gives the plain kick. Here the wall is on her right (away = -1).
        [Test] public void AimedWallKickFollowsTheCursorWithinThePlainKick()
        {
            const float side = 15f, jump = 22.86f;
            void Expect(Vector2 aim, Vector2 kick, string because)
            {
                Vector2 got = MovementMath.AimedWallKick(aim, -1f, side, jump);
                Assert.That(got.x, Is.EqualTo(kick.x).Within(1e-3f), because + " (x)");
                Assert.That(got.y, Is.EqualTo(kick.y).Within(1e-3f), because + " (y)");
            }
            Expect(new Vector2(-side, jump), new Vector2(-side, jump), "the plain kick's angle: the plain kick");
            Expect(new Vector2(-side, jump) * 3f, new Vector2(-side, jump), "however far the cursor is");
            Expect(Vector2.up, new Vector2(0f, jump), "straight up: a jump's speed");
            Expect(new Vector2(-1f, 1f), new Vector2(-side, side), "45 degrees: capped by the sideways speed");
            Expect(new Vector2(-1f, 0f), new Vector2(-side, 0f), "straight away: sideways only");
            Expect(new Vector2(-1f, -1f), new Vector2(-side, -side), "down and away");
            Expect(new Vector2(1f, 1f), new Vector2(0f, jump), "into the wall and up: up along it");
            Expect(new Vector2(1f, -2f), new Vector2(0f, -jump), "into the wall and down: down along it");
            Expect(new Vector2(1f, 0f), new Vector2(0f, jump), "straight into the wall: up along it");
        }

        [Test] public void JumpSpeedMatchesConfiguredHeight()
        {
            float velocity = MovementMath.JumpSpeed(3.2f, 32f);
            Assert.That(velocity * velocity / (2f * 32f), Is.EqualTo(3.2f).Within(0.0001f));
            // The player's take-off speed comes from the jump targets (JumpArc), not from one gravity.
            var tuning = ScriptableObject.CreateInstance<PlayerTuning>();
            try { Assert.That(tuning.JumpSpeed, Is.EqualTo(tuning.Jump.TakeoffSpeed)); }
            finally { Object.DestroyImmediate(tuning); }
        }
        [Test] public void GroundBrakingStopsFasterThanAirCoasting()
        {
            var tuning = ScriptableObject.CreateInstance<PlayerTuning>();
            try
            {
                float airborne = MovementMath.HorizontalSpeed(10f, 0f, false, tuning, 0.02f);
                float grounded = MovementMath.HorizontalSpeed(10f, 0f, true, tuning, 0.02f);
                Assert.That(airborne, Is.GreaterThan(9.8f));
                Assert.That(grounded, Is.LessThan(8f));
            }
            finally { Object.DestroyImmediate(tuning); }
        }
    }
}
