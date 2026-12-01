using System.Collections.Generic;
using ActionPlatformer.Environment;
using ActionPlatformer.Units.Features;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace ActionPlatformer.Player
{
    // A floor, ceiling or wall face the player (and a held enemy) can be teleported onto.
    public struct SurfaceAim
    {
        public Collider2D Surface;  // the box, or the tilemap's collider
        public Bounds Span;         // the solid the face belongs to: the box, or the run of same-type tiles along the face
        public int Group;           // the terrain type
        public Vector2 Normal;      // up = floor, down = ceiling, ±x = wall
        public Vector2 Destination; // the player's root position on that face
    }

    // Faces are the four edges of unrotated box terrain (one-way platforms: the top only; closed gates: none) and the
    // exposed edges of tilemap cells, joined into runs of the same tile type. Only terrain of the given type counts:
    // a box's TerrainLink group, a tile's TerrainTile group (other tiles: their tilemap's TerrainLink), 0 when unmarked.
    public static class SurfaceUtility
    {
        // Main-thread only; usable may query physics into overlaps, so the colliders are copied out first.
        private static readonly List<BoxCollider2D> boxes = new List<BoxCollider2D>(16);
        private static readonly List<Collider2D> tileColliders = new List<Collider2D>(4);
        private static readonly Vector3Int[] Sides = { Vector3Int.up, Vector3Int.down, Vector3Int.left, Vector3Int.right };
        private const int MaxRun = 512;

        private struct Search
        {
            public Vector2 Cursor, Half, Offset;
            public float Radius, Gap;
            public System.Predicate<SurfaceAim> Usable;
            public bool Found, FoundUsable;
            public float Best;
            public SurfaceAim Aim;
        }

        // The nearest usable face within radius of the cursor; when none is usable the nearest face is still
        // returned, so the preview can explain why. False when no face is within radius.
        public static bool TryFind(Vector2 cursor, CapsuleCollider2D player, Vector2 root, float radius, float gap, int mask,
            int group, System.Predicate<SurfaceAim> usable, List<Collider2D> overlaps, out SurfaceAim aim)
        {
            aim = default;
            Physics2D.OverlapCircle(cursor, radius, UnitPhysics2D.Filter(mask), overlaps);
            boxes.Clear();
            tileColliders.Clear();
            for (int i = 0; i < overlaps.Count; i++)
            {
                var collider = overlaps[i];
                if (Mathf.Abs(Mathf.DeltaAngle(collider.transform.eulerAngles.z, 0f)) > .1f) continue;
                if (collider is BoxCollider2D box)
                {
                    if (TerrainLink.GroupOf(box) != group) continue;
                    var barrier = box.GetComponentInParent<IGlitchBarrier>();
                    if (barrier == null || !barrier.BlocksGlitch(box)) boxes.Add(box);
                }
                else if (collider.GetComponent<Tilemap>() != null && !tileColliders.Contains(collider)) tileColliders.Add(collider);
            }
            var search = new Search
            {
                Cursor = cursor, Half = player.bounds.extents, Offset = (Vector2)player.bounds.center - root, Radius = radius, Gap = gap,
                Usable = usable, Best = float.PositiveInfinity
            };
            foreach (var box in boxes)
            {
                int faces = UnitPhysics2D.IsSolid(box) ? 4 : 1; // one-way: the top only
                for (int face = 0; face < faces; face++) Consider(ref search, box, box.bounds, Normal(face), group);
            }
            foreach (var collider in tileColliders) TileFaces(ref search, collider, collider.GetComponent<Tilemap>(), group);
            boxes.Clear();
            tileColliders.Clear();
            aim = search.Aim;
            return search.Found;
        }

        private static Vector2 Normal(int face) => face == 0 ? Vector2.up : face == 1 ? Vector2.down : face == 2 ? Vector2.left : Vector2.right;

        // One face of a solid (box or tile run) as a candidate.
        private static void Consider(ref Search s, Collider2D surface, Bounds bounds, Vector2 normal, int group)
        {
            bool horizontal = normal.y != 0f;
            Vector2 onFace = horizontal
                ? new Vector2(Mathf.Clamp(s.Cursor.x, bounds.min.x, bounds.max.x), normal.y > 0f ? bounds.max.y : bounds.min.y)
                : new Vector2(normal.x < 0f ? bounds.min.x : bounds.max.x, Mathf.Clamp(s.Cursor.y, bounds.min.y, bounds.max.y));
            float distance = Vector2.Distance(s.Cursor, onFace);
            if (distance > s.Radius) return;
            // The gap applies at the face ends too, so a wall standing on the floor can be hung at its foot.
            float insetX = s.Half.x + s.Gap, insetY = s.Half.y + s.Gap;
            Vector2 center = horizontal
                ? new Vector2(Fit(s.Cursor.x, bounds.min.x + insetX, bounds.max.x - insetX), onFace.y + normal.y * insetY)
                : new Vector2(onFace.x + normal.x * insetX, Fit(s.Cursor.y, bounds.min.y + insetY, bounds.max.y - insetY));
            var candidate = new SurfaceAim { Surface = surface, Span = bounds, Group = group, Normal = normal, Destination = center - s.Offset };
            bool free = s.Usable == null || s.Usable(candidate);
            if (s.Found && ((s.FoundUsable && !free) || (s.FoundUsable == free && distance >= s.Best))) return;
            s.Aim = candidate;
            s.Best = distance;
            s.Found = true;
            s.FoundUsable = free;
        }

        // Every exposed side (no tile beyond it) of a tile of the type near the cursor, as the run of same-type tiles
        // whose same side is exposed too.
        private static void TileFaces(ref Search s, Collider2D collider, Tilemap map, int group)
        {
            Vector3 size = map.cellSize;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            Vector3Int origin = map.WorldToCell(s.Cursor);
            int reach = Mathf.CeilToInt(s.Radius / Mathf.Min(size.x, size.y)) + 1;
            for (int dx = -reach; dx <= reach; dx++)
            for (int dy = -reach; dy <= reach; dy++)
            {
                var cell = origin + new Vector3Int(dx, dy, 0);
                if (TileGroup(map, collider, cell) != group) continue;
                for (int side = 0; side < 4; side++)
                {
                    var dir = Sides[side];
                    if (map.HasTile(cell + dir)) continue;
                    Bounds cellBounds = CellBounds(map, cell);
                    Vector2 normal = Normal(side);
                    // Cheap reject on the single cell before walking the run.
                    Vector2 onCell = normal.y != 0f
                        ? new Vector2(Mathf.Clamp(s.Cursor.x, cellBounds.min.x, cellBounds.max.x), normal.y > 0f ? cellBounds.max.y : cellBounds.min.y)
                        : new Vector2(normal.x < 0f ? cellBounds.min.x : cellBounds.max.x, Mathf.Clamp(s.Cursor.y, cellBounds.min.y, cellBounds.max.y));
                    if (Vector2.Distance(s.Cursor, onCell) > s.Radius) continue;
                    Consider(ref s, collider, Run(map, collider, cell, dir, group, cellBounds), normal, group);
                }
            }
        }

        private static Bounds Run(Tilemap map, Collider2D collider, Vector3Int cell, Vector3Int side, int group, Bounds bounds)
        {
            var along = side.y != 0 ? Vector3Int.right : Vector3Int.up;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                for (int k = 1; k <= MaxRun; k++)
                {
                    var next = cell + along * (sign * k);
                    if (TileGroup(map, collider, next) != group || map.HasTile(next + side)) break;
                    bounds.Encapsulate(CellBounds(map, next));
                }
            }
            return bounds;
        }

        private static Bounds CellBounds(Tilemap map, Vector3Int cell) => new Bounds(map.GetCellCenterWorld(cell), map.cellSize);

        // The type of a cell; -1 when it holds no tile.
        public static int TileGroup(Tilemap map, Collider2D collider, Vector3Int cell)
        {
            var tile = map.GetTile(cell);
            if (tile == null) return -1;
            return tile is TerrainTile typed ? typed.Group : TerrainLink.GroupOf(collider);
        }

        // The tile floor a burrow lives in (2026-12-01): from the tile under a point on a top surface, the run of tiles
        // left and right whose tops are open, any terrain type. False when that point is not on an open tile top.
        public static bool TryTileFloorRun(Tilemap map, Vector2 surfacePoint, out Bounds span)
        {
            span = default;
            Vector3 size = map.cellSize;
            if (!(size.x > 0f) || !(size.y > 0f)) return false;
            var cell = map.WorldToCell(surfacePoint + Vector2.down * (size.y * .25f));
            if (!map.HasTile(cell) || map.HasTile(cell + Vector3Int.up)) return false;
            span = CellBounds(map, cell);
            for (int sign = -1; sign <= 1; sign += 2)
                for (int k = 1; k <= MaxRun; k++)
                {
                    var next = cell + Vector3Int.right * (sign * k);
                    if (!map.HasTile(next) || map.HasTile(next + Vector3Int.up)) break;
                    span.Encapsulate(CellBounds(map, next));
                }
            return true;
        }

        // Keeps the body within the face; a face shorter than the body takes its middle.
        private static float Fit(float value, float min, float max) => min > max ? (min + max) * .5f : Mathf.Clamp(value, min, max);
    }
}
