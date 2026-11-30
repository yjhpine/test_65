using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    // An area no teleport may start in, end in or cross (spec 2026-11-30 ch.3). Walking, jumping and fighting inside
    // are fine; only the straight line between a teleport's two body centers is checked, edges included.
    public interface IGlitchBlockZone
    {
        Rect Area { get; }   // world rect, read at every check
    }

    // The block zones active right now; zones add themselves while enabled.
    public static class GlitchBlockZones
    {
        private static readonly List<IGlitchBlockZone> active = new List<IGlitchBlockZone>();
        public static int Count => active.Count;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => active.Clear();
        public static void Add(IGlitchBlockZone zone) { if (zone != null && !active.Contains(zone)) active.Add(zone); }
        public static void Remove(IGlitchBlockZone zone) => active.Remove(zone);

        // True when either point is inside a zone (edges count) or the segment between them touches one.
        public static bool Blocks(Vector2 from, Vector2 to)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i] == null) { active.RemoveAt(i); continue; }
                if (Touches(active[i].Area, from, to)) return true;
            }
            return false;
        }

        // Liang-Barsky clipping with closed bounds: a segment that only grazes an edge or a corner still touches.
        private static bool Touches(Rect area, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float t0 = 0f, t1 = 1f;
            return Clip(-d.x, a.x - area.xMin, ref t0, ref t1) && Clip(d.x, area.xMax - a.x, ref t0, ref t1) &&
                   Clip(-d.y, a.y - area.yMin, ref t0, ref t1) && Clip(d.y, area.yMax - a.y, ref t0, ref t1);
        }

        private static bool Clip(float p, float q, ref float t0, ref float t1)
        {
            if (p == 0f) return q >= 0f;   // parallel to this edge: inside its slab, edge included
            float t = q / p;
            if (p < 0f) { if (t > t1) return false; if (t > t0) t0 = t; }
            else { if (t < t0) return false; if (t < t1) t1 = t; }
            return true;
        }
    }
}
