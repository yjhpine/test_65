using System.Collections.Generic;
using ActionPlatformer.Environment;
using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // A floor, ceiling or wall face a held enemy can be teleported onto with the player.
    public struct SurfaceAim
    {
        public BoxCollider2D Surface;
        public Vector2 Normal;      // up = floor, down = ceiling, ±x = wall
        public Vector2 Destination; // the player's root position on that face
    }

    // Faces are the four edges of unrotated box terrain. One-way platforms offer only their top; closed gates none.
    // Only terrain of the given colour (TerrainLink group, 0 = unmarked) is considered.
    public static class SurfaceUtility
    {
        // Main-thread only; usable may query physics into overlaps, so the boxes are copied out first.
        private static readonly List<BoxCollider2D> boxes = new List<BoxCollider2D>(16);

        // The nearest usable face within radius of the cursor; when none is usable the nearest face is still
        // returned, so the preview can explain why. False when no face is within radius.
        public static bool TryFind(Vector2 cursor, CapsuleCollider2D player, Vector2 root, float radius, float gap, int mask,
            int group, System.Predicate<SurfaceAim> usable, List<Collider2D> overlaps, out SurfaceAim aim)
        {
            aim = default;
            Physics2D.OverlapCircle(cursor, radius, UnitPhysics2D.Filter(mask), overlaps);
            boxes.Clear();
            for (int i = 0; i < overlaps.Count; i++)
            {
                if (!(overlaps[i] is BoxCollider2D box) || Mathf.Abs(Mathf.DeltaAngle(box.transform.eulerAngles.z, 0f)) > .1f)
                    continue;
                if (TerrainLink.GroupOf(box) != group) continue;
                var barrier = box.GetComponentInParent<IGlitchBarrier>();
                if (barrier == null || !barrier.BlocksGlitch(box)) boxes.Add(box);
            }
            Vector2 half = player.bounds.extents;
            Vector2 offset = (Vector2)player.bounds.center - root;
            bool found = false, foundUsable = false;
            float best = float.PositiveInfinity;
            foreach (var box in boxes)
            {
                Bounds bounds = box.bounds;
                int faces = UnitPhysics2D.IsSolid(box) ? 4 : 1; // one-way: the top only
                for (int face = 0; face < faces; face++)
                {
                    Vector2 normal = face == 0 ? Vector2.up : face == 1 ? Vector2.down : face == 2 ? Vector2.left : Vector2.right;
                    Vector2 onFace = face < 2
                        ? new Vector2(Mathf.Clamp(cursor.x, bounds.min.x, bounds.max.x), face == 0 ? bounds.max.y : bounds.min.y)
                        : new Vector2(face == 2 ? bounds.min.x : bounds.max.x, Mathf.Clamp(cursor.y, bounds.min.y, bounds.max.y));
                    float distance = Vector2.Distance(cursor, onFace);
                    if (distance > radius) continue;
                    // The gap applies at the face ends too, so a wall standing on the floor can be hung at its foot.
                    float insetX = half.x + gap, insetY = half.y + gap;
                    Vector2 center = face < 2
                        ? new Vector2(Fit(cursor.x, bounds.min.x + insetX, bounds.max.x - insetX), onFace.y + normal.y * insetY)
                        : new Vector2(onFace.x + normal.x * insetX, Fit(cursor.y, bounds.min.y + insetY, bounds.max.y - insetY));
                    var candidate = new SurfaceAim { Surface = box, Normal = normal, Destination = center - offset };
                    bool free = usable == null || usable(candidate);
                    if (found && ((foundUsable && !free) || (foundUsable == free && distance >= best))) continue;
                    aim = candidate;
                    best = distance;
                    found = true;
                    foundUsable = free;
                }
            }
            boxes.Clear();
            return found;
        }

        // Keeps the body within the face; a face shorter than the body takes its middle.
        private static float Fit(float value, float min, float max) => min > max ? (min + max) * .5f : Mathf.Clamp(value, min, max);
    }
}
