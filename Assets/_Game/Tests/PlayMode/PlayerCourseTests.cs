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

        // Jump spec (2026-12-02, GLITCH 점프 조작 기준): held top 4, let go on take-off 1, top 6 ahead and landing 10 ahead
        // when running at 15, half gravity in the top 0.25 while held. Measured on the lab floor with its enemies off.
        private sealed class JumpTrace
        {
            public float Top, TopX, LandX, AirTime, InBand, SpeedBeforeRelease, SpeedAfterRelease;
        }

        // releaseAfter: physics steps after take-off at which jump is let go (0 = pressed and let go together, < 0 = held).
        // run: run at full speed before jumping, else stand still and press right with jump.
        private IEnumerator Jump(JumpTrace trace, int releaseAfter, bool run)
        {
            foreach (var unit in Object.FindObjectsByType<ActionPlatformer.Units.Unit>(FindObjectsSortMode.None))
                if (unit.gameObject != player.gameObject) unit.gameObject.SetActive(false);
            input.Frame = default;
            player.Motor.Teleport(new Vector2(-12.5f, 1f)); yield return Steps(15);
            Assert.That(player.Motor.IsGrounded, Is.True);
            float floorY = player.Motor.Position.y;
            input.Frame.Move = Vector2.right;
            if (run) { yield return Steps(8); Assert.That(player.Motor.Velocity.x, Is.EqualTo(15f).Within(.01f)); }
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = releaseAfter != 0; input.Frame.JumpReleased = releaseAfter == 0;
            float takeoffX = player.Motor.Position.x;
            for (int wait = 0; wait < 30 && player.Motor.Position.y <= floorY + .0005f; wait++)
            {
                takeoffX = player.Motor.Position.x;
                yield return FixedStep;
            }
            Assert.That(player.Motor.Position.y, Is.GreaterThan(floorY + .0005f), "the jump took off");
            int steps = 1;
            trace.Top = 0f;
            for (; steps < 120; steps++)
            {
                float height = player.Motor.Position.y - floorY;
                if (height > trace.Top) { trace.Top = height; trace.TopX = player.Motor.Position.x - takeoffX; }
                if (height >= 3.75f) trace.InBand += Time.fixedDeltaTime;
                if (steps == releaseAfter)
                {
                    trace.SpeedBeforeRelease = player.Motor.Velocity.y;
                    input.Frame.JumpHeld = false; input.Frame.JumpReleased = true;
                    // The motor lets go at once, so the release lands on exactly this step whatever the frame timing.
                    player.Motor.CutJump();
                }
                yield return FixedStep;
                if (steps == releaseAfter) trace.SpeedAfterRelease = player.Motor.Velocity.y;
                // Back on the floor: the solver may leave the body a hair above its resting height.
                if (player.Motor.IsGrounded || player.Motor.Position.y <= floorY + .02f) break;
            }
            trace.LandX = player.Motor.Position.x - takeoffX;
            trace.AirTime = (steps + 1) * Time.fixedDeltaTime;
            input.Frame = default;
            Debug.Log($"[Jump] release {releaseAfter} run {run}: top {trace.Top:F3} at {trace.TopX:F2}, lands {trace.LandX:F2} " +
                $"after {trace.AirTime:F3}s, band {trace.InBand:F3}s");
        }

        [UnityTest] public IEnumerator AHeldJumpLiftsTheFeetFourUnits()
        {
            var trace = new JumpTrace(); yield return Jump(trace, -1, false);
            Assert.That(trace.Top, Is.EqualTo(4f).Within(.05f));
        }

        [UnityTest] public IEnumerator ATapJumpLiftsTheFeetOneUnit()
        {
            var trace = new JumpTrace(); yield return Jump(trace, 0, false);
            Assert.That(trace.Top, Is.EqualTo(1f).Within(.05f));
        }

        [UnityTest] public IEnumerator ReleasingAfterATenthOfASecondTopsAt2_45()
        {
            var trace = new JumpTrace(); yield return Jump(trace, 5, false);
            Assert.That(trace.Top, Is.EqualTo(2.45f).Within(.06f));
            Assert.That(trace.AirTime, Is.EqualTo(.34f).Within(.03f));
        }

        [UnityTest] public IEnumerator LettingGoKeepsTheRiseSpeed()
        {
            var trace = new JumpTrace(); yield return Jump(trace, 6, false);
            var arc = AuthoredJump();
            // One step of the mean-speed integration: half a step of held rise, half a step of release slowing. No 45% cut.
            float expected = trace.SpeedBeforeRelease - (arc.RiseGravity + arc.ReleaseGravity) * Time.fixedDeltaTime * .5f;
            Assert.That(trace.SpeedAfterRelease, Is.EqualTo(expected).Within(.05f));
            Assert.That(trace.SpeedAfterRelease, Is.GreaterThan(trace.SpeedBeforeRelease * .7f));
        }

        [UnityTest] public IEnumerator ARunningHeldJumpPeaksSixAheadAndLandsTenAhead()
        {
            var trace = new JumpTrace(); yield return Jump(trace, -1, true);
            Assert.That(trace.Top, Is.EqualTo(4f).Within(.05f));
            Assert.That(trace.TopX, Is.EqualTo(6f).Within(.3f));
            Assert.That(trace.LandX, Is.EqualTo(10f).Within(.35f));
            Assert.That(trace.AirTime, Is.EqualTo(10f / 15f).Within(.03f));
        }

        [UnityTest] public IEnumerator AStandingHeldJumpPeaksAt5_52AndLandsAt9_52()
        {
            var trace = new JumpTrace(); yield return Jump(trace, -1, false);
            Assert.That(trace.TopX, Is.EqualTo(5.52f).Within(.35f));
            Assert.That(trace.LandX, Is.EqualTo(9.52f).Within(.35f));
        }

        [UnityTest] public IEnumerator HoldingNearTheTopStaysAboutAFifthOfASecond()
        {
            var trace = new JumpTrace(); yield return Jump(trace, -1, false);
            Assert.That(trace.InBand, Is.EqualTo(.20f).Within(.03f));
        }

        [UnityTest] public IEnumerator ABufferedJumpWithTheButtonUpIsATap()
        {
            float floorY = player.Motor.Position.y;
            player.Motor.Teleport(new Vector2(-10f, floorY + 1.5f));
            for (int i = 0; i < 40 && player.Motor.Position.y > floorY + .35f; i++) yield return FixedStep;
            Assert.That(player.Motor.IsGrounded, Is.False);
            // Pressed and let go just before landing: the buffered jump starts with the button already up.
            input.Frame.JumpPressed = true; input.Frame.JumpHeld = false; input.Frame.JumpReleased = true;
            float top = floorY;
            bool jumped = false;
            for (int i = 0; i < 40; i++)
            {
                yield return FixedStep;
                jumped |= player.Motor.Velocity.y > 0f;
                top = Mathf.Max(top, player.Motor.Position.y);
            }
            Assert.That(jumped, Is.True, "the press was buffered into a jump on landing");
            Assert.That(top - floorY, Is.EqualTo(1f).Within(.05f));
        }

        // A launch or knockback lift (12-02, user: 새 상승 중력 하나) rises at the held jump's gravity whatever the button
        // does: no release slowing, no top band.
        [UnityTest] public IEnumerator LaunchHeightDoesNotDependOnTheJumpButton()
        {
            foreach (var unit in Object.FindObjectsByType<ActionPlatformer.Units.Unit>(FindObjectsSortMode.None))
                if (unit.gameObject != player.gameObject) unit.gameObject.SetActive(false);
            var arc = AuthoredJump();
            float[] tops = new float[2];
            for (int held = 0; held < 2; held++)
            {
                input.Frame = default;
                player.Motor.Teleport(new Vector2(-10f, 1f)); yield return Steps(15);
                float floorY = player.Motor.Position.y;
                input.Frame.JumpHeld = held == 1;
                player.Motor.SetVerticalVelocity(20f);
                float top = 0f;
                for (int i = 0; i < 40; i++) { yield return FixedStep; top = Mathf.Max(top, player.Motor.Position.y - floorY); }
                tops[held] = top;
            }
            Debug.Log($"[Launch] 20 u/s: released {tops[0]:F3}, held {tops[1]:F3}");
            Assert.That(tops[0], Is.EqualTo(20f * 20f / (2f * arc.RiseGravity)).Within(.05f));
            Assert.That(tops[1], Is.EqualTo(tops[0]).Within(.01f));
        }

        private static JumpArc AuthoredJump()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerTuning>("Assets/_Game/Data/PlayerTuning.asset").Jump;
#else
            return JumpArc.Solve(4f, .4f, 10f / 15f, 1f, .25f, .5f);
#endif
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
            // High enough that a late press is still in the air: the fall (151.65 since the 12-02 jump spec) takes
            // about 13 steps from here, past the coyote window and the steps the late-press test waits.
            testLedge.transform.position = new Vector3(3f, 5f, 0f);
            testLedge.AddComponent<BoxCollider2D>().size = new Vector2(3f, 0.5f);
            Physics2D.SyncTransforms();
            player.Motor.Teleport(new Vector2(3f, 6.1f)); yield return Steps(15);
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
