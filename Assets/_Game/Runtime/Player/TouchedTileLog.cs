using ActionPlatformer.Environment;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace ActionPlatformer.Player
{
    // Debug: writes a Console line for each new touch of terrain (2026-12-03, user: 플레이어가 마지막으로 닿은 타일맵
    // 로그로 띄워줘): a landing or a hang, and a change of type while touching. On the ground: the tile under the middle
    // of her feet (as the terrain teleport reads it). Hanging: the tile whose touch last set the kept type
    // (PlayerCling.LastTouched). Walking over tiles of one type logs once. Editor and development builds only; it reads
    // the player and never changes it.
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerUnit))]
    public sealed class TouchedTileLog : MonoBehaviour
    {
        public const string Prefix = "[닿은 타일] ";
        [SerializeField] private bool logToConsole = true;
        private PlayerUnit player;
        private CapsuleCollider2D body;
        private string lastKey;
        private bool airborne = true;
        private readonly float[] probes = new float[3];

        public bool LogToConsole { get => logToConsole; set => logToConsole = value; }

        private void Awake() { player = GetComponent<PlayerUnit>(); body = GetComponent<CapsuleCollider2D>(); }

        private void OnDisable() { lastKey = null; airborne = true; }

        // Logs each new touch: a landing or a hang after being in the air, and a change of type while touching
        // (12-03, user: 콘솔에 로그 뜨게 — landing again on the same tiles logs again).
        private void LateUpdate()
        {
            if (!logToConsole || !Debug.isDebugBuild || player == null || body == null || player.Motor == null) return;
            string key, text;
            if (player.Cling != null && player.Cling.IsClinging) Face(player.Cling, out key, out text);
            else if (player.Motor.Ground != null) Floor(player.Motor.Ground, out key, out text);
            else { airborne = true; return; }   // in the air: the last touch stands until the next one
            if (key == lastKey && !airborne) return;
            lastKey = key;
            airborne = false;
            Debug.Log(Prefix + text, this);
        }

        private void Face(PlayerCling cling, out string key, out string text)
        {
            var touch = cling.LastTouched;
            bool wall = cling.Normal.x != 0f;
            string kind = wall ? "벽" : "천장";
            key = "face:" + cling.TouchedVersion;
            var map = touch.Collider != null ? touch.Collider.GetComponent<Tilemap>() : null;
            if (map != null)
            {
                // The middle of that stretch, half a cell beyond the face line.
                float along = (touch.Min + touch.Max) * .5f;
                float into = wall ? -Mathf.Sign(cling.Normal.x) * map.cellSize.x * .5f : -Mathf.Sign(cling.Normal.y) * map.cellSize.y * .5f;
                Vector2 point = wall ? new Vector2(cling.FaceLine + into, along) : new Vector2(along, cling.FaceLine + into);
                text = Tile(kind, map, map.WorldToCell(point), touch.Group) + " · 저장 종류 " + cling.Group;
                return;
            }
            text = Box(kind, touch.Collider, touch.Group) + " · 저장 종류 " + cling.Group;
        }

        private void Floor(Collider2D ground, out string key, out string text)
        {
            Bounds feet = body.bounds;
            float y = feet.min.y - .05f;
            var map = ground.GetComponent<Tilemap>();
            if (map != null)
            {
                // The middle of her feet, else either edge (over a gap), as the terrain teleport reads it.
                probes[0] = feet.center.x; probes[1] = feet.min.x + .05f; probes[2] = feet.max.x - .05f;
                foreach (float x in probes)
                {
                    var cell = map.WorldToCell(new Vector3(x, y));
                    var tile = map.GetTile(cell);
                    if (tile == null) continue;
                    int group = TerrainLink.GroupAt(ground, new Vector2(x, y));
                    key = "floor:" + ground.GetInstanceID() + ":" + tile.GetInstanceID() + ":" + group;
                    text = Tile("바닥", map, cell, group);
                    return;
                }
            }
            int boxGroup = TerrainLink.GroupOf(ground);
            key = "floor:" + ground.GetInstanceID() + ":" + boxGroup;
            text = Box("바닥", ground, boxGroup);
        }

        private static string Tile(string kind, Tilemap map, Vector3Int cell, int group)
        {
            var tile = map.GetTile(cell);
            string name = tile == null ? "(빈 칸)" : string.IsNullOrEmpty(tile.name) ? tile.GetType().Name : tile.name;
            return kind + " · " + name + " (종류 " + group + ") · 칸 (" + cell.x + ", " + cell.y + ") · " + map.name;
        }

        private static string Box(string kind, Collider2D collider, int group) =>
            kind + " · " + (collider == null ? "(없음)" : collider.name) + " (종류 " + group + ") · 상자";
    }
}
