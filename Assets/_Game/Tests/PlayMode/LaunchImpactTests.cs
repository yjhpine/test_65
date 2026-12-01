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
    }
}
#endif
