using System.Collections.Generic;
using UnityEngine;

namespace ActionPlatformer.Player
{
    // Hanging on a wall or ceiling face after a surface teleport: the body is held still until it lets go.
    public sealed class PlayerCling
    {
        private readonly CharacterMotor2D motor;
        private BoxCollider2D surface;
        private readonly List<Collider2D> overlaps = new List<Collider2D>(8);

        public PlayerCling(CharacterMotor2D motor) { this.motor = motor; }

        public bool IsClinging { get; private set; }
        public BoxCollider2D Surface => surface;
        // The face's outward direction: down = ceiling, ±x = wall.
        public Vector2 Normal { get; private set; }

        public void Begin(BoxCollider2D face, Vector2 normal)
        {
            surface = face;
            Normal = normal;
            motor.Hold();
            IsClinging = true;
        }

        public void End()
        {
            if (!IsClinging) return;
            IsClinging = false;
            Normal = default;
            surface = null;
            motor.Release();
        }

        // Moves along the face (a wall up and down, a ceiling left and right) by input in [-1, 1]. It stops gap short of
        // the face's ends and where the body would overlap terrain; it never turns a corner onto another face.
        public void Crawl(float input, float speed, float gap, float deltaTime, CapsuleCollider2D body, int obstacleMask)
        {
            if (!IsClinging || surface == null || body == null) return;
            float step = Mathf.Clamp(input, -1f, 1f) * speed * deltaTime;
            if (Mathf.Abs(step) < 1e-5f) return;
            Bounds face = surface.bounds;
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
        }

        // A face that is gone or switched off lets go.
        public void Check()
        {
            if (IsClinging && (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy)) End();
        }
    }
}
