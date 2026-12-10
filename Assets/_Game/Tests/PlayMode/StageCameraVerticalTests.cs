using System.Collections;
using ActionPlatformer.Environment;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ActionPlatformer.Tests
{
    // 2026-12-03 (user: 카메라 이동 제한 구역 기능 그냥 없애 → 위아래 데드존, 위아래 한도, 좌우 경계 모두): the stage camera
    // follows the player everywhere, up and down from the start framing (smoothed) and sideways exactly, with no dead zone,
    // no rise or drop limit and no level edge.
    public sealed class StageCameraVerticalTests
    {
        private PlayerUnit player;
        private StageCameraFollow follow;
        private Rigidbody2D body;
        private float startRigY, startPlayerY;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.timeScale = 1f;
            yield return SceneManager.LoadSceneAsync("CoreLoopStage");
            yield return null;
            player = Object.FindFirstObjectByType<PlayerUnit>();
            follow = Object.FindFirstObjectByType<StageCameraFollow>();
            body = player.GetComponent<Rigidbody2D>();
            startRigY = follow.transform.position.y;
            startPlayerY = player.transform.position.y;
        }

        // Holds the player at a place (x and the climb above the start), like a jump apex or a glitch chain.
        private IEnumerator HoldAt(float x, float climb, float seconds)
        {
            body.bodyType = RigidbodyType2D.Kinematic;
            float until = Time.time + seconds;
            while (Time.time < until)
            {
                // The motor may restore its own body mode, so pin the player every frame.
                body.position = new Vector2(x, startPlayerY + climb);
                player.transform.position = body.position;
                body.linearVelocity = Vector2.zero;
                yield return null;
            }
        }

        private IEnumerator HoldAirborne(float climb, float seconds) => HoldAt(player.transform.position.x, climb, seconds);

        [UnityTest]
        public IEnumerator EvenAJumpMovesTheCamera()
        {
            yield return HoldAirborne(4f, 1f);
            Assert.That(follow.transform.position.y - startRigY, Is.EqualTo(4f).Within(.05f), "no dead zone");
        }

        [UnityTest]
        public IEnumerator TheCameraFollowsAnyClimbAndTheBackgroundCoversTheLevelsHeight()
        {
            var camera = follow.GetComponentInChildren<Camera>();
            yield return HoldAirborne(60f, 1.5f);
            Assert.That(follow.transform.position.y - startRigY, Is.EqualTo(60f).Within(.05f), "no rise limit");

            // The background still covers the view well above anything the level reaches (about 11 above the start).
            // 2026-12-10: at the shared view size 15 (TuningLab's) the fastest layer, 03 Mid, covers climbs up to 36
            // (64 at the old size 8), so this checks 30 instead of the old 40 cap.
            yield return HoldAirborne(30f, 1.5f);
            // Layers follow in the camera's render callback, which batch runs never reach, so apply that step directly.
            var apply = typeof(ParallaxLayer2D).GetMethod("ApplyCameraPosition",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var layer in Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsSortMode.None)) apply.Invoke(layer, null);
            float top = camera.transform.position.y + camera.orthographicSize;
            float bottom = camera.transform.position.y - camera.orthographicSize;
            foreach (var layer in Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsSortMode.None))
            {
                float min = float.MaxValue, max = float.MinValue;
                foreach (var image in layer.GetComponentsInChildren<SpriteRenderer>())
                {
                    min = Mathf.Min(min, image.bounds.min.y);
                    max = Mathf.Max(max, image.bounds.max.y);
                }
                Assert.That(max, Is.GreaterThanOrEqualTo(top), layer.name);
                Assert.That(min, Is.LessThanOrEqualTo(bottom), layer.name);
            }
        }

        [UnityTest]
        public IEnumerator TheCameraFollowsAnyDrop()
        {
            yield return HoldAirborne(-30f, 1f);
            Assert.That(follow.transform.position.y - startRigY, Is.EqualTo(-30f).Within(.05f), "no drop limit");
        }

        [UnityTest]
        public IEnumerator TheCameraFollowsPastTheLevelsEnds()
        {
            yield return HoldAt(-20f, 0f, .3f);
            Assert.That(follow.transform.position.x, Is.EqualTo(-20f).Within(.01f), "past the left end");
            yield return HoldAt(260f, 0f, .3f);
            Assert.That(follow.transform.position.x, Is.EqualTo(260f).Within(.01f), "past the right end (217)");
        }
    }
}
