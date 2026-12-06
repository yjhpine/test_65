using System.Collections.Generic;
using ActionPlatformer.Units.Features;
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
        private readonly List<FaceSegment> touchSegments = new List<FaceSegment>(4);   // the segment of each touch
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
        // The face line hung on (x on a wall, y on a ceiling), and the stretch of terrain that last set the kept type,
        // counted by TouchedVersion — for the touched-tile log (12-03, user: 마지막으로 닿은 타일맵 로그로).
        public float FaceLine => line;
        public FaceSegment LastTouched { get; private set; }
        public int TouchedVersion { get; private set; }

        // Call once the body is at the face.
        public void Begin(SurfaceAim face, CapsuleCollider2D body, int obstacleMask)
        {
            Normal = face.Normal;
            line = Normal.x < 0f ? face.Span.min.x : Normal.x > 0f ? face.Span.max.x : face.Span.min.y;
            Surface = face.Surface;
            motor.Hold();
            IsClinging = true;
            touches.Clear();
            touchSegments.Clear();
            if (body != null)
            {
                bool wall = Normal.x != 0f;
                float mid = Along(body.bounds.center, wall), half = HalfAlong(body, wall);
                FaceCover.Gather(Normal, line, mid - half, mid + half, obstacleMask, overlaps, segments);
                CollectTouches(mid, half, mid);
            }
            touched.Begin(face.Group, touches);
            // The aimed type's stretch nearest her middle (the face itself when nothing was read).
            int aimed = -1;
            for (int i = 0; i < touches.Count; i++)
                if (touches[i].Group == face.Group && (aimed < 0 || touches[i].FromCenter < touches[aimed].FromCenter)) aimed = i;
            LastTouched = aimed >= 0 ? touchSegments[aimed] : new FaceSegment { Collider = face.Surface, Group = face.Group };
            TouchedVersion++;
        }

        public void End()
        {
            if (!IsClinging) return;
            IsClinging = false;
            Normal = default;
            LastMove = 0f;
            LastStep = Vector2.zero;
            Surface = null;
            IsMantling = false;
            rising = false;
            touched.Begin(0, System.Array.Empty<GroupTouch>());
            motor.Release();
        }

        // ── Climbing over the top of a wall (2026-12-03, user: 벽 끝에서 타고 올라가기, B 짧게 넘어가기) ──
        // How near her top must be to the face's top end (beyond the hang's gap), and how far her feet clear the top while
        // passing over it.
        private const float MantleSlack = .02f, MantleClearance = .02f;
        // The drawn one-hand ledge vault (px39_ledgevault, 12-03, animation session) grabs the corner at her stomach, 0.575
        // above her middle (the top at sprite row 87, the pivot at row 100 and 0.033 above her middle), and its last cut
        // stands with her middle 11 sprite px past the face (her feet at x 43, the face at x 54). The rise to the grip
        // and the landing follow it, so the drawing joins the climb before it and the idle after it.
        private const float VaultGrip = .575f, VaultLanding = 11f / 24f;
        private readonly List<RaycastHit2D> rays = new List<RaycastHit2D>(4);
        private Vector2 mantleStart, mantleCorner, mantleEnd;
        private float mantleTime, mantleDuration, riseSpeed;
        private bool rising;

        // Rising on to the grip, then vaulting up past the wall's top edge and onto it; still held (clinging) until
        // StepMantle says she is there.
        public bool IsMantling { get; private set; }
        // The vault itself, after the rise: its progress 0..1 over the vault's time, and the corner gone over (x the
        // face, y the top).
        public bool IsVaulting => IsMantling && !rising;
        public float VaultProgress => IsVaulting ? mantleTime / mantleDuration : 0f;
        public Vector2 Ledge { get; private set; }

        // Starts climbing over when she is at the top end of the wall, there is room for her beside it at the grip, at
        // the corner above the edge and where she ends, and the top is ground. False otherwise (she stays at the end).
        // She rises to the grip at riseSpeed, then vaults over in duration.
        public bool TryMantle(CapsuleCollider2D body, float gap, float riseSpeed, float duration, int obstacleMask)
        {
            if (!IsClinging || IsMantling || body == null || Normal.x == 0f) return false;
            Bounds bounds = body.bounds;
            float mid = bounds.center.y, half = bounds.extents.y;
            FaceCover.Gather(Normal, line, mid - half, mid + half + gap + 1f, obstacleMask, overlaps, segments);
            // The stretch of wall at her middle: on a face shorter than her (a platform's end) that is the whole face, and
            // she is at its top already (review fix).
            if (!FaceCover.Joined(segments, mid - .01f, mid + .01f, out _, out float top)) return false;
            if (bounds.max.y < top - gap - MantleSlack) return false;   // stopped short of the end (a ledge), not at it
            float into = -Mathf.Sign(Normal.x);
            float endX = line + into * Mathf.Max(bounds.extents.x + MantleClearance, VaultLanding);
            Vector2 root = motor.Position;
            Vector2 grip = new Vector2(root.x, top - VaultGrip - (bounds.center.y - root.y));
            Vector2 corner = root + Vector2.up * (top + MantleClearance - motor.LowestY);
            Vector2 end = corner + Vector2.right * (endX - bounds.center.x);
            if (!GlitchUtility.SpaceFree(body, root, grip, obstacleMask, overlaps) ||
                !GlitchUtility.SpaceFree(body, root, corner, obstacleMask, overlaps) ||
                !GlitchUtility.SpaceFree(body, root, end, obstacleMask, overlaps)) return false;
            // The top must be ground under where she ends.
            Physics2D.Raycast(new Vector2(endX, top + .1f), Vector2.down, UnitPhysics2D.Filter(obstacleMask), rays, .2f);
            bool ground = false;
            foreach (var hit in rays) if (hit.normal.y > .9f && Mathf.Abs(hit.point.y - top) < .03f) { ground = true; break; }
            if (!ground) return false;
            mantleStart = grip;
            mantleCorner = corner;
            mantleEnd = end;
            mantleTime = 0f;
            mantleDuration = Mathf.Max(duration, 1e-3f);
            this.riseSpeed = Mathf.Max(riseSpeed, 1e-3f);
            rising = Vector2.Distance(root, grip) > 1e-4f;
            Ledge = new Vector2(line, top);
            IsMantling = true;
            return true;
        }

        // One physics step of the climb: rises on to the grip at the climb's speed, then glides to the next point along
        // grip → corner → end over the vault's time. True once she is already at the end (nothing moved this step), so
        // the caller lets go with her standing there.
        public bool StepMantle(float deltaTime)
        {
            LastMove = 0f;
            LastStep = Vector2.zero;
            if (!IsMantling) return false;
            Vector2 now = motor.Position, target;
            if (rising)
            {
                // The last bit is taken with the step before it, so no step barely moves.
                Vector2 toGrip = mantleStart - now;
                float step = riseSpeed * deltaTime;
                target = toGrip.magnitude <= step + 1e-3f ? mantleStart : now + toGrip.normalized * step;
                if (target == mantleStart) rising = false;   // the vault starts with the next step
            }
            else
            {
                if (mantleTime >= mantleDuration) return true;
                mantleTime = Mathf.Min(mantleTime + deltaTime, mantleDuration);
                // Summed steps fall a hair short of the duration (0.02 × 16 < 0.32): snap, or one extra step sits still.
                if (mantleDuration - mantleTime < 1e-4f) mantleTime = mantleDuration;
                float up = Vector2.Distance(mantleStart, mantleCorner), over = Vector2.Distance(mantleCorner, mantleEnd);
                float along = mantleTime / mantleDuration * (up + over);
                target = along <= up && up > 0f
                    ? Vector2.Lerp(mantleStart, mantleCorner, along / up)
                    : Vector2.Lerp(mantleCorner, mantleEnd, over > 0f ? (along - up) / over : 1f);
            }
            motor.Glide(target);
            LastStep = target - now;
            LastMove = LastStep.magnitude;   // positive: the climbing pose plays
            return false;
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
            TakeOver(touched.Update(touches));
        }

        // At the start of each step: lets go when no face touches her any more (it was switched off or taken away), else
        // brings the kept type up to date with what touches her now. A face shorter than her still holds her (she cannot
        // crawl along it: Crawl needs her whole body lined).
        public void Check(CapsuleCollider2D body, int obstacleMask)
        {
            // Climbing over the top leaves the face on purpose; the climb ends by itself.
            if (IsClinging && !IsMantling && body != null && !Reread(body, obstacleMask)) End();
        }

        // Brings the kept type up to date with what touches her now without letting go, for the frame's aim: a box
        // recoloured since the last step is seen at once, as the old live colour was.
        public void Refresh(CapsuleCollider2D body, int obstacleMask)
        {
            if (IsClinging && !IsMantling && body != null) Reread(body, obstacleMask);
        }

        // False when nothing along the face touches her body (the kept type is then left as it is).
        private bool Reread(CapsuleCollider2D body, int obstacleMask)
        {
            bool wall = Normal.x != 0f;
            float mid = Along(body.bounds.center, wall), half = HalfAlong(body, wall);
            FaceCover.Gather(Normal, line, mid - half, mid + half, obstacleMask, overlaps, segments);
            CollectTouches(mid, half, mid);
            if (touches.Count == 0) return false;
            TakeOver(touched.Update(touches));
            return true;
        }

        private static float Along(Vector2 point, bool wall) => wall ? point.y : point.x;
        private static float HalfAlong(CapsuleCollider2D body, bool wall) => wall ? body.bounds.extents.y : body.bounds.extents.x;

        // The segments the body (mid ± half along the face) overlaps, with their distances from the leading end and the
        // middle; the nearest to the middle becomes the Surface.
        private void CollectTouches(float mid, float half, float lead)
        {
            touches.Clear();
            touchSegments.Clear();
            float nearest = float.PositiveInfinity;
            foreach (var segment in segments)
            {
                if (Mathf.Min(segment.Max, mid + half) - Mathf.Max(segment.Min, mid - half) <= TouchSlack) continue;
                float fromCenter = Distance(segment, mid);
                touches.Add(new GroupTouch { Group = segment.Group, FromLead = Distance(segment, lead), FromCenter = fromCenter });
                touchSegments.Add(segment);
                if (fromCenter < nearest) { nearest = fromCenter; Surface = segment.Collider; }
            }
        }

        // Remembers the stretch whose touch took over the kept type (index from TouchedGroup.Update, -1 = none).
        private void TakeOver(int winner)
        {
            if (winner < 0) return;
            LastTouched = touchSegments[winner];
            TouchedVersion++;
        }

        private static float Distance(FaceSegment segment, float point) =>
            point < segment.Min ? segment.Min - point : point > segment.Max ? point - segment.Max : 0f;
    }
}
