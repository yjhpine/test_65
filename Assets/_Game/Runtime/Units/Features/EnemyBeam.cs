using UnityEngine;

namespace ActionPlatformer.Units.Features
{
    public readonly struct EnemyBeam
    {
        public readonly Vector2 Start, End;
        public readonly float Width;
        public EnemyBeam(Vector2 start, Vector2 end, float width) { Start = start; End = end; Width = width; }
        public Vector2 Center => (Start + End) * 0.5f;
        public float Length => (End - Start).magnitude;
        public float AngleDegrees => Mathf.Atan2(End.y - Start.y, End.x - Start.x) * Mathf.Rad2Deg;
    }
}
