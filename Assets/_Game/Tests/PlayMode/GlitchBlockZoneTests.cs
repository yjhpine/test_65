#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Environment;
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
    // Spec 2026-11-30 ch.3: no teleport may start in, end in or cross a block zone; inside it everything else works.
    public sealed class GlitchBlockZoneTests
    {
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private Driver input;
        private Camera camera;
        private float timeScale, fixedStep;
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();
        private const float FloorTop = 220.5f;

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

        private sealed class FakeZone : IGlitchBlockZone
        {
            public Rect Area { get; set; }
        }

        [SetUp] public void Save()
        {
            timeScale = Time.timeScale; fixedStep = Time.fixedDeltaTime;
            player = null;
        }

        [TearDown] public void Cleanup()
        {
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            Time.timeScale = timeScale; Time.fixedDeltaTime = fixedStep;
        }

        private void Block(Vector2 position, Vector2 size)
        {
            var go = new GameObject("Block zone test terrain");
            created.Add(go);
            go.transform.position = position;
            go.AddComponent<BoxCollider2D>().size = size;
            Physics2D.SyncTransforms();
        }

        // A floor with the player at x 0; ledge: a platform whose top is 4 above it at x 4..8.
        private IEnumerator Arena(bool ledge = false)
        {
            Block(new Vector2(0f, 220f), new Vector2(60f, 1f));
            if (ledge) Block(new Vector2(6f, 224f), new Vector2(4f, 1f));
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0f, FloorTop + .82f, 0f), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Block zone test camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, FloorTop + .5f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            yield return null;
            for (int i = 0; i < 5; i++) yield return Step;
        }

        // A monster without its FSM, standing at x.
        private Unit Patrol(float x)
        {
            var definition = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/PatrolEnemyDefinition.asset"));
            created.Add(definition);
            var so = new SerializedObject(definition);
            so.FindProperty("fsm").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();
            var parent = new GameObject("Block zone test unit");
            parent.SetActive(false);
            created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector2(x, FloorTop + .51f), Quaternion.identity, parent.transform);
            var unit = instance.GetComponent<Unit>();
            var link = new SerializedObject(unit);
            link.FindProperty("definition").objectReferenceValue = definition;
            link.ApplyModifiedPropertiesWithoutUndo();
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return unit;
        }

        private GlitchBlockZone Zone(Vector2 center, Vector2 size)
        {
            var go = new GameObject("Block zone test zone");
            created.Add(go);
            go.transform.position = center;
            var zone = go.AddComponent<GlitchBlockZone>();
            zone.Size = size;
            return zone;
        }

        private IEnumerator Settle(int steps = 5) { for (int i = 0; i < steps; i++) yield return Step; }
        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;
        private static Vector2 CenterOf(Unit unit) => unit.GetComponent<Collider2D>().bounds.center;

        private IEnumerator Aim(Vector2 world)
        {
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(world);
            yield return null;
        }

        private IEnumerator Shift(Vector2 world)
        {
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(world);
            input.Command.GlitchPressed = true;
            yield return null; yield return Step; yield return Step;
        }

        // The cursor on the body's left half: arrive on its left.
        private static Vector2 LeftOf(Unit unit) => CenterOf(unit) + Vector2.left * .3f;
        private static Vector2 RightOf(Unit unit) => CenterOf(unit) + Vector2.right * .3f;

        // ── The rule itself ────────────────────────────────────────────────

        [Test] public void EdgesCountAndOnlyTouchingSegmentsBlock()
        {
            var zone = new FakeZone { Area = new Rect(0f, 0f, 2f, 2f) };
            GlitchBlockZones.Add(zone);
            try
            {
                Assert.That(GlitchBlockZones.Blocks(new Vector2(-1f, 2f), new Vector2(3f, 2f)), Is.True, "along the top edge");
                Assert.That(GlitchBlockZones.Blocks(new Vector2(-1f, 2.01f), new Vector2(3f, 2.01f)), Is.False, "just above");
                Assert.That(GlitchBlockZones.Blocks(new Vector2(2f, 1f), new Vector2(5f, 1f)), Is.True, "starting on the edge");
                Assert.That(GlitchBlockZones.Blocks(new Vector2(1f, 1f), new Vector2(1.5f, 1.5f)), Is.True, "wholly inside");
                Assert.That(GlitchBlockZones.Blocks(new Vector2(-1f, -1f), new Vector2(3f, 3f)), Is.True, "crossing");
                Assert.That(GlitchBlockZones.Blocks(new Vector2(4f, 0f), new Vector2(0f, 4f)), Is.True, "touching a corner");
                Assert.That(GlitchBlockZones.Blocks(new Vector2(5f, 0f), new Vector2(0f, 5f)), Is.False, "passing the corner");
                Assert.That(GlitchBlockZones.Blocks(new Vector2(3f, 3f), new Vector2(5f, 5f)), Is.False, "away from it");
            }
            finally { GlitchBlockZones.Remove(zone); }
            Assert.That(GlitchBlockZones.Blocks(new Vector2(1f, 1f), new Vector2(1.5f, 1.5f)), Is.False, "removed");
        }

        [UnityTest] public IEnumerator AZoneIsActiveOnlyWhileEnabled()
        {
            var zone = Zone(new Vector2(0f, 300f), new Vector2(2f, 2f));
            yield return null;
            Assert.That(GlitchBlockZones.Blocks(new Vector2(0f, 300f), new Vector2(0f, 300.5f)), Is.True);
            zone.gameObject.SetActive(false);
            Assert.That(GlitchBlockZones.Blocks(new Vector2(0f, 300f), new Vector2(0f, 300.5f)), Is.False);
        }

        // ── Enemy glitches ─────────────────────────────────────────────────

        [UnityTest] public IEnumerator StartingInsideIsBlocked()
        {
            yield return Arena();
            var pig = Patrol(4f);
            Zone(new Vector2(0f, FloorTop + 1f), new Vector2(2f, 3f));
            yield return Settle();
            uint moved = player.RepositionVersion;
            yield return Aim(LeftOf(pig));
            Assert.That(player.GlitchPreview.CanExecute, Is.False);
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Blocked));
            yield return Shift(LeftOf(pig));
            Assert.That(player.RepositionVersion, Is.EqualTo(moved));
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.05f), "stays where it was");
        }

        [UnityTest] public IEnumerator ArrivingInsideIsBlocked()
        {
            yield return Arena();
            var pig = Patrol(6f);
            yield return Settle();
            yield return Aim(LeftOf(pig));
            Assert.That(player.GlitchPreview.CanExecute, Is.True);
            float arrival = player.GlitchPreview.Bounds.center.x;
            Zone(new Vector2(arrival, FloorTop + 1f), new Vector2(.6f, 3f));
            yield return Aim(LeftOf(pig));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Blocked));
            yield return Shift(LeftOf(pig));
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.05f));
        }

        [UnityTest] public IEnumerator CrossingIsBlocked()
        {
            yield return Arena();
            var pig = Patrol(8f);
            Zone(new Vector2(4f, FloorTop + 1f), new Vector2(1f, 3f));
            yield return Settle();
            yield return Aim(LeftOf(pig));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Blocked), "both ends outside, the path crosses");
            yield return Shift(LeftOf(pig));
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.05f));
        }

        [UnityTest] public IEnumerator SameSideTargetIsNotBlocked()
        {
            yield return Arena();
            var pig = Patrol(4f);
            Zone(new Vector2(-5f, FloorTop + 1f), new Vector2(2f, 3f));
            yield return Settle();
            uint moved = player.RepositionVersion;
            yield return Shift(LeftOf(pig));
            Assert.That(player.RepositionVersion, Is.EqualTo(moved + 1));
            Assert.That(PlayerCenter.x, Is.GreaterThan(2f));
        }

        [UnityTest] public IEnumerator BurrowingAcrossAZoneIsBlocked()
        {
            yield return Arena();
            var pig = Patrol(3f);
            Zone(new Vector2(3f, FloorTop + .1f), new Vector2(.4f, .2f));   // only the line to the burrow marker touches it
            yield return Settle();
            Vector2 below = CenterOf(pig) + Vector2.down * .45f;
            yield return Aim(below);
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Blocked));
            yield return Shift(below);
            Assert.That(player.IsUnderground, Is.False);
        }

        [UnityTest] public IEnumerator EmergenceFromAZoneIsBlocked()
        {
            yield return Arena();
            var pig = Patrol(3f);
            yield return Settle();
            yield return Shift(CenterOf(pig) + Vector2.down * .45f);
            Assert.That(player.IsUnderground, Is.True, "burrowed under the pig");
            var zone = Zone(new Vector2(3f, FloorTop + 1.5f), new Vector2(3f, 3f));
            yield return Settle(2);
            Assert.That(player.Glitch.CanEmerge, Is.False, "the marker turns red");
            input.Command.AttackPressed = true;
            yield return null; yield return Settle(3);
            Assert.That(player.IsUnderground, Is.True, "a blocked emergence stays down, as a blocked glitch stays put");
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(pig.GetComponent<UnitHealth>()));
            zone.gameObject.SetActive(false);
            yield return Settle(2);
            input.Command.AttackPressed = true;
            yield return null; yield return Settle(3);
            Assert.That(player.IsUnderground, Is.False, "rises once nothing is in the way");
            Assert.That(PlayerCenter.x, Is.GreaterThan(1.5f));
        }

        // The body never really left where the burrow began: drifting underground past a zone does not carry the
        // emergence across it.
        [UnityTest] public IEnumerator DriftingUnderAZoneDoesNotCarryTheEmergenceAcrossIt()
        {
            yield return Arena();
            var pig = Patrol(3f);
            yield return Settle();
            yield return Shift(CenterOf(pig) + Vector2.down * .45f);
            Assert.That(player.IsUnderground, Is.True);
            Zone(new Vector2(6f, FloorTop + 1.5f), new Vector2(1f, 3f));
            input.Command.Move = new Vector2(1f, 0f);
            yield return new WaitForSeconds(.6f);
            input.Command.Move = Vector2.zero;
            Assert.That(player.IsUnderground, Is.True);
            Assert.That(player.Glitch.GroundMarkerPosition.x, Is.GreaterThan(7f), "drifted past the zone");
            Assert.That(player.Glitch.CanEmerge, Is.False);
            input.Command.AttackPressed = true;
            yield return null; yield return Settle(3);
            Assert.That(player.IsUnderground, Is.True, "not risen beyond the zone");
        }

        [UnityTest] public IEnumerator ABlockedTryLeavesEverythingAsItWas()
        {
            yield return Arena();
            var first = Patrol(3f);
            var second = Patrol(-6f);
            yield return Settle();
            yield return Shift(LeftOf(first));
            Assert.That(player.LockOnTarget, Is.SameAs(first.GetComponent<UnitHealth>()));
            Zone(new Vector2(-2.5f, FloorTop + 1f), new Vector2(.6f, 3f));
            yield return Settle();
            Vector2 at = PlayerCenter;
            uint moved = player.RepositionVersion, succeeded = player.Glitch.SuccessVersion;
            int combo = player.ComboCount;
            yield return Shift(RightOf(second));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Blocked));
            Assert.That(PlayerCenter.x, Is.EqualTo(at.x).Within(.05f));
            Assert.That(player.RepositionVersion, Is.EqualTo(moved));
            Assert.That(player.Glitch.SuccessVersion, Is.EqualTo(succeeded));
            Assert.That(player.Glitch.CooldownRemaining(Time.timeAsDouble), Is.EqualTo(0f));
            Assert.That(player.ComboCount, Is.EqualTo(combo));
            Assert.That(player.LockOnTarget, Is.SameAs(first.GetComponent<UnitHealth>()), "the lock-on stays");
        }

        // ── Terrain teleports ──────────────────────────────────────────────

        [UnityTest] public IEnumerator TerrainTeleportAcrossAZoneIsBlocked()
        {
            yield return Arena(true);
            var ledge = new Vector2(6f, FloorTop + 4.5f);
            yield return Aim(ledge);
            Assert.That(player.GlitchPreview.CanExecute, Is.True, "the ledge is reachable without the zone");
            Zone(new Vector2(2f, FloorTop + 2f), new Vector2(1f, 4f));
            yield return Aim(ledge);
            Assert.That(player.GlitchPreview.Terrain, Is.True);
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Blocked));
            yield return Shift(ledge);
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.05f));
        }

        // ── Everything but teleporting still works inside ─────────────────

        [UnityTest] public IEnumerator WalkingJumpingAndAttackingInsideStillWork()
        {
            yield return Arena();
            Zone(new Vector2(0f, FloorTop + 1.5f), new Vector2(6f, 4f));
            yield return Settle();
            input.Command.Move = new Vector2(1f, 0f);
            yield return Settle(10);
            input.Command.Move = Vector2.zero;
            Assert.That(PlayerCenter.x, Is.GreaterThan(.5f), "walks");
            input.Command.AttackPressed = true;   // a tap
            yield return null; yield return Settle(2);
            Assert.That(player.Combat.IsAttacking, Is.True, "attacks");
            yield return new WaitForSeconds(.8f);
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Settle(6);
            input.Command.JumpHeld = false;
            Assert.That(player.IsGrounded, Is.False, "jumps");
        }
    }
}
#endif
