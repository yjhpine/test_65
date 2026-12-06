#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ActionPlatformer.Tests
{
    // A launched unit stops and reports what it struck; landing on a floor is not a strike.
    public sealed class LaunchImpactTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<LaunchImpact> impacts = new List<LaunchImpact>();
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();

        [SetUp] public void Floor() { impacts.Clear(); Block(new Vector2(0f, 50f), new Vector2(60f, 1f)); }
        [TearDown] public void Cleanup()
        {
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        private GameObject Block(Vector2 position, Vector2 size, bool oneWay = false)
        {
            var go = new GameObject("Launch test terrain");
            created.Add(go);
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider2D>();
            box.size = size;
            if (oneWay) { go.AddComponent<PlatformEffector2D>(); box.usedByEffector = true; }
            Physics2D.SyncTransforms();
            return go;
        }

        // The enemy has no FSM, so only the launch moves it.
        private Unit Spawn(string name, Vector2 position, bool pushable = true)
        {
            var definition = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/" + name + "Definition.asset"));
            created.Add(definition);
            var so = new SerializedObject(definition);
            so.FindProperty("fsm").objectReferenceValue = null;
            so.FindProperty("allowForcedMovement").boolValue = pushable;
            so.ApplyModifiedPropertiesWithoutUndo();
            var parent = new GameObject("Launch test unit");
            parent.SetActive(false);
            created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/" + name + ".prefab"),
                position, Quaternion.identity, parent.transform);
            var unit = instance.GetComponent<Unit>();
            var link = new SerializedObject(unit);
            link.FindProperty("definition").objectReferenceValue = definition;
            link.ApplyModifiedPropertiesWithoutUndo();
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return unit;
        }

        private Unit Patrol(float x = 0f, bool pushable = true) => Spawn("PatrolEnemy", new Vector2(x, 51.01f), pushable);
        private static IEnumerator Settle() { for (int i = 0; i < 5; i++) yield return Step; }
        private bool Fire(Unit unit, Vector2 velocity, float duration = 1.2f) =>
            unit.GetComponent<ILaunchable>().Launch(velocity, duration, impact => impacts.Add(impact));
        private static IEnumerator UntilLanded(Unit unit, float seconds = 2f)
        {
            float deadline = Time.time + seconds;
            while (unit.GetComponent<ILaunchable>().IsLaunched && Time.time < deadline) yield return Step;
            Assert.That(unit.GetComponent<ILaunchable>().IsLaunched, Is.False, "the launch ends");
        }
        private static Rigidbody2D Body(Unit unit) => unit.GetComponent<Rigidbody2D>();

        [UnityTest] public IEnumerator WallHitReportsOnceAndStops()
        {
            Block(new Vector2(3.5f, 52f), new Vector2(1f, 6f));
            var enemy = Patrol(); yield return Settle();
            Assert.That(Fire(enemy, new Vector2(18f, 4f)), Is.True);
            yield return UntilLanded(enemy);
            yield return Step; yield return Step;
            Assert.That(impacts.Count, Is.EqualTo(1));
            Assert.That(impacts[0].Kind, Is.EqualTo(LaunchImpactKind.Wall));
            Assert.That(Mathf.Abs(Body(enemy).linearVelocity.x), Is.LessThan(.01f));
            Assert.That(Body(enemy).position.x, Is.LessThan(3f));
        }

        [UnityTest] public IEnumerator CeilingHitReportsCeiling()
        {
            Block(new Vector2(0f, 54.5f), new Vector2(4f, 1f));
            var enemy = Patrol(); yield return Settle();
            Fire(enemy, new Vector2(0f, 20f));
            yield return UntilLanded(enemy);
            Assert.That(impacts.Count, Is.EqualTo(1));
            Assert.That(impacts[0].Kind, Is.EqualTo(LaunchImpactKind.Ceiling));
        }

        [UnityTest] public IEnumerator OneWayPlatformUndersideCountsAsCeiling()
        {
            Block(new Vector2(0f, 54.5f), new Vector2(4f, .5f), true);
            var enemy = Patrol(); yield return Settle();
            Fire(enemy, new Vector2(0f, 20f));
            yield return UntilLanded(enemy);
            Assert.That(impacts.Count, Is.EqualTo(1));
            Assert.That(impacts[0].Kind, Is.EqualTo(LaunchImpactKind.Ceiling));
        }

        [UnityTest] public IEnumerator OneWayPlatformSideIsIgnored()
        {
            Block(new Vector2(3.5f, 51.5f), new Vector2(1f, 2f), true);
            var enemy = Patrol(); yield return Settle();
            Fire(enemy, new Vector2(18f, 4f));
            yield return UntilLanded(enemy);
            Assert.That(impacts, Is.Empty);
        }

        [UnityTest] public IEnumerator RisingIntoAOneWayPlatformSideIsIgnored()
        {
            // A thin ledge at x 2..5, y 53.35..53.75: the rising launch enters from the side with its head just inside,
            // where the overlap's shortest way out points down, like an underside hit.
            Block(new Vector2(3.5f, 53.55f), new Vector2(3f, .4f), true);
            var enemy = Patrol(); yield return Settle();
            Fire(enemy, new Vector2(18f, 22f));
            yield return UntilLanded(enemy);
            Assert.That(impacts, Is.Empty);
        }

        [UnityTest] public IEnumerator FloorLandingEndsWithoutImpact()
        {
            var enemy = Patrol(); yield return Settle();
            float started = Time.time;
            Fire(enemy, new Vector2(8f, 4f));
            yield return UntilLanded(enemy);
            Assert.That(Time.time - started, Is.LessThan(1.1f), "landing ends it before the time limit");
            Assert.That(impacts, Is.Empty);
        }

        [UnityTest] public IEnumerator TouchingAWallImpactsOnTheFirstStep()
        {
            Block(new Vector2(1f, 52f), new Vector2(1f, 6f));
            var enemy = Patrol(); yield return Settle();
            Fire(enemy, new Vector2(18f, 4f));
            yield return Step; yield return Step;
            Assert.That(impacts.Count, Is.EqualTo(1));
            Assert.That(impacts[0].Kind, Is.EqualTo(LaunchImpactKind.Wall));
        }

        [UnityTest] public IEnumerator HittingAnotherMonsterReportsIt()
        {
            var enemy = Patrol();
            var other = Patrol(2.5f); yield return Settle();
            Fire(enemy, new Vector2(18f, 4f));
            yield return UntilLanded(enemy);
            Assert.That(impacts.Count, Is.EqualTo(1));
            Assert.That(impacts[0].Kind, Is.EqualTo(LaunchImpactKind.Unit));
            Assert.That(impacts[0].Other, Is.SameAs(other.GetComponent<UnitHealth>()));
            Assert.That(Body(other).position.x, Is.EqualTo(2.5f).Within(.05f), "the struck one does not move");
        }

        [UnityTest] public IEnumerator UnpushableUnitRefusesLaunch()
        {
            var enemy = Patrol(0f, false); yield return Settle();
            Vector2 before = Body(enemy).position;
            Assert.That(Fire(enemy, new Vector2(18f, 4f)), Is.False);
            yield return Step; yield return Step;
            Assert.That(enemy.GetComponent<ILaunchable>().IsLaunched, Is.False);
            Assert.That(Vector2.Distance(Body(enemy).position, before), Is.LessThan(.02f));
        }

        [UnityTest] public IEnumerator FlyingDroneLaunchHitsWall()
        {
            Block(new Vector2(3.5f, 54f), new Vector2(1f, 8f));
            var drone = Spawn("FlyingDrone", new Vector2(0f, 54f)); yield return Settle();
            Assert.That(Fire(drone, new Vector2(18f, 4f)), Is.True);
            yield return UntilLanded(drone);
            Assert.That(impacts.Count, Is.EqualTo(1));
            Assert.That(impacts[0].Kind, Is.EqualTo(LaunchImpactKind.Wall));
        }

        [UnityTest] public IEnumerator MaxDurationEndsLaunch()
        {
            var enemy = Spawn("PatrolEnemy", new Vector2(0f, 80f)); yield return Step;
            Fire(enemy, new Vector2(5f, 30f), .5f);
            yield return new WaitForSeconds(.6f);
            Assert.That(enemy.GetComponent<ILaunchable>().IsLaunched, Is.False);
            Assert.That(impacts, Is.Empty);
        }

        // 2026-12-06 강타 공중전 기획서: a parabola under its own gravity. 448 px/s at 60° under 564.48 px/s² peaks 133 px
        // (2.807 units) and comes back to its height 1.375 s later, 6.48 ahead; the ground and the flying mover alike.
        private const float ArcSpeed = 448f / 47.5f, ArcGravity = 564.48f / 47.5f;
        private static Vector2 Arc(float degrees) =>
            new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad)) * ArcSpeed;
        private bool FireArc(Unit unit, Vector2 velocity) =>
            unit.GetComponent<ILaunchable>().Launch(velocity, 4f, impact => impacts.Add(impact), ArcGravity);

        // The pig stands on the floor, so it lands back at its own height; the drone hovers higher and falls further.
        [UnityTest] public IEnumerator ASixtyDegreeArcPeaksAtTwoPointEight([Values("PatrolEnemy", "FlyingDrone")] string name)
        {
            bool ground = name == "PatrolEnemy";
            var enemy = Spawn(name, new Vector2(0f, ground ? 51.01f : 54f));
            yield return Settle();
            Vector2 start = Body(enemy).position;
            Assert.That(FireArc(enemy, Arc(60f)), Is.True);
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(flight.LaunchGravity, Is.EqualTo(ArcGravity).Within(1e-4f));
            float peak = start.y;
            int steps = 0;
            while (flight.IsLaunched && steps < 250) { yield return Step; steps++; peak = Mathf.Max(peak, Body(enemy).position.y); }
            Assert.That(peak - start.y, Is.EqualTo(2.807f).Within(.04f), "peak");
            Assert.That(flight.IsLaunched, Is.False, "it comes down");
            Assert.That(flight.LaunchGravity, Is.Zero);
            Assert.That(impacts, Is.Empty, "landing is not a strike");
            if (!ground) yield break;
            Assert.That(steps * Time.fixedDeltaTime, Is.EqualTo(1.375f).Within(.05f), "lands on the level after 1.37 s");
            Assert.That(Body(enemy).position.x - start.x, Is.EqualTo(6.485f).Within(.15f));
            Assert.That(Body(enemy).gravityScale, Is.GreaterThan(0f), "its own gravity is back");
        }

        // User decision D1 (12-06): walls, ceilings and other monsters still end a parabola as a strike (the crush).
        [UnityTest] public IEnumerator AnArcStillReportsAWall()
        {
            Block(new Vector2(3.5f, 52f), new Vector2(1f, 6f));
            var enemy = Patrol(); yield return Settle();
            Assert.That(FireArc(enemy, Arc(35f)), Is.True);
            yield return UntilLanded(enemy);
            Assert.That(impacts.Count, Is.EqualTo(1));
            Assert.That(impacts[0].Kind, Is.EqualTo(LaunchImpactKind.Wall));
        }

        [UnityTest] public IEnumerator AnArcLandsOnAOneWayPlatform()
        {
            Block(new Vector2(6f, 52.25f), new Vector2(6f, .5f), oneWay: true);
            var enemy = Patrol(); yield return Settle();
            Assert.That(FireArc(enemy, Arc(60f)), Is.True);
            yield return UntilLanded(enemy, 3f);
            Assert.That(impacts, Is.Empty, "came down on its top");
            Assert.That(enemy.GetComponent<Collider2D>().bounds.min.y, Is.EqualTo(52.5f).Within(.1f));
            Assert.That(enemy.GetComponent<UnitHealth>().IsAlive, Is.True);
        }

        // 2026-12-06 강타 공중전 (Task 8): a body flying a parabola leans its picture along its path, at most 35°, about the
        // body's middle; the physics root stays upright, and the picture is back as it was once it comes down.
        [UnityTest] public IEnumerator AFlyingEnemyLeansAlongItsArc([Values(1f, -1f)] float side)
        {
            var enemy = Patrol(); yield return Settle();
            var root = enemy.transform;
            var visual = root.Find("Visual");
            var body = enemy.GetComponent<Collider2D>();
            Quaternion restRotation = visual.localRotation;
            Vector3 restPosition = visual.localPosition;
            Vector3 pivot = root.InverseTransformPoint(body.bounds.center), pivotOnPicture = visual.InverseTransformPoint(body.bounds.center);
            var flight = enemy.GetComponent<ILaunchable>();
            Vector2 launch = Arc(60f);
            Assert.That(FireArc(enemy, new Vector2(launch.x * side, launch.y)), Is.True);
            yield return Step; yield return null; yield return null;
            Assert.That(Mathf.DeltaAngle(0f, visual.localEulerAngles.z), Is.EqualTo(35f * side).Within(.5f), "rising at 60°: held to 35°");
            Assert.That(root.rotation, Is.EqualTo(Quaternion.identity), "the physics root stays upright");
            Assert.That(Body(enemy).rotation, Is.Zero);
            Assert.That(Vector3.Distance(visual.TransformPoint(pivotOnPicture), root.TransformPoint(pivot)), Is.LessThan(1e-3f),
                "turned about the body's middle");
            float until = Time.time + 1f;
            while (flight.IsLaunched && flight.LaunchVelocity.y > -2f && Time.time < until) yield return null;
            yield return null;
            Vector2 velocity = flight.LaunchVelocity;
            float along = Mathf.Atan2(velocity.y, Mathf.Abs(velocity.x)) * Mathf.Rad2Deg * side;
            Assert.That(along * side, Is.InRange(-35f, -10f), "coming down, under the cap");
            Assert.That(Mathf.DeltaAngle(0f, visual.localEulerAngles.z), Is.EqualTo(along).Within(4f), "coming down: along its path");
            yield return UntilLanded(enemy);
            yield return null; yield return null;
            Assert.That(Quaternion.Angle(visual.localRotation, restRotation), Is.LessThan(.01f), "upright again");
            Assert.That(Vector3.Distance(visual.localPosition, restPosition), Is.LessThan(1e-4f), "back in its place");
        }

        // Only a parabola leans: a straight launch (a throw, a burst, a strike sent down) keeps the picture upright.
        [UnityTest] public IEnumerator AStraightLaunchStaysUpright()
        {
            var enemy = Patrol(); yield return Settle();
            var visual = enemy.transform.Find("Visual");
            Quaternion rest = visual.localRotation;
            Assert.That(Fire(enemy, new Vector2(6f, 4f)), Is.True);
            yield return Step; yield return null; yield return null;
            Assert.That(enemy.GetComponent<ILaunchable>().IsLaunched, Is.True);
            Assert.That(Quaternion.Angle(visual.localRotation, rest), Is.LessThan(.01f));
        }

        // The air strong-strike hold (Task 7): held still with its flight kept, then on its way again.
        [UnityTest] public IEnumerator ASuspendedArcResumesWithTheSameVelocity()
        {
            var enemy = Patrol(); yield return Settle();
            var flight = enemy.GetComponent<ILaunchable>();
            Assert.That(FireArc(enemy, Arc(60f)), Is.True);
            for (int i = 0; i < 10; i++) yield return Step;
            Vector2 velocity = flight.LaunchVelocity, at = Body(enemy).position;
            Assert.That(flight.SuspendLaunch(), Is.True);
            for (int i = 0; i < 15; i++) yield return Step;
            Assert.That(Vector2.Distance(Body(enemy).position, at), Is.LessThan(.01f), "held where it was");
            Assert.That(flight.IsLaunched, Is.True);
            Assert.That(flight.LaunchVelocity.x, Is.EqualTo(velocity.x).Within(1e-4f));
            Assert.That(flight.LaunchVelocity.y, Is.EqualTo(velocity.y).Within(1e-4f));
            flight.ResumeLaunch();
            yield return Step;
            Assert.That(Body(enemy).position.x - at.x, Is.EqualTo(velocity.x * Time.fixedDeltaTime).Within(.02f), "flies on");
            // LaunchVelocity is the speed the step's move starts from: the step after shows gravity at work again.
            yield return Step;
            Assert.That(flight.LaunchVelocity.y, Is.LessThan(velocity.y), "gravity again");
        }
    }
}
#endif
