using ActionPlatformer.Units.Features;
using UnityEditor;
using UnityEngine;

namespace ActionPlatformer.Editor
{
    // Explicit, repeatable wiring (2026-12-06 강타 공중전): every enemy and boss prefab that can be launched gets a
    // LaunchTilt on its root, pointed at its Visual child and its body collider. Variants inherit it from their base.
    // Never changes a scene or runs on import. Batch: -executeMethod ActionPlatformer.Editor.LaunchTiltSetup.AddToEnemies
    public static class LaunchTiltSetup
    {
        [MenuItem("Game/Prototype/Add Launch Tilt To Enemies")]
        public static void AddToEnemies()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("Stop Play Mode before adding the launch tilt."); return; }
            int added = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Game/Prefabs/Enemies", "Assets/_Game/Prefabs/Bosses" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || PrefabUtility.GetPrefabAssetType(asset) == PrefabAssetType.Variant) continue;
                if (asset.GetComponent<ILaunchable>() == null || asset.GetComponent<LaunchTilt>() != null) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var visual = root.transform.Find("Visual");
                    if (visual == null) { Debug.LogWarning("No Visual child, launch tilt skipped: " + path); continue; }
                    Collider2D body = null;
                    foreach (var candidate in root.GetComponents<Collider2D>())
                        if (!candidate.isTrigger) { body = candidate; break; }
                    var tilt = root.AddComponent<LaunchTilt>();
                    var serialized = new SerializedObject(tilt);
                    serialized.FindProperty("visual").objectReferenceValue = visual;
                    serialized.FindProperty("body").objectReferenceValue = body;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    added++;
                    Debug.Log("Launch tilt added: " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            Debug.Log("Launch tilt added to " + added + " prefab(s).");
        }
    }
}
