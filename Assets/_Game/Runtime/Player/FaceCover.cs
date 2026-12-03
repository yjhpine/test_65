using System.Collections.Generic;
using ActionPlatformer.Environment;
using ActionPlatformer.Units.Features;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace ActionPlatformer.Player
{
    // A stretch of terrain right beyond a wall or ceiling face, along the face (y on a wall, x on a ceiling).
    public struct FaceSegment
    {
        public float Min, Max;
        public int Group;
        public Collider2D Collider;
    }

    // What terrain lines a face, read fresh each step (2026-12-03, user: 벽 타기·미끄러지기가 서로 다른 벽에선 끊기는데 →
    // 이어지게): a hang carries on across tile types, separate boxes and box-to-tile seams, wherever the face goes on.
    // Only terrain that is a face there counts: a tile whose neighbour on her side is empty, a box that does not reach
    // past the face onto her side; triggers, one-way platforms, closed gates and rotated colliders never do.
    public static class FaceCover
    {
        // The probe reaches this far into the terrain beyond the face line.
        private const float Near = .02f, Far = .06f;
        // Seams up to this wide join; a box this far over the line onto her side is still flush with it.
        private const float Join = 1e-3f, Flush = .01f;
        private static readonly System.Comparison<FaceSegment> ByMin = (a, b) => a.Min.CompareTo(b.Min);

        // normal: the face's outward direction (±x wall, down ceiling); line: the face's x (wall) or y (ceiling);
        // from..to: the stretch along the face to read. segments is cleared and refilled.
        public static void Gather(Vector2 normal, float line, float from, float to, int mask, List<Collider2D> overlaps,
            List<FaceSegment> segments)
        {
            segments.Clear();
            if (!(to > from)) return;
            bool wall = normal.x != 0f;
            float outward = wall ? Mathf.Sign(normal.x) : Mathf.Sign(normal.y);
            float a = line - outward * Near, b = line - outward * Far;
            float across = (a + b) * .5f, thickness = Mathf.Abs(a - b), along = (from + to) * .5f;
            Vector2 center = wall ? new Vector2(across, along) : new Vector2(along, across);
            Vector2 size = wall ? new Vector2(thickness, to - from) : new Vector2(to - from, thickness);
            Physics2D.OverlapBox(center, size, 0f, UnitPhysics2D.Filter(mask), overlaps);
            for (int i = 0; i < overlaps.Count; i++)
            {
                var collider = overlaps[i];
                if (collider == null || collider.isTrigger || !UnitPhysics2D.IsSolid(collider)) continue;
                if (Mathf.Abs(Mathf.DeltaAngle(collider.transform.eulerAngles.z, 0f)) > .1f) continue;
                var barrier = collider.GetComponentInParent<IGlitchBarrier>();
                if (barrier != null && barrier.BlocksGlitch(collider)) continue;
                var map = collider.GetComponent<Tilemap>();
                if (map != null) { TileSegments(map, collider, wall, outward, line, from, to, segments); continue; }
                Bounds bounds = collider.bounds;
                // Flush with the line, not reaching onto her side (a floor under the wall, a ledge out of it).
                float nearSide = wall ? (outward < 0f ? bounds.min.x : bounds.max.x) : (outward < 0f ? bounds.min.y : bounds.max.y);
                if ((nearSide - line) * outward > Flush) continue;
                segments.Add(new FaceSegment
                {
                    Min = wall ? bounds.min.y : bounds.min.x, Max = wall ? bounds.max.y : bounds.max.x,
                    Group = TerrainLink.GroupOf(collider), Collider = collider
                });
            }
        }

        // The cells of the row (ceiling) or column (wall) beyond the line whose neighbour on her side is empty.
        private static void TileSegments(Tilemap map, Collider2D collider, bool wall, float outward, float line, float from,
            float to, List<FaceSegment> segments)
        {
            Vector3 size = map.cellSize;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            float inside = line - outward * (wall ? size.x : size.y) * .5f;
            Vector3Int first = map.WorldToCell(wall ? new Vector3(inside, from) : new Vector3(from, inside));
            Vector3Int last = map.WorldToCell(wall ? new Vector3(inside, to) : new Vector3(to, inside));
            var step = wall ? Vector3Int.up : Vector3Int.right;
            var toward = wall ? new Vector3Int((int)outward, 0, 0) : new Vector3Int(0, (int)outward, 0);
            int count = wall ? last.y - first.y : last.x - first.x;
            for (int k = 0; k <= count; k++)
            {
                var cell = first + step * k;
                if (!map.HasTile(cell) || map.HasTile(cell + toward)) continue;
                Vector3 middle = map.GetCellCenterWorld(cell);
                float halfAlong = (wall ? size.y : size.x) * .5f, at = wall ? middle.y : middle.x;
                segments.Add(new FaceSegment
                {
                    Min = at - halfAlong, Max = at + halfAlong,
                    Group = SurfaceUtility.TileGroup(map, collider, cell), Collider = collider
                });
            }
        }

        // Whether the segments, joined across seams, cover lo..hi in one run; min..max is that run. Sorts segments.
        public static bool Joined(List<FaceSegment> segments, float lo, float hi, out float min, out float max)
        {
            min = max = 0f;
            if (segments.Count == 0) return false;
            segments.Sort(ByMin);
            float runMin = segments[0].Min, runMax = segments[0].Max;
            for (int i = 1; i <= segments.Count; i++)
            {
                if (i < segments.Count && segments[i].Min <= runMax + Join) { runMax = Mathf.Max(runMax, segments[i].Max); continue; }
                if (runMin <= lo + Join && runMax >= hi - Join) { min = runMin; max = runMax; return true; }
                if (i < segments.Count) { runMin = segments[i].Min; runMax = segments[i].Max; }
            }
            return false;
        }
    }
}
