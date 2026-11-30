using ActionPlatformer.Units.Features;
using UnityEngine;

namespace ActionPlatformer.Environment
{
    // A purple hatched rectangle placed in a level: no teleport may start in it, end in it or cross it, while it is
    // enabled. The area is the size centered on this transform (rotation and scale are ignored).
    [DisallowMultipleComponent]
    public sealed class GlitchBlockZone : MonoBehaviour, IGlitchBlockZone
    {
        [SerializeField] private Vector2 size = new Vector2(4f, 4f);
        [Tooltip("Optional tiled hatch resized to the area.")]
        [SerializeField] private SpriteRenderer hatch;

        public Vector2 Size
        {
            get => size;
            set { size = Vector2.Max(value, Vector2.zero); Fit(); }
        }

        public Rect Area
        {
            get
            {
                Vector2 center = transform.position;
                return new Rect(center - size * .5f, size);
            }
        }

        private void OnEnable() { Fit(); GlitchBlockZones.Add(this); }
        private void OnDisable() => GlitchBlockZones.Remove(this);
        private void OnValidate()
        {
            size = Vector2.Max(size, Vector2.zero);
#if UNITY_EDITOR
            // A renderer's size cannot be set inside OnValidate (it sends a message); do it right after.
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Fit(); };
#endif
        }

        private void Fit()
        {
            if (hatch != null && hatch.drawMode != SpriteDrawMode.Simple && hatch.size != size) hatch.size = size;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(.7f, .35f, 1f, .9f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
