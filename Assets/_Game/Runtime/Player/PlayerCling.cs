using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // Hanging on a wall or ceiling face after a surface teleport: the body is held still until it lets go.
    public sealed class PlayerCling
    {
        // Overlapping by no more than this along the face is meeting end to end, not touching.
        private const float TouchSlack = 1e-3f;
        private readonly CharacterMotor2D motor;
        private readonly List<Collider2D> overlaps = new List<Collider2D>(8);
        private readonly List<FaceSegment> segments = new List<FaceSegment>(8);
        private readonly List<GroupTouch> touches = new List<GroupTouch>(4);
        private readonly TouchedGroup touched = new TouchedGroup();
        // The face line hung on: its x on a wall, its y on a ceiling. Fixed while hanging.
        private float line;

        public PlayerCling(CharacterMotor2D motor) { this.motor = motor; }

        public bool IsClinging { get; private set; }
        // The terrain beside her middle.
        public Collider2D Surface { get; private set; }
        // The terrain type hung on, which the next terrain teleport is limited to: the type that last started touching
        // her along the face (2026-12-03, user: 몸에 닿은 타일 타입을 저장해두고 다른 타일이 닿으면 갱신).
        public int Group => touched.Current;
        // The face's outward direction: down = ceiling, ±x = wall.
        public Vector2 Normal { get; private set; }
        // How far the last Crawl moved along the face (+ up/right, - down/left); 0 when it did not move.
        public float LastMove { get; private set; }
        // The same move as a world offset. The crawl glides through the physics step, so until that step runs the body
        // is still this far short of where it is going.
        public Vector2 LastStep { get; private set; }

        // Call once the body is at the face.
        public void Begin(SurfaceAim face, CapsuleCollider2D body, int obstacleMask)
        {
            Normal = face.Normal;
            line = Normal.x < 0f ? face.Span.min.x : Normal.x > 0f ? face.Span.max.x : face.Span.min.y;
            Surface = face.Surface;
            motor.Hold();
            IsClinging = true;
            touches.Clear();
            if (body != null)
            {
                bool wall = Normal.x != 0f;
                float mid = Along(body.bounds.center, wall), half = HalfAlong(body, wall);
                FaceCover.Gather(Normal, line, mid - half, mid + half, obstacleMask, overlaps, segments);
                CollectTouches(mid, half, mid);
            }
            touched.Begin(face.Group, touches);
        }

        public void End()
        {
            if (!IsClinging) return;
            IsClinging = false;
            Normal = default;
            LastMove = 0f;
            LastStep = Vector2.zero;
            Surface = null;
            touched.Begin(0, System.Array.Empty<GroupTouch>());
            motor.Release();
        }

        // Moves along the face (a wall up and down, a ceiling left and right) by input in [-1, 1]. It goes on wherever
        // the face goes on beside her, across tile types and separate boxes (FaceCover), stops gap short of where it
        // ends and where the body would overlap terrain, and never turns a corner onto another face. Every step, moving
        // or not, the kept terrain type follows what touches her.
        public void Crawl(float input, float speed, float gap, float deltaTime, CapsuleCollider2D body, int obstacleMask)
        {
            LastMove = 0f;
            LastStep = Vector2.zero;
            if (!IsClinging || body == null) return;
            float step = Mathf.Clamp(input, -1f, 1f) * speed * deltaTime;
            bool wall = Normal.x != 0f;
            Vector2 root = motor.Position;
            Vector2 offset = (Vector2)body.bounds.center - root, center = root + offset;
            float half = HalfAlong(body, wall), now = Along(center, wall), reach = half + gap + Mathf.Abs(step) + .5f;
            FaceCover.Gather(Normal, line, now - reach, now + reach, obstacleMask, overlaps, segments);
            if (Mathf.Abs(step) >= 1e-5f && FaceCover.Joined(segments, now - half, now + half, out float min, out float max))
            {
                float lo = min + half + gap, hi = max - half - gap;
                float target = lo > hi ? now : Mathf.Clamp(now + step, lo, hi);
                Vector2 next = wall ? new Vector2(center.x, target) : new Vector2(target, center.y);
                if (Mathf.Abs(target - now) >= 1e-5f && GlitchUtility.SpaceFree(body, root, next - offset, obstacleMask, overlaps))
                {
                    // Glides through the physics step (12-03): a direct move would show only on steps, a hop each one.
                    motor.Glide(next - offset);
                    LastMove = target - now;
                    LastStep = next - center;
                }
            }
            float mid = now + LastMove;
            CollectTouches(mid, half, LastMove > 0f ? mid + half : LastMove < 0f ? mid - half : mid);
            touched.Update(touches);
        }

        // At the start of each step: lets go when no face touches her any more (it was switched off or taken away), else
        // brings the kept type up to date with what touches her now. A face shorter than her still holds her (she cannot
        // crawl along it: Crawl needs her whole body lined).
        public void Check(CapsuleCollider2D body, int obstacleMask)
        {
            if (IsClinging && body != null && !Reread(body, obstacleMask)) End();
        }

        // Brings the kept type up to date with what touches her now without letting go, for the frame's aim: a box
        // recoloured since the last step is seen at once, as the old live colour was.
        public void Refresh(CapsuleCollider2D body, int obstacleMask)
        {
            if (IsClinging && body != null) Reread(body, obstacleMask);
        }

        // False when nothing along the face touches her body (the kept type is then left as it is).
        private bool Reread(CapsuleCollider2D body, int obstacleMask)
        {
            bool wall = Normal.x != 0f;
            float mid = Along(body.bounds.center, wall), half = HalfAlong(body, wall);
            FaceCover.Gather(Normal, line, mid - half, mid + half, obstacleMask, overlaps, segments);
            CollectTouches(mid, half, mid);
            if (touches.Count == 0) return false;
            touched.Update(touches);
            return true;
        }

        private static float Along(Vector2 point, bool wall) => wall ? point.y : point.x;
        private static float HalfAlong(CapsuleCollider2D body, bool wall) => wall ? body.bounds.extents.y : body.bounds.extents.x;

        // The segments the body (mid ± half along the face) overlaps, with their distances from the leading end and the
        // middle; the nearest to the middle becomes the Surface.
        private void CollectTouches(float mid, float half, float lead)
        {
            touches.Clear();
            float nearest = float.PositiveInfinity;
            foreach (var segment in segments)
            {
                if (Mathf.Min(segment.Max, mid + half) - Mathf.Max(segment.Min, mid - half) <= TouchSlack) continue;
                float fromCenter = Distance(segment, mid);
                touches.Add(new GroupTouch { Group = segment.Group, FromLead = Distance(segment, lead), FromCenter = fromCenter });
                if (fromCenter < nearest) { nearest = fromCenter; Surface = segment.Collider; }
            }
        }

        private static float Distance(FaceSegment segment, float point) =>
            point < segment.Min ? segment.Min - point : point > segment.Max ? point - segment.Max : 0f;
    }
}
