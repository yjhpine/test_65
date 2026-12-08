#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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
    public sealed class AbsorbEveryHit : MonoBehaviour, IUnitHitAbsorber
    {
        public bool TryAbsorb(Vector2 direction) => true;
    }

    // Right click raises a two-second shield; a hit it takes or a second press bursts it.
    public sealed class PlayerShieldTests
    {
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private UnitHealth health;
        private Driver input;
        private float timeScale, fixedStep;
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Command;
            public PlayerCommand Sample()
            {
                var result = Command;
                Command.ShieldPressed = Command.GlitchPressed = Command.AttackPressed = false;
                return result;
            }
        }

        [UnitySetUp] public IEnumerator Setup()
        {
            timeScale = Time.timeScale; fixedStep = Time.fixedDeltaTime;
            var floor = new GameObject("Shield test floor"); created.Add(floor);
            floor.transform.position = new Vector3(0, 120, 0);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(40, 1);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0, 121.32f, 0), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            health = go.GetComponent<UnitHealth>();
            yield return null;
            for (int i = 0; i < 5; i++) yield return Step;
        }

        [TearDown] public void Cleanup()
        {
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            Time.timeScale = timeScale; Time.fixedDeltaTime = fixedStep;
        }

        private IEnumerator Press()
        {
            input.Command = new PlayerCommand { ShieldPressed = true };
            yield return null; yield return Step; yield return null;
        }

        private UnitHealth AbsorbingUnit()
        {
            var go = new GameObject("Absorbing unit"); created.Add(go); go.SetActive(false);
            var unit = go.AddComponent<Unit>();
            var so = new SerializedObject(unit);
            so.FindProperty("definition").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/TrainingDummyDefinition.asset");
            so.ApplyModifiedPropertiesWithoutUndo();
            go.AddComponent<AbsorbEveryHit>();
            var target = go.AddComponent<UnitHealth>();
            go.SetActive(true);
            return target;
        }

        [UnityTest] public IEnumerator PositionedAndDirectedHitsAreAbsorbed()
        {
            var target = AbsorbingUnit();
            yield return null;
            Assert.That(target.ApplyDamage(10, (Vector2)target.transform.position + Vector2.left * 3f), Is.Zero);
            Assert.That(target.ApplyDirectedDamage(10, Vector2.right), Is.Zero);
            Assert.That(target.CurrentHealth, Is.EqualTo(target.MaxHealth));
            Assert.That(target.DamageVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator ContextFreeDamageIsNotAbsorbed()
        {
            var target = AbsorbingUnit();
            yield return null;
            Assert.That(target.ApplyDamage(10), Is.EqualTo(10));
        }

        [UnityTest] public IEnumerator PressOpensForTwoSecondsThenCoolsDownTwo()
        {
            yield return Press();
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Active));
            yield return new WaitForSeconds(1.7f);
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Active));
            yield return new WaitForSeconds(.4f);
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Cooldown));
            Assert.That(player.Shield.BurstVersion, Is.Zero, "running out does not burst");
            yield return Press();
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Cooldown), "a press during the cooldown is ignored");
            yield return new WaitForSeconds(1.9f);
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Off));
        }

        [UnityTest] public IEnumerator SecondPressBursts()
        {
            yield return Press();
            yield return new WaitForSeconds(.3f);
            yield return Press();
            Assert.That(player.Shield.BurstVersion, Is.EqualTo(1u));
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Cooldown));
        }

        [UnityTest] public IEnumerator CannotOpenWhileControlIsLocked()
        {
            using (player.AcquireControlLock())
            {
                yield return Press();
                Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Off));
            }
        }

        [UnityTest] public IEnumerator CannotOpenWhileBurrowed()
        {
            var enemy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/TrainingDummy.prefab"),
                new Vector3(2f, 121.02f, 0f), Quaternion.identity);
            created.Add(enemy);
            yield return null;
            for (int i = 0; i < 10; i++) yield return Step;
            Physics2D.SyncTransforms();
            Assert.That(player.Glitch.TryExecute(new GlitchRequest { Target = enemy.GetComponent<UnitHealth>(), Direction = GlitchDirection.Down },
                Time.timeAsDouble), Is.True);
            yield return null;
            Assert.That(player.IsUnderground, Is.True);
            yield return Press();
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Off));
        }

        [UnityTest] public IEnumerator DirectedHitIsBlockedAndGrantsProtection()
        {
            yield return Press();
            Assert.That(health.ApplyDirectedDamage(10, Vector2.right), Is.Zero);
            Assert.That(health.CurrentHealth, Is.EqualTo(health.MaxHealth));
            Assert.That(health.Invulnerable, Is.True);
            yield return Step; yield return null;
            Assert.That(player.Shield.BurstVersion, Is.EqualTo(1u));
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Cooldown));
        }

        [UnityTest] public IEnumerator BlockedHitProtectsLongerThanSweepsAndBlasts()
        {
            yield return Press();
            Assert.That(health.ApplyDirectedDamage(10, Vector2.right), Is.Zero);
            float until = Time.time + 1f;
            while (Time.time < until)
            {
                Assert.That(health.ApplyDirectedDamage(10, Vector2.left), Is.Zero, "a sweep or blast right after the block");
                yield return Step;
            }
            Assert.That(health.CurrentHealth, Is.EqualTo(health.MaxHealth));
        }

        [UnityTest] public IEnumerator DomainDamageIsNotBlocked()
        {
            yield return Press();
            Assert.That(health.ApplyDamage(1), Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator ControlLockCancelsWithoutBurst()
        {
            yield return Press();
            using (player.AcquireControlLock()) yield return null;
            Assert.That(player.Shield.Phase, Is.EqualTo(ShieldPhase.Cooldown));
            Assert.That(player.Shield.BurstVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator DeathCancelsWithoutBurst()
        {
            yield return Press();
            health.ApplyDamage(health.CurrentHealth);
            yield return Step; yield return Step; yield return null;
            Assert.That(player.Shield.Phase, Is.Not.EqualTo(ShieldPhase.Active));
            Assert.That(player.Shield.BurstVersion, Is.Zero);
        }

        private ShieldTuning Burst => AssetDatabase.LoadAssetAtPath<ShieldTuning>("Assets/_Game/Data/ShieldTuning.asset");
        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;

        private GameObject Wall(float x, float y = 123f, float height = 6f, float width = .4f)
        {
            var go = new GameObject("Shield test wall"); created.Add(go);
            go.transform.position = new Vector3(x, y, 0f);
            go.AddComponent<BoxCollider2D>().size = new Vector2(width, height);
            Physics2D.SyncTransforms();
            return go;
        }

        // Without an FSM the unit only moves when something pushes it.
        private UnitHealth Enemy(string prefab, Vector2 position, bool keepFsm = false)
        {
            var parent = new GameObject("Shield test enemy"); parent.SetActive(false); created.Add(parent);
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

        private UnitHealth Patrol(float x) => Enemy("Enemies/PatrolEnemy", new Vector2(x, 121.01f));
        private int Explode() => ShieldBurst.Execute(player, PlayerCenter, 1f, Burst,
            new List<Collider2D>(16), new List<RaycastHit2D>(16), null);
        private static Rigidbody2D Body(UnitHealth unit) => unit.GetComponent<Rigidbody2D>();

        private static IEnumerator UntilDead(UnitHealth unit, float seconds = 2f)
        {
            float until = Time.time + seconds;
            while (unit.IsAlive && Time.time < until) yield return Step;
        }

        [UnityTest] public IEnumerator PressingAgainDamagesAndPushesNearbyEnemiesOutward()
        {
            var right = Patrol(1.5f);
            var left = Patrol(-1.5f);
            yield return null; yield return Step;
            yield return Press();
            yield return Press();
            yield return null;
            Assert.That(right.CurrentHealth, Is.EqualTo(40));
            Assert.That(left.CurrentHealth, Is.EqualTo(40));
            Assert.That(Body(right).linearVelocity.x, Is.GreaterThan(1f));
            Assert.That(Body(left).linearVelocity.x, Is.LessThan(-1f));
        }

        [UnityTest] public IEnumerator BurstSkipsOutOfRadiusAndBehindWalls()
        {
            var far = Patrol(3.5f);
            var hidden = Patrol(-1.8f);
            Wall(-1f, 122f, 3f, .2f);
            yield return null; yield return Step;
            Assert.That(Explode(), Is.Zero);
            Assert.That(far.CurrentHealth, Is.EqualTo(50));
            Assert.That(hidden.CurrentHealth, Is.EqualTo(50));
        }

        // 12-08: a wall or a ceiling only ends the flight; it no longer kills (another monster still does).
        [UnityTest] public IEnumerator LaunchedIntoAWallOrACeilingStopsAndLives()
        {
            var right = Patrol(1.2f);
            var left = Patrol(-1.2f);
            Wall(3.2f);
            Wall(-2.6f, 122.1f, .2f, 3f);   // a ceiling over the left one's way, short of the player
            yield return null; yield return Step;
            Assert.That(Explode(), Is.EqualTo(2));
            var rightFlight = right.GetComponent<ILaunchable>();
            var leftFlight = left.GetComponent<ILaunchable>();
            float until = Time.time + 2f;
            while ((rightFlight.IsLaunched || leftFlight.IsLaunched) && Time.time < until) yield return Step;
            Assert.That(rightFlight.IsLaunched || leftFlight.IsLaunched, Is.False, "the wall and the ceiling ended both flights");
            Assert.That(right.IsAlive, Is.True, "a wall no longer kills");
            Assert.That(left.IsAlive, Is.True, "a ceiling no longer kills");
            Assert.That(right.GetComponent<Collider2D>().bounds.max.x, Is.LessThan(3.05f), "stopped at the wall");
        }

        [UnityTest] public IEnumerator LaunchedIntoAnotherOnlyTheFlyerDies()
        {
            var flyer = Patrol(1.2f);
            var other = Patrol(3.5f);
            yield return null; yield return Step;
            Explode();
            yield return UntilDead(flyer);
            Assert.That(flyer.IsAlive, Is.False);
            Assert.That(other.CurrentHealth, Is.EqualTo(50));
        }

        [UnityTest] public IEnumerator ShieldSoldierFrontBlocksTheBurst()
        {
            var soldier = Enemy("Enemies/ShieldSoldier", new Vector2(10f, 121.31f), true);
            yield return null;
            float facing = soldier.GetComponent<EnemyCombat2D>().Facing;
            soldier.Owner.Fsm.Stop();
            // In front: the player stands on the side the shield faces.
            Body(soldier).position = new Vector2(-facing * 1.5f, 121.31f);
            soldier.transform.position = Body(soldier).position;
            Physics2D.SyncTransforms();
            Explode();
            Assert.That(soldier.CurrentHealth, Is.EqualTo(75), "the front shield takes the burst");
            Assert.That(soldier.GetComponent<ILaunchable>().IsLaunched, Is.False);
            Body(soldier).position = new Vector2(facing * 1.5f, 121.31f);
            soldier.transform.position = Body(soldier).position;
            Physics2D.SyncTransforms();
            Explode();
            Assert.That(soldier.CurrentHealth, Is.EqualTo(65));
            Assert.That(soldier.GetComponent<ILaunchable>().IsLaunched, Is.True);
        }

        // The rush covers about 0.37 per physics step, so the start distance decides how deep the first contact is.
        private static float[] RushDistances() =>
            System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, 17), i => 4.8f + i * .025f));

        [UnityTest] public IEnumerator RushingShieldSoldierBurstLeavesBothUnhurt([ValueSource(nameof(RushDistances))] float distance)
        {
            var soldier = Enemy("Enemies/ShieldSoldier", new Vector2(distance, 121.31f), true);
            yield return Press();
            float until = Time.time + 1.8f;
            while (player.Shield.BurstVersion == 0 && Time.time < until) yield return null;
            Assert.That(player.Shield.BurstVersion, Is.EqualTo(1u), "the rush reaches the raised shield");
            yield return new WaitForSeconds(.4f);
            Assert.That(health.CurrentHealth, Is.EqualTo(health.MaxHealth));
            Assert.That(soldier.CurrentHealth, Is.EqualTo(75));
        }

        [UnityTest] public IEnumerator BossAndTurretAreDamagedButNotLaunched()
        {
            var boss = Enemy("Bosses/TestBoss", new Vector2(2f, 121.72f));
            var turret = Enemy("Enemies/SurveillanceTurret", new Vector2(-1.5f, 121.12f));
            yield return null; yield return Step;
            Vector2 bossAt = Body(boss).position, turretAt = Body(turret).position;
            Explode();
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(boss.CurrentHealth, Is.EqualTo(boss.MaxHealth - 10));
            Assert.That(turret.CurrentHealth, Is.EqualTo(turret.MaxHealth - 10));
            Assert.That(Mathf.Abs(Body(boss).position.x - bossAt.x), Is.LessThan(.05f));
            Assert.That(Mathf.Abs(Body(turret).position.x - turretAt.x), Is.LessThan(.05f));
        }

        [UnityTest] public IEnumerator ShieldPresentationFollowsTheShield()
        {
            yield return Press();
            Assert.That(player.ShieldPresentation.Active, Is.True);
            Assert.That(player.ShieldPresentation.Remaining01, Is.GreaterThan(.9f));
            yield return Press();
            yield return Step; yield return null;
            Assert.That(player.ShieldPresentation.Active, Is.False);
            Assert.That(player.ShieldPresentation.BurstVersion, Is.EqualTo(1u));
            Assert.That(Vector2.Distance(player.ShieldPresentation.BurstCenter, PlayerCenter), Is.LessThan(.5f));
            Assert.That(player.ShieldPresentation.BurstRadius, Is.EqualTo(Burst.BurstRadius));
        }

        // The shield control is disconnected for now (2026-11-30). When it is wired again, expect True here.
        [UnityTest] public IEnumerator RightClickIsDisconnectedForNow()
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
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
                InputSystem.Update();
                PlayerCommand command = reader.Sample();
                Assert.That(command.ShieldPressed, Is.False);
                Assert.That(command.AttackPressed, Is.False);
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
