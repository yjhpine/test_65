#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ActionPlatformer.Environment;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // 2026-11-30 (user request): terrain teleports on tilemaps reach only tiles of the type stood on.
    public sealed class TileSurfaceTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>(16);
        private PlayerUnit player;
        private Driver input;
        private Camera camera;
        private Tilemap map;
        private TerrainTile one, two;
        private float timeScale, fixedStep;
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();
        private const float Gap = .15f;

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

        [SetUp] public void Save() { timeScale = Time.timeScale; fixedStep = Time.fixedDeltaTime; }

        [TearDown] public void Cleanup()
        {
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
            Time.timeScale = timeScale; Time.fixedDeltaTime = fixedStep;
        }

        // A tilemap with merged (composite) colliders, cells 1 x 1 from the world origin, far from other tests.
        private void Grid()
        {
            var grid = new GameObject("Tile test grid", typeof(Grid));
            created.Add(grid);
            grid.transform.position = new Vector3(0f, 300f, 0f);
            var go = new GameObject("Tiles", typeof(Tilemap));
            go.transform.SetParent(grid.transform, false);
            map = go.GetComponent<Tilemap>();
            go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
            go.AddComponent<TilemapCollider2D>().compositeOperation = Collider2D.CompositeOperation.Merge;
            go.AddComponent<CompositeCollider2D>().geometryType = CompositeCollider2D.GeometryType.Polygons;
            one = TerrainTile.Create(1, Color.cyan); two = TerrainTile.Create(2, Color.magenta);
            created.Add(one); created.Add(two);
        }

        // Cells x0..x1, y0..y1 (inclusive), in grid coordinates (world y = 300 + cell y).
        private void Paint(TileBase tile, int x0, int x1, int y0, int y1)
        {
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) map.SetTile(new Vector3Int(x, y, 0), tile);
        }

        private void Bake()
        {
            map.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
            map.GetComponent<CompositeCollider2D>().GenerateGeometry();
            Physics2D.SyncTransforms();
        }

        private static Vector2 W(float x, float y) => new Vector2(x, 300f + y);

        private IEnumerator Spawn(float x)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(x, 300.85f, 0f), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Tile test camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(x, 303f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            yield return null;
            for (int i = 0; i < 6; i++) yield return Step;
        }

        private IEnumerator Aim(Vector2 world)
        {
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(world);
            yield return null;
        }

        private IEnumerator Shift(Vector2 world)
        {
            yield return Aim(world);
            input.Command.GlitchPressed = true;
            yield return null; yield return Step; yield return Step;
        }

        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;

        [UnityTest] public IEnumerator TileFacesOfTheTypeAreFoundAsRuns()
        {
            Grid();
            Paint(one, 0, 9, -1, -1);     // a floor of type 1, top at y 0
            Paint(two, 10, 10, 0, 5);     // a wall of type 2 standing at its end
            Bake();
            yield return Spawn(-20f);
            var body = player.GetComponent<CapsuleCollider2D>();
            int mask = 1;
            Assert.That(SurfaceUtility.TryFind(W(5f, .3f), body, player.Motor.Position, 1.5f, Gap, mask, 1, null, overlaps, out var floor), Is.True);
            Assert.That(floor.Normal, Is.EqualTo(Vector2.up));
            Assert.That(floor.Group, Is.EqualTo(1));
            Assert.That(floor.Surface, Is.SameAs(map.GetComponent<CompositeCollider2D>()));
            Assert.That(floor.Span.min.x, Is.EqualTo(0f).Within(1e-3f), "the run covers the whole floor");
            Assert.That(floor.Span.max.x, Is.EqualTo(10f).Within(1e-3f));
            Assert.That(floor.Destination.x, Is.EqualTo(5f).Within(.01f));
            Assert.That(SurfaceUtility.TryFind(W(9.7f, 3f), body, player.Motor.Position, 1.5f, Gap, mask, 1, null, overlaps, out _), Is.False,
                "the wall is another type");
            Assert.That(SurfaceUtility.TryFind(W(9.7f, 3f), body, player.Motor.Position, 1.5f, Gap, mask, 2, null, overlaps, out var wall), Is.True);
            Assert.That(wall.Normal, Is.EqualTo(Vector2.left));
            Assert.That(wall.Span.min.y, Is.EqualTo(300f).Within(1e-3f)); Assert.That(wall.Span.max.y, Is.EqualTo(306f).Within(1e-3f));
        }

        [UnityTest] public IEnumerator OnTilesOnlyTheTypeUnderFootIsReached()
        {
            Grid();
            Paint(one, -5, 4, -1, -1);    // type 1 under the player
            Paint(two, 5, 14, -1, -1);    // type 2 further right
            Paint(two, -4, -1, 4, 4);     // a type 2 ledge
            Paint(one, 2, 5, 4, 4);       // a type 1 ledge
            Bake();
            yield return Spawn(0f);
            Assert.That(player.IsGrounded, Is.True);
            yield return Aim(W(-2.5f, 5.2f));
            Assert.That(player.GlitchPreview.Visible, Is.False, "type 2 while standing on type 1");
            yield return Shift(W(3.5f, 5.2f));
            yield return Step;
            Assert.That(PlayerCenter.y, Is.GreaterThan(305f), "on the type 1 ledge");
            Assert.That(PlayerCenter.x, Is.EqualTo(3.5f).Within(.1f));
        }

        [UnityTest] public IEnumerator StandingOnTheOtherTypeChangesWhatIsReached()
        {
            Grid();
            Paint(one, -5, 4, -1, -1);
            Paint(two, 5, 14, -1, -1);
            Paint(two, 8, 11, 4, 4);      // a type 2 ledge above the type 2 floor
            Bake();
            yield return Spawn(9f);
            yield return Aim(W(9.5f, 5.2f));
            Assert.That(player.GlitchPreview.Visible, Is.True, "standing on type 2 now");
            Assert.That(player.GlitchPreview.CanExecute, Is.True);
        }

        // A monster standing on the tiles, its FSM off so it stays put.
        private ActionPlatformer.Units.Features.UnitHealth Enemy(float x)
        {
            var parent = new GameObject("Tile test enemy"); parent.SetActive(false); created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector3(x, 300.52f, 0f), Quaternion.identity, parent.transform);
            var unit = instance.GetComponent<ActionPlatformer.Units.Unit>();
            var definition = Object.Instantiate(unit.Definition); created.Add(definition);
            var data = new SerializedObject(definition); data.FindProperty("fsm").objectReferenceValue = null; data.ApplyModifiedPropertiesWithoutUndo();
            var link = new SerializedObject(unit); link.FindProperty("definition").objectReferenceValue = definition; link.ApplyModifiedPropertiesWithoutUndo();
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return instance.GetComponent<ActionPlatformer.Units.Features.UnitHealth>();
        }

        // 2026-12-01 (user: 튜닝랩에서 잠복 글리치 안됨): burrowing under a monster works on a tile floor too. The floor is
        // the run of tiles open on top under it, so the burrow moves and rises within that run.
        [UnityTest] public IEnumerator BurrowingWorksOnATileFloorWithinItsRun()
        {
            Grid();
            Paint(one, -5, 14, -1, -1);   // the floor, top at y 0
            Paint(two, 9, 9, 0, 3);       // a pillar on it: the run under the monster ends at x 9
            Bake();
            yield return Spawn(0f);
            var enemy = Enemy(5f);
            for (int i = 0; i < 4; i++) yield return Step;
            var request = new GlitchRequest { Target = enemy, Direction = GlitchDirection.Down };
            Assert.That(player.Glitch.TryExecute(request, Time.timeAsDouble), Is.True, "burrows under the monster on the tiles");
            Assert.That(player.Glitch.IsUnderground, Is.True);
            Assert.That(player.Glitch.GroundMarkerPosition.y, Is.EqualTo(300f).Within(.01f), "the marker sits on the tiles' top");
            for (int i = 0; i < 200; i++) player.Glitch.MoveUnderground(1f, .02f);
            float half = player.GetComponent<CapsuleCollider2D>().bounds.extents.x;
            Assert.That(player.Glitch.GroundMarkerPosition.x, Is.EqualTo(9f - half).Within(.01f), "stops where the pillar closes the run");
            for (int i = 0; i < 40; i++) player.Glitch.MoveUnderground(-1f, .02f);
            Assert.That(player.Glitch.TryEmerge(), Is.True, "rises out of the tiles");
            Physics2D.SyncTransforms();
            Assert.That(player.GetComponent<CapsuleCollider2D>().bounds.min.y, Is.GreaterThanOrEqualTo(300f - .01f), "standing on the floor");
        }

        // ── 2026-12-03 (user: 이어지게 바꾸는데 순간이동 갈 수 있는 타일도 갱신되게): a hang carries on across tile
        // types; the type kept is the one that last started touching her, and the terrain teleport follows it. ──

        private const float Eps = 1e-3f;
        private Bounds Body => player.GetComponent<CapsuleCollider2D>().bounds;

        // Hanging on the left face of a wall at x 6: type 1 up to y 4, then type 2 up to y 9.
        private IEnumerator HangOnTwoTypeWall(bool ledge = false)
        {
            Grid();
            Paint(one, -5, 14, -1, -1);
            Paint(one, 6, 6, 0, 3);
            Paint(two, 6, 6, 4, 8);
            Paint(one, 6, 7, 10, 10);   // a lid: no room on the wall top (y 9), so climbing stops at its end (12-03)
            if (ledge) Paint(two, 1, 3, 6, 6);   // a type 2 ledge to the left, top at y 7
            Bake();
            yield return Spawn(0f);
            yield return Shift(W(5.9f, 2f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.left));
            Assert.That(player.Cling.Group, Is.EqualTo(1));
        }

        // Climbs step by step until type 2 is kept; each step the type is 2 exactly when her top has entered it.
        private IEnumerator ClimbUntilTypeTwo()
        {
            input.Command.Move = Vector2.up;
            bool switched = false;
            for (int i = 0; i < 100 && !switched; i++)
            {
                yield return Step;
                float top = Body.max.y;
                Assert.That(player.Cling.Group, Is.EqualTo(top > 304f + Eps ? 2 : 1), $"climbing, top {top}");
                switched = player.Cling.Group == 2;
            }
            input.Command.Move = Vector2.zero;
            Assert.That(switched, Is.True, "reached the type 2 tiles");
        }

        [UnityTest] public IEnumerator CrawlingCrossesWhereTheTileTypeChanges()
        {
            yield return HangOnTwoTypeWall();
            input.Command.Move = Vector2.up;
            yield return new WaitForSeconds(1f);
            input.Command.Move = Vector2.zero;
            yield return Step;
            float half = Body.extents.y;
            Assert.That(PlayerCenter.y, Is.EqualTo(309f - half - Gap).Within(.05f), "climbs past the change to the wall's top");
            Assert.That(player.Cling.Group, Is.EqualTo(2));
        }

        [UnityTest] public IEnumerator TheTypeChangesWhenANewTileFirstTouches()
        {
            yield return HangOnTwoTypeWall();
            yield return ClimbUntilTypeTwo();
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(Body.min.y, Is.LessThan(304f), "still straddling the change");
            Assert.That(player.Cling.Group, Is.EqualTo(2), "straddling keeps the newly touched type");
            input.Command.Move = Vector2.up;
            yield return new WaitForSeconds(1f);
            input.Command.Move = Vector2.down;
            bool back = false;
            for (int i = 0; i < 100 && !back; i++)
            {
                yield return Step;
                float bottom = Body.min.y;
                Assert.That(player.Cling.Group, Is.EqualTo(bottom < 304f - Eps ? 1 : 2), $"sliding down, bottom {bottom}");
                back = player.Cling.Group == 1;
            }
            input.Command.Move = Vector2.zero;
            Assert.That(back, Is.True, "type 1 again once her feet reach it");
        }

        [UnityTest] public IEnumerator TheTeleportFollowsTheTouchedType()
        {
            yield return HangOnTwoTypeWall(ledge: true);
            yield return Aim(W(2.5f, 7.3f));
            Assert.That(player.GlitchPreview.Visible, Is.False, "hanging on type 1: the type 2 ledge is not a target");
            yield return ClimbUntilTypeTwo();
            yield return new WaitForSeconds(1f);   // past the teleport's cooldown
            yield return Aim(W(2.5f, 7.3f));
            Assert.That(player.GlitchPreview.Visible, Is.True, "touching type 2 now");
            Assert.That(player.GlitchPreview.CanExecute, Is.True);
        }

        [UnityTest] public IEnumerator CeilingCrawlCrossesTileTypes()
        {
            Grid();
            Paint(one, -5, 14, -1, -1);
            Paint(one, -2, 1, 5, 5);      // the ceiling: type 1 from x -2 ...
            Paint(two, 2, 6, 5, 5);       // ... then type 2 to x 7, its underside at y 5
            Bake();
            yield return Spawn(0f);
            yield return Shift(W(-.5f, 4.6f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.down));
            input.Command.Move = Vector2.right;
            yield return new WaitForSeconds(1f);
            input.Command.Move = Vector2.zero;
            yield return Step;
            Assert.That(PlayerCenter.x, Is.EqualTo(7f - Body.extents.x - Gap).Within(.05f), "crawls past the change to the ceiling's end");
            Assert.That(player.Cling.Group, Is.EqualTo(2));
        }

        // A tile sticking out of the wall toward her ends the face there, as before.
        [UnityTest] public IEnumerator TileCrawlStopsUnderATileStickingOut()
        {
            Grid();
            Paint(one, -5, 14, -1, -1);
            Paint(one, 6, 6, 0, 8);
            Paint(one, 5, 5, 5, 5);
            Bake();
            yield return Spawn(0f);
            yield return Shift(W(5.9f, 2f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            input.Command.Move = Vector2.up;
            yield return new WaitForSeconds(1f);
            input.Command.Move = Vector2.zero;
            yield return Step;
            // Exact: without the exposed-side rule the overlap check would stop her one step later, at ~304.9.
            Assert.That(Body.max.y, Is.EqualTo(305f - Gap).Within(.01f));
            Assert.That(player.Cling.Group, Is.EqualTo(1));
        }

        // 12-03 (user: 플레이어가 마지막으로 닿은 타일맵 로그로 띄워줘): a Console line when the tile type she last touched
        // changes — under her feet, or the tile that last set the kept type while hanging.
        [UnityTest] public IEnumerator TheLastTouchedTileIsLogged()
        {
            LogAssert.Expect(LogType.Log, new Regex(@"^\[닿은 타일\] 바닥 · .*\(종류 1\) · 칸 \(-?\d+, -1\)"));
            LogAssert.Expect(LogType.Log, new Regex(@"^\[닿은 타일\] 벽 · .*\(종류 1\) · 칸 \(6, [12]\)"));
            LogAssert.Expect(LogType.Log, new Regex(@"^\[닿은 타일\] 벽 · .*\(종류 2\) · 칸 \(6, 4\)"));
            yield return HangOnTwoTypeWall();
            yield return ClimbUntilTypeTwo();
            yield return null;
        }

        // Every new touch logs, not only a change of type (user: 콘솔에 로그 뜨게): landing again on the same tiles logs again.
        [UnityTest] public IEnumerator LandingAgainLogsTheTileAgain()
        {
            var floor = new Regex(@"^\[닿은 타일\] 바닥 · .*\(종류 1\)");
            LogAssert.Expect(LogType.Log, floor);
            LogAssert.Expect(LogType.Log, floor);
            Grid();
            Paint(one, -5, 14, -1, -1);
            Bake();
            yield return Spawn(0f);
            input.Command.JumpPressed = true;   // a tap jump
            yield return null;
            for (int i = 0; i < 40; i++) yield return Step;
            Assert.That(player.IsGrounded, Is.True, "landed again");
            yield return null;
        }

        // The end of a one-tile-thick platform is shorter than her: she can hang there (as before) but not crawl.
        [UnityTest] public IEnumerator AShortTileFaceStillHolds()
        {
            Grid();
            Paint(one, -5, 14, -1, -1);
            Paint(one, 6, 9, 3, 3);       // a platform one tile thick, its left end face x 6, y 3..4
            Bake();
            yield return Spawn(0f);
            yield return Shift(W(5.9f, 3.5f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            float y = PlayerCenter.y;
            // Only waits: pressing along it now climbs over or steps off at its ends (12-03).
            for (int i = 0; i < 15; i++) yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True, "still hanging on the short face");
            Assert.That(PlayerCenter.y, Is.EqualTo(y).Within(.001f));
        }

        // 12-03 (user: 끝에 도달하면 타고 올라가는 기능): holding up at the top of a tile wall with room on it climbs onto it.
        [UnityTest] public IEnumerator ClimbingOntoATileWallTop()
        {
            Grid();
            Paint(one, -5, 14, -1, -1);
            Paint(one, 6, 6, 0, 3);       // a wall up to y 4, nothing above it
            Bake();
            yield return Spawn(0f);
            yield return Shift(W(5.9f, 2f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            input.Command.Move = Vector2.up;
            for (int i = 0; i < 100 && (player.Cling.IsClinging || i < 5); i++) yield return Step;
            input.Command.Move = Vector2.zero;
            yield return Step; yield return Step;
            Assert.That(player.Cling.IsClinging, Is.False);
            Assert.That(player.IsGrounded, Is.True, "standing on the wall top");
            Assert.That(PlayerCenter.x, Is.GreaterThan(6f));
            Assert.That(Body.min.y, Is.EqualTo(304f).Within(.06f));
        }

        // Spec goal: a hang crosses a seam between tiles and a box stacked flush on them.
        [UnityTest] public IEnumerator CrawlCrossesFromTilesOntoABox()
        {
            Grid();
            Paint(one, -5, 14, -1, -1);
            Paint(one, 6, 6, 0, 3);       // a tile column up to y 4 ...
            var box = new GameObject("Tile test box"); created.Add(box);
            box.transform.position = W(6.5f, 6f);
            box.AddComponent<BoxCollider2D>().size = new Vector2(1f, 4f);   // ... then a box from y 4 to 8, flush with it
            var lid = new GameObject("Tile test lid"); created.Add(lid);
            lid.transform.position = W(6.5f, 9f);
            lid.AddComponent<BoxCollider2D>().size = new Vector2(1f, 1f);   // no room on the box top (12-03)
            Bake();
            yield return Spawn(0f);
            yield return Shift(W(5.9f, 2f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            input.Command.Move = Vector2.up;
            yield return new WaitForSeconds(1f);
            input.Command.Move = Vector2.zero;
            yield return Step;
            Assert.That(PlayerCenter.y, Is.EqualTo(308f - Body.extents.y - Gap).Within(.05f), "climbs onto the box");
            Assert.That(player.Cling.Group, Is.EqualTo(0), "the box's colour (unmarked)");
        }
    }
}
#endif
