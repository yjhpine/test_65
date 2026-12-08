#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // Holding attack after a swing charges; releasing a full charge is the strong strike.
    public sealed class PlayerStrongStrikeTests
    {
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private UnitHealth health;
        private Driver input;
        private Camera camera;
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
            var floor = new GameObject("Strong strike floor"); created.Add(floor);
            floor.transform.position = new Vector3(0, 150, 0);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(60, 1);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0, 151.32f, 0), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            health = go.GetComponent<UnitHealth>();
            var cameraGo = new GameObject("Strong strike camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, 151f, -10f); camera.enabled = false;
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

        private IEnumerator PressAndHold(float seconds)
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(seconds);
        }

        private IEnumerator Release()
        {
            input.Command.AttackHeld = false;
            yield return null; yield return Step; yield return null;
        }

        private double Now => Time.timeAsDouble;
        private double ChargeNow => player.ChargeClock;

        [UnityTest] public IEnumerator QuickClicksNeverCharge()
        {
            for (int i = 0; i < 5; i++)
            {
                input.Command.AttackPressed = input.Command.AttackHeld = true;
                yield return null;
                input.Command.AttackHeld = false;
                yield return new WaitForSeconds(.1f);
                Assert.That(player.Charge.IsCharging(ChargeNow), Is.False);
            }
            Assert.That(player.Charge.ReleaseVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator HoldingPastTheDelayChargesThenReady()
        {
            yield return PressAndHold(.17f);
            Assert.That(player.Charge.IsCharging(ChargeNow), Is.True);
            Assert.That(player.Charge.IsReady(ChargeNow), Is.False);
            yield return new WaitForSeconds(.25f);
            Assert.That(player.Charge.IsReady(ChargeNow), Is.True);
            Assert.That(player.Charge.Progress(ChargeNow), Is.EqualTo(1f));
        }

        // Spec 2026-11-30: a short press is the slash, released before the charge is ready.
        [UnityTest] public IEnumerator ReleasingBeforeReadySlashes()
        {
            yield return PressAndHold(.15f);
            Assert.That(player.Combat.IsAttacking, Is.False, "nothing on the press itself");
            yield return Release();
            Assert.That(player.Combat.IsAttacking, Is.True);
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Side));
            Assert.That(player.Charge.ReleaseVersion, Is.Zero);
            Assert.That(player.Charge.IsCharging(ChargeNow), Is.False);
        }

        [UnityTest] public IEnumerator HoldingPastChargeNeverSlashes()
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            float until = Time.time + .4f;
            while (Time.time < until)
            {
                yield return null;
                Assert.That(player.Combat.IsAttacking, Is.False, "no slash while the button is held");
            }
            yield return Release();
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Strong));
            Assert.That(player.Charge.ReleaseVersion, Is.EqualTo(1u));
        }

        [UnityTest] public IEnumerator FullChargeStrikesByItself()
        {
            yield return PressAndHold(1.15f);
            Assert.That(player.Charge.ReleaseVersion, Is.EqualTo(1u), "struck while still held");
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Strong));
            yield return Release();
            yield return new WaitForSeconds(.2f);
            Assert.That(player.Charge.ReleaseVersion, Is.EqualTo(1u), "letting go afterwards adds nothing");
        }

        [UnityTest] public IEnumerator TapDuringASwingIsTheFollowUp()
        {
            Assert.That(player.Combat.TryAttack(null, 1f, false, Now), Is.True);
            input.Command.AttackPressed = true;   // pressed and let go within the frame
            yield return null;
            float until = Time.time + 1f;
            while (player.Combat.Strike < 2 && Time.time < until) yield return null;
            Assert.That(player.Combat.Strike, Is.EqualTo(2), "the tap is kept and swings next");
        }

        // A burrowing glitch and a normal click (held a moment) in the same instant: the click becomes the emergence.
        [UnityTest] public IEnumerator BurrowWithAHeldClickEmerges()
        {
            var dummy = Dummy(4f);
            yield return null;
            for (int i = 0; i < 10; i++) yield return Step;
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint((Vector2)dummy.GetComponent<Collider2D>().bounds.center + Vector2.down * .6f);
            input.Command.GlitchPressed = true;
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            bool burrowed = false, emerged = false;
            float until = Time.time + 1f;
            while (Time.time < until && !emerged)
            {
                yield return null;
                burrowed |= player.IsUnderground;
                emerged = burrowed && !player.IsUnderground;
            }
            Assert.That(burrowed, Is.True);
            Assert.That(emerged, Is.True, "the held click is the emergence");
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
        }

        [UnityTest] public IEnumerator EmergenceStillOnPress()
        {
            var dummy = Dummy(4f);
            yield return null;
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(player.Glitch.TryExecute(new GlitchRequest { Target = dummy, Direction = GlitchDirection.Down }, Now), Is.True);
            yield return Step; yield return Step;
            input.Command.AttackPressed = input.Command.AttackHeld = true;   // still held
            float until = Time.time + .5f;
            while (player.IsUnderground && Time.time < until) yield return null;
            Assert.That(player.IsUnderground, Is.False, "emerges on the press");
        }

        [UnityTest] public IEnumerator ReleasingAfterReadyRequestsOneStrike()
        {
            yield return PressAndHold(.4f);
            yield return Release();
            yield return new WaitForSeconds(.1f);
            Assert.That(player.Charge.ReleaseVersion, Is.EqualTo(1u));
        }

        [UnityTest] public IEnumerator ChargingKeepsWalkingSpeed()
        {
            input.Command.Move = Vector2.right;
            yield return PressAndHold(.6f);
            yield return Step;
            Assert.That(player.Charge.IsCharging(ChargeNow), Is.True);
            float runSpeed = AssetDatabase.LoadAssetAtPath<PlayerTuning>("Assets/_Game/Data/PlayerTuning.asset").RunSpeed;
            Assert.That(player.Motor.Velocity.x, Is.EqualTo(runSpeed).Within(.5f));
        }

        [UnityTest] public IEnumerator DamageCancelsTheCharge()
        {
            yield return PressAndHold(.4f);
            health.ApplyDamage(1);
            yield return null; yield return new WaitForSeconds(.1f);
            yield return Release();
            Assert.That(player.Charge.ReleaseVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator ControlLockCancelsTheCharge()
        {
            yield return PressAndHold(.4f);
            using (player.AcquireControlLock()) yield return null;
            yield return Release();
            Assert.That(player.Charge.ReleaseVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator BurrowCancelsTheCharge()
        {
            var dummy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/TrainingDummy.prefab"),
                new Vector3(4f, 151.02f, 0f), Quaternion.identity);
            created.Add(dummy);
            yield return null;
            for (int i = 0; i < 10; i++) yield return Step;
            Physics2D.SyncTransforms();
            yield return PressAndHold(.5f);
            Assert.That(player.Glitch.TryExecute(new GlitchRequest { Target = dummy.GetComponent<UnitHealth>(), Direction = GlitchDirection.Down },
                Now), Is.True);
            yield return null; yield return null;
            Assert.That(player.IsUnderground, Is.True);
            yield return Release();
            Assert.That(player.Charge.ReleaseVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator PauseThenReleaseDoesNotLeaveAStaleCharge()
        {
            yield return PressAndHold(.4f);
            var manager = GameManager.Instance;
            Assert.That(manager.TryPause(), Is.True);
            input.Command.AttackHeld = false;
            yield return null; yield return null;
            manager.Resume();
            yield return null; yield return Step; yield return null;
            Assert.That(player.Charge.ReleaseVersion, Is.Zero);
            Assert.That(player.Charge.IsCharging(ChargeNow), Is.False);
        }

        // 2026-12-06 강타 공중전 기획서: the held time is real time, so a hit stop never turns a strong-strike hold into a
        // slash (0.1 s held, a 0.2 s stop, let go at 0.35 s real: only 0.15 s of game time passed).
        [UnityTest] public IEnumerator HitStopDoesNotTurnAHoldIntoASlash()
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            float pressed = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < pressed + .1f) yield return null;
            player.Feedback.Play(new PlayerImpact(Vector2.right, PlayerImpactStrength.Strong), Time.unscaledTimeAsDouble, false);
            Assert.That(Time.timeScale, Is.Zero);
            while (Time.realtimeSinceStartup < pressed + .35f) yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(1f), "the stop is over");
            yield return Release();
            Assert.That(player.Charge.ReleaseVersion, Is.EqualTo(1u), "held 0.35 s: the strong strike");
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Strong));
        }

        // The game paused while the button is held does not count toward the charge (regression guard).
        [UnityTest] public IEnumerator PauseDoesNotCountTowardTheCharge()
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSecondsRealtime(.1f);
            var manager = GameManager.Instance;
            Assert.That(manager.TryPause(), Is.True);
            yield return new WaitForSecondsRealtime(.5f);
            manager.Resume();
            yield return new WaitForSecondsRealtime(.08f);
            yield return Release();
            Assert.That(player.Charge.ReleaseVersion, Is.Zero, "about 0.2 s counted: the slash");
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Side));
        }

        // The animation spec: in the air the sword is drawn and the gauge shows from 0.09 s; on the ground still 0.12 s.
        [UnityTest] public IEnumerator TheChargeShowsSoonerInTheAir()
        {
            yield return PressAndHold(.1f);
            Assert.That(player.ChargePresentation.Active, Is.False, "on the ground 0.1 s is a tap");
            yield return Release();
            yield return new WaitForSeconds(.5f);
            player.Motor.Teleport(new Vector2(0f, 158f));
            yield return Step;
            yield return PressAndHold(.1f);
            Assert.That(player.Motor.IsGrounded, Is.False);
            Assert.That(player.ChargePresentation.Active, Is.True, "in the air it shows from 0.09 s");
        }

        // 2026-12-06 강타 공중전 기획서: she aims within 60° of the horizon ahead; the cursor going behind her keeps the last
        // angle aimed ahead, and she does not turn round.
        [UnityTest] public IEnumerator TheStrongStrikeAimsOnlyAhead()
        {
            yield return ChargeUp(new Vector2(4f, 1f));
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(PlayerCenter + new Vector2(-3f, .5f));
            yield return null; yield return null;
            Assert.That(player.Facing, Is.EqualTo(1f), "still facing ahead while charging");
            yield return Release();
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Strong));
            Assert.That(player.Facing, Is.EqualTo(1f));
            Vector2 direction = player.StrongDirection;
            Assert.That(direction.x, Is.GreaterThan(0f), "kept ahead");
            Assert.That(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, Is.EqualTo(14.04f).Within(1.5f), "the last angle aimed ahead");
        }

        [UnityTest] public IEnumerator TheStrongStrikeAimsAtMostSixtyDegreesUp()
        {
            yield return ChargeUp(new Vector2(1f, 3f));
            yield return Release();
            Vector2 direction = player.StrongDirection;
            Assert.That(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, Is.EqualTo(60f).Within(.5f));
        }

        // 2026-12-06 강타 공중전 기획서: a level strike sends it up at the 35° minimum on a parabola (448 px/s, 564.48 px/s²).
        [UnityTest] public IEnumerator ALevelStrongStrikeLaunchesAtThirtyFiveDegrees()
        {
            yield return ChargeUp(new Vector2(4f, 0f));
            var enemy = Patrol(1.5f);
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            yield return UntilHit(enemy);
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.IsLaunched, Is.True);
            Assert.That(flight.LaunchGravity, Is.EqualTo(Strong.ArcGravity).Within(1e-4f));
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(Strong.ArcSpeed * Mathf.Cos(35f * Mathf.Deg2Rad)).Within(.01f));
            Assert.That(flight.LaunchVelocity.y, Is.EqualTo(Strong.ArcSpeed * Mathf.Sin(35f * Mathf.Deg2Rad)).Within(.3f));
        }

        [UnityTest] public IEnumerator AnUpwardStrongStrikeFliesAtItsAngle()
        {
            yield return ChargeUp(new Vector2(2f, 2f));
            var enemy = Patrol(1.5f);
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            yield return UntilHit(enemy);
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(Strong.ArcSpeed * Mathf.Cos(45f * Mathf.Deg2Rad)).Within(.05f));
        }

        // Aimed down it keeps the straight launch (no gravity of its own).
        [UnityTest] public IEnumerator ADownwardStrongStrikeStaysStraight()
        {
            yield return ChargeUp(new Vector2(3f, -3f));
            var enemy = Patrol(1f, 152.8f);
            Body(enemy).gravityScale = 0f;
            yield return null;
            input.Command.AttackHeld = false;
            yield return UntilHit(enemy);
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.IsLaunched, Is.True);
            Assert.That(flight.LaunchGravity, Is.Zero);
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(Strong.LaunchSpeed * Mathf.Sqrt(.5f)).Within(.05f));
        }

        // An ordinary side or air hit on an enemy flying a parabola leaves its flight alone (it carries on after the stop);
        // a lift still takes it over.
        [UnityTest] public IEnumerator AnAirSideHitKeepsTheArc()
        {
            var enemy = Patrol(3f);
            yield return null; yield return Step;
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.Launch(new Vector2(4f, 6f), 4f, null, Strong.ArcGravity), Is.True);
            yield return Step;
            float across = flight.LaunchVelocity.x;
            var reaction = new GroundHitReaction(AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset"));
            reaction.Apply(enemy, new PlayerAttackSelection(PlayerAttack.Air, -1f, Vector2.zero, Vector2.zero), PlayerComboStep.Basic);
            reaction.Apply(enemy, new PlayerAttackSelection(PlayerAttack.Side, -1f, Vector2.zero, Vector2.zero), PlayerComboStep.Basic);
            yield return Step;
            Assert.That(flight.IsLaunched, Is.True);
            Assert.That(flight.LaunchGravity, Is.GreaterThan(0f));
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(across).Within(1e-4f), "no knockback");
            reaction.Apply(enemy, new PlayerAttackSelection(PlayerAttack.Lift, 1f, Vector2.zero, Vector2.zero), PlayerComboStep.Basic);
            Assert.That(flight.IsLaunched, Is.False, "a lift takes it over");
        }

        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;
        private StrongStrikeTuning Strong => AssetDatabase.LoadAssetAtPath<StrongStrikeTuning>("Assets/_Game/Data/StrongStrikeTuning.asset");

        private GameObject Wall(float x, float y = 153f, float height = 6f)
        {
            var go = new GameObject("Strong strike wall"); created.Add(go);
            go.transform.position = new Vector3(x, y, 0f);
            go.AddComponent<BoxCollider2D>().size = new Vector2(.4f, height);
            Physics2D.SyncTransforms();
            return go;
        }

        private UnitHealth Enemy(string prefab, Vector2 position, bool keepFsm = false)
        {
            var parent = new GameObject("Strong strike enemy"); parent.SetActive(false); created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/" + prefab + ".prefab"),
                position, Quaternion.identity, parent.transform);
            if (!keepFsm)
            {
                var unit = instance.GetComponent<Unit>();
                var definition = Object.Instantiate(unit.Definition); created.Add(definition);
                var so = new SerializedObject(definition);
                so.FindProperty("fsm").objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();
                var link = new SerializedObject(unit);
                link.FindProperty("definition").objectReferenceValue = definition;
                link.ApplyModifiedPropertiesWithoutUndo();
            }
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return instance.GetComponent<UnitHealth>();
        }

        private UnitHealth Patrol(float x, float y = 151.01f) => Enemy("Enemies/PatrolEnemy", new Vector2(x, y));
        private static Rigidbody2D Body(UnitHealth unit) => unit.GetComponent<Rigidbody2D>();

        // The first press swings; enemies are spawned after it ends so only the strike can reach them.
        private IEnumerator ChargeUp(Vector2 aimFromPlayer)
        {
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(PlayerCenter + aimFromPlayer);
            yield return PressAndHold(.5f);
        }

        private static IEnumerator UntilHit(UnitHealth unit, float seconds = 1f)
        {
            int before = unit.CurrentHealth;
            float until = Time.realtimeSinceStartup + seconds;
            while (unit.CurrentHealth == before && Time.realtimeSinceStartup < until) yield return null;
        }

        // Both in front (12-03: nothing behind her is struck): one beside her, one over her head, whose outward
        // direction is straight up, so it shows the launch follows the cursor.
        [UnityTest] public IEnumerator ChargedReleaseLaunchesEveryEnemyInReachTowardTheCursor()
        {
            yield return ChargeUp(new Vector2(4f, 3f));
            var right = Patrol(1.5f);
            var above = Patrol(.5f, 153.3f);
            Body(above).gravityScale = 0f;
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            yield return UntilHit(above);
            Assert.That(right.CurrentHealth, Is.EqualTo(30));
            Assert.That(above.CurrentHealth, Is.EqualTo(30));
            foreach (var enemy in new[] { right, above })
            {
                Assert.That(Body(enemy).linearVelocity.x, Is.GreaterThan(5f), "toward the cursor, not outward");
                Assert.That(Body(enemy).linearVelocity.y, Is.GreaterThan(1f));
            }
        }

        // Out of reach: behind her, even right behind (12-03, user: 파란 원을 제거 — no circle round her any more), and in
        // front past the crescent's tip. The one beside her in front shows the strike went off.
        [UnityTest] public IEnumerator EnemiesOutsideReachAreUntouched()
        {
            yield return ChargeUp(new Vector2(4f, 0f));
            var front = Patrol(1.5f);
            var nearBehind = Patrol(-1.5f);
            var behind = Patrol(-3.5f);
            // 12-01: she steps 0.75 forward before the strike lands, so "past the crescent" is measured from there.
            var beyond = Patrol(6.8f + .75f);
            yield return null; yield return Step;
            yield return Release();
            yield return new WaitForSeconds(.4f);
            // Launched right, it may die crashing into the far one; either way it was struck.
            Assert.That(front.CurrentHealth, Is.LessThan(50), "in front, struck");
            Assert.That(nearBehind.CurrentHealth, Is.EqualTo(50), "right behind her: no circle round her");
            Assert.That(behind.CurrentHealth, Is.EqualTo(50), "behind");
            Assert.That(beyond.CurrentHealth, Is.EqualTo(50), "past the crescent");
        }

        // 2026-11-30 (user: 검기 쪽 판정 늘려): in front the strike reaches as far as its crescent is drawn, about 5.7 ahead
        // and up over her head, on either side.
        [UnityTest] public IEnumerator TheCrescentStrikesAsFarAsItIsDrawn([Values(1f, -1f)] float side)
        {
            yield return ChargeUp(new Vector2(4f * side, 0f));
            var ahead = Patrol(4.5f * side);
            var high = Patrol(3.5f * side, 153.2f);
            Body(high).gravityScale = 0f;
            var behind = Patrol(-3.5f * side);
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            yield return UntilHit(ahead);
            yield return Step;
            Assert.That(ahead.CurrentHealth, Is.EqualTo(30), "ahead, past the old radius");
            Assert.That(high.CurrentHealth, Is.EqualTo(30), "up in front, under the crescent");
            Assert.That(behind.CurrentHealth, Is.EqualTo(50), "not behind her");
        }

        // 2026-12-06 강타 공중전 기획서: a strong hit holds both bodies at the contact for 12 frames (0.2 s, real time).
        [UnityTest] public IEnumerator StrongHitStopsForTwelveFrames()
        {
            yield return ChargeUp(new Vector2(4f, 0f));
            var front = Patrol(1.5f);
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (Time.timeScale > 0f && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(Time.timeScale, Is.Zero, "the strike stopped the world");
            Assert.That(front.CurrentHealth, Is.LessThan(50), "on the hit");
            float started = Time.realtimeSinceStartup;
            while (Time.timeScale == 0f && Time.realtimeSinceStartup < started + 1f) yield return null;
            Assert.That(Time.realtimeSinceStartup - started, Is.EqualTo(.2f).Within(.035f));
        }

        [UnityTest] public IEnumerator AimingDownLaunchesDownwardWithoutLift()
        {
            yield return ChargeUp(new Vector2(3f, -3f));
            var enemy = Patrol(1f, 152.8f);
            Body(enemy).gravityScale = 0f;
            yield return null;
            input.Command.AttackHeld = false;
            yield return UntilHit(enemy);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(30));
            Assert.That(Body(enemy).linearVelocity.y, Is.LessThan(-1f));
        }

        // 12-08: a wall only ends the flight; it no longer kills (another monster still does).
        [UnityTest] public IEnumerator LaunchedByStrikeIntoAWallLives()
        {
            yield return ChargeUp(new Vector2(4f, .3f));
            var enemy = Patrol(1.2f);
            Wall(3.2f);
            yield return null; yield return Step;
            yield return Release();
            var flight = enemy.GetComponent<ILaunchable>();
            float until = Time.time + 1f;
            while (!flight.IsLaunched && Time.time < until) yield return Step;
            Assert.That(flight.IsLaunched, Is.True, "the strike launched it");
            until = Time.time + 2f;
            while (flight.IsLaunched && Time.time < until) yield return Step;
            Assert.That(flight.IsLaunched, Is.False, "the wall ended the flight");
            Assert.That(enemy.IsAlive, Is.True, "a wall no longer kills");
            Assert.That(enemy.GetComponent<Collider2D>().bounds.max.x, Is.LessThan(3.05f), "stopped at the wall");
        }

        // Both in front of her (12-03: nothing behind her is struck): the soldier facing her, so its front shield is
        // toward her, and the boss past it.
        [UnityTest] public IEnumerator ShieldSoldierFrontAndBossFollowTheBurstRules()
        {
            var soldier = Enemy("Enemies/ShieldSoldier", new Vector2(10f, 151.31f), true);
            yield return null;
            float facing = soldier.GetComponent<EnemyCombat2D>().Facing;
            soldier.Owner.Fsm.Stop();
            float side = -facing;   // where the soldier stands so it faces her; she faces it
            input.Command.Move = new Vector2(side, 0f);
            yield return Step; yield return Step;
            input.Command.Move = Vector2.zero;
            yield return new WaitForSeconds(.15f);
            Assert.That(player.Facing, Is.EqualTo(side));
            yield return ChargeUp(new Vector2(0f, 4f));   // straight up keeps her facing
            float x = PlayerCenter.x;
            Body(soldier).position = new Vector2(x + side * 1.5f, 151.31f);
            soldier.transform.position = Body(soldier).position;
            var boss = Enemy("Bosses/TestBoss", new Vector2(x + side * 3.5f, 151.72f));
            yield return null;
            Physics2D.SyncTransforms();
            Vector2 bossAt = Body(boss).position;
            input.Command.AttackHeld = false;
            yield return UntilHit(boss);
            yield return Step;
            Assert.That(soldier.CurrentHealth, Is.EqualTo(75), "the front shield takes the strike");
            Assert.That(boss.CurrentHealth, Is.EqualTo(boss.MaxHealth - 20));
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(Mathf.Abs(Body(boss).position.x - bossAt.x), Is.LessThan(.05f));
        }

        // The target stands past the swing's reach but inside the strike's crescent (12-03: it used to stand behind her,
        // in the circle the strike no longer has).
        [UnityTest] public IEnumerator ReleaseDuringASwingFiresWhenReady()
        {
            yield return ChargeUp(new Vector2(4f, 0f));
            var far = Patrol(4.5f);
            yield return null; yield return Step;
            Assert.That(player.Combat.TryAttack(null, 1f, false, Now), Is.True, "a swing that cannot reach it");
            input.Command.AttackHeld = false;
            yield return null;
            Assert.That(player.Combat.Phase, Is.Not.EqualTo(PlayerAttackPhase.Ready), "released mid-swing");
            Assert.That(far.CurrentHealth, Is.EqualTo(50));
            yield return new WaitForSeconds(.6f);
            Assert.That(far.CurrentHealth, Is.EqualTo(30));
        }

        [UnityTest] public IEnumerator BurrowingDropsAReleasedStrike()
        {
            var dummy = Dummy(4f);
            yield return null;
            for (int i = 0; i < 10; i++) yield return Step;
            yield return ChargeUp(new Vector2(4f, 0f));
            // Past the swing's reach and the dummy, inside the strike's crescent had it gone off (12-03: no circle behind her).
            var far = Patrol(5.2f);
            yield return null; yield return Step;
            Assert.That(player.Combat.TryAttack(null, 1f, false, Now), Is.True);
            input.Command.AttackHeld = false;
            yield return null;
            Assert.That(player.Glitch.TryExecute(new GlitchRequest { Target = dummy, Direction = GlitchDirection.Down }, Now), Is.True);
            yield return new WaitForSeconds(.4f);
            player.Glitch.CancelUnderground();
            yield return new WaitForSeconds(.5f);
            Assert.That(far.CurrentHealth, Is.EqualTo(50), "no strike after the burrow");
            Assert.That(player.Combat.Attack, Is.Not.EqualTo(PlayerAttack.Strong));
        }

        [UnityTest] public IEnumerator StraightUpStrikeKeepsTheCurrentFacing()
        {
            yield return ChargeUp(new Vector2(4f, 0f));
            input.Command.Move = Vector2.left;
            yield return new WaitForSeconds(.2f);
            input.Command.Move = Vector2.zero;
            yield return new WaitForSeconds(.1f);
            Assert.That(player.Facing, Is.EqualTo(-1f));
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(PlayerCenter + new Vector2(0f, 4f));
            input.Command.AttackHeld = false;
            float until = Time.time + .5f;
            while (player.Combat.Attack != PlayerAttack.Strong && Time.time < until) yield return null;
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Strong));
            Assert.That(player.Facing, Is.EqualTo(-1f));
        }

        [UnityTest] public IEnumerator StrongStrikeResetsTheCombo()
        {
            yield return ChargeUp(new Vector2(4f, 0f));
            yield return Release();
            yield return new WaitForSeconds(.6f);
            input.Command.AttackPressed = true;
            yield return null; yield return Step; yield return null;
            Assert.That(player.Combat.Strike, Is.EqualTo(1));
        }

        // A wide view so targets past the glitch reach (12) are still on screen.
        private void WidenView() { camera.aspect = 2f; camera.transform.position = new Vector3(6f, 151f, -10f); }

        private UnitHealth Dummy(float x)
        {
            var dummy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/TrainingDummy.prefab"),
                new Vector3(x, 151.02f, 0f), Quaternion.identity);
            created.Add(dummy);
            return dummy.GetComponent<UnitHealth>();
        }

        private GlitchPreview PreviewTo(UnitHealth target) =>
            player.Glitch.Preview(new GlitchRequest { Target = target, Direction = GlitchDirection.Left }, Now);

        [UnityTest] public IEnumerator ExemptTargetsIgnoreRangeForTheWindowOnly()
        {
            WidenView();
            var far = Dummy(13f);
            var other = Dummy(-13f);
            yield return null;
            for (int i = 0; i < 5; i++) yield return Step;
            Physics2D.SyncTransforms();
            Assert.That(PreviewTo(far).Reason, Is.EqualTo(GlitchBlockReason.OutOfRange));
            player.Glitch.ExemptRange(new[] { far }, Now + 1.0);
            Assert.That(PreviewTo(far).CanExecute, Is.True);
            camera.transform.position = new Vector3(-6f, 151f, -10f);
            Assert.That(PreviewTo(other).Reason, Is.EqualTo(GlitchBlockReason.OutOfRange), "others keep the normal range");
            camera.transform.position = new Vector3(6f, 151f, -10f);
            yield return new WaitForSeconds(1.1f);
            Assert.That(PreviewTo(far).Reason, Is.EqualTo(GlitchBlockReason.OutOfRange));
        }

        [UnityTest] public IEnumerator StrikeLetsTheStruckEnemyBeChasedPastTheRange()
        {
            yield return ChargeUp(new Vector2(4f, 3f));
            var enemy = Patrol(1.5f);
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            yield return UntilHit(enemy);
            enemy.GetComponent<GroundMovement2D>().CancelForcedMovement();
            Body(enemy).position = new Vector2(13f, 151.01f);
            enemy.transform.position = Body(enemy).position;
            Physics2D.SyncTransforms();
            WidenView();
            yield return Step;
            Assert.That(PreviewTo(enemy).CanExecute, Is.True, "the struck enemy ignores the range for a moment");
            yield return new WaitForSeconds(1.1f);
            Assert.That(PreviewTo(enemy).Reason, Is.EqualTo(GlitchBlockReason.OutOfRange));
        }

        [UnityTest] public IEnumerator ShiftAfterTheStrikeArrivesNextToTheFlyingEnemy()
        {
            yield return ChargeUp(new Vector2(4f, 3f));
            var enemy = Patrol(1.5f);
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            yield return UntilHit(enemy);
            yield return new WaitForSeconds(.12f);
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(enemy.GetComponent<Collider2D>().bounds.center);
            input.Command.GlitchPressed = true;
            uint before = player.Glitch.SuccessVersion;
            float until = Time.time + .5f;
            while (player.Glitch.SuccessVersion == before && Time.time < until) yield return null;
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(Vector2.Distance(player.Motor.Position, Body(enemy).position), Is.LessThan(2f));
        }

        [UnityTest] public IEnumerator HeldAttackReachesTheCommand()
        {
            var background = InputSystem.settings.backgroundBehavior;
            var editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var playerInput = player.GetComponent<PlayerInput>();
                var reader = new PlayerInputReader(playerInput);
                playerInput.enabled = false; playerInput.enabled = true;
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                InputSystem.Update();
                Assert.That(reader.Sample().AttackHeld, Is.True);
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                Assert.That(reader.Sample().AttackHeld, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
            yield return null;
        }
    }
}
#endif
