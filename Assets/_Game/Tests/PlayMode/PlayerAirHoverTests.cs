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
    // 2026-11-30 (user: 공중에서 공격할때 잠깐 멈추게; 12-01: 0.05초 멈추게): an air swing holds her still in the air for
    // 0.05 s, then she falls; only a few swings per time in the air, so clicking cannot keep her up.
    public sealed class PlayerAirHoverTests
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

        // 12-01 (user: 0.05초 멈추게): held about 0.05 s from the swing's start, then she falls through the rest of it.
        [UnityTest] public IEnumerator AnAirSwingHoldsHerBrieflyThenSheFalls()
        {
            for (int i = 0; i < 6; i++) yield return Step;
            Assert.That(player.IsGrounded, Is.False);
            yield return Swing();
            double started = player.AttackPresentation.StartedAt;
            float held = Height;
            double heldUntil = Time.timeAsDouble;
            bool fellWhileSwinging = false;
            while (player.Combat.IsAttacking)
            {
                yield return Step;
                if (Mathf.Abs(Height - held) < .001f) { heldUntil = Time.timeAsDouble; continue; }
                fellWhileSwinging = player.Combat.IsAttacking;
                break;
            }
            Assert.That(heldUntil - started, Is.InRange(.02, .07), "held for about 0.05 s");
            Assert.That(fellWhileSwinging, Is.True, "falls before the swing is over");
        }

        [UnityTest] public IEnumerator OnlyThreeSwingsHoldHerPerTimeInTheAir()
        {
            for (int i = 0; i < 3; i++)
            {
                yield return Swing();
                float held = Height;
                yield return Step;
                Assert.That(Height, Is.EqualTo(held).Within(.001f), $"swing {i + 1} holds her");
                yield return UntilSwingEnds();
            }
            yield return Swing();
            yield return Step;
            float start = Height;
            yield return Step; yield return Step; yield return Step;
            Assert.That(Height, Is.LessThan(start - .01f), "the fourth swing falls");
        }
    }
}
#endif
