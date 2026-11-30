using System.Collections.Generic;
using ActionPlatformer.Environment;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace ActionPlatformer.Player
{
    // Hanging on a wall or ceiling face after a surface teleport: the body is held still until it lets go.
    public sealed class PlayerCling
    {
        private readonly CharacterMotor2D motor;
        private Collider2D surface;
        private Bounds span;
        private readonly List<Collider2D> overlaps = new List<Collider2D>(8);

        public PlayerCling(CharacterMotor2D motor) { this.motor = motor; }

        public bool IsClinging { get; private set; }
        public Collider2D Surface => surface;
        // The terrain type hung on, which the next terrain teleport is limited to: a box's current colour, or the type of
        // the tile run it was hung on.
        public int Group => surface != null && surface.GetComponent<Tilemap>() == null ? TerrainLink.GroupOf(surface) : group;
        private int group;
        // The face's outward direction: down = ceiling, ±x = wall.
        public Vector2 Normal { get; private set; }
        // How far the last Crawl moved along the face (+ up/right, - down/left); 0 when it did not move.
        public float LastMove { get; private set; }

        public void Begin(SurfaceAim face)
        {
            surface = face.Surface;
            span = face.Span;
            group = face.Group;
            Normal = face.Normal;
            motor.Hold();
            IsClinging = true;
        }

        public void End()
        {
            if (!IsClinging) return;
            IsClinging = false;
            Normal = default;
            LastMove = 0f;
            surface = null;
            group = 0;
            motor.Release();
        }

        // Moves along the face (a wall up and down, a ceiling left and right) by input in [-1, 1]. It stops gap short of
        // the face's ends (a box's ends, or where the run of same-type tiles ends) and where the body would overlap
        // terrain; it never turns a corner onto another face.
        public void Crawl(float input, float speed, float gap, float deltaTime, CapsuleCollider2D body, int obstacleMask)
        {
            LastMove = 0f;
            if (!IsClinging || surface == null || body == null) return;
            float step = Mathf.Clamp(input, -1f, 1f) * speed * deltaTime;
            if (Mathf.Abs(step) < 1e-5f) return;
            Bounds face = span;
            Vector2 half = body.bounds.extents, root = motor.Position;
            Vector2 offset = (Vector2)body.bounds.center - root, center = root + offset;
            bool wall = Normal.x != 0f;
            float min = wall ? face.min.y + half.y + gap : face.min.x + half.x + gap;
            float max = wall ? face.max.y - half.y - gap : face.max.x - half.x - gap;
            float now = wall ? center.y : center.x;
            float target = min > max ? now : Mathf.Clamp(now + step, min, max);
            if (Mathf.Abs(target - now) < 1e-5f) return;
            Vector2 next = wall ? new Vector2(center.x, target) : new Vector2(target, center.y);
            if (!GlitchUtility.SpaceFree(body, root, next - offset, obstacleMask, overlaps)) return;
            motor.Relocate(next - offset, Vector2.zero);
            LastMove = target - now;
        }

        // A face that is gone or switched off lets go.
        public void Check()
        {
            if (IsClinging && (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy)) End();
        }
    }
}
