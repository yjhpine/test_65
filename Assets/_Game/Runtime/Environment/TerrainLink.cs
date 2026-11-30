using UnityEngine;

namespace ActionPlatformer.Environment
{
    // A terrain colour: a terrain teleport only reaches faces of the colour the player stands on.
    // Unmarked terrain is group 0, so everything unmarked counts as one colour.
    [DisallowMultipleComponent]
    public sealed class TerrainLink : MonoBehaviour
    {
        [SerializeField, Min(0)] private int group;
        [Tooltip("Shown on this terrain's sprite renderers (its own and its children's). Group 0 is not painted.")]
        [SerializeField] private Color tint = Color.white;

        public int Group => group;
        public Color Tint => tint;

        public static int GroupOf(Collider2D collider)
        {
            if (collider == null) return 0;
            var link = collider.GetComponentInParent<TerrainLink>();
            return link != null ? link.group : 0;
        }

        private void Awake() => Paint();
        private void OnValidate() => Paint();

        private void Paint()
        {
            if (group == 0) return;
            foreach (var renderer in GetComponentsInChildren<SpriteRenderer>(true)) renderer.color = tint;
        }
    }
}
