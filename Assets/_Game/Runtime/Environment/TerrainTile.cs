using UnityEngine;
using UnityEngine.Tilemaps;

namespace ActionPlatformer.Environment
{
    // A tilemap tile with a terrain type: a terrain teleport only reaches faces of the type stood on (TerrainLink does
    // the same for whole objects). Other tiles take the type of their tilemap's TerrainLink, or 0.
    [CreateAssetMenu(menuName = "Action Platformer/Environment/Terrain Tile")]
    public sealed class TerrainTile : Tile
    {
        [SerializeField, Min(0)] private int group;

        public int Group => group;

        // A grid-shaped tile of a type, for tests and level tools.
        public static TerrainTile Create(int group, Color color, Sprite sprite = null)
        {
            var tile = CreateInstance<TerrainTile>();
            tile.group = group;
            tile.color = color;
            tile.sprite = sprite;
            tile.colliderType = ColliderType.Grid;
            return tile;
        }
    }
}
