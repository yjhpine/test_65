#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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

        [UnityTest] public IEnumerator CrawlingStopsWhereTheTileTypeChanges()
        {
            Grid();
            Paint(one, -5, 14, -1, -1);
            Paint(one, 6, 6, 0, 3);       // the wall: type 1 up to y 4 ...
            Paint(two, 6, 6, 4, 8);       // ... then type 2
            Bake();
            yield return Spawn(0f);
            yield return Shift(W(5.9f, 2f));
            yield return Step;
            Assert.That(player.Cling.IsClinging, Is.True);
            Assert.That(player.Cling.Normal, Is.EqualTo(Vector2.left));
            input.Command.Move = new Vector2(0f, 1f);
            yield return new WaitForSeconds(1f);
            float half = player.GetComponent<CapsuleCollider2D>().bounds.extents.y;
            Assert.That(PlayerCenter.y, Is.EqualTo(304f - half - Gap).Within(.05f), "stops at the end of the type 1 run");
        }
    }
}
#endif
