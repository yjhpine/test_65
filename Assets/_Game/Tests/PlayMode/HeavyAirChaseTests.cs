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
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // 2026-12-06 강타 공중전 기획서: for a second after a strong strike, Shift chases the struck enemy without aiming at
    // it, beside it on the side it flies toward (above or below with up or down held).
    public sealed class HeavyAirChaseTests
    {
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private Driver input;
        private Camera camera;
        private float timeScale, fixedStep;
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();
        // Nothing within the aim assist (3.5) of it: an aim at empty air.
        private static readonly Vector2 EmptyAir = new Vector2(-7f, 157f);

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
            Block(new Vector2(0f, 150f), new Vector2(60f, 1f));
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0, 151.32f, 0), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Chase camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.aspect = 2f; camera.transform.position = new Vector3(4f, 152f, -10f); camera.enabled = false;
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

        private GameObject Block(Vector2 position, Vector2 size)
        {
            var go = new GameObject("Chase terrain"); created.Add(go);
            go.transform.position = position;
            go.AddComponent<BoxCollider2D>().size = size;
            Physics2D.SyncTransforms();
            return go;
        }

        private UnitHealth Patrol(float x, bool pushable = true)
        {
            var parent = new GameObject("Chase enemy"); parent.SetActive(false); created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector3(x, 151.01f, 0f), Quaternion.identity, parent.transform);
            var unit = instance.GetComponent<Unit>();
            var definition = Object.Instantiate(unit.Definition); created.Add(definition);
            var so = new SerializedObject(definition);
            so.FindProperty("fsm").objectReferenceValue = null;
            so.FindProperty("allowForcedMovement").boolValue = pushable;
            so.ApplyModifiedPropertiesWithoutUndo();
            var link = new SerializedObject(unit);
            link.FindProperty("definition").objectReferenceValue = definition;
            link.ApplyModifiedPropertiesWithoutUndo();
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return instance.GetComponent<UnitHealth>();
        }

        private static Bounds BodyOf(UnitHealth unit) => unit.GetComponent<Collider2D>().bounds;
        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;
        private void AimAt(Vector2 world)
        {
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(world);
        }

        // A full charge aimed from her, then the enemies (spawned after the charge so only the strike reaches them),
        // then the release; returns once the first of them is struck (in the hit stop).
        private IEnumerator Strike(Vector2 aimFromPlayer, params UnitHealth[] enemies)
        {
            AimAt(PlayerCenter + aimFromPlayer);
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(.5f);
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            int before = enemies[0].CurrentHealth;
            float until = Time.realtimeSinceStartup + 1f;
            while (enemies[0].CurrentHealth == before && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(enemies[0].CurrentHealth, Is.LessThan(before), "struck");
        }

        private IEnumerator UntilGlitched(uint before, float seconds = .6f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (player.Glitch.SuccessVersion == before && Time.realtimeSinceStartup < until) yield return null;
        }

        private IEnumerator Shift(Vector2 aimWorld, float moveY = 0f)
        {
            AimAt(aimWorld);
            input.Command.Move = new Vector2(0f, moveY);
            input.Command.GlitchPressed = true;
            yield return null;
        }

        [UnityTest] public IEnumerator ShiftAfterAStrongHitChasesWithoutAiming()
        {
            var enemy = Patrol(1.5f);
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "chased with the cursor on empty air");
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(enemy));
            Bounds body = BodyOf(enemy);
            Assert.That(PlayerCenter.x, Is.GreaterThan(body.max.x), "ahead of it: it flies right");
            Assert.That(player.Facing, Is.EqualTo(-1f), "facing it");
        }

        [UnityTest] public IEnumerator TheCursorOnTheBodyPicksTheFace()
        {
            var enemy = Patrol(1.5f);
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift((Vector2)BodyOf(enemy).center + new Vector2(-.4f, 0f));
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(PlayerCenter.x, Is.LessThan(BodyOf(enemy).min.x), "the face the cursor is on, behind its flight");
            Assert.That(player.Facing, Is.EqualTo(1f));
        }

        [UnityTest] public IEnumerator UpOrDownWithShiftPicksAboveOrBelow([Values(1f, -1f)] float vertical)
        {
            var enemy = Patrol(1.5f);
            // Sent up steeply (60°) so there is room under it too.
            yield return Strike(new Vector2(1f, 3f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.35f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir, vertical);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Bounds body = BodyOf(enemy), her = player.GetComponent<CapsuleCollider2D>().bounds;
            if (vertical > 0f) Assert.That(her.min.y, Is.GreaterThan(body.max.y - .1f), "above it");
            else Assert.That(her.max.y, Is.LessThan(body.min.y + .1f), "below it");
        }

        // Struck off the floor: a Shift pressed in the hit stop waits until it is up min(0.358, half its rise) off the
        // floor; without that she would arrive as the strike's 0.06 s ends, 0.3 up.
        [UnityTest] public IEnumerator AShiftDuringTheHitStopWaitsForLiftOff()
        {
            var enemy = Patrol(1.5f);
            float floorY = BodyOf(enemy).min.y;
            yield return Strike(new Vector2(4f, 0f), enemy);
            Assert.That(Time.timeScale, Is.Zero, "in the hit stop");
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            float rise = 0f;
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Glitch.SuccessVersion == before && Time.realtimeSinceStartup < until)
            {
                rise = BodyOf(enemy).min.y - floorY;
                yield return null;
            }
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "the kept Shift ran");
            Assert.That(rise, Is.GreaterThanOrEqualTo(.34f), "it waited until the enemy was off the floor");
        }

        // Up held: above it even when there is no room there (12-06 spec audit: an explicit side never falls back).
        [UnityTest, Category("SpecAudit2")] public IEnumerator NoRoomKeepsHerInPlace()
        {
            var enemy = Patrol(1.5f);
            // Sent up steeply under a slab: clear of its flight (its top peaks at 155.72), not of her on top of it (from
            // about 0.37 s into the flight).
            Block(new Vector2(4.5f, 156.1f), new Vector2(5f, .5f));
            yield return Strike(new Vector2(1f, 3f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.45f);
            uint before = player.Glitch.SuccessVersion;
            Vector2 at = player.Motor.Position;
            yield return Shift(EmptyAir, 1f);
            yield return null;
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.NoSpace), "the chase aimed above it");
            yield return new WaitForSeconds(.3f);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before));
            Assert.That(Vector2.Distance(player.Motor.Position, at), Is.LessThan(.2f), "stayed where she was");
        }

        [UnityTest] public IEnumerator ChasingEndsTheStrongRecovery()
        {
            var enemy = Patrol(1.5f);
            yield return Strike(new Vector2(4f, 0f), enemy);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(player.Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready), "free to swing at once");
        }

        // Review focus: several struck, one chased — the one nearest her.
        [UnityTest] public IEnumerator OnlyTheNearestStruckEnemyIsPursued()
        {
            var near = Patrol(1.5f);
            var far = Patrol(3.5f);
            yield return Strike(new Vector2(4f, 0f), near, far);
            Assert.That(far.CurrentHealth, Is.LessThan(far.MaxHealth), "both struck");
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(near));
        }

        // Final audit: one that the strike does not move, nearer, does not take the chase from one flying its parabola.
        [UnityTest, Category("SpecAudit3")] public IEnumerator AFlyingStruckEnemyWinsTheChaseOverANearerUnmovedOne()
        {
            var unmoved = Patrol(1.5f, pushable: false);
            var flying = Patrol(3.5f);
            yield return Strike(new Vector2(4f, 0f), unmoved, flying);
            Assert.That(flying.CurrentHealth, Is.LessThan(flying.MaxHealth), "both struck");
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(flying));
        }

        // Review focus: the chased enemy dies against a wall before the kept Shift runs; nothing runs.
        [UnityTest] public IEnumerator APursuitWhoseTargetDiesIsDropped()
        {
            var enemy = Patrol(1.5f);
            yield return Strike(new Vector2(4f, 0f), enemy);
            // 12-08: a wall no longer kills a launch; it dies in flight from a blow instead.
            Assert.That(enemy.GetComponent<ILaunchable>().IsLaunched, Is.True);
            enemy.ApplyDamage(enemy.CurrentHealth);
            uint before = player.Glitch.SuccessVersion;
            Vector2 at = player.Motor.Position;
            yield return Shift(EmptyAir);
            yield return new WaitForSecondsRealtime(.3f);
            yield return new WaitForSeconds(.3f);
            Assert.That(enemy.IsAlive, Is.False, "killed in flight");
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before), "the chase was dropped");
            Assert.That(Mathf.Abs(player.Motor.Position.x - at.x), Is.LessThan(1f));
        }

        // Review focus: a wall face of her floor's colour under the cursor; the chase still wins.
        [UnityTest] public IEnumerator PursuitWinsOverTerrainUnderTheCursor()
        {
            var enemy = Patrol(1.5f);
            Block(new Vector2(-6f, 153f), new Vector2(1f, 6f));
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(new Vector2(-5.3f, 152f));
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(enemy));
            Assert.That(player.ClingPresentation.Clinging, Is.False, "not onto the wall");
            Assert.That(PlayerCenter.x, Is.GreaterThan(0f));
        }

        [UnityTest] public IEnumerator PursuitEndsAfterOneSecond()
        {
            var enemy = Patrol(1.5f);
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(1.1f);
            Assert.That(enemy.IsAlive, Is.True);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return new WaitForSeconds(.3f);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before), "an aim at empty air does nothing again");
        }

        // ---- Task 6: riding the flight (2026-12-06 강타 공중전): beside or on top of a parabola she takes on its velocity
        // and gravity once, then both bodies fly on their own; below it she just falls.

        private Vector2 Gap(UnitHealth enemy) => PlayerCenter - (Vector2)BodyOf(enemy).center;

        // A level strike, then a chase Shift with the cursor on empty air (up/down held when given); returns arrived.
        private IEnumerator ChaseAfterLevelStrike(UnitHealth enemy, float vertical = 0f, Vector2? aim = null)
        {
            yield return Strike(aim ?? new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir, vertical);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "arrived");
            input.Command.Move = Vector2.zero;
        }

        private IEnumerator AssertGapHolds(UnitHealth enemy, int steps, string message)
        {
            Vector2 start = Gap(enemy);
            for (int i = 0; i < steps; i++)
            {
                yield return Step;
                Assert.That(Vector2.Distance(Gap(enemy), start), Is.LessThan(.05f), message + " at step " + i);
            }
        }

        [UnityTest] public IEnumerator ArrivingBesideAnArcRidesItsFlight()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True);
            Assert.That(player.Motor.IsGrounded, Is.False);
            yield return AssertGapHolds(enemy, 15, "the two fly together");
        }

        [UnityTest] public IEnumerator ArrivingOnTopAlsoRides()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy, 1f);
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True);
            Assert.That(Gap(enemy).y, Is.GreaterThan(.9f), "on top");
            yield return AssertGapHolds(enemy, 15, "riding on top");
        }

        [UnityTest] public IEnumerator ArrivingBelowDoesNotRide()
        {
            var enemy = Patrol(1.5f);
            // Sent up steeply so there is room under it.
            yield return Strike(new Vector2(1f, 3f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.35f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir, -1f);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            input.Command.Move = Vector2.zero;
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.False);
        }

        // 12-06 (user: 공중에서 대상 글리치 후 따라갈 때 이동 막자): on the ride the stick does not move her either way.
        [UnityTest] public IEnumerator InputDoesNotMoveHerOnTheRide([Values(1f, -1f)] float stick)
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True, "riding");
            Vector2 start = Gap(enemy);
            input.Command.Move = new Vector2(stick, 0f);
            for (int i = 0; i < 15; i++) yield return Step;
            input.Command.Move = Vector2.zero;
            Assert.That(player.Motor.IsCarried, Is.True, "still riding");
            Assert.That(Vector2.Distance(Gap(enemy), start), Is.LessThan(.05f), "the same gap");
        }

        // No 0.05 s hold and no push back for an air swing while riding; after the swing's stop the gap is the same.
        [UnityTest] public IEnumerator AnAirSwingMidRideDoesNotStopHer()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return Step;
            Vector2 start = Gap(enemy);
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Combat.Attack != PlayerAttack.Air && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Air), "an air swing");
            yield return Step; yield return Step; yield return Step;
            Assert.That(Mathf.Abs(player.Velocity.y), Is.GreaterThan(.5f), "not held still");
            until = Time.realtimeSinceStartup + 1f;
            while (player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(player.Motor.IsCarried, Is.True, "still riding");
            Assert.That(Vector2.Distance(Gap(enemy), start), Is.LessThan(.05f), "the same gap");
        }

        [UnityTest] public IEnumerator LandingEndsTheRide()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True);
            float until = Time.time + 2f;
            while (!player.Motor.IsGrounded && Time.time < until) yield return Step;
            yield return Step;
            Assert.That(player.Motor.IsGrounded, Is.True);
            Assert.That(player.Motor.IsCarried, Is.False);
        }

        // Review focus: a pause mid-ride stops both; after it they fly on along the same arcs.
        [UnityTest] public IEnumerator PausingMidCarryResumesTheSameArcs()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return Step; yield return Step;
            Vector2 start = Gap(enemy);
            var manager = GameManager.Instance;
            Assert.That(manager.TryPause(), Is.True);
            yield return new WaitForSecondsRealtime(.3f);
            manager.Resume();
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True);
            Assert.That(Vector2.Distance(Gap(enemy), start), Is.LessThan(.05f));
        }

        // ---- Final review (12-06): the cursor on the chased enemy itself is still the chase (only another enemy's arrival
        // zone takes the Shift away from it), and the ride ends with its partner's flight and with a control lock.

        [UnityTest] public IEnumerator AimingAtTheChasedBodyIsStillTheChase()
        {
            var enemy = Patrol(1.5f);
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            Assert.That(player.Combat.IsAttacking, Is.True, "still in the strike's follow-through");
            uint before = player.Glitch.SuccessVersion;
            yield return Shift((Vector2)BodyOf(enemy).center + new Vector2(-.4f, 0f));
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(PlayerCenter.x, Is.LessThan(BodyOf(enemy).min.x), "the face the cursor is on");
            Assert.That(player.Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready), "the follow-through skipped");
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True, "riding beside it");
        }

        // Its flight crushed against a ceiling: from the next step she falls on her own gravity, not the enemy's.
        [UnityTest] public IEnumerator TheRideEndsWithItsPartnersFlight()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True);
            Bounds body = BodyOf(enemy);
            Assert.That(PlayerCenter.x - body.center.x, Is.GreaterThan(.8f), "beside it, ahead of its flight");
            // A ceiling just over its head, short of her.
            Block(new Vector2(body.center.x - .075f, body.max.y + .2f), new Vector2(.85f, .2f));
            var flight = enemy.GetComponent<ILaunchable>();
            float until = Time.time + .5f;
            while (flight.IsLaunched && Time.time < until) yield return Step;
            Assert.That(flight.IsLaunched, Is.False, "its flight ended on the ceiling");
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.False, "the ride is over");
            float speed = player.Velocity.y;
            yield return Step;
            Assert.That(speed - player.Velocity.y, Is.GreaterThan(1f), "her own gravity, not the enemy's 0.24 a step");
        }

        [UnityTest] public IEnumerator AControlLockEndsTheRide()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True);
            var hold = player.AcquireControlLock();
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.False);
            hold.Dispose();
        }

        // ---- Spec audit (12-06): a Shift pressed with the release, or in the strike's windup before it lands, waits for
        // the strike (struck: the chase; missed: the cursor's target, after the strike); in the hit stop the chase goes the
        // moment the stop ends, without waiting out the strike's active frames.

        [UnityTest] public IEnumerator AShiftWithTheReleaseIsTheChase([Values(0, 2)] int framesAfterRelease)
        {
            AimAt(PlayerCenter + new Vector2(4f, 0f));
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(.5f);
            var enemy = Patrol(1.5f);
            yield return null; yield return Step;
            int health = enemy.CurrentHealth;
            uint before = player.Glitch.SuccessVersion;
            input.Command.AttackHeld = false;
            for (int i = 0; i < framesAfterRelease; i++) yield return null;
            Assert.That(enemy.CurrentHealth, Is.EqualTo(health), "pressed before the strike lands");
            // The cursor goes on empty air behind her: the strike keeps its last aim ahead.
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before, 1f);
            Assert.That(enemy.CurrentHealth, Is.LessThan(health), "struck");
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "the Shift ran");
            Assert.That(PlayerCenter.x, Is.GreaterThan(BodyOf(enemy).max.x), "ahead of its flight: the chase");
            Assert.That(player.Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready), "the follow-through skipped");
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.True, "riding beside it");
        }

        // Missed: the Shift still waits for the strike, then goes where the cursor was (here another enemy).
        [UnityTest] public IEnumerator AShiftWithAMissedReleaseGoesToTheCursorAfterTheStrike()
        {
            var other = Patrol(9f);
            AimAt(PlayerCenter + new Vector2(4f, 0f));
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(.5f);
            uint before = player.Glitch.SuccessVersion;
            input.Command.AttackHeld = false;
            yield return Shift(BodyOf(other).center);
            bool struckFirst = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Glitch.SuccessVersion == before && Time.realtimeSinceStartup < until)
            {
                struckFirst |= player.Combat.Attack == PlayerAttack.Strong && player.Combat.Phase != PlayerAttackPhase.Windup &&
                    player.Combat.IsAttacking;
                yield return null;
            }
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "the Shift ran");
            Assert.That(struckFirst, Is.True, "after the strike swung, not instead of it");
            Assert.That(Mathf.Abs(PlayerCenter.x - BodyOf(other).center.x), Is.LessThan(1.6f), "beside the enemy under the cursor");
            Assert.That(player.Motor.IsCarried, Is.False);
        }

        // From the air (no lift-off wait): the first physics step after the stop.
        [UnityTest] public IEnumerator AShiftInTheHitStopChasesTheMomentTheStopEnds()
        {
            var enemy = Patrol(1.5f);
            yield return StrongFromBeside(enemy);
            Assert.That(player.Feedback.IsHitStopped, Is.True, "in the hit stop");
            Assert.That(player.Motor.IsGrounded, Is.False);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Feedback.IsHitStopped && Time.realtimeSinceStartup < until) yield return null;
            int steps = 0;
            while (player.Glitch.SuccessVersion == before && steps < 10) { yield return Step; steps++; }
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "chased");
            Assert.That(steps, Is.LessThanOrEqualTo(1), "on the first step after the stop, not after the strike's active frames");
        }

        // ---- Spec audit 2 (12-06, lab.js): the cursor counts only once moved (more than 12 px at a 660 px screen) since
        // the hit; a tap pressed over an enemy keeps the slam; the air charge holds only the enemy she has just come to or
        // rides with; the forward return needs that ride and its parabola. (What the chase does with no room ahead, and
        // which struck enemies it follows, the final audit below settles.)

        [UnityTest, Category("SpecAudit2")] public IEnumerator TheCursorLeftWhereItWasAtTheHitStillGoesAhead()
        {
            var enemy = Patrol(1.5f);
            // Aimed low (a 35° launch): its flight passes just under the cursor.
            yield return Strike(new Vector2(3.6f, .8f), enemy);
            Vector2 cursor = camera.ScreenToWorldPoint(input.Command.AimScreenPosition);
            yield return new WaitForSecondsRealtime(.25f);
            Time.timeScale = .2f;
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until &&
                !(player.Glitch.InArrivalZone(enemy, cursor) && BodyOf(enemy).center.x > cursor.x + .15f)) yield return null;
            Assert.That(player.Glitch.InArrivalZone(enemy, cursor), Is.True, "the cursor, not moved since the hit, is on its back");
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(cursor);
            yield return UntilGlitched(before, 2f);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(PlayerCenter.x, Is.GreaterThan(BodyOf(enemy).max.x), "ahead of its flight, not the face under the cursor");
        }

        // ---- Final audit (12-06, lab.js 73-76/115/149, core/targeting.js 82-95): any struck enemy is chased for the second
        // until its parabola lands; with no room ahead (or no parabola) she takes its first free side, never the terrain;
        // up or down held beats a cursor moved onto its face; a Shift kept for the strike is never a new aim.

        [UnityTest, Category("SpecAudit3")] public IEnumerator AStruckEnemyThatDoesNotFlyIsChasedOnItsNearSide()
        {
            var enemy = Patrol(1.5f, pushable: false);
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "chased with the cursor on empty air");
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(enemy));
            Assert.That(PlayerCenter.x, Is.LessThan(BodyOf(enemy).min.x), "its near side");
        }

        [UnityTest, Category("SpecAudit3")] public IEnumerator AChaseEndsWhenItsArcLands()
        {
            var enemy = Patrol(1.5f);
            // A ledge ahead catches it on its way down (its bottom clears the ledge's near edge by 0.66).
            Block(new Vector2(10f, 151.1f), new Vector2(3f, 1f));
            yield return Strike(new Vector2(4f, 0f), enemy);
            var flight = enemy.GetComponent<ILaunchable>();
            float until = Time.realtimeSinceStartup + 2f;
            while (flight.IsLaunched && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(flight.IsLaunched, Is.False, "landed on the ledge");
            Assert.That(enemy.IsAlive, Is.True);
            yield return new WaitForSeconds(.05f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return new WaitForSeconds(.2f);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before), "no chase once it has landed");
        }

        [UnityTest, Category("SpecAudit3")] public IEnumerator NoRoomAheadTriesItsOtherSides()
        {
            var enemy = Patrol(1.5f);
            Block(new Vector2(-6f, 153f), new Vector2(1f, 6f));
            // A slab over its path ahead: clear of its flight (its top peaks at 153.36), not of her taller body beside it
            // near the peak (about 0.45 to 0.6 s into the flight); her near side behind it stays clear of the slab.
            Block(new Vector2(8.5f, 153.75f), new Vector2(4f, .5f));
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.45f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(new Vector2(-5.3f, 152f));
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1), "a Shift ran");
            Assert.That(player.ClingPresentation.Clinging, Is.False, "not onto the wall under the cursor");
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(enemy));
            Assert.That(PlayerCenter.x, Is.LessThan(BodyOf(enemy).min.x), "its near side");
        }

        [UnityTest, Category("SpecAudit3")] public IEnumerator UpOrDownBeatsAMovedCursorOnItsFace()
        {
            var enemy = Patrol(1.5f);
            yield return Strike(new Vector2(4f, 0f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.1f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift((Vector2)BodyOf(enemy).center + new Vector2(-.4f, 0f), 1f);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Bounds body = BodyOf(enemy), her = player.GetComponent<CapsuleCollider2D>().bounds;
            Assert.That(her.min.y, Is.GreaterThan(body.max.y - .1f), "on top of it, not on the face under the cursor");
        }

        // The press cursor aimed the strike; moving the mouse in the windup is not a new aim (lab.js lets go and strikes
        // at one instant).
        [UnityTest, Category("SpecAudit3")] public IEnumerator AShiftKeptForTheStrikeIsNotReaimedByTheWindup()
        {
            // Its back face: a little down from her middle, still a level strike.
            Vector2 face = new Vector2(1.1f, 151.01f);
            AimAt(face);
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(.5f);
            var enemy = Patrol(1.5f);
            yield return null; yield return Step;
            int health = enemy.CurrentHealth;
            uint before = player.Glitch.SuccessVersion;
            input.Command.AttackHeld = false;
            yield return Shift(face);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(health), "pressed before the strike lands");
            AimAt(EmptyAir);
            yield return UntilGlitched(before, 1f);
            Assert.That(enemy.CurrentHealth, Is.LessThan(health), "struck");
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(before + 1));
            Assert.That(PlayerCenter.x, Is.GreaterThan(BodyOf(enemy).max.x), "ahead of its flight");
        }

        // Pressed right over it, let go once it has moved out from under her: still the slam while it is below her and
        // within the blade's width.
        [UnityTest, Category("SpecAudit2")] public IEnumerator ATapPressedOverAnEnemyStillSlamsIt()
        {
            var enemy = Patrol(1.5f);
            Vector2 offset = PlayerCenter - player.Motor.Position;
            player.Motor.Teleport((Vector2)BodyOf(enemy).center + new Vector2(0f, 1.25f) - offset);
            yield return Step;
            Assert.That(player.Motor.IsGrounded, Is.False);
            uint version = player.AttackPresentation.Version;
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            enemy.transform.position += new Vector3(1.4f, 0f, 0f);
            Physics2D.SyncTransforms();
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (player.AttackPresentation.Version == version && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(player.AttackPresentation.Version, Is.Not.EqualTo(version), "a swing");
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
        }

        // Struck from beside, then charged again at once without coming to it again: it flies on.
        [UnityTest, Category("SpecAudit2")] public IEnumerator ASecondChargeDoesNotHoldTheEnemyAgain()
        {
            var enemy = Patrol(1.5f);
            yield return StrongFromBeside(enemy);
            yield return HoldAttack(.4f);
            Assert.That(player.ChargePresentation.Ready, Is.True);
            Assert.That(player.Motor.IsGrounded, Is.False);
            Vector2 at = BodyOf(enemy).center;
            for (int i = 0; i < 5; i++) yield return Step;
            Assert.That(Vector2.Distance(BodyOf(enemy).center, at), Is.GreaterThan(.2f), "it flies on");
        }

        // Its parabola taken over by a straight push: the cursor kept, the strike uses her aim (35° at least), not the return.
        [UnityTest, Category("SpecAudit2")] public IEnumerator AnEnemyOffItsParabolaIsNotSentStraightBack()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return HoldAttack(.35f);
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.Launch(new Vector2(-.5f, 0f), 1f, null), Is.True);
            int health = enemy.CurrentHealth;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (enemy.CurrentHealth == health && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(enemy.CurrentHealth, Is.LessThan(health), "struck");
            Assert.That(Mathf.Abs(flight.LaunchVelocity.x), Is.EqualTo(Strong.ArcSpeed * Mathf.Cos(35f * Mathf.Deg2Rad)).Within(.05f));
        }

        // ---- Task 7: the air charge (2026-12-06 강타 공중전): a ready charge in the air holds her height until the strike
        // is over, and the enemy she rode with when it is within the strike; from beside it with the cursor left where it
        // was, the strike sends it straight ahead (6.105 across, rising at most 1.516 under the view's top margin).

        private static float ReturnSpeed => 290f / 47.5f;
        private static StrongStrikeTuning Strong =>
            AssetDatabase.LoadAssetAtPath<StrongStrikeTuning>("Assets/_Game/Data/StrongStrikeTuning.asset");
        private static float ArcGravity => Strong.ArcGravity;

        private IEnumerator HoldAttack(float seconds)
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            yield return new WaitForSeconds(seconds);
        }

        private IEnumerator LetGo()
        {
            input.Command.AttackHeld = false;
            yield return null; yield return Step; yield return null;
        }

        private IEnumerator HighInTheAir(float y = 190f)
        {
            player.Motor.Teleport(new Vector2(0f, y));
            yield return Step;
            Assert.That(player.Motor.IsGrounded, Is.False);
        }

        [UnityTest] public IEnumerator AReadyChargeInTheAirHoldsHer()
        {
            yield return HighInTheAir();
            yield return HoldAttack(.35f);
            Assert.That(player.ChargePresentation.Ready, Is.True);
            float y = player.Motor.Position.y;
            yield return new WaitForSeconds(.3f);
            Assert.That(player.Motor.Position.y, Is.EqualTo(y).Within(.01f), "held while the button is held");
            Assert.That(player.Velocity.magnitude, Is.LessThan(.01f));
        }

        [UnityTest] public IEnumerator TheChasedEnemyInReachHoldsToo()
        {
            var near = Patrol(1.5f);
            var far = Patrol(3.5f);
            yield return Strike(new Vector2(4f, 0f), near, far);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.05f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(near));
            yield return HoldAttack(.35f);
            Assert.That(player.ChargePresentation.Ready, Is.True);
            Vector2 at = BodyOf(near).center, farAt = BodyOf(far).center;
            for (int i = 0; i < 8; i++) yield return Step;
            Assert.That(Vector2.Distance(BodyOf(near).center, at), Is.LessThan(.01f), "the one she came to is held with her");
            Assert.That(near.GetComponent<ILaunchable>().IsLaunched, Is.True, "still in flight, only held");
            Assert.That(Vector2.Distance(BodyOf(far).center, farAt), Is.GreaterThan(.5f), "the other flies on");
        }

        // Out of the strike's reach (behind her, past the lock-on's 4) the one she came to is not held.
        [UnityTest] public IEnumerator AChasedEnemyOutOfReachFliesOn()
        {
            var enemy = Patrol(1.5f);
            // Sent up steeply (60°, 1.7 s in the air) so there is time to get away from it first.
            yield return Strike(new Vector2(1f, 3f), enemy);
            yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSeconds(.05f);
            uint before = player.Glitch.SuccessVersion;
            yield return Shift(EmptyAir);
            yield return UntilGlitched(before);
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(enemy));
            // Riding, the stick does not move her (12-06): put her away from it, high enough to charge before landing.
            Bounds body = BodyOf(enemy);
            player.Motor.Teleport(new Vector2(body.center.x + 5f, body.center.y + 10f));
            yield return Step;
            Assert.That(player.Motor.IsCarried, Is.False);
            Assert.That(Gap(enemy).x, Is.GreaterThan(4.5f), "away from it");
            AimAt(PlayerCenter + new Vector2(4f, 0f));
            yield return HoldAttack(.35f);
            Assert.That(player.ChargePresentation.Ready, Is.True);
            Assert.That(player.Facing, Is.EqualTo(1f), "her back to it");
            Vector2 at = BodyOf(enemy).center;
            for (int i = 0; i < 5; i++) yield return Step;
            Assert.That(Vector2.Distance(BodyOf(enemy).center, at), Is.GreaterThan(.2f), "it flies on");
        }

        [UnityTest] public IEnumerator AMissLetsTheHeldEnemyFlyOn()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return HoldAttack(.35f);
            var flight = enemy.GetComponent<ILaunchable>();
            Vector2 held = flight.LaunchVelocity, at = BodyOf(enemy).center;
            yield return Step; yield return Step;
            Assert.That(Vector2.Distance(BodyOf(enemy).center, at), Is.LessThan(.01f), "held");
            // The strike cannot hurt it: a miss.
            enemy.SetInvulnerable(true);
            int health = enemy.CurrentHealth;
            yield return LetGo();
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Combat.Attack == PlayerAttack.Strong && player.Combat.Phase == PlayerAttackPhase.Windup &&
                Time.realtimeSinceStartup < until) yield return null;
            yield return Step; yield return Step;
            Assert.That(enemy.CurrentHealth, Is.EqualTo(health), "missed");
            Assert.That(flight.IsLaunched, Is.True);
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(held.x).Within(1e-3f), "its own flight again");
            Assert.That(Vector2.Distance(BodyOf(enemy).center, at), Is.GreaterThan(.05f), "on its way");
        }

        private IEnumerator StrongFromBeside(UnitHealth enemy, Vector2? reaim = null)
        {
            yield return ChaseAfterLevelStrike(enemy);
            yield return HoldAttack(.35f);
            if (reaim.HasValue) { AimAt(PlayerCenter + reaim.Value); yield return null; yield return null; }
            int health = enemy.CurrentHealth;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (enemy.CurrentHealth == health && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(enemy.CurrentHealth, Is.LessThan(health), "struck again");
        }

        [UnityTest] public IEnumerator KeepingTheCursorReturnsItStraightAhead()
        {
            var enemy = Patrol(1.5f);
            yield return StrongFromBeside(enemy);
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(player.Facing, Is.EqualTo(-1f), "beside it ahead of its flight, facing back at it");
            Assert.That(flight.LaunchGravity, Is.EqualTo(ArcGravity).Within(1e-3f));
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(-ReturnSpeed).Within(.01f), "straight ahead of her");
            Assert.That(flight.LaunchVelocity.y, Is.EqualTo(Mathf.Sqrt(2f * ArcGravity * 72f / 47.5f)).Within(.3f), "rising 1.516");
        }

        [UnityTest] public IEnumerator TheReturnRisesLessNearTheTopOfTheView()
        {
            var enemy = Patrol(1.5f);
            yield return ChaseAfterLevelStrike(enemy);
            yield return HoldAttack(.35f);
            // The view's top comes down to 0.5 + its 1.01 margin above the held enemy; the cursor stays put on screen.
            Vector3 cameraAt = camera.transform.position;
            camera.transform.position = new Vector3(cameraAt.x, BodyOf(enemy).center.y + .5f + 48f / 47.5f - camera.orthographicSize, cameraAt.z);
            int health = enemy.CurrentHealth;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (enemy.CurrentHealth == health && Time.realtimeSinceStartup < until) yield return null;
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(-ReturnSpeed).Within(.01f));
            Assert.That(flight.LaunchVelocity.y, Is.EqualTo(Mathf.Sqrt(2f * ArcGravity * .5f)).Within(.3f), "rising only 0.5");
        }

        // Moving the cursor (more than 12 screen pixels) aims anew: a level aim flies the 35° minimum.
        [UnityTest] public IEnumerator ReAimingUsesTheNewAngle()
        {
            var enemy = Patrol(1.5f);
            yield return StrongFromBeside(enemy, new Vector2(-4f, 0f));
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(-Strong.ArcSpeed * Mathf.Cos(35f * Mathf.Deg2Rad)).Within(.02f));
            Assert.That(flight.LaunchVelocity.y, Is.EqualTo(Strong.ArcSpeed * Mathf.Sin(35f * Mathf.Deg2Rad)).Within(.3f));
        }

        // Windup 0.1 + hit 0.06 + follow-through 0.25 at one height, then she falls.
        [UnityTest] public IEnumerator SheFallsAQuarterSecondAfterTheAirStrike()
        {
            yield return HighInTheAir();
            yield return HoldAttack(.35f);
            float y = player.Motor.Position.y;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Combat.Attack != PlayerAttack.Strong && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Strong));
            double started = Time.timeAsDouble;
            while (player.Combat.IsAttacking && Time.timeAsDouble - started < 1.0)
            {
                Assert.That(player.Motor.Position.y, Is.EqualTo(y).Within(.01f), "held through the strike");
                yield return Step;
            }
            Assert.That(Time.timeAsDouble - started, Is.EqualTo(.41f).Within(.06f));
            yield return new WaitForSeconds(.15f);
            Assert.That(player.Motor.Position.y, Is.LessThan(y - .2f), "then she falls");
        }

        // The strong strike's hold is its own: after one in the air, three swings still each hop (2026-12-11; was a 0.05 s hold).
        [UnityTest] public IEnumerator AirStrikesDoNotUseUpTheSwingHops()
        {
            yield return HighInTheAir(230f);
            yield return HoldAttack(.35f);
            yield return LetGo();
            float until = Time.realtimeSinceStartup + 2f;
            while ((player.Combat.Attack != PlayerAttack.Strong || player.Combat.IsAttacking) && Time.realtimeSinceStartup < until)
                yield return null;
            for (int swing = 1; swing <= 3; swing++)
            {
                uint version = player.AttackPresentation.Version;
                input.Command.AttackPressed = input.Command.AttackHeld = true;
                yield return null;
                input.Command.AttackHeld = false;
                until = Time.realtimeSinceStartup + 1f;
                while (player.AttackPresentation.Version == version && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Air), "swing " + swing);
                Assert.That(player.Velocity.y, Is.GreaterThan(0f), "swing " + swing + " hops her");
                while (player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return null;
            }
        }
    }
}
#endif
