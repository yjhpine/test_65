using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using ActionPlatformer.Presentation;

namespace ActionPlatformer.Editor
{
    // Explicit authoring commands only. Never change combat tuning or scene instances.
    public static class GlitchSlashImporter
    {
        private const string ProfilePath = "Assets/_Game/Data/Presentation/PlayerVfx.asset";

        [Serializable] private sealed class Manifest { public float[] unityPivot; }

        [MenuItem("Game/Effects/Import Generated Glitch Combo")]
        public static void Import()
        {
            const string root = "Assets/_Game/Art/Effects/PixelFxGlitchCombo";
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<PlayerVfxProfile>(ProfilePath));
            for (int strike = 1; strike <= 3; strike++)
                Assign(data.FindProperty($"comboSlash{strike}Frames"), ImportFrames($"custom/glitch-slash-{strike}",
                    $"{root}/Strike{strike}", 96, new Vector2(.4f, .5f), "Generate glitch-slash-1/2/3 with Tools/PixelFx first."));
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("Glitch combo VFX imported: three separate strike frame arrays; combat settings unchanged.");
        }

        // Slashes traced on the 36 px hero's sword trails (hero-slash-ground1/2, air1/2, lift, emergence, slam and their
        // -finisher cuts): two art pixels per hero pixel (48 PPU beside the hero's 24), pivot on the hero's pivot.
        // A shorter render leaves no stale frames.
        [MenuItem("Game/Effects/Import Generated Hero Slash Trails")]
        public static void ImportHeroSlashTrails()
        {
            const string root = "Assets/_Game/Art/Effects/PixelFxHeroSlash";
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<PlayerVfxProfile>(ProfilePath));
            foreach (var (kind, folder) in new[] { ("ground", "Ground"), ("air", "Air") })
                foreach (bool finisher in new[] { false, true })
                    for (int swing = 1; swing <= 2; swing++)
                    {
                        string name = $"hero-slash-{kind}{swing}" + (finisher ? "-finisher" : ""), id = "custom/" + name;
                        string destination = $"{root}/{folder}{swing}" + (finisher ? "Finisher" : "");
                        string manifest = $"Library/PixelFxPipeline/output/{id}/manifest.json", missing = $"Generate {name} with Tools/PixelFx first.";
                        if (!File.Exists(manifest)) throw new InvalidOperationException(missing);
                        var pivot = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifest)).unityPivot;
                        if (Directory.Exists(destination))
                            foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
                        Assign(data.FindProperty($"{kind}{(finisher ? "Finisher" : "Slash")}{swing}Frames"),
                            ImportFrames(id, destination, 48, new Vector2(pivot[0], pivot[1]), missing));
                    }
            // Lift, emergence and the slam's landing: one sprite each, so one trail each.
            foreach (var (kind, folder) in new[] { ("lift", "Lift"), ("emergence", "Emergence"), ("slam", "Slam") })
                foreach (bool finisher in new[] { false, true })
                {
                    string name = $"hero-slash-{kind}" + (finisher ? "-finisher" : ""), id = "custom/" + name;
                    string destination = $"{root}/{folder}" + (finisher ? "Finisher" : "");
                    string manifest = $"Library/PixelFxPipeline/output/{id}/manifest.json", missing = $"Generate {name} with Tools/PixelFx first.";
                    if (!File.Exists(manifest)) throw new InvalidOperationException(missing);
                    var pivot = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifest)).unityPivot;
                    if (Directory.Exists(destination))
                        foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
                    Assign(data.FindProperty($"{kind}{(finisher ? "Finisher" : "Slash")}Frames"),
                        ImportFrames(id, destination, 48, new Vector2(pivot[0], pivot[1]), missing));
                }
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("Hero slash trails imported into PlayerVfx: ground and air swings 1-2, lift, emergence and slam, with finisher cuts; combat settings unchanged.");
        }

        // The charged strike (2026-11-30): its long crescent (hero-slash-strong) and the energy drawn in while it charges
        // (charge-gather). Both on the hero's grid like the trails: two art pixels per hero pixel (48 PPU), pivot on her pivot.
        // 2026-12-06: also the crescent of a strike aimed up (hero-slash-strong-up).
        public static readonly (string name, string destination, string field)[] StrongStrikeEffects = {
            ("hero-slash-strong", "Assets/_Game/Art/Effects/PixelFxHeroSlash/Strong", "strongSlashFrames"),
            ("hero-slash-strong-up", "Assets/_Game/Art/Effects/PixelFxHeroSlash/StrongUp", "strongUpSlashFrames"),
            ("charge-gather", "Assets/_Game/Art/Effects/PixelFxChargeGather", "chargeGatherFrames") };

        [MenuItem("Game/Effects/Import Generated Strong Strike Effects")]
        public static void ImportStrongStrikeEffects()
        {
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<PlayerVfxProfile>(ProfilePath));
            foreach (var (name, destination, field) in StrongStrikeEffects) ImportStrongStrikeEffect(data, name, destination, field);
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("Strong strike crescents and charge gather imported into PlayerVfx; strike rules unchanged.");
        }

        // One of StrongStrikeEffects into the profile (not applied or saved: the caller does that).
        public static void ImportStrongStrikeEffect(SerializedObject data, string name, string destination, string field)
        {
            string id = "custom/" + name, missing = $"Generate {name} with Tools/PixelFx first.";
            string manifest = $"Library/PixelFxPipeline/output/{id}/manifest.json";
            if (!File.Exists(manifest)) throw new InvalidOperationException(missing);
            string text = File.ReadAllText(manifest);
            var pivot = JsonUtility.FromJson<Manifest>(text).unityPivot;
            // A shorter render must not leave stale frames behind (they would sort into the array).
            if (Directory.Exists(destination))
                foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            Assign(data.FindProperty(field), ImportFrames(id, destination, 48, new Vector2(pivot[0], pivot[1]), missing));
            if (field == "strongSlashFrames") data.FindProperty("strongSlashFps").floatValue = JsonUtility.FromJson<LoopManifest>(text).fps;
        }

        // The ground combo's three swings (2026-12-02): the strong crescent's drawing at half its size for the first and
        // second (hero-slash-ground1/2-arc), a ring round her for the finisher's spin (hero-slash-ground3-arc), on the
        // hero's grid like the trails (48 PPU), pivot on her pivot.
        // 12-02 later: every other sword swing too (air 2, lift, emergence, the slam's landing; air 1/3 use ground 1's).
        [MenuItem("Game/Effects/Import Generated Swing Arcs")]
        public static void ImportGroundSwingArcs()
        {
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<PlayerVfxProfile>(ProfilePath));
            foreach (var (name, destination, field) in new[] {
                ("hero-slash-ground1-arc", "Assets/_Game/Art/Effects/PixelFxHeroSlash/Ground1Arc", "groundArc1Frames"),
                ("hero-slash-ground2-arc", "Assets/_Game/Art/Effects/PixelFxHeroSlash/Ground2Arc", "groundArc2Frames"),
                ("hero-slash-ground3-arc", "Assets/_Game/Art/Effects/PixelFxHeroSlash/Ground3Arc", "groundArc3Frames"),
                ("hero-slash-air2-arc", "Assets/_Game/Art/Effects/PixelFxHeroSlash/Air2Arc", "air2ArcFrames"),
                ("hero-slash-lift-arc", "Assets/_Game/Art/Effects/PixelFxHeroSlash/LiftArc", "liftArcFrames"),
                ("hero-slash-slam-arc", "Assets/_Game/Art/Effects/PixelFxHeroSlash/SlamArc", "slamArcFrames") })
            {
                string id = "custom/" + name, missing = $"Generate {name} with Tools/PixelFx first.";
                string manifest = $"Library/PixelFxPipeline/output/{id}/manifest.json";
                if (!File.Exists(manifest)) throw new InvalidOperationException(missing);
                string text = File.ReadAllText(manifest);
                var pivot = JsonUtility.FromJson<Manifest>(text).unityPivot;
                // A shorter render must not leave stale frames behind (they would sort into the array).
                if (Directory.Exists(destination))
                    foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
                Assign(data.FindProperty(field), ImportFrames(id, destination, 48, new Vector2(pivot[0], pivot[1]), missing));
                data.FindProperty("groundArcFps").floatValue = JsonUtility.FromJson<LoopManifest>(text).fps;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("Swing arcs imported into PlayerVfx (ground 1-3, air 2, lift, emergence, slam); attack rules unchanged.");
        }

        // Ready and blocked variants of the aiming marker, on the player's 18 px grid, centered on the destination.
        [MenuItem("Game/Effects/Import Generated Glitch Marker")]
        public static void ImportGlitchMarker()
        {
            ImportOnPlayerGrid(("glitch-marker-ready", "Assets/_Game/Art/Effects/PixelFxGlitchMarker/Ready", "glitchMarkerReadyFrames"),
                ("glitch-marker-blocked", "Assets/_Game/Art/Effects/PixelFxGlitchMarker/Blocked", "glitchMarkerBlockedFrames"));
            Debug.Log("Glitch marker VFX imported into PlayerVfx; glitch rules unchanged.");
        }

        // The reticle round the monster a glitch locked onto: native 18 px grid, centered on the monster.
        [MenuItem("Game/Effects/Import Generated Lock-On Marker")]
        public static void ImportLockOnMarker()
        {
            const string destination = "Assets/_Game/Art/Effects/PixelFxLockOn";
            // A shorter render must not leave stale frames behind (they would sort into the array).
            if (Directory.Exists(destination))
                foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            ImportOnPlayerGrid(("lock-on", destination, "lockOnFrames"));
            Debug.Log("Lock-on marker imported into PlayerVfx; glitch rules unchanged.");
        }

        // The straight glitch streak between departure and arrival: left-edge pivot, tiled along the path at its own size.
        [MenuItem("Game/Effects/Import Generated Glitch Streak")]
        public static void ImportGlitchStreak()
        {
            const string destination = "Assets/_Game/Art/Effects/PixelFxGlitchStreak";
            // A shorter render must not leave stale frames behind (they would sort into the array).
            if (Directory.Exists(destination))
                foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            ImportOnPlayerGrid(("glitch-streak", destination, "glitchStreakFrames"));
            Debug.Log("Glitch streak imported into PlayerVfx; glitch rules unchanged.");
        }

        // Hit debris (pivot on the contact point) and the kill burst (pivot on the body center), on the player's grid.
        [MenuItem("Game/Effects/Import Generated Contact Bursts")]
        public static void ImportContactBursts()
        {
            ImportOnPlayerGrid(("glitch-hit-debris", "Assets/_Game/Art/Effects/PixelFxContactBursts/Debris", "hitDebrisFrames"),
                ("glitch-shatter", "Assets/_Game/Art/Effects/PixelFxContactBursts/Shatter", "killShatterFrames"));
            Debug.Log("Contact burst VFX imported into PlayerVfx; combat settings unchanged.");
        }

        [Serializable] private sealed class LoopManifest { public float fps; }

        // The shared enemy danger zone: a looping red glitch tile on the player's 18 px grid, put into Data/Presentation/AttackZone.
        // Only the frames and their fps are replaced; the opacity ramp and sorting already in the profile are kept.
        [MenuItem("Game/Effects/Import Generated Attack Zone")]
        public static void ImportAttackZone()
        {
            const string id = "custom/attack-zone", destination = "Assets/_Game/Art/Effects/PixelFxAttackZone";
            const string profilePath = "Assets/_Game/Data/Presentation/AttackZone.asset", missing = "Generate attack-zone with Tools/PixelFx first.";
            string manifest = $"Library/PixelFxPipeline/output/{id}/manifest.json";
            if (!File.Exists(manifest)) throw new InvalidOperationException(missing);
            string text = File.ReadAllText(manifest);
            var pivot = JsonUtility.FromJson<Manifest>(text).unityPivot;
            float fps = JsonUtility.FromJson<LoopManifest>(text).fps;
            // A shorter loop must not leave stale frames behind (they would sort into the array).
            if (Directory.Exists(destination))
                foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            var frames = ImportFrames(id, destination, 18, new Vector2(pivot[0], pivot[1]), missing);
            // A 1 px border, drawn Tiled: the rim stays one art pixel wide and the glitch noise keeps its pixel size.
            for (int i = 0; i < frames.Length; i++)
            {
                string path = AssetDatabase.GetAssetPath(frames[i]);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.spriteBorder = new Vector4(1, 1, 1, 1);
                importer.SaveAndReimport();
                frames[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            var profile = AssetDatabase.LoadAssetAtPath<AttackZoneProfile>(profilePath);
            if (profile == null) { profile = ScriptableObject.CreateInstance<AttackZoneProfile>(); AssetDatabase.CreateAsset(profile, profilePath); }
            var data = new SerializedObject(profile);
            Assign(data.FindProperty("frames"), frames);
            if (fps > 0f) data.FindProperty("fps").floatValue = fps;
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log($"Attack zone imported into Data/Presentation/AttackZone ({frames.Length} frames, {fps} fps); enemy attacks unchanged.");
        }

        // Barrage shots, the mortar blast and the shot pop into Data/Presentation/EnemyProjectiles, and the active domain
        // field (a looping violet tile, drawn Tiled like the attack zone) into Data/Presentation/DomainField.
        // Only frames and fps are replaced; damage, motion and the profiles' other settings stay as they are.
        [MenuItem("Game/Effects/Import Generated Ranged Enemy Effects")]
        public static void ImportRangedEnemyEffects()
        {
            const string root = "Assets/_Game/Art/Effects/PixelFxEnemyShots", shotsPath = "Assets/_Game/Data/Presentation/EnemyProjectiles.asset";
            var shots = AssetDatabase.LoadAssetAtPath<EnemyProjectileProfile>(shotsPath);
            if (shots == null) { shots = ScriptableObject.CreateInstance<EnemyProjectileProfile>(); AssetDatabase.CreateAsset(shots, shotsPath); }
            var data = new SerializedObject(shots);
            foreach (var (name, folder, slot) in new[] { ("enemy-bolt", "Bolt", "boltFrames"), ("enemy-pellet", "Pellet", "pelletFrames"),
                ("enemy-heavy", "Heavy", "heavyFrames"), ("enemy-shell", "Shell", "shellFrames"), ("enemy-blast", "Blast", "blastFrames"),
                ("enemy-shot-pop", "Pop", "popFrames") })
                Assign(data.FindProperty(slot), ImportFresh("custom/" + name, $"{root}/{folder}", $"Generate {name} with Tools/PixelFx first.", false, out _));
            data.ApplyModifiedPropertiesWithoutUndo();
            const string fieldPath = "Assets/_Game/Data/Presentation/DomainField.asset";
            var frames = ImportFresh("custom/domain-field", "Assets/_Game/Art/Effects/PixelFxDomainField", "Generate domain-field with Tools/PixelFx first.", true, out float fps);
            var profile = AssetDatabase.LoadAssetAtPath<AttackZoneProfile>(fieldPath);
            bool created = profile == null;
            if (created) { profile = ScriptableObject.CreateInstance<AttackZoneProfile>(); AssetDatabase.CreateAsset(profile, fieldPath); }
            var field = new SerializedObject(profile);
            Assign(field.FindProperty("frames"), frames);
            if (fps > 0f) field.FindProperty("fps").floatValue = fps;
            if (created)
            {
                // A steady field (no ramp), drawn just under the red attack zones.
                field.FindProperty("startAlpha").floatValue = .55f; field.FindProperty("impactAlpha").floatValue = .55f;
                field.FindProperty("sortingOffset").intValue = 1;
            }
            field.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("Ranged enemy effects imported into Data/Presentation/EnemyProjectiles and DomainField; enemy rules unchanged.");
        }

        // Replaces the folder's frames (a shorter render leaves no stale ones) on the player's 18 px grid; tiles get a 1 px border.
        private static Sprite[] ImportFresh(string id, string destination, string missing, bool tile, out float fps)
        {
            string manifest = $"Library/PixelFxPipeline/output/{id}/manifest.json";
            if (!File.Exists(manifest)) throw new InvalidOperationException(missing);
            string text = File.ReadAllText(manifest);
            var pivot = JsonUtility.FromJson<Manifest>(text).unityPivot;
            fps = JsonUtility.FromJson<LoopManifest>(text).fps;
            if (Directory.Exists(destination))
                foreach (string old in Directory.GetFiles(destination, "*.png")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            var frames = ImportFrames(id, destination, 18, new Vector2(pivot[0], pivot[1]), missing);
            if (!tile) return frames;
            for (int i = 0; i < frames.Length; i++)
            {
                string path = AssetDatabase.GetAssetPath(frames[i]);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.spriteBorder = new Vector4(1, 1, 1, 1);
                importer.SaveAndReimport();
                frames[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            return frames;
        }

        private static void ImportOnPlayerGrid(params (string name, string destination, string field)[] effects)
        {
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<PlayerVfxProfile>(ProfilePath));
            foreach (var (name, destination, field) in effects)
            {
                string id = "custom/" + name, missing = $"Generate {name} with Tools/PixelFx first.";
                string manifest = $"Library/PixelFxPipeline/output/{id}/manifest.json";
                if (!File.Exists(manifest)) throw new InvalidOperationException(missing);
                var pivot = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifest)).unityPivot;
                Assign(data.FindProperty(field), ImportFrames(id, destination, 18, new Vector2(pivot[0], pivot[1]), missing));
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        private static Sprite[] ImportFrames(string id, string destination, float pixelsPerUnit, Vector2 pivot, string missing)
        {
            string source = $"Library/PixelFxPipeline/output/{id}";
            if (!Directory.Exists(source + "/frames")) throw new InvalidOperationException(missing);
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source + "/frames", "*.png"))
                File.Copy(file, destination + "/" + Path.GetFileName(file), true);
            foreach (string file in new[] { "manifest.json", "LICENSE", "NOTICE.md" })
                File.Copy(source + "/" + file, destination + "/" + file, true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var files = Directory.GetFiles(destination, "*.png").OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var sprites = new Sprite[files.Length];
            for (int i = 0; i < files.Length; i++)
            {
                string path = files[i].Replace('\\', '/');
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = pixelsPerUnit;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = pivot;
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
                sprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            return sprites;
        }

        private static void Assign(SerializedProperty array, Sprite[] sprites)
        {
            array.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }
    }
}
