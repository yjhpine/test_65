#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // 2026-12-11 (user: 공중 공격 때 잠깐 멈추는 대신 위로 살짝 뛰어오르며 진행 방향으로 떨어지게, 45도로 약간 가속): an air
    // swing hops her up and forward at 45 degrees, then she falls on; only a few swings per time in the air hop, so
    // clicking cannot carry her up for ever. (Replaces the 0.05 s hold of 11-30/12-01.)
    public sealed class PlayerAirHopTests
    {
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
            var floor = new GameObject("Air hover floor"); created.Add(floor);
            floor.transform.position = new Vector3(0, 200, 0);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(60, 1);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0, 230f, 0), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Air hover camera"); created.Add(cameraGo);
            var camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, 225f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            yield return null;
            yield return Step;
        }

        [TearDown] public void Cleanup()
        {
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            Time.timeScale = timeScale; Time.fixedDeltaTime = fixedStep;
        }

        private float Height => player.GetComponent<Rigidbody2D>().position.y;

        // A quick click: the slash goes on the release.
        private IEnumerator Swing()
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.time + .5f;
            while (!player.Combat.IsAttacking && Time.time < until) yield return Step;
            Assert.That(player.Combat.IsAttacking, Is.True, "the click swings");
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Air));
        }

        private IEnumerator UntilSwingEnds()
        {
            float until = Time.time + 1f;
            while (player.Combat.IsAttacking && Time.time < until) yield return Step;
        }

        [UnityTest] public IEnumerator AnAirSwingHopsUpAndForwardAtFortyFiveDegreesThenSheFalls()
        {
            for (int i = 0; i < 6; i++) yield return Step;
            Assert.That(player.IsGrounded, Is.False);
            Assert.That(player.Velocity.y, Is.LessThan(0f), "falling before the swing");
            float startX = player.Motor.Position.x, startY = Height;
            yield return Swing();
            float side = player.Facing;
            Vector2 hop = player.Velocity;
            Assert.That(hop.y, Is.GreaterThan(0f), "the swing sends her up");
            Assert.That(hop.x * side, Is.GreaterThan(0f), "and forward, the way she is going");
            // 45 degrees: the step's own gravity has already taken a little off the rise.
            Assert.That(hop.x * side, Is.EqualTo(hop.y).Within(1f), "at 45 degrees");
            float peak = startY;
            while (player.Combat.IsAttacking) { yield return Step; peak = Mathf.Max(peak, Height); }
            Assert.That(peak - startY, Is.InRange(.2f, 1f), "a small hop, not a jump");
            Assert.That((player.Motor.Position.x - startX) * side, Is.GreaterThan(.5f), "carried forward");
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(Height, Is.LessThan(peak - .1f), "then she falls");
        }

        [UnityTest] public IEnumerator OnlyThreeSwingsHopPerTimeInTheAir()
        {
            for (int i = 0; i < 3; i++)
            {
                yield return Swing();
                Assert.That(player.Velocity.y, Is.GreaterThan(0f), $"swing {i + 1} hops");
                yield return UntilSwingEnds();
            }
            yield return Swing();
            Assert.That(player.Velocity.y, Is.LessThan(0f), "the fourth swing does not");
        }
    }
}
#endif
