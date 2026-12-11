#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // 2026-12-01 (anim session: 지상 공격에 앞으로 내딛기): every ground swing of the combo steps 0.45 forward and a strong
    // strike from the ground 0.75, fast at first and easing out so most of it is covered by the time the swing hits.
    // Walls, enemies and platform edges stop it; air swings never step. The plain hits no longer recoil.
    public sealed class PlayerAttackStepTests
    {
        private const float FloorY = 300f, FloorHalfWidth = 30f;
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private Driver input;
        private float timeScale, fixedStep;
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Command;
            public PlayerCommand Sample()
            {
                var result = Command;
                Command.AttackPressed = Command.GlitchPressed = Command.JumpPressed = false;
                return result;
            }
        }

        [UnitySetUp] public IEnumerator Setup()
        {
            timeScale = Time.timeScale; fixedStep = Time.fixedDeltaTime;
            Block(new Vector2(0f, FloorY), new Vector2(FloorHalfWidth * 2f, 1f));
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0f, FloorY + 1.32f, 0f), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Attack step camera"); created.Add(cameraGo);
            var camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, FloorY + 1f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            yield return null;
            for (int i = 0; i < 5; i++) yield return Step;
        }

        [TearDown] public void Cleanup()
        {
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            Time.timeScale = timeScale; Time.fixedDeltaTime = fixedStep;
        }

        private void Block(Vector2 center, Vector2 size)
        {
            var go = new GameObject("Attack step block"); created.Add(go);
            go.transform.position = center;
            go.AddComponent<BoxCollider2D>().size = size;
        }

        private float X => player.GetComponent<Rigidbody2D>().position.x;
        private Bounds Body => player.GetComponent<CapsuleCollider2D>().bounds;

        private IEnumerator Place(Vector2 point)
        {
            player.Motor.Teleport(point);
            Physics2D.SyncTransforms();
            for (int i = 0; i < 4; i++) yield return Step;
        }

        // A quick click: the slash goes on the release.
        private IEnumerator Click()
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (!player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.IsAttacking, Is.True, "the click swings");
        }

        private IEnumerator UntilReady()
        {
            float until = Time.realtimeSinceStartup + 3f;
            while (player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.IsAttacking, Is.False, "the swing ends");
        }

        [Test] public void TheLiveTuningStepsAndOnlyTheFinisherRecoils()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset");
            Assert.That(tuning.SideStepDistance, Is.EqualTo(.45f));
            Assert.That(tuning.StrongStepDistance, Is.EqualTo(.75f));
            Assert.That(tuning.SideStepTime, Is.Zero, "the swing's own windup + active time");
            Assert.That(tuning.StrongStepTime, Is.Zero);
            Assert.That(tuning.RecoilSpeed, Is.Zero, "the plain hits no longer push back");
            Assert.That(tuning.FinisherRecoilSpeed, Is.EqualTo(3.5f));
            Assert.That(tuning.FinisherRecoilDuration, Is.EqualTo(.1f));
        }

        [UnityTest] public IEnumerator EachGroundSwingStepsForwardMostlyBeforeItHits()
        {
            for (int strike = 1; strike <= 3; strike++)
            {
                float start = X;
                yield return Click();
                Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Side));
                Assert.That(player.Combat.Strike, Is.EqualTo(strike), "each hit of the combo");
                float atHit = float.NaN, atActiveEnd = float.NaN;
                while (player.Combat.IsAttacking)
                {
                    if (float.IsNaN(atHit) && player.Combat.Phase == PlayerAttackPhase.Active) atHit = X;
                    if (float.IsNaN(atActiveEnd) && player.Combat.Phase == PlayerAttackPhase.Recovery) atActiveEnd = X;
                    yield return Step;
                }
                Assert.That(X - start, Is.EqualTo(.45f).Within(.03f), $"swing {strike} steps 0.45 forward");
                Assert.That(atHit - start, Is.GreaterThan(.45f * .75f), $"swing {strike} covers most of it by the hit");
                Assert.That(X, Is.EqualTo(atActiveEnd).Within(.005f), $"swing {strike} stands still through its recovery");
                Assert.That(player.Motor.IsGrounded, Is.True);
            }
        }

        [UnityTest] public IEnumerator AStrongStrikeFromTheGroundStepsFarther()
        {
            float start = X;
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(.45f);
            Assert.That(X, Is.EqualTo(start).Within(.005f), "charging alone does not move her");
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (!player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Strong));
            yield return UntilReady();
            Assert.That(X - start, Is.EqualTo(.75f).Within(.04f));
        }

        [UnityTest] public IEnumerator AWallStopsTheStep()
        {
            float face = Body.max.x + .2f;
            Block(new Vector2(face + .5f, FloorY + 1.5f), new Vector2(1f, 2f));
            yield return Step; yield return Step;
            float start = X;
            yield return Click();
            yield return UntilReady();
            Assert.That(Body.max.x, Is.LessThanOrEqualTo(face + .01f), "the wall holds her");
            Assert.That(X - start, Is.GreaterThan(.1f), "she still steps up to it");
        }

        [UnityTest] public IEnumerator AnEnemyAheadStopsTheStepAtItsBody()
        {
            var dummy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/TrainingDummy.prefab"),
                new Vector3(3f, FloorY + 1.2f, 0f), Quaternion.identity);
            created.Add(dummy);
            for (int i = 0; i < 10; i++) yield return Step;
            var enemy = dummy.GetComponent<BoxCollider2D>().bounds;
            // Her front 0.2 short of its back: the full step would carry her well into it.
            yield return Place(new Vector2(X + (enemy.min.x - .2f - Body.max.x), player.Motor.Position.y));
            float start = X;
            var health = dummy.GetComponent<UnitHealth>();
            uint hits = health.DamageVersion;
            yield return Click();
            yield return UntilReady();
            Assert.That(health.DamageVersion, Is.Not.EqualTo(hits), "the swing reaches it");
            Assert.That(Body.max.x, Is.LessThanOrEqualTo(enemy.min.x + .01f), "stops at its body");
            Assert.That(X - start, Is.GreaterThan(.1f), "she still steps up to it");
        }

        [UnityTest] public IEnumerator APlatformEdgeStopsTheStep()
        {
            float edge = FloorHalfWidth;
            yield return Place(new Vector2(edge - .3f, player.Motor.Position.y));
            Assert.That(player.Motor.IsGrounded, Is.True);
            float height = player.Motor.Position.y;
            yield return Click();
            yield return UntilReady();
            for (int i = 0; i < 5; i++) yield return Step;
            Assert.That(player.Motor.IsGrounded, Is.True, "still on the platform");
            Assert.That(X, Is.LessThan(edge), "never past the edge");
            Assert.That(player.Motor.Position.y, Is.EqualTo(height).Within(.01f));
        }

        [UnityTest] public IEnumerator AirSwingsNeverStep()
        {
            // The air hop (2026-12-11) carries her forward on purpose; this checks only that no ground step is taken.
            var tuning = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset"));
            created.Add(tuning);
            var data = new SerializedObject(tuning); data.FindProperty("airHopAttacks").intValue = 0; data.ApplyModifiedPropertiesWithoutUndo();
            var unit = new SerializedObject(player); unit.FindProperty("combatTuning").objectReferenceValue = tuning; unit.ApplyModifiedPropertiesWithoutUndo();
            yield return Place(new Vector2(0f, FloorY + 14f));
            Assert.That(player.Motor.IsGrounded, Is.False);
            float start = X;
            yield return Click();
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Air));
            yield return UntilReady();
            Assert.That(X, Is.EqualTo(start).Within(.005f));
        }
    }
}
#endif
