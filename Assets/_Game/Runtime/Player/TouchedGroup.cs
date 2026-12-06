using System.Collections.Generic;

namespace ActionPlatformer.Player
{
    // One stretch of terrain beside the hanging body: its terrain type, and how far it is from the body's leading end
    // (the end moving forward; the middle when still) and from the body's middle, along the face. 0 when it covers that
    // point.
    public struct GroupTouch
    {
        public int Group;
        public float FromLead;
        public float FromCenter;
    }

    // The terrain type kept while hanging on a wall or ceiling (2026-12-03, user: 몸에 닿은 타일 타입을 저장해두고 다른
    // 타일이 닿으면 갱신). A type that starts touching takes over (the one nearest the leading end when several do); a
    // type that stays touching never does, so straddling two types keeps the kept one. When the kept type no longer
    // touches at all, the touching type nearest the body's middle takes over. Nothing touching keeps it.
    public sealed class TouchedGroup
    {
        private readonly HashSet<int> last = new HashSet<int>();

        public int Current { get; private set; }

        public void Begin(int group, IReadOnlyList<GroupTouch> touches)
        {
            Current = group;
            Remember(touches);
        }

        // Returns the index of the touch that took over, or -1 when the kept type stays.
        public int Update(IReadOnlyList<GroupTouch> touches)
        {
            int kept = Current;
            int fresh = -1, nearest = -1;
            float freshLead = float.PositiveInfinity, nearestCenter = float.PositiveInfinity;
            bool keptTouching = false;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.Group == Current) keptTouching = true;
                if (!last.Contains(touch.Group) && touch.FromLead < freshLead) { fresh = i; freshLead = touch.FromLead; }
                if (touch.FromCenter < nearestCenter) { nearest = i; nearestCenter = touch.FromCenter; }
            }
            int winner = fresh >= 0 ? fresh : !keptTouching && nearest >= 0 ? nearest : -1;
            if (winner >= 0) Current = touches[winner].Group;
            Remember(touches);
            return winner >= 0 && Current != kept ? winner : -1;
        }

        private void Remember(IReadOnlyList<GroupTouch> touches)
        {
            last.Clear();
            for (int i = 0; i < touches.Count; i++) last.Add(touches[i].Group);
        }
    }
}
