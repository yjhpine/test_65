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
    // Teleporting a held enemy onto floors, walls and ceilings.
    public sealed class SurfaceTeleportTests
    {
        private const float Gap = .05f, Radius = 1.5f;
        private const int Terrain = 1;
        private readonly List<Object> created = new List<Object>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>(16);
        private PlayerUnit player;
        private UnitHealth health;
        private Driver input;
        private Camera camera;
        private IGlitchHazard hazard;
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

        private sealed class Field : IGlitchHazard
        {
            public Rect Area;
            public bool ContainsPoint(Vector2 point) => Area.Contains(point);
        }

        private sealed class Barrier : MonoBehaviour, IGlitchBarrier
        {
            public bool BlocksGlitch(Collider2D collider) => true;
        }

        [SetUp] public void Save()
        {
            timeScale = Time.timeScale; fixedStep = Time.fixedDeltaTime;
            player = null;
        }

        [TearDown] public void Cleanup()
        {
            if (hazard != null) { GlitchHazards.Remove(hazard); hazard = null; }
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            Time.timeScale = timeScale; Time.fixedDeltaTime = fixedStep;
        }

        private GameObject Block(Vector2 position, Vector2 size, bool oneWay = false)
        {
            var go = new GameObject("Surface test terrain");
            created.Add(go);
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider2D>();
            box.size = size;
            if (oneWay) { go.AddComponent<PlatformEffector2D>(); box.usedByEffector = true; }
            Physics2D.SyncTransforms();
            return go;
        }

        private PlayerUnit Spawn(Vector2 position)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                position, Quaternion.identity);
            created.Add(go);
            Physics2D.SyncTransforms();
            return go.GetComponent<PlayerUnit>();
        }

        // A floor with the player at x 0 and a ledge whose top is 4 above it at x 4..8.
        private IEnumerator Arena(bool ledge = true)
        {
            Block(new Vector2(0f, 220f), new Vector2(60f, 1f));
            if (ledge) Block(new Vector2(6f, 224f), new Vector2(4f, 1f));
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0f, FloorTop + .82f, 0f), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            health = go.GetComponent<UnitHealth>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Surface test camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, FloorTop + .5f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            yield return null;
            for (int i = 0; i < 5; i++) yield return Step;
        }

        private const float LedgeTop = 224.5f;
        private float Clearance => AssetDatabase.LoadAssetAtPath<GlitchTuning>("Assets/_Game/Data/GlitchTuning.asset").Clearance;
        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;
        private double Now => Time.timeAsDouble;

        // A monster without its FSM, standing at x.
        private Unit Patrol(float x, string name = "PatrolEnemy", float height = .51f)
        {
            var definition = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/" + name + "Definition.asset"));
            created.Add(definition);
            var so = new SerializedObject(definition);
            so.FindProperty("fsm").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();
            var parent = new GameObject("Surface test unit");
            parent.SetActive(false);
            created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/" + name + ".prefab"),
                new Vector2(x, FloorTop + height), Quaternion.identity, parent.transform);
            var unit = instance.GetComponent<Unit>();
            var link = new SerializedObject(unit);
            link.FindProperty("definition").objectReferenceValue = definition;
            link.ApplyModifiedPropertiesWithoutUndo();
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return unit;
        }

        private Unit held;
        private IEnumerator Settle(int steps = 5) { for (int i = 0; i < steps; i++) yield return Step; }

        private IEnumerator ArenaHolding(bool ledge = true)
        {
            yield return Arena(ledge);
            held = Patrol(1.2f);
            yield return Settle();
            input.Command.GrabPressed = true;
            yield return null; yield return Step; yield return null;
            Assert.That(player.Grab.IsHolding, Is.True);
        }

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
            yield return null; yield return Step;
        }

        private Vector2 CarriedAt => (Vector2)held.GetComponent<Collider2D>().bounds.center;

        private static GameObject TerrainAt(Vector2 point) => Physics2D.OverlapPoint(point, Terrain).gameObject;

        [UnityTest] public IEnumerator MotorRecordsTheGroundCollider()
        {
            yield return Arena(false);
            Assert.That(player.Motor.Ground, Is.SameAs(TerrainAt(new Vector2(0f, 220f)).GetComponent<Collider2D>()));
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Settle(5);
            Assert.That(player.Motor.Ground, Is.Null, "in the air");
        }

        [UnityTest] public IEnumerator TheTeleportOnlyReachesTheStandingColour()
        {
            yield return ArenaHolding();
            Link(TerrainAt(new Vector2(0f, 220f)), 1);
            var ledge = TerrainAt(new Vector2(6f, 224f));
            Link(ledge, 2);
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.Visible, Is.False, "another colour");
            Link(ledge, 1);
            yield return Aim(new Vector2(6.1f, 225f));
            Assert.That(player.GlitchPreview.Visible, Is.True, "the same colour");
        }

        // ── Task 2: moving while holding ───────────────────────────────────

        [UnityTest] public IEnumerator ShiftWhileHoldingMovesBothToTheAimedFloor()
        {
            yield return ArenaHolding();
            uint moved = player.RepositionVersion;
            yield return Shift(new Vector2(6f, 225f));
            yield return Step;
            Assert.That(player.RepositionVersion, Is.EqualTo(moved + 1));
            Assert.That(PlayerCenter.x, Is.EqualTo(6f).Within(.1f));
            Assert.That(PlayerCenter.y, Is.GreaterThan(LedgeTop).And.LessThan(LedgeTop + 1.6f));
            yield return Settle(10);
            Assert.That(player.IsGrounded, Is.True, "a floor arrival just stands");
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(player.Grab.IsHolding, Is.True);
            Assert.That(Vector2.Distance(CarriedAt, PlayerCenter + new Vector2(player.Facing * .8f, 1.1f)), Is.LessThan(.2f));
        }

        [UnityTest] public IEnumerator SurfaceMarkerShowsTheArrivalWhileHolding()
        {
            yield return ArenaHolding();
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.Visible, Is.True);
            Assert.That(player.GlitchPreview.CanExecute, Is.True);
            Assert.That(player.GlitchPreview.Terrain, Is.True, "terrain targets show the marker without HUD text");
            Assert.That(player.GlitchPreview.Bounds.center.x, Is.EqualTo(6f).Within(.05f));
            Assert.That(player.GlitchPreview.Bounds.min.y, Is.EqualTo(LedgeTop + Clearance).Within(.05f));
            yield return Aim(new Vector2(0f, 230f));
            Assert.That(player.GlitchPreview.Visible, Is.False, "nothing near the cursor");
        }

        [UnityTest] public IEnumerator SurfaceRefusalsExplainWhy()
        {
            yield return ArenaHolding();
            yield return Aim(new Vector2(13f, 220.6f));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.OutOfRange));
            Block(new Vector2(0f, 231f), new Vector2(3f, .5f));
            yield return Aim(new Vector2(0f, 231.6f));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.OffScreen));
            var gate = Block(new Vector2(3f, FloorTop + 3f), new Vector2(.3f, 6f));
            gate.AddComponent<Barrier>();
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.GateClosed));
            Object.DestroyImmediate(gate);
            Block(new Vector2(6f, 222.5f), new Vector2(4f, 2f));     // fill under the ledge
            Block(new Vector2(6f, 225.5f), new Vector2(4f, 1.5f));   // leaves .25 above it
            yield return Aim(new Vector2(6f, 224.6f));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.NoSpace));
            yield return Shift(new Vector2(6f, 224.6f));
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.1f), "nothing happens");
            Assert.That(player.Grab.IsHolding, Is.True);
        }

        // Under a floor with nothing below there is no way back up, so it is never an arrival.
        [UnityTest] public IEnumerator NothingBelowMeansNoArrival()
        {
            yield return ArenaHolding(false);
            yield return Aim(new Vector2(2f, 219.6f));   // nearer the underside than the top
            Assert.That(player.GlitchPreview.CanExecute, Is.True);
            Assert.That(player.GlitchPreview.Bounds.center.y, Is.GreaterThan(FloorTop), "the top instead");
            yield return Aim(new Vector2(2f, 218.6f));   // only the underside is near
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.NoSpace));
            yield return Shift(new Vector2(2f, 218.6f));
            yield return Settle(10);
            Assert.That(PlayerCenter.y, Is.GreaterThan(FloorTop));
        }

        [UnityTest] public IEnumerator SurfaceGlitchUsesTheGlitchCooldown()
        {
            yield return ArenaHolding();
            player.Glitch.BlockFor(Now, 1f);
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Cooldown));
        }

        [UnityTest] public IEnumerator HoldTimeStartsOverAfterTheTeleport()
        {
            yield return ArenaHolding();
            // Waits overshoot by up to one slow frame (0.33 s): checks stay ~0.8 s away from either deadline.
            yield return new WaitForSeconds(2.2f);
            yield return Shift(new Vector2(6f, 225f));
            yield return new WaitForSeconds(1.6f);   // past the first grab's 3 s
            Assert.That(player.Grab.IsHolding, Is.True);
            yield return new WaitForSeconds(1.8f);   // past 3 s from the teleport
            Assert.That(player.Grab.IsHolding, Is.False);
        }

        // ── Spec 2026-11-30: terrain teleport with empty hands, only while standing, enemies first ──

        [UnityTest] public IEnumerator EmptyHandsShiftMovesOntoTheAimedFloor()
        {
            yield return Arena();
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.CanExecute, Is.True);
            yield return Shift(new Vector2(6f, 225f));
            yield return Settle(10);
            Assert.That(PlayerCenter.x, Is.EqualTo(6f).Within(.1f));
            Assert.That(PlayerCenter.y, Is.GreaterThan(LedgeTop));
            Assert.That(player.Glitch.ArrivalTarget, Is.Null);
        }

        // 2026-12-08 (user decision): a terrain teleport works in the air too. Its colour there is the last one stood on or
        // hung on, so jumping does not open faces of other colours.
        [UnityTest] public IEnumerator InTheAirTheTeleportReachesTheColourLastStoodOn()
        {
            yield return Arena();
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Settle(4);
            input.Command.JumpPressed = false;
            Assert.That(player.IsGrounded, Is.False);
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.Visible && player.GlitchPreview.CanExecute, Is.True, "the ledge is a target in the air");
            yield return Shift(new Vector2(6f, 225f));
            yield return Settle(10);
            Assert.That(PlayerCenter.x, Is.EqualTo(6f).Within(.1f));
            Assert.That(PlayerCenter.y, Is.GreaterThan(LedgeTop), "on the ledge");
        }

        [UnityTest] public IEnumerator InTheAirAFaceOfAnotherColourStaysOutOfReach()
        {
            yield return Arena();
            Link(TerrainAt(new Vector2(0f, 220f)), 1);
            Link(TerrainAt(new Vector2(6f, 224f)), 2);
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Settle(4);
            input.Command.JumpPressed = false;
            Assert.That(player.IsGrounded, Is.False);
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.Visible, Is.False, "the ledge is another colour than the floor jumped from");
            yield return Shift(new Vector2(6f, 225f));
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.3f), "no teleport");
        }

        [UnityTest] public IEnumerator InTheAirAimAssistStillReachesTheEnemy()
        {
            yield return Arena(false);
            var target = Patrol(3f);
            yield return Settle();
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Settle(4);
            Assert.That(player.IsGrounded, Is.False);
            // Beside the pig and above its arrival zone, with no face within reach of the cursor: since 12-08 a face near
            // the cursor wins in the air too (as on the ground), so this aims where only the aim assist can find a target.
            yield return Shift(new Vector2(1.5f, FloorTop + 2.5f));
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(target.GetComponent<UnitHealth>()));
        }

        [UnityTest] public IEnumerator AnUnusableFaceDoesNotHideAUsableEnemy()
        {
            yield return Arena(false);
            camera.aspect = 2f;
            var target = Patrol(10f);
            yield return Settle();
            yield return Aim(new Vector2(12.2f, FloorTop + .5f));   // the floor there is past the reach; the pig is not
            Assert.That(player.GlitchPreview.CanExecute, Is.True, "the pig, not the out-of-range floor");
            yield return Shift(new Vector2(12.2f, FloorTop + .5f));
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(target.GetComponent<UnitHealth>()));
        }

        private IEnumerator ClingEmptyToWall()
        {
            yield return Arena(false);
            Block(new Vector2(6f, 223f), new Vector2(1f, 5f));
            Block(new Vector2(-4f, 226f), new Vector2(4f, .5f));
            yield return Shift(new Vector2(WallX - .3f, 223f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        [UnityTest] public IEnumerator AnAttackKeepsRunningWhileHanging()
        {
            yield return ClingEmptyToWall();
            Assert.That(player.Combat.TryAttack(null, 1f, false, Now, false), Is.True);
            yield return new WaitForSeconds(1f);
            Assert.That(player.AttackPhase, Is.EqualTo(PlayerAttackPhase.Ready), "the swing ends even on a wall");
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        // 2026-12-02: Space on a wall is a wall jump, and a swing that locks movement swallows it (as a jump on the ground).
        [UnityTest] public IEnumerator SpaceDuringAnAttackThatLocksMovementIsIgnored()
        {
            yield return ClingEmptyToWall();
            Assert.That(player.Combat.TryAttack(null, 1f, true, Now, true), Is.True);
            Assert.That(player.Combat.BlocksMovement(false), Is.True);
            input.Command.JumpPressed = true;
            yield return null; yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True, "still on the wall");
            float until = Time.realtimeSinceStartup + 2f;
            while (player.AttackPhase != PlayerAttackPhase.Ready && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.AttackPhase, Is.EqualTo(PlayerAttackPhase.Ready));
            yield return Settle(10);
            Assert.That(player.Cling.IsClinging, Is.True, "the swallowed press does not kick later");
            Assert.That(player.IsWallKicking, Is.False);
        }

        [UnityTest] public IEnumerator FromAWallTheWallIsTheGround()
        {
            yield return ClingToWall();
            yield return PressF();
            yield return Settle(5);
            Link(TerrainAt(new Vector2(6f, 223f)), 3);        // the wall
            Link(TerrainAt(new Vector2(-4f, 226f)), 3);       // the ceiling
            yield return Shift(new Vector2(-4f, CeilingY - .35f));
            yield return Settle(5);
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.down));
        }

        [UnityTest] public IEnumerator EnemyArrivalZoneWinsOverTerrain()
        {
            yield return Arena(false);
            var target = Patrol(4f);
            yield return Settle();
            uint moved = player.RepositionVersion;
            yield return Shift(new Vector2(3.1f, FloorTop + .4f));   // just left of it, near the floor
            Assert.That(player.RepositionVersion, Is.EqualTo(moved + 1));
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(target.GetComponent<UnitHealth>()));
        }

        [UnityTest] public IEnumerator AimingAwayFromTheEnemyPicksTheFloor()
        {
            yield return Arena(false);
            Patrol(4f);
            yield return Settle();
            yield return Shift(new Vector2(1.5f, FloorTop + .3f));
            yield return Settle(5);
            Assert.That(player.Glitch.ArrivalTarget, Is.Null);
            Assert.That(PlayerCenter.x, Is.EqualTo(1.5f).Within(.1f));
        }

        [UnityTest] public IEnumerator EmptyHandsShiftStillTargetsEnemies()
        {
            yield return Arena();
            var target = Patrol(4f);
            yield return Settle();
            uint moved = player.RepositionVersion;
            yield return Shift((Vector2)target.GetComponent<Collider2D>().bounds.center);
            Assert.That(player.RepositionVersion, Is.EqualTo(moved + 1));
            Assert.That(player.Glitch.ArrivalTarget, Is.SameAs(target.GetComponent<UnitHealth>()));
        }

        [UnityTest] public IEnumerator ArrivingInADomainKills()
        {
            yield return ArenaHolding();
            hazard = new Field { Area = new Rect(4f, LedgeTop, 4f, 3f) };
            GlitchHazards.Add(hazard);
            yield return Aim(new Vector2(6f, 225f));
            Assert.That(player.GlitchPreview.Lethal, Is.True);
            yield return Shift(new Vector2(6f, 225f));
            yield return Step;
            Assert.That(health.IsAlive, Is.False);
        }

        // ── Task 3: hanging on walls and ceilings ──────────────────────────

        private const float WallX = 5.5f, CeilingY = 225.75f;
        private Rigidbody2D PlayerBody => player.GetComponent<Rigidbody2D>();

        // A wall rising from the floor at x 5.5 and a ceiling block over x -6..-2.
        private IEnumerator ClingArena()
        {
            yield return ArenaHolding(false);
            Block(new Vector2(6f, 223f), new Vector2(1f, 5f));
            Block(new Vector2(-4f, 226f), new Vector2(4f, .5f));
            Block(new Vector2(6f, 226.5f), new Vector2(1f, 1f));   // a lid: no room on the wall top, so climbing stops at its end
        }

        private IEnumerator ClingToWall(float y = 223f)
        {
            yield return ClingArena();
            yield return Shift(new Vector2(WallX - .3f, y));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        private void AssertReleased()
        {
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(PlayerBody.bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
        }

        private IEnumerator PressF()
        {
            input.Command.GrabPressed = true;
            yield return null; yield return Step; yield return null;
        }

        // ── Spec 2026-11-30: moving along the wall or ceiling ──────────────

        private float HalfHeight => player.GetComponent<CapsuleCollider2D>().bounds.extents.y;
        private float HalfWidth => player.GetComponent<CapsuleCollider2D>().bounds.extents.x;

        private IEnumerator Hold(Vector2 move, float seconds)
        {
            input.Command.Move = move;
            yield return new WaitForSeconds(seconds);
            input.Command.Move = Vector2.zero;
            yield return Step;
        }

        [UnityTest] public IEnumerator WallClimbsWithUpAndDown()
        {
            yield return ClingToWall();
            float start = PlayerCenter.y, x = PlayerCenter.x;
            yield return Hold(Vector2.up, .15f);
            Assert.That(PlayerCenter.y, Is.GreaterThan(start + .5f));
            float high = PlayerCenter.y;
            yield return Hold(Vector2.down, .1f);
            Assert.That(PlayerCenter.y, Is.LessThan(high - .3f));
            yield return Hold(Vector2.right, .2f);
            Assert.That(PlayerCenter.x, Is.EqualTo(x).Within(.01f), "sideways input does nothing on a wall");
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        // ── 2026-12-03 (user: 이어지게 바꾸는데 순간이동 갈 수 있는 타일도 갱신되게): the hang carries on wherever the
        // wall goes on beside her, across separate boxes too; gaps, one-way platforms and closed gates still end it. ──

        private GameObject lowerWall;

        // Hanging on the left face of a wall box over y 220.5..225.5; `above` builds what sits on top of it first.
        // Without `above`, a lid leaves no room on the wall top (climbing stops at its end) unless lid is false.
        private IEnumerator HangOnLowerWall(System.Action above = null, bool lid = true)
        {
            yield return Arena(false);
            lowerWall = Block(new Vector2(6f, 223f), new Vector2(1f, 5f));
            if (above != null) above();
            else if (lid) Block(new Vector2(6f, 226.5f), new Vector2(1f, 1f));
            yield return Shift(new Vector2(WallX - .3f, 223f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        [UnityTest] public IEnumerator CrawlCrossesStackedBoxes()
        {
            yield return HangOnLowerWall(() =>
            {
                Link(Block(new Vector2(6f, 227f), new Vector2(1f, 3f)), 2);
                Block(new Vector2(6f, 229.5f), new Vector2(1f, 1f));   // a lid over the upper box
            });
            yield return Hold(Vector2.up, 1f);
            Assert.That(PlayerCenter.y, Is.EqualTo(228.5f - HalfHeight - Clearance).Within(.05f), "climbs onto the box above");
            Assert.That(player.Cling.Group, Is.EqualTo(2), "the colour of the box she is touching now");
        }

        [UnityTest] public IEnumerator CrawlStopsAtAGapBetweenWalls()
        {
            yield return HangOnLowerWall(() => Block(new Vector2(6f, 227.05f), new Vector2(1f, 3f)));
            yield return Hold(Vector2.up, 1f);
            Assert.That(PlayerCenter.y, Is.EqualTo(225.5f - HalfHeight - Clearance).Within(.05f));
        }

        [UnityTest] public IEnumerator CrawlDoesNotRideAOneWayPlatform()
        {
            yield return HangOnLowerWall(() => Block(new Vector2(6f, 227f), new Vector2(1f, 3f), oneWay: true));
            yield return Hold(Vector2.up, 1f);
            Assert.That(PlayerCenter.y, Is.EqualTo(225.5f - HalfHeight - Clearance).Within(.05f));
        }

        [UnityTest] public IEnumerator CrawlDoesNotRideAClosedGate()
        {
            yield return HangOnLowerWall(() => Block(new Vector2(6f, 227f), new Vector2(1f, 3f)).AddComponent<Barrier>());
            yield return Hold(Vector2.up, 1f);
            Assert.That(PlayerCenter.y, Is.EqualTo(225.5f - HalfHeight - Clearance).Within(.05f));
        }

        [UnityTest] public IEnumerator RemovingTheWallBesideHerLetsGo()
        {
            yield return HangOnLowerWall();
            lowerWall.SetActive(false);
            yield return Step;
            yield return Step;
            AssertReleased();
        }

        // The side of a box shorter than her (the arena's 1-unit ledge): she hangs there as before. (Pressing along it now
        // climbs over or steps off at its ends, 12-03, so this only waits.)
        [UnityTest] public IEnumerator AShortBoxFaceStillHolds()
        {
            yield return Arena();
            yield return Shift(new Vector2(3.7f, 224f));   // the ledge's left side, x 4, y 223.5..224.5
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.left));
            float y = PlayerCenter.y;
            for (int i = 0; i < 15; i++) yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True, "still hanging on the short face");
            Assert.That(PlayerCenter.y, Is.EqualTo(y).Within(.001f));
        }

        // ── 2026-12-03 (user: 벽타기 도중 끝에 도달하면 타고 올라가거나 바닥에 내려가는 기능): at an end of the wall,
        // holding on climbs over the top (Task 2) or, at the bottom, lets go. ──

        [UnityTest] public IEnumerator HoldingDownAtTheBottomStepsOffOntoTheFloor()
        {
            yield return HangOnLowerWall();
            input.Command.Move = Vector2.down;
            for (int i = 0; i < 60 && player.Cling.IsClinging; i++) yield return Step;
            for (int i = 0; i < 10; i++) yield return Step;
            input.Command.Move = Vector2.zero;
            Assert.That(player.Cling.IsClinging, Is.False, "let go at the bottom end");
            Assert.That(player.IsGrounded, Is.True, "standing on the floor");
        }

        private float Lowest
        {
            get
            {
                float lowest = float.PositiveInfinity;
                foreach (var collider in player.GetComponents<Collider2D>())
                    if (!collider.isTrigger) lowest = Mathf.Min(lowest, collider.bounds.min.y);
                return lowest;
            }
        }

        // Holds up until she has climbed over and let go (or 100 steps); began/ended are the game times of the climb.
        private double climbBegan, climbEnded;
        private IEnumerator ClimbOver()
        {
            input.Command.Move = Vector2.up;
            climbBegan = climbEnded = -1;
            Vector2 last = PlayerCenter;
            for (int i = 0; i < 100 && climbEnded < 0; i++)
            {
                yield return Step;
                if (player.Cling.IsMantling)
                {
                    if (climbBegan < 0) climbBegan = Time.timeAsDouble;
                    else Assert.That(Vector2.Distance(PlayerCenter, last), Is.GreaterThan(1e-4f), "moves every step of the climb");
                    Assert.That(player.Cling.IsClinging, Is.True, "still held while climbing over");
                }
                else if (climbBegan >= 0 && !player.Cling.IsClinging) climbEnded = Time.timeAsDouble;
                last = PlayerCenter;
            }
            input.Command.Move = Vector2.zero;
        }

        // 2026-12-03: the vault over the top takes as long as its drawing (the one-hand ledge vault, 80+80+160 ms).
        [UnityTest] public IEnumerator TheVaultOverTakesItsDrawnTime()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<GrabTuning>("Assets/_Game/Data/GrabTuning.asset");
            Assert.That(tuning.WallMantleTime, Is.EqualTo(.32f));
            var defaults = ScriptableObject.CreateInstance<GrabTuning>();
            created.Add(defaults);
            Assert.That(defaults.WallMantleTime, Is.EqualTo(.32f), "the code default matches the asset");
            yield break;
        }

        // 2026-12-03: at the top she sprints on up until the corner is at her stomach (where the drawn vault grabs it, 0.575
        // above her middle), then vaults: the presentation says so with its progress and the corner, and she ends with her
        // middle 11 sprite px past the face (where the drawing's last cut stands).
        [UnityTest] public IEnumerator TheClimbRisesToTheCornerThenVaults()
        {
            yield return HangOnLowerWall(lid: false);   // the wall's left face x 5.5, its top y 225.5
            input.Command.Move = Vector2.up;
            for (int i = 0; i < 100 && !player.ClingPresentation.Vaulting; i++) yield return Step;
            var cling = player.ClingPresentation;
            Assert.That(cling.Vaulting, Is.True, "vaulting");
            Assert.That(cling.Ledge.x, Is.EqualTo(WallX).Within(1e-3f), "the face");
            Assert.That(cling.Ledge.y, Is.EqualTo(225.5f).Within(1e-3f), "the top");
            Assert.That(cling.VaultProgress, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(PlayerCenter.y, Is.EqualTo(225.5f - .575f).Within(.01f), "risen until the corner is at her stomach");
            float last = 0f;
            int steps = 0;
            while (player.Cling.IsClinging && steps++ < 60)
            {
                yield return Step;
                cling = player.ClingPresentation;
                if (!cling.Vaulting) break;
                Assert.That(cling.VaultProgress, Is.GreaterThanOrEqualTo(last), "the vault only goes forward");
                last = cling.VaultProgress;
            }
            input.Command.Move = Vector2.zero;
            Assert.That(last, Is.EqualTo(1f).Within(1e-4f), "the vault played to its end");
            Assert.That(steps * Time.fixedDeltaTime, Is.InRange(.32f, .38f), "for as long as its drawing");
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(PlayerCenter.x, Is.EqualTo(WallX + 11f / 24f).Within(.01f), "11 sprite px past the face");
            Assert.That(Lowest, Is.EqualTo(225.5f).Within(.05f));
        }

        // 2026-12-03: held up, the sprint runs straight into the climb over: no step stands still (that step showed the
        // still hang between the sprint and the vault).
        [UnityTest] public IEnumerator TheSprintRunsStraightIntoTheClimbOver()
        {
            yield return HangOnLowerWall(lid: false);
            input.Command.Move = Vector2.up;
            bool moved = false;
            for (int i = 0; i < 100 && !player.Cling.IsVaulting; i++)
            {
                yield return Step;
                if (player.Cling.LastMove != 0f) moved = true;
                else if (moved) Assert.Fail("stood still at step " + i + " (mantling " + player.Cling.IsMantling + ")");
            }
            input.Command.Move = Vector2.zero;
            Assert.That(player.Cling.IsVaulting, Is.True);
        }

        [UnityTest] public IEnumerator HoldingUpAtTheTopClimbsOntoIt()
        {
            yield return HangOnLowerWall(lid: false);
            yield return ClimbOver();
            Assert.That(climbBegan, Is.GreaterThanOrEqualTo(0), "began climbing over");
            Assert.That(climbEnded, Is.GreaterThanOrEqualTo(0), "let go on top");
            Assert.That(climbEnded - climbBegan, Is.InRange(.33, .48), "the rise to the corner and the vault");
            yield return Step; yield return Step;
            Assert.That(player.IsGrounded, Is.True, "standing on the wall top");
            Assert.That(Lowest, Is.EqualTo(225.5f).Within(.05f));
            Assert.That(PlayerCenter.x, Is.GreaterThan(5.5f), "over the top");
            Assert.That(player.Facing, Is.EqualTo(1f), "facing the way she climbed");
        }

        [UnityTest] public IEnumerator NoClimbWhenThereIsNoRoomOnTop()
        {
            yield return HangOnLowerWall();   // with the lid
            yield return Hold(Vector2.up, 1f);
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.IsMantling, Is.False);
            Assert.That(PlayerCenter.y, Is.EqualTo(225.5f - HalfHeight - Clearance).Within(.05f));
        }

        [UnityTest] public IEnumerator NoClimbBelowALedge()
        {
            yield return HangOnLowerWall(() => Block(new Vector2(5f, 224.5f), new Vector2(1f, .5f)));   // sticking out of the wall
            yield return Hold(Vector2.up, 1f);
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.IsMantling, Is.False);
        }

        [UnityTest] public IEnumerator TheHeldEnemyClimbsUpWithHer()
        {
            yield return ArenaHolding(false);
            Block(new Vector2(6f, 223f), new Vector2(1f, 5f));
            yield return Shift(new Vector2(WallX - .3f, 223f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            yield return ClimbOver();
            Assert.That(climbEnded, Is.GreaterThanOrEqualTo(0), "climbed over");
            yield return Step;
            Assert.That(player.Grab.IsHolding, Is.True);
            Assert.That(CarriedAt.y, Is.GreaterThan(225.5f), "carried up onto the top");
        }

        [UnityTest] public IEnumerator AHitDuringTheClimbLetsGo()
        {
            yield return HangOnLowerWall(lid: false);
            input.Command.Move = Vector2.up;
            for (int i = 0; i < 60 && !player.Cling.IsMantling; i++) yield return Step;
            Assert.That(player.Cling.IsMantling, Is.True);
            Assert.That(health.ApplyDirectedDamage(10, Vector2.left), Is.EqualTo(1));
            yield return null; yield return Step; yield return Step;
            input.Command.Move = Vector2.zero;
            Assert.That(player.Cling.IsMantling, Is.False);
            AssertReleased();
        }

        [UnityTest] public IEnumerator InputsDuringTheClimbAreDropped()
        {
            yield return HangOnLowerWall(lid: false);
            input.Command.Move = Vector2.up;
            for (int i = 0; i < 60 && !player.Cling.IsMantling; i++) yield return Step;
            Assert.That(player.Cling.IsMantling, Is.True);
            input.Command.JumpPressed = true;
            for (int i = 0; i < 30 && player.Cling.IsClinging; i++) yield return Step;
            input.Command.Move = Vector2.zero;
            Assert.That(player.IsWallKicking, Is.False, "no wall jump out of the climb");
            yield return Step; yield return Step;
            Assert.That(Lowest, Is.EqualTo(225.5f).Within(.05f), "finished climbing onto the top");
        }

        // Review fix: putting down (F) and throwing (attack) are dropped during the climb too; she still holds it on top.
        [UnityTest] public IEnumerator GrabAndThrowDuringTheClimbAreDropped()
        {
            yield return ArenaHolding(false);
            Block(new Vector2(6f, 223f), new Vector2(1f, 5f));
            yield return Shift(new Vector2(WallX - .3f, 223f));
            yield return Step;
            input.Command.Move = Vector2.up;
            for (int i = 0; i < 60 && !player.Cling.IsMantling; i++) yield return Step;
            Assert.That(player.Cling.IsMantling, Is.True);
            input.Command.GrabPressed = true;
            yield return null; yield return Step;
            input.Command.AttackPressed = true;
            yield return null; yield return Step;
            for (int i = 0; i < 30 && player.Cling.IsClinging; i++) yield return Step;
            input.Command.Move = Vector2.zero;
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(player.Grab.IsHolding, Is.True, "neither put down nor thrown during the climb");
        }

        // Review fix: a face shorter than her (the arena's 1-unit ledge side) is at its top end already: up climbs onto it.
        [UnityTest] public IEnumerator ClimbingUpFromAShortFace()
        {
            yield return Arena();
            yield return Shift(new Vector2(3.7f, 224f));   // the ledge's left side, x 4, y 223.5..224.5
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            input.Command.Move = Vector2.up;
            for (int i = 0; i < 100 && (player.Cling.IsClinging || i < 5); i++) yield return Step;
            input.Command.Move = Vector2.zero;
            yield return Step; yield return Step;
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(player.IsGrounded, Is.True, "standing on the ledge");
            Assert.That(Lowest, Is.EqualTo(224.5f).Within(.05f));
            Assert.That(PlayerCenter.x, Is.GreaterThan(4f));
        }

        [UnityTest] public IEnumerator HoldingDownAtTheEndOfAFloatingWallDropsOff()
        {
            yield return Arena(false);
            Block(new Vector2(6f, 228f), new Vector2(1f, 3f));   // a wall hanging in the air, y 226.5..229.5
            yield return Shift(new Vector2(WallX - .3f, 228f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            input.Command.Move = Vector2.down;
            for (int i = 0; i < 60 && player.Cling.IsClinging; i++) yield return Step;
            Assert.That(player.Cling.IsClinging, Is.False, "let go at the bottom end");
            float y = PlayerCenter.y;
            for (int i = 0; i < 10; i++) yield return Step;
            input.Command.Move = Vector2.zero;
            Assert.That(PlayerCenter.y, Is.LessThan(y - .2f), "falls");
        }

        [UnityTest] public IEnumerator ABoxChangingColourChangesTheGroup()
        {
            yield return HangOnLowerWall();
            Assert.That(player.Cling.Group, Is.EqualTo(0));
            Link(lowerWall, 3);
            yield return Step;
            yield return Step;
            Assert.That(player.Cling.Group, Is.EqualTo(3));
        }

        // 12-03 (user: 벽 내려가기 속도 2배로): down a wall goes at WallSlideSpeed (15), twice the climb; climbing and the
        // ceiling keep the crawl speed (7.5).
        [UnityTest] public IEnumerator SlidingDownAWallIsTwiceTheClimb()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<GrabTuning>("Assets/_Game/Data/GrabTuning.asset");
            Assert.That(tuning.SurfaceCrawlSpeed, Is.EqualTo(7.5f));
            Assert.That(tuning.WallSlideSpeed, Is.EqualTo(15f));
            var defaults = ScriptableObject.CreateInstance<GrabTuning>();
            created.Add(defaults);
            Assert.That(defaults.WallSlideSpeed, Is.EqualTo(15f), "the code default matches the asset");
            yield return ClingToWall();
            input.Command.Move = Vector2.up;
            yield return null; yield return Step; yield return Step;
            float up = player.Cling.LastMove;
            input.Command.Move = Vector2.down;
            yield return null; yield return Step; yield return Step;
            float down = player.Cling.LastMove;
            input.Command.Move = Vector2.zero;
            Assert.That(up, Is.EqualTo(7.5f * Time.fixedDeltaTime).Within(1e-4f), "climbing keeps the crawl speed");
            Assert.That(down, Is.EqualTo(-15f * Time.fixedDeltaTime).Within(1e-4f), "sliding down is twice as fast");
        }

        [UnityTest] public IEnumerator CeilingSlidesWithLeftAndRight()
        {
            yield return ClingArena();
            yield return Shift(new Vector2(-4f, CeilingY - .35f));
            yield return Settle(3);
            float start = PlayerCenter.x;
            yield return Hold(Vector2.right, .1f);
            Assert.That(PlayerCenter.x, Is.GreaterThan(start + .3f));
            Assert.That(player.Facing, Is.EqualTo(1f));
            float right = PlayerCenter.x;
            yield return Hold(Vector2.left, .1f);
            Assert.That(PlayerCenter.x, Is.LessThan(right - .3f));
            Assert.That(player.Facing, Is.EqualTo(-1f));
        }

        [UnityTest] public IEnumerator CrawlStopsAtTheFaceEnd()
        {
            yield return ClingToWall();
            yield return Hold(Vector2.up, 1f);
            Assert.That(PlayerCenter.y, Is.EqualTo(225.5f - HalfHeight - Clearance).Within(.05f));
            yield return Settle(10);
            Assert.That(player.Cling.IsClinging, Is.True, "stops, does not fall off");
        }

        [UnityTest] public IEnumerator CrawlStopsAgainstOtherTerrain()
        {
            yield return ClingToWall();
            Block(new Vector2(5f, 224.5f), new Vector2(1f, .5f));   // a ledge sticking out of the wall above
            yield return Hold(Vector2.up, 1f);
            Assert.That(PlayerCenter.y + HalfHeight, Is.LessThanOrEqualTo(224.26f));
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        [UnityTest] public IEnumerator CarriedEnemyFollowsTheCrawl()
        {
            yield return ClingToWall();
            float before = CarriedAt.y;
            yield return Hold(Vector2.up, .15f);
            yield return Step;
            Assert.That(CarriedAt.y, Is.GreaterThan(before + .5f));
        }

        // 12-03 (user: 벽 내려가기가 꾹 눌렀을 때 끊기는 기분): the crawl moves the body through the physics step, so the
        // drawn body glides in the frames between steps as a run does, instead of jumping 0.15 a step and holding still.
        [UnityTest] public IEnumerator CrawlingGlidesBetweenPhysicsSteps()
        {
            yield return ClingToWall();
            yield return Hold(Vector2.up, .2f);
            input.Command.Move = Vector2.down;
            yield return Step;
            yield return Step;
            int frames = 0, steps = 0, glides = 0;
            double lastStep = Time.fixedTimeAsDouble;
            float lastY = player.transform.position.y;
            while (steps < 6 && frames < 5000)
            {
                yield return null;
                frames++;
                float y = player.transform.position.y;
                if (Time.fixedTimeAsDouble != lastStep) { steps++; lastStep = Time.fixedTimeAsDouble; }
                else if (y < lastY - 1e-4f) glides++;
                lastY = y;
            }
            bool sliding = player.Cling.LastMove < 0f;
            input.Command.Move = Vector2.zero;
            Assert.That(sliding, Is.True, "still sliding down the wall when measured");
            if (frames <= steps + 1) Assert.Inconclusive($"{frames} frames for {steps} physics steps: no frame between them");
            Assert.That(glides, Is.GreaterThan(0), $"{frames} frames, {steps} steps: the drawn body moved only on physics steps");
        }

        // The carried enemy goes where she will be after the step, so it keeps its place beside her while she crawls.
        [UnityTest] public IEnumerator CarriedEnemyKeepsItsPlaceDuringTheCrawl()
        {
            yield return ClingToWall();
            yield return Settle(2);
            Vector2 rest = CarriedAt - PlayerCenter;
            input.Command.Move = Vector2.up;
            for (int i = 0; i < 4; i++) yield return Step;
            Vector2 moving = CarriedAt - PlayerCenter;
            bool crawling = player.Cling.LastMove > 0f;
            input.Command.Move = Vector2.zero;
            Assert.That(crawling, Is.True, "still climbing when measured");
            Assert.That(moving.x, Is.EqualTo(rest.x).Within(.02f));
            Assert.That(moving.y, Is.EqualTo(rest.y).Within(.02f));
        }

        [UnityTest] public IEnumerator ArrivingOnAWallHangsFacingAway()
        {
            yield return ClingToWall();
            Assert.That(player.Facing, Is.EqualTo(-1f));
            Assert.That(PlayerCenter.x, Is.EqualTo(WallX - player.GetComponent<CapsuleCollider2D>().bounds.extents.x - Clearance).Within(.05f));
            Vector2 at = PlayerCenter;
            yield return Settle(20);
            Assert.That(Vector2.Distance(PlayerCenter, at), Is.LessThan(.02f), "it does not fall");
            Assert.That(PlayerBody.bodyType, Is.EqualTo(RigidbodyType2D.Kinematic));
            Assert.That(player.Grab.IsHolding, Is.True);
        }

        [UnityTest] public IEnumerator ShiftFromAWallOntoTheCeilingHangsThere()
        {
            yield return ClingToWall();
            yield return Shift(new Vector2(-4f, CeilingY - .35f));
            yield return Settle(10);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.down));
            Assert.That(PlayerCenter.x, Is.EqualTo(-4f).Within(.1f));
            Assert.That(PlayerCenter.y, Is.EqualTo(CeilingY - player.GetComponent<CapsuleCollider2D>().bounds.extents.y - Clearance).Within(.05f));
            Assert.That(player.Grab.IsHolding, Is.True);
        }

        [UnityTest] public IEnumerator ShiftFromAWallOntoTheFloorStands()
        {
            yield return ClingToWall();
            yield return Shift(new Vector2(1f, 221f));
            yield return Settle(15);
            AssertReleased();
            Assert.That(PlayerCenter.x, Is.EqualTo(1f).Within(.1f));
            Assert.That(player.IsGrounded, Is.True);
        }

        [UnityTest] public IEnumerator SpaceAndShiftTogetherKeepTheNewHang()
        {
            yield return ClingToWall();
            input.Command.JumpPressed = true;
            yield return Shift(new Vector2(-4f, CeilingY - .35f));
            yield return Settle(5);
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.down));
        }

        [UnityTest] public IEnumerator LeavingFromADomainKillsWithoutMoving()
        {
            yield return ArenaHolding();
            hazard = new Field { Area = new Rect(-2f, FloorTop, 4f, 3f) };
            GlitchHazards.Add(hazard);
            yield return Shift(new Vector2(6f, 225f));
            yield return Step;
            Assert.That(health.IsAlive, Is.False);
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.2f));
        }

        [UnityTest] public IEnumerator ArrivingOnACeilingHangsAndCarriesBelow()
        {
            yield return ClingArena();
            yield return Shift(new Vector2(-4f, CeilingY - .35f));
            yield return Settle(3);
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.down));
            Assert.That(CarriedAt.y, Is.LessThan(PlayerCenter.y), "carried below");
            Assert.That(held.GetComponent<Collider2D>().bounds.max.y, Is.LessThanOrEqualTo(CeilingY + .01f));
        }

        // ── 2026-12-02: Space on a wall kicks off it (user: 벽에 붙었을때 스페이스로 점프) ──────────────

        // A floor and the wall alone (no ceiling block in the kick's way); she hangs on its left face.
        private IEnumerator ClingToBareWall(float y = 223f, bool holding = false)
        {
            if (holding) yield return ArenaHolding(false); else yield return Arena(false);
            Block(new Vector2(6f, 223f), new Vector2(1f, 5f));
            yield return Shift(new Vector2(WallX - .3f, y));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.left));
            // No cursor (the keyboard alone) from here: a wall jump is the plain kick away (12-03; with a cursor it
            // goes toward it, see TheWallJumpGoesTowardTheCursor).
            input.Command.HasAim = false;
        }

        private float kickPeak;
        // Presses Space (held, or let go in the same frame) and records the highest body center before she falls.
        private IEnumerator KickAndTrackPeak(bool tap = false)
        {
            input.Command.JumpPressed = true; input.Command.JumpHeld = !tap; input.Command.JumpReleased = tap;
            yield return null;
            input.Command.JumpReleased = false;
            kickPeak = float.NegativeInfinity;
            for (int i = 0; i < 80; i++)
            {
                yield return Step;
                kickPeak = Mathf.Max(kickPeak, PlayerCenter.y);
                if (i > 2 && player.Motor.Velocity.y < 0f) break;
            }
        }

        [UnityTest] public IEnumerator SpaceKicksOffTheWall()
        {
            yield return ClingToBareWall();
            float start = PlayerCenter.y;
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step;
            AssertReleased();
            Assert.That(player.Motor.Velocity.x, Is.EqualTo(-15f).Within(.01f), "kicked away from the wall at run speed");
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0f));
            Assert.That(player.Facing, Is.EqualTo(-1f), "facing away from the wall");
            float peak = PlayerCenter.y;
            for (int i = 0; i < 80 && player.Motor.Velocity.y >= 0f; i++) { yield return Step; peak = Mathf.Max(peak, PlayerCenter.y); }
            Assert.That(peak - start, Is.EqualTo(4f).Within(.15f), "a held jump's height");
        }

        // 2026-12-03 (user: 벽에서 점프 시 마우스 방향으로): with a cursor the kick goes toward it, within the plain kick's
        // sideways speed and a jump's speed, facing the way it goes, and its sideways speed holds through the lock.
        [UnityTest] public IEnumerator TheWallJumpGoesTowardTheCursor()
        {
            yield return ClingToBareWall();
            yield return Aim(PlayerCenter + new Vector2(-3f, 3f));   // up and away at 45 degrees
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step;
            AssertReleased();
            Assert.That(player.Motor.Velocity.x, Is.EqualTo(-15f).Within(.01f), "sideways at the plain kick's speed");
            Assert.That(player.Motor.Velocity.y, Is.InRange(12f, 15f), "up as fast, less a step of gravity");
            Assert.That(player.Facing, Is.EqualTo(-1f), "facing the way it goes");
            yield return Step;
            Assert.That(player.Motor.Velocity.x, Is.EqualTo(-15f).Within(.01f), "held through the lock");
        }

        [UnityTest] public IEnumerator AimingIntoTheWallJumpsUpAlongIt()
        {
            yield return ClingToBareWall();
            float start = PlayerCenter.y, x = PlayerCenter.x;
            yield return Aim(PlayerCenter + new Vector2(2f, 1f));   // into the wall, a little up
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step;
            AssertReleased();
            Assert.That(player.Motor.Velocity.x, Is.EqualTo(0f).Within(.01f), "nothing into the wall");
            float peak = PlayerCenter.y;
            for (int i = 0; i < 80 && player.Motor.Velocity.y >= 0f; i++) { yield return Step; peak = Mathf.Max(peak, PlayerCenter.y); }
            Assert.That(peak - start, Is.EqualTo(4f).Within(.15f), "a held jump's height, up along the wall");
            Assert.That(PlayerCenter.x, Is.EqualTo(x).Within(.05f), "stayed beside the wall");
        }

        [UnityTest] public IEnumerator AimingDownLeapsDownAndAway()
        {
            yield return ClingToBareWall(224f);
            yield return Aim(PlayerCenter + new Vector2(-3f, -3f));
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step;
            AssertReleased();
            Assert.That(player.Motor.Velocity.x, Is.EqualTo(-15f).Within(.01f), "away at the plain kick's speed");
            Assert.That(player.Motor.Velocity.y, Is.LessThan(-14f), "down as fast");
        }

        [UnityTest] public IEnumerator ATappedWallJumpIsLow()
        {
            yield return ClingToBareWall();
            float start = PlayerCenter.y;
            yield return KickAndTrackPeak(tap: true);
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(kickPeak - start, Is.EqualTo(1f).Within(.15f), "a tapped jump's height");
        }

        [UnityTest] public IEnumerator TheKickHoldsItsSpeedThenAirControlReturns()
        {
            yield return ClingToBareWall();
            input.Command.Move = Vector2.right;   // pushing back toward the wall throughout
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null;
            int held = 0;
            for (int i = 0; i < 20; i++)
            {
                yield return Step;
                if (Mathf.Abs(player.Motor.Velocity.x + 15f) > .01f) break;
                held++;
                Assert.That(player.Facing, Is.EqualTo(-1f), "still facing away while the kick holds");
            }
            Assert.That(held, Is.InRange(7, 9), "0.15 s of 0.02 s steps");
            Assert.That(player.IsWallKicking, Is.False);
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(-14f), "air control turns her back toward the wall");
            yield return null;
            Assert.That(player.Facing, Is.EqualTo(1f), "then she faces where she pushes");
        }

        [UnityTest] public IEnumerator AWallJumpFromTheBottomOfTheWallStillJumps()
        {
            yield return ClingToBareWall(221.3f);   // as low as the wall goes, nearly touching the floor
            float start = PlayerCenter.y;
            yield return KickAndTrackPeak();
            Assert.That(kickPeak - start, Is.GreaterThan(3.8f), "not swallowed by the floor below");
        }

        [UnityTest] public IEnumerator DownAndSpaceStillKicks()
        {
            yield return ClingToBareWall();
            input.Command.Move = Vector2.down;
            float start = PlayerCenter.y;
            yield return KickAndTrackPeak();
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(kickPeak - start, Is.GreaterThan(3.5f), "there is no plain letting go of a wall");
        }

        [UnityTest] public IEnumerator MashingSpaceKicksOnce()
        {
            yield return ClingToBareWall();
            float start = PlayerCenter.y;
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null;
            input.Command.JumpPressed = true;   // mashed again
            yield return KickAndTrackPeak();
            Assert.That(kickPeak - start, Is.InRange(3.8f, 4.15f), "one jump's height, not two");
            for (int i = 0; i < 40 && !player.IsGrounded; i++)
            {
                Assert.That(player.Motor.Velocity.y, Is.LessThan(.5f), "no second jump in the air");
                yield return Step;
            }
        }

        [UnityTest] public IEnumerator SpaceOnTheCeilingStillDrops()
        {
            yield return Arena(false);
            Block(new Vector2(-4f, 226f), new Vector2(4f, .5f));
            yield return Shift(new Vector2(-4f, CeilingY - .35f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.down));
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step;
            AssertReleased();
            Assert.That(player.IsWallKicking, Is.False);
            for (int i = 0; i < 20; i++)
            {
                Assert.That(player.Motor.Velocity.y, Is.LessThan(.5f), "drops, never jumps");
                yield return Step;
            }
        }

        [UnityTest] public IEnumerator AHitDuringTheKickKnocksBack()
        {
            yield return ClingToBareWall();
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step;
            Assert.That(player.IsWallKicking, Is.True);
            Assert.That(health.ApplyDirectedDamage(1, Vector2.right), Is.EqualTo(1));
            yield return Step;
            Assert.That(player.IsWallKicking, Is.False, "the hit ends the kick");
            float until = Time.realtimeSinceStartup + 1f;
            while (player.Motor.Velocity.x <= 0f && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f), "pushed the way the hit came from, not the kick's way");
        }

        [UnityTest] public IEnumerator HoldingAnEnemyCanWallJump()
        {
            yield return ClingToBareWall(holding: true);
            float start = PlayerCenter.y;
            yield return KickAndTrackPeak();
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(player.Grab.IsHolding, Is.True, "still carrying it");
            Assert.That(kickPeak - start, Is.GreaterThan(3.8f));
        }

        [UnityTest] public IEnumerator ASpacePressedWithTheTeleportDoesNotKick()
        {
            yield return Arena(false);
            Block(new Vector2(6f, 223f), new Vector2(1f, 5f));
            input.Command.JumpPressed = input.Command.JumpHeld = true;   // the same frame as the Shift onto the wall
            yield return Shift(new Vector2(WallX - .3f, 223f));
            input.Command.JumpHeld = false;
            yield return Settle(10);
            Assert.That(player.Cling.IsClinging, Is.True, "the press was for the floor, not the hang");
            Assert.That(player.IsWallKicking, Is.False);
        }

        [UnityTest] public IEnumerator ClingStaysAfterAThrow()
        {
            yield return ClingToWall();
            yield return Aim(PlayerCenter + new Vector2(-4f, 1f));
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null; yield return Step;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;   // after the throw's wind-up
            while (player.Grab.IsHolding && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Grab.IsHolding, Is.False);
            Assert.That(held.GetComponent<ILaunchable>().IsLaunched, Is.True);
            yield return Settle(10);
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        [UnityTest] public IEnumerator ClingStaysAfterPuttingDown()
        {
            yield return ClingToWall();
            yield return PressF();
            Assert.That(player.Grab.IsHolding, Is.False);
            yield return Settle(10);
            Assert.That(player.Cling.IsClinging, Is.True);
        }

        [UnityTest] public IEnumerator MovingInputDoesNotMoveWhileClinging()
        {
            yield return ClingToWall();
            Vector2 at = PlayerCenter;
            input.Command.Move = Vector2.right;
            yield return new WaitForSeconds(.3f);
            Assert.That(Vector2.Distance(PlayerCenter, at), Is.LessThan(.02f));
            Assert.That(player.Facing, Is.EqualTo(-1f));
        }

        [UnityTest] public IEnumerator ALightHitDropsTheCling()
        {
            yield return ClingToWall();
            Assert.That(health.ApplyDirectedDamage(1, Vector2.left, true), Is.EqualTo(1));
            yield return null; yield return Step;
            AssertReleased();
        }

        [UnityTest] public IEnumerator AHitDropsTheClingAndKnocksBack()
        {
            yield return ClingToWall();
            Assert.That(health.ApplyDirectedDamage(10, Vector2.left), Is.EqualTo(1));
            yield return null; yield return Step; yield return Step;
            AssertReleased();
            Assert.That(player.Motor.Velocity.x, Is.LessThan(-1f), "pushed away");
        }

        [UnityTest] public IEnumerator AControlLockReleasesTheCling()
        {
            yield return ClingToWall();
            using (player.AcquireControlLock()) yield return null;
            AssertReleased();
        }

        [UnityTest] public IEnumerator ARestTransferReleasesTheCling()
        {
            yield return ClingToWall();
            Assert.That(player.BeginScriptedTransfer(), Is.True);
            Assert.That(player.Cling.IsClinging, Is.False);
            player.EndScriptedTransfer(true);
            yield return Step;
            AssertReleased();
        }

        [UnityTest] public IEnumerator DisablingReleasesTheCling()
        {
            yield return ClingToWall();
            player.gameObject.SetActive(false);
            player.gameObject.SetActive(true);
            yield return Step;
            AssertReleased();
        }

        [UnityTest] public IEnumerator DyingReleasesTheCling()
        {
            yield return ClingToWall();
            health.ApplyDamage(health.CurrentHealth);
            yield return null; yield return Step;
            AssertReleased();
        }

        [UnityTest] public IEnumerator AttackWithEmptyHandsLetsGoThenSwings()
        {
            yield return ClingToWall();
            yield return PressF();
            yield return Settle(10);
            input.Command.AttackPressed = true;
            yield return null; yield return Step;
            AssertReleased();
            Assert.That(player.Combat.IsAttacking, Is.True);
        }

        [UnityTest] public IEnumerator ADownGlitchFromAClingStillBurrowsAndReturns()
        {
            yield return ClingToWall();
            yield return PressF();
            var dummy = Patrol(3f, "TrainingDummy", .42f);
            yield return Settle(10);
            yield return Shift((Vector2)dummy.GetComponent<Collider2D>().bounds.center + Vector2.down * .6f);
            yield return Step;
            Assert.That(player.IsUnderground, Is.True);
            Assert.That(player.Cling.IsClinging, Is.False);
            input.Command.JumpPressed = true;
            yield return null; yield return Step; yield return Step;
            Assert.That(player.IsUnderground, Is.False);
            AssertReleased();
        }

        private CapsuleCollider2D Capsule => player.GetComponent<CapsuleCollider2D>();
        private Vector2 Root => player.GetComponent<Rigidbody2D>().position;
        private Vector2 CenterAt(Vector2 destination) => destination + ((Vector2)Capsule.bounds.center - Root);
        private float HalfW => Capsule.bounds.extents.x;
        private float HalfH => Capsule.bounds.extents.y;

        private bool Find(Vector2 cursor, out SurfaceAim aim, System.Predicate<SurfaceAim> usable = null) =>
            SurfaceUtility.TryFind(cursor, Capsule, Root, Radius, Gap, Terrain, 0, usable, overlaps, out aim);

        private void Viewer() => player = Spawn(new Vector2(-30f, 230f));

        private static void Near(Vector2 actual, Vector2 expected) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(.01f), $"{actual} vs {expected}");

        [Test] public void FloorTopUnderTheCursor()
        {
            Viewer();
            var floor = Block(new Vector2(0f, 200f), new Vector2(10f, 1f));
            Assert.That(Find(new Vector2(1f, 201f), out var aim), Is.True);
            Assert.That(aim.Normal, Is.EqualTo(Vector2.up));
            Assert.That(aim.Surface.gameObject, Is.SameAs(floor));
            Near(CenterAt(aim.Destination), new Vector2(1f, 200.5f + HalfH + Gap));
        }

        [Test] public void CeilingBottomAndBothWallSides()
        {
            Viewer();
            Block(new Vector2(0f, 205f), new Vector2(2f, 6f));
            Assert.That(Find(new Vector2(0f, 201.6f), out var below), Is.True);
            Assert.That(below.Normal, Is.EqualTo(Vector2.down));
            Near(CenterAt(below.Destination), new Vector2(0f, 202f - HalfH - Gap));
            Assert.That(Find(new Vector2(-1.4f, 205f), out var left), Is.True);
            Assert.That(left.Normal, Is.EqualTo(Vector2.left));
            Near(CenterAt(left.Destination), new Vector2(-1f - HalfW - Gap, 205f));
            Assert.That(Find(new Vector2(1.4f, 205f), out var right), Is.True);
            Assert.That(right.Normal, Is.EqualTo(Vector2.right));
            Near(CenterAt(right.Destination), new Vector2(1f + HalfW + Gap, 205f));
        }

        [Test] public void CursorInsideTheTerrainTakesTheNearestFace()
        {
            Viewer();
            Block(new Vector2(0f, 205f), new Vector2(2f, 6f));
            Assert.That(Find(new Vector2(.8f, 205f), out var aim), Is.True);
            Assert.That(aim.Normal, Is.EqualTo(Vector2.right));
        }

        [Test] public void OneWayPlatformOnlyItsTop()
        {
            Viewer();
            Block(new Vector2(0f, 205f), new Vector2(4f, .5f), true);
            Assert.That(Find(new Vector2(0f, 204.6f), out var aim), Is.True);
            Assert.That(aim.Normal, Is.EqualTo(Vector2.up), "never its underside");
        }

        [Test] public void ClosedGateFacesAreNotSurfaces()
        {
            Viewer();
            Block(new Vector2(0f, 205f), new Vector2(.3f, 4f)).AddComponent<Barrier>();
            Physics2D.SyncTransforms();
            Assert.That(Find(new Vector2(-.6f, 205f), out _), Is.False);
        }

        [Test] public void DestinationStaysWithinTheFaceEnds()
        {
            Viewer();
            Block(new Vector2(0f, 200f), new Vector2(10f, 1f));
            Assert.That(Find(new Vector2(4.7f, 201f), out var aim), Is.True);
            Assert.That(aim.Normal, Is.EqualTo(Vector2.up));
            Assert.That(CenterAt(aim.Destination).x, Is.EqualTo(5f - HalfW - Gap).Within(.01f));
        }

        [Test] public void NothingWithinRadius()
        {
            Viewer();
            Block(new Vector2(0f, 200f), new Vector2(10f, 1f));
            Assert.That(Find(new Vector2(0f, 210f), out _), Is.False);
        }

        private static void Link(GameObject terrain, int group)
        {
            var link = terrain.GetComponent<TerrainLink>() ?? terrain.AddComponent<TerrainLink>();
            var so = new SerializedObject(link);
            so.FindProperty("group").intValue = group;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [Test] public void OnlyFacesOfTheStandingColourAreFound()
        {
            Viewer();
            Link(Block(new Vector2(0f, 205f), new Vector2(2f, 6f)), 2);
            var cursor = new Vector2(-1.4f, 205f);
            Assert.That(SurfaceUtility.TryFind(cursor, Capsule, Root, Radius, Gap, Terrain, 1, null, overlaps, out _), Is.False);
            Assert.That(SurfaceUtility.TryFind(cursor, Capsule, Root, Radius, Gap, Terrain, 2, null, overlaps, out var aim), Is.True);
            Assert.That(aim.Normal, Is.EqualTo(Vector2.left));
        }

        [Test] public void UnmarkedTerrainIsColourZero()
        {
            Viewer();
            var box = Block(new Vector2(0f, 205f), new Vector2(2f, 6f));
            Assert.That(TerrainLink.GroupOf(box.GetComponent<Collider2D>()), Is.Zero);
            Assert.That(SurfaceUtility.TryFind(new Vector2(-1.4f, 205f), Capsule, Root, Radius, Gap, Terrain, 0, null, overlaps, out _), Is.True);
            Assert.That(SurfaceUtility.TryFind(new Vector2(-1.4f, 205f), Capsule, Root, Radius, Gap, Terrain, 1, null, overlaps, out _), Is.False);
        }

        [Test] public void UsableFacePreferredOverTheNearest()
        {
            Viewer();
            Block(new Vector2(0f, 200f), new Vector2(10f, 1f));
            Assert.That(Find(new Vector2(4.7f, 201f), out var other, a => a.Normal != Vector2.up), Is.True);
            Assert.That(other.Normal, Is.EqualTo(Vector2.right));
            Assert.That(Find(new Vector2(4.7f, 201f), out var none, a => false), Is.True, "still reported to explain why");
            Assert.That(none.Normal, Is.EqualTo(Vector2.up));
        }
    }
}
#endif
