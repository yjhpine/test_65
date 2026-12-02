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
