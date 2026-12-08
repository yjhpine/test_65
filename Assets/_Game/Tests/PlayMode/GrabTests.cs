#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using ActionPlatformer.Units.Fsm;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // Held enemies stay where they are put; the player picks them up, puts them down and throws them.
    public sealed class GrabTests
    {
        private const float FloorTop = 180.5f;
        private readonly List<Object> created = new List<Object>();
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();
        private PlayerUnit player;
        private UnitHealth health;
        private Driver input;
        private Camera camera;
        private float timeScale, fixedStep;

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Command;
            public PlayerCommand Sample()
            {
                var result = Command;
                Command.AttackPressed = Command.GlitchPressed = Command.JumpPressed = Command.ShieldPressed = Command.GrabPressed = false;
                return result;
            }
        }

        [SetUp] public void Floor()
        {
            timeScale = Time.timeScale; fixedStep = Time.fixedDeltaTime;
            player = null;
            Block(new Vector2(0f, 180f), new Vector2(60f, 1f));
        }

        [TearDown] public void Cleanup()
        {
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            Time.timeScale = timeScale; Time.fixedDeltaTime = fixedStep;
        }

        private IEnumerator SpawnPlayer()
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0f, FloorTop + .82f, 0f), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            health = go.GetComponent<UnitHealth>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Grab test camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, FloorTop + .5f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            yield return null;
            yield return Settle();
        }

        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;
        private static Vector2 CenterOf(Unit unit) => unit.GetComponent<Collider2D>().bounds.center;
        private double Now => Time.timeAsDouble;

        private IEnumerator PressF()
        {
            input.Command.GrabPressed = true;
            yield return null; yield return Step; yield return null;
        }

        private GameObject Block(Vector2 position, Vector2 size)
        {
            var go = new GameObject("Grab test terrain");
            created.Add(go);
            go.transform.position = position;
            go.AddComponent<BoxCollider2D>().size = size;
            Physics2D.SyncTransforms();
            return go;
        }

        // Without its FSM an enemy only moves when the test (or the hold) moves it.
        private Unit Spawn(string name, Vector2 position, bool? pushable = null, bool thinking = false) =>
            Spawn("Assets/_Game/Prefabs/Enemies/" + name + ".prefab", "Assets/_Game/Data/Units/" + name + "Definition.asset",
                position, pushable, thinking);

        // pushable null keeps the asset's own AllowForcedMovement.
        private Unit Spawn(string prefabPath, string definitionPath, Vector2 position, bool? pushable, bool thinking,
            UnitDefinition prepared = null)
        {
            var definition = prepared != null ? prepared : Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>(definitionPath));
            created.Add(definition);
            var so = new SerializedObject(definition);
            if (!thinking) so.FindProperty("fsm").objectReferenceValue = null;
            if (pushable.HasValue) so.FindProperty("allowForcedMovement").boolValue = pushable.Value;
            so.ApplyModifiedPropertiesWithoutUndo();
            var parent = new GameObject("Grab test unit");
            parent.SetActive(false);
            created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath),
                position, Quaternion.identity, parent.transform);
            var unit = instance.GetComponent<Unit>();
            var link = new SerializedObject(unit);
            link.FindProperty("definition").objectReferenceValue = definition;
            link.ApplyModifiedPropertiesWithoutUndo();
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return unit;
        }

        private Unit Patrol(float x = 0f, bool? pushable = null, bool thinking = false) =>
            Spawn("PatrolEnemy", new Vector2(x, FloorTop + .51f), pushable, thinking);

        // A shield soldier that keeps standing (it would only rush after a very long recognition).
        private Unit IdleSoldier(float x)
        {
            var definition = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/ShieldSoldierDefinition.asset"));
            var fsm = Object.Instantiate(definition.Fsm);
            created.Add(fsm);
            var settings = new SerializedObject(fsm);
            settings.FindProperty("recognitionDelay").floatValue = 100f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var link = new SerializedObject(definition);
            link.FindProperty("fsm").objectReferenceValue = fsm;
            link.ApplyModifiedPropertiesWithoutUndo();
            return Spawn("Assets/_Game/Prefabs/Enemies/ShieldSoldier.prefab", null, new Vector2(x, FloorTop + .9f), null, true, definition);
        }

        private static void Place(Unit unit, float x)
        {
            var body = unit.GetComponent<Rigidbody2D>();
            var position = new Vector2(x, body.position.y);
            body.position = position;
            unit.transform.position = position;
            Physics2D.SyncTransforms();
        }
        private static IEnumerator Settle(int steps = 5) { for (int i = 0; i < steps; i++) yield return Step; }
        private static Rigidbody2D Body(Unit unit) => unit.GetComponent<Rigidbody2D>();
        private static IHoldable Holdable(Unit unit) => unit.GetComponent<IHoldable>();

        // ── Task 1: being held ─────────────────────────────────────────────

        [UnityTest] public IEnumerator HeldUnitStaysWhereItIsPutAndFallsAfterRelease()
        {
            var enemy = Patrol(); yield return Settle();
            Assert.That(Holdable(enemy).BeginHeld(), Is.True);
            var spot = new Vector2(2f, FloorTop + 3f);
            Holdable(enemy).SetHeldPosition(spot);
            yield return Settle(15);
            Assert.That(Holdable(enemy).IsHeld, Is.True);
            Assert.That(Vector2.Distance(Body(enemy).position, spot), Is.LessThan(.01f), "gravity does not move it");
            Assert.That(enemy.GetComponent<IForcedMovementReceiver>().IsForcedMoving, Is.True);
            enemy.GetComponent<IForcedMovementReceiver>().ApplyForcedMovement(new Vector2(10f, 10f), .5f);
            enemy.GetComponent<IForcedMovementReceiver>().CancelForcedMovement();
            yield return Settle(3);
            Assert.That(Holdable(enemy).IsHeld, Is.True, "hits on a held unit do not free it");
            Assert.That(Vector2.Distance(Body(enemy).position, spot), Is.LessThan(.01f));
            Holdable(enemy).EndHeld();
            Assert.That(Holdable(enemy).IsHeld, Is.False);
            Assert.That(Body(enemy).bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
            yield return Settle(15);
            Assert.That(Body(enemy).position.y, Is.LessThan(spot.y - .5f), "falls again");
        }

        [UnityTest] public IEnumerator HeldDroneDoesNotCruise()
        {
            var drone = Spawn("FlyingDrone", new Vector2(0f, FloorTop + 4f)); yield return Settle();
            var flying = drone.GetComponent<FlyingMovement2D>();
            flying.Configure(3f, .5f, 3f, 3f);
            flying.Cruise(true);
            yield return Settle(10);
            var free = Body(drone).bodyType;
            Assert.That(Holdable(drone).BeginHeld(), Is.True);
            Assert.That(Body(drone).bodyType, Is.EqualTo(RigidbodyType2D.Kinematic));
            var spot = new Vector2(-2f, FloorTop + 2f);
            Holdable(drone).SetHeldPosition(spot);
            yield return Settle(15);
            Assert.That(Vector2.Distance(Body(drone).position, spot), Is.LessThan(.01f), "no cruising while held");
            Holdable(drone).EndHeld();
            Assert.That(Holdable(drone).IsHeld, Is.False);
            Assert.That(Body(drone).bodyType, Is.EqualTo(free));
        }

        [UnityTest] public IEnumerator UnpushableUnitCannotBeHeld()
        {
            var enemy = Patrol(0f, false); yield return Settle();
            Assert.That(Holdable(enemy).BeginHeld(), Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
            Assert.That(Body(enemy).bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
        }

        [UnityTest] public IEnumerator LaunchWorksRightAfterRelease()
        {
            var enemy = Patrol(); yield return Settle();
            Holdable(enemy).BeginHeld();
            Holdable(enemy).SetHeldPosition(new Vector2(0f, FloorTop + 3f));
            yield return Settle(3);
            Holdable(enemy).EndHeld();
            Assert.That(enemy.GetComponent<ILaunchable>().Launch(new Vector2(10f, 8f), 1.2f, _ => { }), Is.True);
            yield return Settle(5);
            Assert.That(Body(enemy).position.x, Is.GreaterThan(.5f));
        }

        [UnityTest] public IEnumerator ShieldStopsGrabsFromAnyPointNotBehindWithoutCountingABlock()
        {
            var soldier = Spawn("ShieldSoldier", new Vector2(0f, FloorTop + .9f), true, true); yield return Settle();
            var combat = soldier.GetComponent<EnemyCombat2D>();
            var health = soldier.GetComponent<UnitHealth>();
            Vector2 front = combat.Center + Vector2.right * combat.Facing * 2f;
            Vector2 behind = combat.Center - Vector2.right * combat.Facing * 2f;
            uint blocks = combat.BlockVersion, guarded = health.GuardBlockVersion;
            Assert.That(combat.BlocksGrab(front), Is.True);
            Assert.That(combat.BlocksGrab(behind), Is.False);
            Assert.That(combat.BlocksGrab(combat.Center + Vector2.right * combat.Facing * .2f), Is.True, "overlapped from the front");
            Assert.That(combat.BlocksGrab(combat.Center + Vector2.up * 2f), Is.True, "above is not behind");
            Assert.That(combat.BlockVersion, Is.EqualTo(blocks));
            Assert.That(health.GuardBlockVersion, Is.EqualTo(guarded));
            Assert.That(combat.BlocksDamage(front), Is.True, "same rule as the real block");
            Assert.That(combat.BlockVersion, Is.EqualTo(blocks + 1));
        }

        // ── Task 2: picking up with F ───────────────────────────────────────

        [UnityTest] public IEnumerator FPicksUpTheNearestEnemyInReach()
        {
            yield return SpawnPlayer();
            var near = Patrol(1.2f);
            Patrol(-1.5f);
            yield return Settle();
            yield return PressF();
            Assert.That(player.Grab.Held, Is.SameAs(near.GetComponent<UnitHealth>()));
            yield return Settle(3);
            var expected = PlayerCenter + new Vector2(player.Facing * .8f, 1.1f);
            Assert.That(Vector2.Distance(CenterOf(near), expected), Is.LessThan(.1f), "carried in front, above");
        }

        [UnityTest] public IEnumerator NothingInReachOrBehindAWallGrabsNothing()
        {
            yield return SpawnPlayer();
            var far = Patrol(3f);
            Block(new Vector2(-.8f, FloorTop + 1f), new Vector2(.2f, 3f));
            var hidden = Patrol(-1.6f);
            yield return Settle();
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(far).IsHeld, Is.False);
            Assert.That(Holdable(hidden).IsHeld, Is.False);
        }

        [UnityTest] public IEnumerator BossAndTurretCannotBeGrabbed()
        {
            yield return SpawnPlayer();
            Spawn("SurveillanceTurret", new Vector2(-1.2f, FloorTop + .62f));
            Spawn("Assets/_Game/Prefabs/Bosses/TestBoss.prefab", "Assets/_Game/Data/Bosses/TestBoss/TestBossDefinition.asset",
                new Vector2(1.4f, FloorTop + 1.22f), null, false);
            yield return Settle();
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.False);
        }

        [UnityTest] public IEnumerator ShieldSoldierOnlyFromBehind()
        {
            yield return SpawnPlayer();
            var soldier = IdleSoldier(6f);
            var combat = soldier.GetComponent<EnemyCombat2D>();
            yield return Settle(10);
            Place(soldier, -combat.Facing * 1.2f);   // the player is in front of the shield
            yield return Settle(2);
            uint blocks = combat.BlockVersion, guarded = soldier.GetComponent<UnitHealth>().GuardBlockVersion;
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(combat.BlockVersion, Is.EqualTo(blocks), "no block reaction");
            Assert.That(soldier.GetComponent<UnitHealth>().GuardBlockVersion, Is.EqualTo(guarded));
            Place(soldier, -combat.Facing * .2f);    // walked into it from the front
            yield return Settle(2);
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.False, "overlapped from the front");
            Place(soldier, combat.Facing * 1.2f);    // the player is behind it
            yield return Settle(2);
            yield return PressF();
            Assert.That(player.Grab.Held, Is.SameAs(soldier.GetComponent<UnitHealth>()));
        }

        [UnityTest] public IEnumerator RushingShieldSoldierCannotBeGrabbedThroughItsShield()
        {
            yield return SpawnPlayer();
            var soldier = Spawn("ShieldSoldier", new Vector2(4f, FloorTop + .9f), null, true);
            var combat = soldier.GetComponent<EnemyCombat2D>();
            float until = Time.time + 3f;
            while ((combat.State == null || combat.State.Phase != EnemyPhase.Dash) && Time.time < until) yield return null;
            Assert.That(combat.State.Phase, Is.EqualTo(EnemyPhase.Dash));
            Assert.That(player.Grab.TryGrab(combat.Center, 1f, Now), Is.False, "overlapping it mid-rush is still in front");
            Assert.That(player.Grab.TryGrab(combat.Center - Vector2.right * combat.Facing * 1.2f, 1f, Now), Is.True, "clearly past it");
        }

        [UnityTest] public IEnumerator GrabbingADroneMidTelegraphEndsTheAttack()
        {
            yield return SpawnPlayer();
            var drone = Spawn("FlyingDrone", new Vector2(3f, FloorTop + 3f), null, true);
            var combat = drone.GetComponent<EnemyCombat2D>();
            float until = Time.time + 8f;
            while ((combat.State == null || combat.State.Phase != EnemyPhase.Preparing) && Time.time < until) yield return null;
            Assert.That(combat.State.Phase, Is.EqualTo(EnemyPhase.Preparing));
            Assert.That(player.Grab.TryGrab(combat.Center, 1f, Now), Is.True);
            Assert.That(combat.State.Phase, Is.EqualTo(EnemyPhase.Idle), "no frozen warning while held");
            Assert.That(drone.Fsm.IsRunning, Is.False);
        }

        [UnityTest] public IEnumerator GrabbingARangedEnemyMidTelegraphEndsTheAttack()
        {
            yield return SpawnPlayer();
            var ranged = Spawn("Assets/_Game/Prefabs/Enemies/Ranged/RangedStraight.prefab",
                "Assets/_Game/Data/Units/RangedStraightDefinition.asset", new Vector2(5f, FloorTop + .9f), null, true);
            var combat = ranged.GetComponent<RangedCombat2D>();
            float until = Time.time + 8f;
            while ((combat.State == null || combat.State.Phase != RangedPhase.Preparing) && Time.time < until) yield return null;
            Assert.That(combat.State.Phase, Is.EqualTo(RangedPhase.Preparing));
            Assert.That(player.Grab.TryGrab(combat.Center, 1f, Now), Is.True);
            Assert.That(combat.State.Phase, Is.EqualTo(RangedPhase.Idle));
        }

        [UnityTest] public IEnumerator WhileHoldingGlitchShieldAndChargeDoNothing()
        {
            yield return SpawnPlayer();
            Patrol(1.2f);
            // In the air, away from any floor or wall face (Shift while holding moves onto those).
            var other = Spawn("FlyingDrone", new Vector2(4.5f, FloorTop + 4f));
            yield return Settle();
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.True);
            uint moved = player.RepositionVersion;
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(CenterOf(other));
            yield return null;
            Assert.That(player.GlitchPreview.Visible, Is.False);
            input.Command.GlitchPressed = true;
            yield return null; yield return Step; yield return Step;
            Assert.That(player.RepositionVersion, Is.EqualTo(moved));
            input.Command.ShieldPressed = true;
            yield return null; yield return Step; yield return Step;
            Assert.That(player.Shield.Phase, Is.Not.EqualTo(ShieldPhase.Active));
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(.2f);
            Assert.That(player.Charge.IsCounting, Is.False);
            Assert.That(player.Combat.IsAttacking, Is.False);
        }

        [UnityTest] public IEnumerator WhileHoldingWalkAndJumpStillWork()
        {
            yield return SpawnPlayer();
            var held = Patrol(1.2f);
            yield return Settle();
            yield return PressF();
            float x = player.transform.position.x;
            input.Command.Move = Vector2.right;
            yield return new WaitForSeconds(.3f);
            Assert.That(player.transform.position.x, Is.GreaterThan(x + 1f));
            input.Command.Move = Vector2.zero;
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step; yield return Step; yield return Step;
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0f));
            Assert.That(player.Grab.IsHolding, Is.True);
            var expected = PlayerCenter + new Vector2(player.Facing * .8f, 1.1f);
            Assert.That(Vector2.Distance(CenterOf(held), expected), Is.LessThan(.4f), "follows the player");
        }

        [UnityTest] public IEnumerator PressingFAgainPutsItDownAndItResumesActing()
        {
            yield return SpawnPlayer();
            var enemy = Patrol(1.5f, null, true);
            yield return Settle(2);
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.True);
            Assert.That(enemy.Fsm.IsRunning, Is.False);
            yield return Settle(3);
            float carriedX = Body(enemy).position.x;
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
            Assert.That(Body(enemy).bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
            Assert.That(Body(enemy).position.x, Is.EqualTo(carriedX).Within(.15f), "let go where it was carried (spec 2026-11-30)");
            Assert.That(enemy.Fsm.IsRunning, Is.True);
        }

        [UnityTest] public IEnumerator FKeyReachesTheCommand()
        {
            var background = InputSystem.settings.backgroundBehavior;
            var editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                yield return SpawnPlayer();
                var playerInput = player.GetComponent<PlayerInput>();
                var reader = new PlayerInputReader(playerInput);
                playerInput.enabled = false; playerInput.enabled = true;   // pair the virtual devices
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F));
                InputSystem.Update();
                Assert.That(reader.Sample().GrabPressed, Is.True);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                Assert.That(reader.Sample().GrabPressed, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                InputSystem.settings.backgroundBehavior = background;
            }
        }

        // ── Task 3: throwing and letting go ────────────────────────────────

        // Picks up the patrol standing at x (the player faces right unless turned).
        // A thinking patrol could strike before the grab on a slow frame; the player cannot be hit until it is held.
        private IEnumerator GrabPatrol(float x = 1.2f, bool thinking = false)
        {
            if (thinking) health.SetDamageEnabled(false);
            enemy = Patrol(x, null, thinking);
            yield return Settle(thinking ? 2 : 5);
            yield return PressF();
            health.SetDamageEnabled(true);
            Assert.That(player.Grab.IsHolding, Is.True);
        }
        private Unit enemy;
        private UnitHealth EnemyHealth => enemy.GetComponent<UnitHealth>();

        private IEnumerator ClickToward(Vector2 offset)
        {
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(PlayerCenter + offset);
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            // The enemy leaves the hand after the throw's wind-up (GrabTuning.throwDelay, 12-01 night).
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Grab.IsHolding && Time.realtimeSinceStartup < until) yield return Step;
        }

        private IEnumerator UntilDead(UnitHealth target, float seconds = 1.5f)
        {
            float until = Time.time + seconds;
            while (target.IsAlive && Time.time < until) yield return Step;
        }

        [UnityTest] public IEnumerator ClickThrowsTowardTheCursorWithTenDamage()
        {
            yield return SpawnPlayer();
            double beforeGrab = Time.timeAsDouble;
            yield return GrabPatrol();
            // The pick-up and the throw tell the visual when they began (12-01 night: their poses play once).
            Assert.That(player.HoldPresentation.GrabbedAt, Is.InRange(beforeGrab, Time.timeAsDouble));
            uint throws = player.HoldPresentation.ThrowVersion;
            double beforeThrow = Time.timeAsDouble;
            yield return ClickToward(new Vector2(4f, 3f));
            Assert.That(player.HoldPresentation.ThrowVersion, Is.EqualTo(throws + 1));
            Assert.That(player.HoldPresentation.ThrownAt, Is.InRange(beforeThrow, Time.timeAsDouble));
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(EnemyHealth.CurrentHealth, Is.EqualTo(40));
            Assert.That(enemy.GetComponent<ILaunchable>().IsLaunched, Is.True);
            Assert.That(Body(enemy).linearVelocity.x, Is.EqualTo(22f * .8f).Within(.5f));
            Assert.That(Body(enemy).linearVelocity.y, Is.GreaterThan(10f));
            Assert.That(player.Combat.IsAttacking, Is.False, "the click throws, it does not swing");
        }

        // 12-01 night (user, matching the throw pose): during the wind-up the enemy sits on the fist swung behind the head,
        // and it leaves from the open hand thrust forward at shoulder height.
        [UnityTest] public IEnumerator TheThrowWindsItBehindTheHeadThenLetsGoFromTheHand()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol();
            yield return Settle(3);
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(PlayerCenter + new Vector2(4f, 0f));
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            yield return Step;
            Assert.That(player.Grab.IsHolding, Is.True, "still winding up");
            var behind = PlayerCenter + new Vector2(-.69f, 1.05f);
            Assert.That(Vector2.Distance(CenterOf(enemy), behind), Is.LessThan(.15f), "on the fist behind her head");
        }

        [UnityTest] public IEnumerator AThrowLeavesFromTheHandThrustForward()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol();
            yield return Settle(3);
            foreach (float side in new[] { 1f, -1f })
            {
                if (!player.Grab.IsHolding) { yield return GrabPatrol(side * 1.2f); yield return Settle(3); }
                Vector2 center = PlayerCenter;
                Assert.That(player.Grab.Throw(center, new Vector2(side, 0f), null, side), Is.True);
                Assert.That(Vector2.Distance(CenterOf(enemy), center + new Vector2(side * .85f, .03f)), Is.LessThan(.05f),
                    "from the open hand, on the throw's side");
                yield return Settle(10);
            }
        }

        // 12-08: a wall only ends the flight; it no longer kills (another monster still does).
        [UnityTest] public IEnumerator ThrownIntoAWallStopsThereAndLives()
        {
            Block(new Vector2(6f, FloorTop + 3f), new Vector2(1f, 6f));
            yield return SpawnPlayer();
            yield return GrabPatrol();
            yield return ClickToward(new Vector2(6f, 0f));
            var flight = enemy.GetComponent<ILaunchable>();
            float until = Time.time + 1.5f;
            while (flight.IsLaunched && Time.time < until) yield return Step;
            Assert.That(flight.IsLaunched, Is.False, "the wall ended the flight");
            Assert.That(EnemyHealth.IsAlive, Is.True, "a wall no longer kills");
            Assert.That(enemy.GetComponent<Collider2D>().bounds.max.x, Is.LessThan(5.55f), "stopped at the wall");
        }

        [UnityTest] public IEnumerator ThrownIntoAnotherOnlyTheThrownOneDies()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol(-1.2f);
            // 12-01 night: the throw leaves from the hand at shoulder height, so a downward throw meets the floor sooner;
            // the other one stands near enough to be reached first.
            var other = Patrol(2.2f);
            yield return Settle();
            yield return ClickToward(new Vector2(.94f, -.35f) * 3f);
            yield return UntilDead(EnemyHealth);
            Assert.That(EnemyHealth.IsAlive, Is.False);
            Assert.That(other.GetComponent<UnitHealth>().CurrentHealth, Is.EqualTo(50));
        }

        [UnityTest] public IEnumerator LowHealthDiesFromTheThrowDamageWithoutFlying()
        {
            yield return SpawnPlayer();
            enemy = Patrol(1.2f);
            yield return Settle();
            EnemyHealth.ApplyDamage(45);
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.True);
            yield return ClickToward(new Vector2(4f, 2f));
            Assert.That(EnemyHealth.IsAlive, Is.False);
            Assert.That(enemy.GetComponent<ILaunchable>().IsLaunched, Is.False);
        }

        [UnityTest] public IEnumerator ThrowNextToAWallStartsFromThePlayer()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol(-1.2f);
            Block(new Vector2(.9f, FloorTop + 2f), new Vector2(.4f, 4f));   // where it is carried
            yield return Settle(2);
            yield return ClickToward(new Vector2(-4f, 1f));
            Assert.That(Body(enemy).position.x, Is.LessThan(.1f), "starts at the player, not inside the wall");
            Assert.That(Body(enemy).linearVelocity.x, Is.LessThan(0f));
        }

        [UnityTest] public IEnumerator PutDownAgainstAWallDoesNotEmbed()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol(-1.2f);
            Block(new Vector2(.9f, FloorTop + 2f), new Vector2(.4f, 4f));
            yield return Settle(2);
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Body(enemy).position.x + .5f, Is.LessThanOrEqualTo(.71f), "left of the wall face");
        }

        [UnityTest] public IEnumerator HoldingReportsWhereAClickThrows()
        {
            yield return SpawnPlayer();
            Assert.That(player.HoldPresentation.Holding, Is.False);
            yield return GrabPatrol();
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(PlayerCenter + new Vector2(0f, 4f));
            yield return null;
            Assert.That(player.HoldPresentation.Holding, Is.True);
            Assert.That(Vector2.Angle(player.HoldPresentation.Direction, Vector2.up), Is.LessThan(2f));
        }

        [UnityTest] public IEnumerator BeingHitDropsIt()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol(1.2f, true);
            health.ApplyDamage(1);
            yield return null; yield return Step;
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
            Assert.That(enemy.Fsm.IsRunning, Is.True, "it acts again");
            Assert.That(health.CurrentHealth, Is.EqualTo(health.MaxHealth - 1), "the hit still counts");
        }

        // Letting go any way while pressed against a thin gate-like wall must not drop it on the far side.
        [UnityTest] public IEnumerator LettingGoAgainstAThinWallKeepsItOnThisSide()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol(-1.2f);
            Block(new Vector2(2f, FloorTop + 3f), new Vector2(.3f, 6f));
            input.Command.Move = Vector2.right;
            yield return new WaitForSeconds(.4f);
            Assert.That(player.Grab.IsHolding, Is.True);
            Assert.That(player.transform.position.x, Is.GreaterThan(1.3f), "pressed against the wall");
            Assert.That(Body(enemy).position.x + .5f, Is.LessThanOrEqualTo(1.9f), "carried on this side");
            health.ApplyDamage(1);
            yield return null; yield return Settle(20);
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Body(enemy).position.x, Is.LessThan(1.85f), "still on this side");
        }

        [UnityTest] public IEnumerator ALightHitDropsItToo()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol();
            Assert.That(health.ApplyDirectedDamage(1, Vector2.left, true), Is.EqualTo(1));
            yield return null; yield return Step;
            Assert.That(player.Grab.IsHolding, Is.False);
        }

        [UnityTest] public IEnumerator ControlLockDropsIt()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol();
            using (player.AcquireControlLock()) yield return null;
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
        }

        [UnityTest] public IEnumerator DeathDropsIt()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol();
            health.ApplyDamage(health.CurrentHealth);
            yield return null; yield return Step;
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
        }

        [UnityTest] public IEnumerator BurrowingDropsIt()
        {
            yield return SpawnPlayer();
            var dummy = Spawn("TrainingDummy", new Vector2(4f, FloorTop + .92f)).GetComponent<UnitHealth>();
            yield return GrabPatrol();
            Assert.That(player.Glitch.TryExecute(new GlitchRequest { Target = dummy, Direction = GlitchDirection.Down }, Now), Is.True);
            Assert.That(player.IsUnderground, Is.True);
            yield return Step; yield return Step;
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
        }

        [UnityTest] public IEnumerator HeldTooLongIsLetGo()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol(1.2f, true);
            // Waits overshoot by up to one slow frame (0.33 s), so check well inside and well past the 3 s.
            yield return new WaitForSeconds(2.2f);
            Assert.That(player.Grab.IsHolding, Is.True);
            yield return new WaitForSeconds(1.3f);
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
            Assert.That(enemy.Fsm.IsRunning, Is.True);
        }

        [UnityTest] public IEnumerator DisablingThePlayerDropsIt()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol();
            player.gameObject.SetActive(false);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
        }

        [UnityTest] public IEnumerator HeldEnemyDyingEmptiesTheHands()
        {
            yield return SpawnPlayer();
            yield return GrabPatrol();
            EnemyHealth.ApplyDamage(EnemyHealth.CurrentHealth);
            yield return null; yield return Step; yield return Step;
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(Holdable(enemy).IsHeld, Is.False);
            var next = Patrol(1.2f);
            yield return Settle();
            yield return PressF();
            Assert.That(player.Grab.Held, Is.SameAs(next.GetComponent<UnitHealth>()));
        }
    }
}
#endif
