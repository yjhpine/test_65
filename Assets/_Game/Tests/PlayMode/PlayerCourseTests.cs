using System.Collections;
using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ActionPlatformer.Tests
{
    public sealed class PlayerCourseTests
    {
        private PlayerUnit player;
        private Driver input;
        private Keyboard testKeyboard;
        private Mouse testMouse;
        private Gamepad testGamepad;
        private GameObject testLedge;
        private static readonly WaitForFixedUpdate FixedStep = new WaitForFixedUpdate();

        private sealed class InputFocusScope : System.IDisposable
        {
#if UNITY_EDITOR
            private readonly InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            private readonly InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
#endif
            public InputFocusScope()
            {
#if UNITY_EDITOR
                // Synthetic input must not depend on which Editor window currently has focus.
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            }
            public void Dispose()
            {
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                InputSystem.settings.backgroundBehavior = background;
#endif
            }
        }

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Frame;
            public PlayerCommand Sample()
            {
                var command = Frame;
                Frame.JumpPressed = Frame.JumpReleased = false;
                return command;
            }
        }

        [UnitySetUp] public IEnumerator LoadLab()
        {
            yield return SceneManager.LoadSceneAsync("MovementLab");
            yield return null;
            player = Object.FindFirstObjectByType<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            yield return Steps(12);
            Assert.That(player.Motor.IsGrounded, Is.True);
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            if (testKeyboard != null) InputSystem.RemoveDevice(testKeyboard);
            if (testMouse != null) InputSystem.RemoveDevice(testMouse);
            if (testGamepad != null) InputSystem.RemoveDevice(testGamepad);
            testKeyboard = null; testMouse = null; testGamepad = null;
            if (testLedge != null) Object.Destroy(testLedge);
            yield return null;
            // Leave no live lab behind: its enemy samples (the rush shield dashes toward the player) would keep
            // acting, and hitting the player, during the classes that run after this one.
            var lab = SceneManager.GetSceneByName("MovementLab");
            var empty = SceneManager.CreateScene("PlayerCourseCleanup");
            SceneManager.SetActiveScene(empty);
            if (lab.IsValid() && lab.isLoaded) yield return SceneManager.UnloadSceneAsync(lab);
        }

        private static IEnumerator Steps(int count) { for (int i = 0; i < count; i++) yield return FixedStep; }

        private static IEnumerator WaitForVisualState(Animator animator, string state)
        {
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!animator.GetCurrentAnimatorStateInfo(0).IsName(state) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName(state), Is.True, "Expected player animation: " + state);
        }

        [UnityTest] public IEnumerator VisualFollowsMovementAndJumpWithoutMovingPhysicsRoot()
        {
            var visual = player.transform.Find("Visual");
            var animator = visual.GetComponent<Animator>();
            var renderer = visual.GetComponent<SpriteRenderer>();
            Vector3 visualPosition = visual.localPosition;
            Vector2 idlePosition = player.Motor.Position;
            yield return WaitForVisualState(animator, "Idle");
            Sprite first = renderer.sprite;
            bool advanced = false;
            for (int i = 0; i < 12; i++)
            {
                yield return FixedStep;
                advanced |= renderer.sprite != first;
            }
            Assert.That(advanced, Is.True, "Idle animation must advance sprite frames.");
            Assert.That(Vector2.Distance(player.Motor.Position, idlePosition), Is.LessThan(0.01f));

            input.Frame.Move = Vector2.right; yield return Steps(10);
            yield return WaitForVisualState(animator, "Run");
            Assert.That(renderer.flipX, Is.False);
            input.Frame.Move = Vector2.left; yield return Steps(15);
            Assert.That(renderer.flipX, Is.True);
            input.Frame.Move = Vector2.zero; yield return Steps(10);
            yield return WaitForVisualState(animator, "Idle");
            Assert.That(renderer.flipX, Is.True, "Stopping should preserve the facing direction.");

            input.Frame.JumpPressed = true; input.Frame.JumpHeld = true;
            yield return Steps(3);
            yield return WaitForVisualState(animator, "Jump");
            for (int i = 0; i < 60 && player.Motor.Velocity.y >= 0f; i++) yield return FixedStep;
            yield return WaitForVisualState(animator, "Fall");
            yield return Steps(40);
            yield return WaitForVisualState(animator, "Idle");
            Assert.That(visual.localPosition, Is.EqualTo(visualPosition));
            Assert.That(player.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(animator.applyRootMotion, Is.False);
        }

        [UnityTest] public IEnumerator RunningReversesAndStopsResponsively()
        {
            input.Frame.Move = Vector2.right; yield return Steps(15);
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(9f));
            input.Frame.Move = Vector2.left; yield return Steps(15);
            Assert.That(player.Motor.Velocity.x, Is.LessThan(-9f));
            input.Frame.Move = Vector2.zero; yield return Steps(10);
            Assert.That(Mathf.Abs(player.Motor.Velocity.x), Is.LessThan(0.1f));
        }

        [UnityTest] public IEnumerator HoldJumpRisesHigherThanTapJump()
        {
            float floorY = player.Motor.Position.y;
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = true;
            float high = floorY;
            for (int i = 0; i < 45; i++) { yield return FixedStep; high = Mathf.Max(high, player.Motor.Position.y); }
            input.Frame = default; player.Motor.Teleport(new Vector2(-10f, 1f)); yield return Steps(12);
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = true; yield return Steps(3);
            input.Frame.JumpHeld = false; input.Frame.JumpReleased = true;
            float low = player.Motor.Position.y;
            for (int i = 0; i < 35; i++) { yield return FixedStep; low = Mathf.Max(low, player.Motor.Position.y); }
            // Follow the authored jump height; do not silently change the player's tuning for the test.
            float expectedHeight = 4f;
#if UNITY_EDITOR
            var authored = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerTuning>("Assets/_Game/Data/PlayerTuning.asset");
            expectedHeight = new UnityEditor.SerializedObject(authored).FindProperty("jumpHeight").floatValue;
#endif
            Assert.That(high - floorY, Is.InRange(expectedHeight - 0.5f, expectedHeight + 0.3f));
            Assert.That(high - low, Is.GreaterThan(1f));
        }

        // 12-01 (user: 최소 4 최대 6): however early jump is let go, the jump still tops out at the minimum height; a later
        // release rises higher, up to the full jump.
        [UnityTest] public IEnumerator EvenATappedJumpReachesTheMinimumHeight()
        {
            float minimum = 4f, full = 6f;
#if UNITY_EDITOR
            var authored = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerTuning>("Assets/_Game/Data/PlayerTuning.asset");
            minimum = authored.MinJumpHeight;
            full = new UnityEditor.SerializedObject(authored).FindProperty("jumpHeight").floatValue;
#endif
            Assert.That(minimum, Is.GreaterThan(0f), "the authored tuning sets a minimum");
            float[] tops = new float[3];
            int[] heldSteps = { 0, 12, 40 };
            for (int run = 0; run < heldSteps.Length; run++)
            {
                input.Frame = default; player.Motor.Teleport(new Vector2(-10f, 1f)); yield return Steps(15);
                Assert.That(player.Motor.IsGrounded, Is.True);
                float floorY = player.Motor.Position.y;
                // 0 held steps: pressed and let go in the same frame, the shortest tap there is.
                input.Frame.JumpPressed = true; input.Frame.JumpHeld = heldSteps[run] > 0;
                float top = floorY;
                for (int i = 0; i < heldSteps[run]; i++) { yield return FixedStep; top = Mathf.Max(top, player.Motor.Position.y); }
                input.Frame.JumpHeld = false; input.Frame.JumpReleased = true;
                for (int i = 0; i < 60; i++) { yield return FixedStep; top = Mathf.Max(top, player.Motor.Position.y); }
                tops[run] = top - floorY;
            }
            Debug.Log($"[JumpHeights] tap {tops[0]:F2}, release after 12 steps {tops[1]:F2}, held {tops[2]:F2} (min {minimum}, full {full})");
            Assert.That(tops[0], Is.InRange(minimum - .35f, minimum + .1f), "a tap still reaches the minimum");
            Assert.That(tops[1], Is.InRange(tops[0] + .1f, full), "a release past the minimum rises a little more");
            Assert.That(tops[2], Is.GreaterThan(tops[0] + 1f), "holding rises well past it");
            Assert.That(tops[2], Is.InRange(full - .5f, full + .3f));
        }

        [UnityTest] public IEnumerator JumpPressedJustBeforeLandingIsBuffered()
        {
            player.Motor.Teleport(new Vector2(-10f, 2.5f));
            for (int i = 0; i < 40 && player.Motor.Position.y > 1.35f; i++) yield return FixedStep;
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = true;
            yield return Steps(10);
            Assert.That(player.Motor.Position.y, Is.GreaterThan(1.4f));
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0f));
        }

        private IEnumerator WalkOffMiddleLedge()
        {
            // The editable lab layout is not a test fixture. Supply our own ledge.
            testLedge = new GameObject("Coyote test ledge");
            testLedge.transform.position = new Vector3(3f, 3f, 0f);
            testLedge.AddComponent<BoxCollider2D>().size = new Vector2(3f, 0.5f);
            Physics2D.SyncTransforms();
            player.Motor.Teleport(new Vector2(3f, 4.1f)); yield return Steps(15);
            Assert.That(player.Motor.IsGrounded, Is.True);
            input.Frame.Move = Vector2.right;
            for (int i = 0; i < 60; i++)
            {
                yield return FixedStep;
                if (!player.Motor.IsGrounded) break;
            }
            Assert.That(player.Motor.IsGrounded, Is.False);
            input.Frame.Move = Vector2.zero;
        }

        [UnityTest] public IEnumerator CoyoteTimeAllowsJumpJustAfterLeavingLedge()
        {
            yield return WalkOffMiddleLedge();
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = true;
            yield return Steps(3);
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(10f));
        }

        [UnityTest] public IEnumerator CoyoteTimeExpiresBeforeALateAirbornePress()
        {
            yield return WalkOffMiddleLedge();
            yield return Steps(9);
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = true;
            yield return Steps(2);
            Assert.That(player.Motor.IsGrounded, Is.False);
            Assert.That(player.Motor.Velocity.y, Is.LessThan(0f));
        }

        [UnityTest] public IEnumerator AnotherPressDoesNotAddAnAirJump()
        {
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = true;
            yield return Steps(10);
            float velocityBefore = player.Motor.Velocity.y;
            input.Frame.JumpPressed = true;
            yield return Steps(3);
            Assert.That(player.Motor.Velocity.y, Is.LessThan(velocityBefore));
        }

        [UnityTest] public IEnumerator KeyboardAndGamepadBindingsProduceMovementAndJump()
        {
            using (new InputFocusScope())
            {
                var playerInput = player.GetComponent<PlayerInput>();
                Assert.That(playerInput, Is.Not.Null);
                var reader = new PlayerInputReader(playerInput);
                Assert.That(playerInput.currentActionMap.name, Is.EqualTo("Player"));
                testKeyboard = InputSystem.AddDevice<Keyboard>();
                testMouse = InputSystem.AddDevice<Mouse>();
                // Batch editors have no physical devices at initial PlayerInput.OnEnable.
                playerInput.enabled = false; playerInput.enabled = true;
                InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.D, Key.Space));
                InputSystem.Update();
                PlayerCommand keyboard = reader.Sample();
                Assert.That(playerInput.currentControlScheme, Is.EqualTo("Keyboard&Mouse"));
                Assert.That(keyboard.Move.x, Is.GreaterThan(0.9f));
                Assert.That(keyboard.JumpPressed, Is.True);
                Assert.That(keyboard.JumpHeld, Is.True);
                InputSystem.QueueStateEvent(testKeyboard, new KeyboardState()); InputSystem.Update();
                Assert.That(reader.Sample().JumpReleased, Is.True);
                testGamepad = InputSystem.AddDevice<Gamepad>();
                InputSystem.QueueStateEvent(testGamepad, new GamepadState { leftStick = Vector2.right }.WithButton(GamepadButton.South));
                InputSystem.Update();
                PlayerCommand gamepad = reader.Sample();
                Assert.That(playerInput.currentControlScheme, Is.EqualTo("Gamepad"));
                Assert.That(gamepad.Move.x, Is.GreaterThan(0.9f));
                Assert.That(gamepad.JumpPressed, Is.True);
                Assert.That(gamepad.JumpHeld, Is.True);
                InputSystem.QueueStateEvent(testGamepad, new GamepadState()); InputSystem.Update();
                Assert.That(reader.Sample().JumpReleased, Is.True);
                yield return null;
            }
        }

        [UnityTest] public IEnumerator PlayerInputDrivesMovementAndResumesAfterDisable()
        {
            using (new InputFocusScope())
            {
                var playerInput = player.GetComponent<PlayerInput>();
                var reader = new PlayerInputReader(playerInput);
                testGamepad = InputSystem.AddDevice<Gamepad>();
                playerInput.enabled = false; playerInput.enabled = true;
                playerInput.SwitchCurrentControlScheme("Gamepad", testGamepad);
                player.SetInputSource(null);

                InputSystem.QueueStateEvent(testGamepad, new GamepadState { leftStick = Vector2.right }.WithButton(GamepadButton.South));
                yield return Steps(5);
                Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
                Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0f));
                Assert.That(reader.Sample().JumpHeld, Is.True);

                playerInput.DeactivateInput();
                Assert.That(reader.Sample(), Is.EqualTo(default(PlayerCommand)));
                InputSystem.QueueStateEvent(testGamepad, new GamepadState()); InputSystem.Update();
                playerInput.ActivateInput();
                Assert.That(reader.Sample().JumpPressed, Is.False);
                InputSystem.QueueStateEvent(testGamepad, new GamepadState { leftStick = Vector2.left }.WithButton(GamepadButton.South));
                InputSystem.Update();
                Assert.That(reader.Sample().Move.x, Is.LessThan(-0.9f));
                Assert.That(reader.Sample().JumpPressed, Is.True);

                playerInput.actions.FindActionMap("Player", true).Disable();
                Assert.That(reader.Sample(), Is.EqualTo(default(PlayerCommand)));
                playerInput.actions.FindActionMap("Player", true).Enable();

                for (int i = 0; i < 2; i++)
                {
                    playerInput.enabled = false;
                    Assert.That(reader.Sample(), Is.EqualTo(default(PlayerCommand)));
                    InputSystem.QueueStateEvent(testGamepad, new GamepadState()); InputSystem.Update();
                    playerInput.enabled = true;
                    playerInput.SwitchCurrentControlScheme("Gamepad", testGamepad);
                    InputSystem.Update();
                    Assert.That(reader.Sample(), Is.EqualTo(default(PlayerCommand)));
                    InputSystem.QueueStateEvent(testGamepad, new GamepadState { leftStick = Vector2.right }.WithButton(GamepadButton.South));
                    InputSystem.Update();
                    Assert.That(reader.Sample().Move.x, Is.GreaterThan(0.9f));
                    Assert.That(reader.Sample().JumpPressed, Is.True);
                }
            }
        }
    }
}
