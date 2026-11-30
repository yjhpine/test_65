using UnityEngine;
using UnityEngine.Tilemaps;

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

        // The type at a point of this collider: on a tilemap, the tile there (TerrainTile type, other tiles the tilemap's
        // link); -1 when no tile is there. Other colliders: their link, as GroupOf.
        public static int GroupAt(Collider2D collider, Vector2 point)
        {
            if (collider == null) return -1;
            var map = collider.GetComponent<Tilemap>();
            if (map == null) return GroupOf(collider);
            var tile = map.GetTile(map.WorldToCell(point));
            if (tile == null) return -1;
            return tile is TerrainTile typed ? typed.Group : GroupOf(collider);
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
