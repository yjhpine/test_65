using System.Linq;
using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    public sealed class PlayerVisualAssetTests
    {
        [Test] public void PlayerEffectsHaveAllOrderedFramesAndDoNotAddGameplayComponents()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var visual = prefab.GetComponentInChildren<PlayerVisual>();
            var data = new SerializedObject(new SerializedObject(visual).FindProperty("vfxProfile").objectReferenceValue);
            var slash = data.FindProperty("basicAttackEffectFrames"); Assert.That(slash.arraySize, Is.EqualTo(16));
            for (int i = 0; i < slash.arraySize; i++)
            {
                var frame = (Sprite)slash.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(frame, Is.Not.Null);
                Assert.That(frame.name, Is.EqualTo("white_slash_" + i.ToString("D2")));
                Assert.That(frame.rect.size, Is.EqualTo(new Vector2(128,128)));
                Assert.That(frame.pivot, Is.EqualTo(new Vector2(64,64)));
                Assert.That(frame.pixelsPerUnit, Is.EqualTo(128f));
                Assert.That(AssetDatabase.GetAssetPath(frame), Does.StartWith("Assets/_Game/Art/Effects/CombatFxFree/"));
            }
            // 2026-12-01 (user: 글리치 vfx 새로 만든거로 적용): the glitch endpoint burst is the Codixel one (7 drawings, the last
            // two held for two 30 fps steps). The game scales it to GlitchEffectSize.
            var burst = data.FindProperty("glitchEffectFrames");
            int[] order = { 0, 1, 2, 3, 4, 5, 5, 6, 6 };
            Assert.That(burst.arraySize, Is.EqualTo(order.Length));
            for (int i = 0; i < burst.arraySize; i++)
            {
                var frame = (Sprite)burst.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(frame, Is.Not.Null);
                Assert.That(frame.name, Is.EqualTo("codixel-glitch-burst-" + order[i].ToString("D3")));
                Assert.That(frame.rect.size, Is.EqualTo(new Vector2(48,48)));
                Assert.That(frame.pivot, Is.EqualTo(new Vector2(24,24)));
                Assert.That(frame.pixelsPerUnit, Is.EqualTo(24f));
                Assert.That(AssetDatabase.GetAssetPath(frame), Does.StartWith("Assets/_Game/Art/Effects/CodixelFx/GlitchBurst/"));
            }
            Assert.That(visual.GetComponentsInChildren<Collider2D>(true), Is.Empty);
            Assert.That(visual.GetComponent<Animator>().applyRootMotion, Is.False);
        }
        // The slashes traced on the 36 px hero's sword trails (2026-11-30): 20 frames per swing, two art pixels per hero
        // pixel (48 PPU beside the hero's 24), pivot on the hero's pivot (128, 120 of a 256 px frame).
        [Test] public void HeroSlashTrailsHaveTwentyFramesOnTheHeroPivot()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var profile = (ActionPlatformer.Presentation.PlayerVfxProfile)new SerializedObject(prefab.GetComponentInChildren<PlayerVisual>())
                .FindProperty("vfxProfile").objectReferenceValue;
            var kinds = new[] { (PlayerAttack.Side, "ground", true), (PlayerAttack.Air, "air", true),
                (PlayerAttack.Lift, "lift", false), (PlayerAttack.Emergence, "emergence", false), (PlayerAttack.Slam, "slam", false) };
            foreach (var (kind, label, alternates) in kinds)
            foreach (bool finisher in new[] { false, true })
            for (int variant = 0; variant <= 1; variant++)
            {
                // Combos have an art per alternating swing; the others one art for both.
                string name = "hero-slash-" + label + (alternates ? (variant + 1).ToString() : "") + (finisher ? "-finisher" : "");
                var frames = profile.TrailSlashFrames(kind, variant, finisher);
                Assert.That(frames, Has.Length.EqualTo(20), name);
                for (int i = 0; i < frames.Length; i++)
                {
                    Assert.That(frames[i], Is.Not.Null, name);
                    Assert.That(frames[i].name, Is.EqualTo(name + "-" + i.ToString("D3")));
                    Assert.That(frames[i].rect.size, Is.EqualTo(new Vector2(256, 256)), name);
                    Assert.That(frames[i].pivot, Is.EqualTo(new Vector2(128, 120)), name);
                    Assert.That(frames[i].pixelsPerUnit, Is.EqualTo(48f), name);
                    string path = AssetDatabase.GetAssetPath(frames[i]);
                    Assert.That(path, Does.StartWith("Assets/_Game/Art/Effects/PixelFxHeroSlash/"));
                    Assert.That(((TextureImporter)AssetImporter.GetAtPath(path)).filterMode, Is.EqualTo(FilterMode.Point));
                }
            }
        }
        [Test] public void PlayerDamageFeedbackUsesTheRequestedSlowShakeAndHurtSound()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset");
            // User request 2026-12-01 (was a full stop, 11-05): slow motion at 0.25x for 0.2 s, then 0.1 s back to normal
            // speed, the hit pose playing through it.
            Assert.That(tuning.DamageSlowTimeScale, Is.EqualTo(.25f).Within(1e-6f));
            Assert.That(tuning.DamageSlowDuration, Is.EqualTo(.2f).Within(1e-6f));
            Assert.That(tuning.DamageSlowRecovery, Is.EqualTo(.1f).Within(1e-6f));
            Assert.That(tuning.DamageShakeAmplitude, Is.EqualTo(8f).Within(1e-6f));
            Assert.That(tuning.DamageInvulnerability, Is.EqualTo(1.5f).Within(1e-6f));
            Assert.That(tuning.TryValidate(), Is.True);
            var sounds = AssetDatabase.LoadAssetAtPath<PlayerSfxDefinition>("Assets/_Game/Audio/Combat/PlayerSfx.asset");
            Assert.That(sounds.Hurt, Is.Not.Null);
            Assert.That(sounds.Hurt.name, Is.EqualTo("Hurt"));
            Assert.That(AssetDatabase.GetAssetPath(sounds.Hurt), Is.EqualTo("Assets/_Game/Audio/Combat/Hurt.wav"));
            Assert.That(sounds.Hurt.length, Is.InRange(.2f, .5f));
        }
        [Test] public void GlitchStreakIsAnEightFrameTealAndRedTileOnThePlayerGrid()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var profile = (ActionPlatformer.Presentation.PlayerVfxProfile)new SerializedObject(prefab.GetComponentInChildren<PlayerVisual>())
                .FindProperty("vfxProfile").objectReferenceValue;
            Assert.That(profile.GlitchStreakFrames, Has.Length.EqualTo(8));
            Assert.That(profile.GlitchStreakFps, Is.EqualTo(30f).Within(1e-4f));
            Assert.That(profile.GlitchStreakDrawTime, Is.EqualTo(.05f).Within(1e-4f));
            var looks = new System.Collections.Generic.HashSet<string>();
            int teal = 0, red = 0;
            foreach (var frame in profile.GlitchStreakFrames)
            {
                string path = AssetDatabase.GetAssetPath(frame);
                // 2026-12-01: the Codixel streak, on the 24 PPU hero's pixel grid.
                Assert.That(path, Does.StartWith("Assets/_Game/Art/Effects/CodixelFx/GlitchStreak/"));
                Assert.That(frame.rect.size, Is.EqualTo(new Vector2(32, 16)), path);
                Assert.That(frame.pixelsPerUnit, Is.EqualTo(24f), path);
                Assert.That(frame.pivot, Is.EqualTo(new Vector2(0, 8)), path + ": left edge = the departure side");
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
                Assert.That(settings.spriteMeshType, Is.EqualTo(SpriteMeshType.FullRect), "Tiled drawing needs a full-rect mesh.");
                Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point));
                var art = new Texture2D(2, 2);
                try
                {
                    Assert.That(art.LoadImage(System.IO.File.ReadAllBytes(path)), Is.True);
                    foreach (var pixel in art.GetPixels())
                    {
                        if (pixel.a < .5f) continue;
                        if (pixel.b > pixel.r + .2f) teal++;
                        else if (pixel.r > pixel.b + .2f) red++;
                    }
                    looks.Add(System.Convert.ToBase64String(art.EncodeToPNG()));
                }
                finally { Object.DestroyImmediate(art); }
            }
            Assert.That(teal, Is.GreaterThan(0)); Assert.That(red, Is.GreaterThan(0), "the glitch teal/red pair");
            Assert.That(looks.Count, Is.EqualTo(8), "every frame differs");
        }

        // Design v0.3: the player and the slammed enemy fall at one speed (user decision 2026-11-05: 36).
        [Test] public void SlamDescentAndKnockdownShareOneSpeed()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset");
            Assert.That(tuning.SlamSpeed, Is.EqualTo(36f).Within(1e-6f));
            Assert.That(tuning.SlamKnockdownSpeed, Is.EqualTo(tuning.SlamSpeed).Within(1e-6f));
            var defaults = ScriptableObject.CreateInstance<PlayerCombatTuning>();
            try { Assert.That(defaults.SlamSpeed, Is.EqualTo(defaults.SlamKnockdownSpeed).Within(1e-6f), "code defaults agree too"); }
            finally { Object.DestroyImmediate(defaults); }
        }
        // 2026-11-30: wall cling (4 x 250 ms), wall slide (2 x 90 ms) and ceiling hang (4 x 250 ms), looping, on the
        // hero's sprite grid; played directly while hanging, without transitions or the action timeline.
        [Test] public void ClingPosesAreLoopingHeroClips()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var controller = (AnimatorController)prefab.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            var machine = controller.layers[0].stateMachine;
            foreach (var (name, frames, seconds) in new[] { ("WallCling", 4, 1f), ("WallSlide", 2, .18f), ("CeilingHang", 4, 1f),
                ("WallSprint", 8, .8f), ("CeilingCrawl", 8, .8f) })
            {
                var state = machine.states.Single(s => s.state.name == name).state;
                Assert.That(state.timeParameterActive, Is.False, name);
                Assert.That(state.transitions, Is.Empty, name);
                var clip = (AnimationClip)state.motion;
                Assert.That(clip, Is.Not.Null, name);
                Assert.That(clip.isLooping, Is.True, name);
                Assert.That(clip.length, Is.EqualTo(seconds).Within(.02f), name);
                var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
                Assert.That(keys, Has.Length.EqualTo(frames), name);
                // 2026-12-03 (user): the wall climb holds each cut for six 60 fps frames (100 ms).
                if (name == "WallSprint")
                    for (int i = 0; i < keys.Length; i++)
                        Assert.That(keys[i].time, Is.EqualTo(i * 6f / 60f).Within(1e-4f), name + " cut " + i);
                foreach (var key in keys)
                {
                    var sprite = (Sprite)key.value;
                    Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(128f, 128f)), name);
                    Assert.That(sprite.pixelsPerUnit, Is.EqualTo(24f), name);
                    Assert.That(sprite.pivot, Is.EqualTo(new Vector2(65.5f, 28f)), name);
                    Assert.That(AssetDatabase.GetAssetPath(sprite), Does.StartWith("Assets/Art/PixelHero/"), name);
                }
            }
        }

        // 2026-11-30: the charged strike has its own pose (windup, then the end pose) read by ActionTime, one long crescent
        // and the energy gathered while it charges, both on the hero's grid (48 PPU beside her 24, pivot on her pivot),
        // and the sprite shader can draw the two-tone glitch outline of a full charge.
        [Test] public void StrongStrikePoseCrescentAndChargeGatherAreOnTheHeroGrid()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var visual = prefab.transform.Find("Visual");
            var controller = (AnimatorController)visual.GetComponent<Animator>().runtimeAnimatorController;
            var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == "Strike").state;
            Assert.That(state.timeParameterActive, Is.True);
            Assert.That(state.timeParameter, Is.EqualTo("ActionTime"));
            Assert.That(state.transitions, Is.Empty);
            var clip = (AnimationClip)state.motion;
            Assert.That(clip.isLooping, Is.False);
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
            Assert.That(keys.Select(k => k.time), Is.EqualTo(new[] { 0f, .5f }));
            Assert.That(keys.Select(k => k.value.name), Is.EqualTo(new[] { "hero_strike_01", "hero_strike_02" }));
            foreach (var key in keys)
            {
                var sprite = (Sprite)key.value;
                Assert.That(sprite.pixelsPerUnit, Is.EqualTo(24f));
                Assert.That(sprite.pivot, Is.EqualTo(new Vector2(65.5f, 28f)));
            }
            var profile = AssetDatabase.LoadAssetAtPath<ActionPlatformer.Presentation.PlayerVfxProfile>("Assets/_Game/Data/Presentation/PlayerVfx.asset");
            Assert.That(profile.StrongSlashFrames, Has.Length.EqualTo(26));
            Assert.That(profile.StrongSlashFps, Is.EqualTo(60f));
            Assert.That(profile.ChargeGatherFrames, Has.Length.EqualTo(19));
            // Aimed up, its own rising crescent (12-06), on the same grid with its pivot on hers.
            Assert.That(profile.StrongUpSlashFrames, Has.Length.EqualTo(26));
            foreach (var (frames, pivot) in new[] { (profile.StrongSlashFrames, new Vector2(176f, 152f)),
                (profile.StrongUpSlashFrames, new Vector2(64f, 80f)), (profile.ChargeGatherFrames, new Vector2(96f, 88f)) })
                foreach (var sprite in frames)
                {
                    Assert.That(sprite, Is.Not.Null);
                    Assert.That(sprite.pixelsPerUnit, Is.EqualTo(48f), sprite.name);
                    Assert.That(sprite.pivot, Is.EqualTo(pivot), sprite.name);
                    Assert.That(sprite.texture.filterMode, Is.EqualTo(FilterMode.Point), sprite.name);
                }
            var material = visual.GetComponent<SpriteRenderer>().sharedMaterial;
            Assert.That(material.HasProperty("_OutlineColor2"), Is.True);
            Assert.That(material.HasProperty("_OutlineSplit"), Is.True);
            Assert.That(material.GetFloat("_OutlineSplit"), Is.EqualTo(0f), "one color unless the player turns it on");
        }

        // 2026-12-01 (animation session): bridges between actions, played once by time on the hero's sprite grid.
        // 2026-12-03 (animation session, user: 벽타기 중 끝에서 위로 올라가는 애님): the one-hand ledge vault, 3 cuts
        // 80/80/160 ms played once (the landing crouch dropped, user: 이 프레임은 그냥 빼자), read by ActionTime (the
        // climb-over's progress) on the hero's grid.
        [Test] public void TheLedgeVaultIsAOneShotHeroClipReadByActionTime()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var controller = (AnimatorController)prefab.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == "LedgeVault").state;
            Assert.That(state.timeParameterActive, Is.True);
            Assert.That(state.timeParameter, Is.EqualTo("ActionTime"));
            Assert.That(state.transitions, Is.Empty);
            var clip = (AnimationClip)state.motion;
            Assert.That(clip.isLooping, Is.False);
            Assert.That(clip.length, Is.EqualTo(.32f).Within(.005f));
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
            Assert.That(keys.Select(k => k.time), Is.EqualTo(new[] { 0f, .08f, .16f }).Within(1e-4f));
            for (int i = 0; i < keys.Length; i++)
            {
                var sprite = (Sprite)keys[i].value;
                Assert.That(sprite.name, Is.EqualTo($"hero_ledge_vault_{i + 1:00}"));
                Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(128f, 128f)));
                Assert.That(sprite.pixelsPerUnit, Is.EqualTo(24f));
                Assert.That(sprite.pivot, Is.EqualTo(new Vector2(65.5f, 28f)));
                Assert.That(AssetDatabase.GetAssetPath(sprite), Does.StartWith("Assets/Art/PixelHero/ledge_vault/"));
            }
        }

        [Test] public void BridgesAreOneShotHeroClips()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var controller = (AnimatorController)prefab.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            var machine = controller.layers[0].stateMachine;
            foreach (var (name, frames, seconds) in new[] { ("ReturnIdle1", 4, .28f), ("ReturnIdle2", 4, .28f), ("ReturnStrike", 4, .28f),
                ("RunStop", 2, .16f), ("LandIdle", 2, .15f),
                ("RunStart", 1, .06f), ("IdleToAttack", 1, .04f), ("RunToAttack", 1, .04f),
                // Second set (12-01 evening): own returns after the slam and the lift, air endings into the fall, turns.
                ("ReturnSlam", 2, .14f), ("ReturnLift", 4, .28f), ("EmergenceFall", 1, .06f), ("AirFall1", 2, .12f),
                ("AirFall2", 2, .12f), ("TurnIdle", 2, .1f), ("TurnRun", 2, .1f),
                // Picking up and throwing an enemy (12-01 night); holding loops (below).
                ("Grab", 3, .33f), ("Throw", 4, .51f),
                // Air swings landing (12-02).
                ("ReturnAir1", 4, .28f), ("ReturnAir2", 4, .28f),
                // The finisher spin's return, landing on the move, the jump's apex, turning in the air (12-02).
                ("ReturnSpin", 4, .28f), ("LandRun", 1, .06f), ("JumpApex", 2, .14f), ("AirTurn", 2, .1f) })
            {
                var state = machine.states.Single(s => s.state.name == name).state;
                Assert.That(state.timeParameterActive, Is.False, name);
                Assert.That(state.transitions, Is.Empty, name);
                var clip = (AnimationClip)state.motion;
                Assert.That(clip.isLooping, Is.False, name);
                Assert.That(clip.length, Is.EqualTo(seconds).Within(.005f), name);
                var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
                Assert.That(keys, Has.Length.EqualTo(frames), name);
                foreach (var key in keys)
                {
                    var sprite = (Sprite)key.value;
                    Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(128f, 128f)), name);
                    Assert.That(sprite.pixelsPerUnit, Is.EqualTo(24f), name);
                    Assert.That(sprite.pivot, Is.EqualTo(new Vector2(65.5f, 28f)), name);
                }
            }
        }

        // 2026-12-02 (animation session, user: 검기를 강타처럼, 절반 크기): the first and second ground swings draw their crescent
        // as an effect (19 frames, 60 fps, 384x256 at 48 PPU, pivot on the hero's pivot), so their clips hold the windup
        // frame, then the end pose from the hit (0.36); the sprite trail frames are no longer shown.
        [Test] public void TheFirstTwoGroundSwingsLeaveTheirTrailToTheCrescent()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var controller = (AnimatorController)prefab.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            foreach (var (name, art) in new[] { ("Attack1", "smear_ground1"), ("Attack2", "smear_ground2") })
            {
                var clip = (AnimationClip)controller.layers[0].stateMachine.states.Single(s => s.state.name == name).state.motion;
                var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
                Assert.That(keys.Select(k => k.time), Is.EqualTo(new[] { 0f, .36f }).Within(.001f), name);
                Assert.That(keys.Select(k => k.value.name), Is.EqualTo(new[] { $"hero_{art}_01", $"hero_{art}_04" }), name);
            }
            var profile = AssetDatabase.LoadAssetAtPath<ActionPlatformer.Presentation.PlayerVfxProfile>("Assets/_Game/Data/Presentation/PlayerVfx.asset");
            Assert.That(profile.GroundArcFps, Is.EqualTo(90f), "1.5x (12-08, user wanted it faster)");
            foreach (int variant in new[] { 0, 1, 2 })
            {
                var frames = profile.GroundArcFrames(variant);
                Assert.That(frames, Has.Length.EqualTo(19));
                foreach (var frame in frames)
                {
                    Assert.That(frame.name, Does.StartWith($"hero-slash-ground{variant + 1}-arc-"));
                    // The finisher's ring is 1.25 times the crescents' reach on a wider canvas (12-02); the pivot is still
                    // the hero's pivot (160 / 192 px in from the left, 120 up).
                    bool ring = variant == 2;
                    Assert.That(frame.rect.size, Is.EqualTo(new Vector2(ring ? 448f : 384f, 256f)));
                    Assert.That(frame.pixelsPerUnit, Is.EqualTo(48f));
                    Assert.That(frame.pivot, Is.EqualTo(new Vector2(ring ? 192f : 160f, 120f)));
                    var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(frame));
                    Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point));
                }
            }
        }

        // 2026-12-02 (user: 검기 없는 공격모션들에 이제 검기 추가하자): the other sword swings draw their crescent as an effect
        // (19 frames each, 384x256 at 48 PPU, on the hero's pivot), so their clips leave the trail frames out: the smear swings
        // hold the windup frame, then the end pose from the hit; the slam's landing starts on its landed pose.
        [Test] public void TheOtherSwingsLeaveTheirTrailToTheirCrescent()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var controller = (AnimatorController)prefab.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            foreach (var (name, times, sprites) in new[] {
                ("AirAttack1", new[] { 0f, .36f }, new[] { "hero_smear_air1_01", "hero_smear_air1_04" }),
                ("AirAttack2", new[] { 0f, .36f }, new[] { "hero_smear_air2_01", "hero_smear_air2_04" }),
                ("Lift", new[] { 0f, .36f }, new[] { "hero_smear_lift_01", "hero_smear_lift_04" }),
                ("Emergence", new[] { 0f, .36f }, new[] { "hero_smear_emergence_01", "hero_smear_emergence_04" }),
                // The front-on kneeling landing (12-02, user: 1,4 프레임만): one frame from the landing to the end.
                ("SlamLand", new[] { 0f }, new[] { "hero_slam_land_front" }) })
            {
                var clip = (AnimationClip)controller.layers[0].stateMachine.states.Single(s => s.state.name == name).state.motion;
                var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
                Assert.That(keys.Select(k => k.time), Is.EqualTo(times).Within(.001f), name);
                Assert.That(keys.Select(k => k.value.name), Is.EqualTo(sprites), name);
            }
            var profile = AssetDatabase.LoadAssetAtPath<ActionPlatformer.Presentation.PlayerVfxProfile>("Assets/_Game/Data/Presentation/PlayerVfx.asset");
            // Air swings 1 and 3 draw ground 1's crescent (user: 공중 1,3타는 지상 1타꺼 써); the emergence the lift's arch
            // (user: 잠복 후에 튀어 나오는 공격도 띄우기 공격이랑 같은 모션).
            foreach (var (kind, variant, label) in new[] { (PlayerAttack.Air, 0, "ground1"), (PlayerAttack.Air, 1, "air2"),
                (PlayerAttack.Lift, 0, "lift"), (PlayerAttack.Emergence, 0, "lift"), (PlayerAttack.Slam, 0, "slam") })
            {
                var frames = profile.AttackArcFrames(kind, variant);
                Assert.That(frames, Has.Length.EqualTo(19), label);
                // The slam's landing blade is 5 high (user sketch): a taller canvas, the pivot still the hero's.
                bool tall = kind == PlayerAttack.Slam;
                foreach (var frame in frames)
                {
                    Assert.That(frame.name, Does.StartWith($"hero-slash-{label}-arc-"));
                    Assert.That(frame.rect.size, Is.EqualTo(new Vector2(384f, tall ? 448f : 256f)));
                    Assert.That(frame.pixelsPerUnit, Is.EqualTo(48f));
                    Assert.That(frame.pivot, Is.EqualTo(new Vector2(160f, tall ? 112f : 120f)));
                }
            }
            Assert.That(profile.AttackArcFrames(PlayerAttack.Strong, 0), Is.Null, "the strong strike keeps its own crescent");
        }

        // 2026-12-02 (animation session, user: 1·2·3타 휘두르기): the ground finisher is its own spin, five keys on the
        // 1 s ActionTime clip: wind (0) and turning to the front (0.2) inside the windup, the ring slash on the hit (0.36),
        // the rest of the slash (0.48), the end pose from recovery (0.6).
        [Test] public void TheGroundFinisherIsItsOwnSpin()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var controller = (AnimatorController)prefab.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == "Attack3").state;
            var clip = (AnimationClip)state.motion;
            Assert.That(clip.name, Is.EqualTo("Attack3"), "no longer the first swing's clip");
            Assert.That(clip.length, Is.EqualTo(1f).Within(.001f));
            Assert.That(state.timeParameterActive && state.timeParameter == "ActionTime", Is.True);
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
            // Its ring is an effect since 12-02 (hero-slash-ground3-arc): wind, turn, then the end pose from the hit.
            Assert.That(keys.Select(k => k.time), Is.EqualTo(new[] { 0f, .2f, .36f }).Within(.001f));
            for (int i = 0; i < keys.Length; i++)
            {
                var sprite = (Sprite)keys[i].value;
                Assert.That(sprite.name, Is.EqualTo($"hero_smear_ground3_{new[] { 1, 2, 5 }[i]:00}"));
                Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(128f, 128f)));
                Assert.That(sprite.pixelsPerUnit, Is.EqualTo(24f));
                Assert.That(sprite.pivot, Is.EqualTo(new Vector2(65.5f, 28f)));
            }
        }

        // 2026-12-01 night (animation session): holding an enemy overhead loops a 1 px breath on the hero grid; carrying
        // it on the run (user: the run's legs under the holding upper body) loops like the run.
        // The lock-on backward jog (12-01 night) loops too: 80/110/70/80 ms twice.
        [TestCase("Hold", 2, .6f)]
        [TestCase("HoldRun", 8, .64f)]
        [TestCase("BackJog", 8, .68f)]
        public void LoopingPosesAreOnTheHeroGrid(string name, int frames, float seconds)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var controller = (AnimatorController)prefab.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == name).state;
            Assert.That(state.transitions, Is.Empty);
            var clip = (AnimationClip)state.motion;
            Assert.That(clip.isLooping, Is.True);
            Assert.That(clip.length, Is.EqualTo(seconds).Within(.005f));
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
            Assert.That(keys.Select(k => k.value.name).Distinct().Count(), Is.EqualTo(frames));
            foreach (var key in keys)
            {
                var sprite = (Sprite)key.value;
                Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(128f, 128f)));
                Assert.That(sprite.pixelsPerUnit, Is.EqualTo(24f));
                Assert.That(sprite.pivot, Is.EqualTo(new Vector2(65.5f, 28f)));
            }
        }

        [Test] public void PlayerActionsHaveCompleteSpriteOnlyClipsAndGuardedLocomotion()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            Assert.That(prefab, Is.Not.Null);
            foreach (var transform in prefab.GetComponentsInChildren<Transform>(true))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject), Is.Zero);
            var visual = prefab.transform.Find("Visual");
            var animator = visual.GetComponent<Animator>();
            Assert.That(animator.applyRootMotion, Is.False);
            var sprite = visual.GetComponent<SpriteRenderer>().sprite;
            // Pixel hero art (2026-11-30): 128 px frames whose soles end 8 px above the bottom edge.
            Assert.That(sprite.name, Is.EqualTo("hero_idle_01"));
            float feetY = visual.localPosition.y + (8f - sprite.pivot.y) / sprite.pixelsPerUnit;
            var collider = prefab.GetComponent<CapsuleCollider2D>();
            Assert.That(feetY, Is.EqualTo(collider.offset.y - collider.size.y * .5f).Within(.001f));
            Assert.That(new SerializedObject(visual.GetComponent<PlayerVisual>()).FindProperty("showAttackArea").boolValue, Is.False);
            var controller = (AnimatorController)animator.runtimeAnimatorController;
            var machine = controller.layers[0].stateMachine;
            string[] names = { "Idle","Run","Jump","Fall","Attack1","Attack2","Attack3","AirAttack1","AirAttack2","AirAttack3","Lift","Emergence","SlamHover","SlamFall","SlamLand","Hit","Die" };
            foreach (string name in names)
            {
                var state = machine.states.Single(s => s.state.name == name).state;
                var clip = state.motion as AnimationClip; Assert.That(clip, Is.Not.Null, name);
                Assert.That(clip.isLooping, Is.EqualTo(new[] { "Idle", "Run", "SlamFall" }.Contains(name)), name);
                Assert.That(AnimationUtility.GetCurveBindings(clip), Is.Empty, "No transform or gameplay curves: " + name);
                Assert.That(AnimationUtility.GetAnimationEvents(clip), Is.Empty);
                var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
                Assert.That(bindings.Length, Is.EqualTo(1));
                Assert.That(bindings[0].type, Is.EqualTo(typeof(SpriteRenderer)));
                Assert.That(bindings[0].propertyName, Is.EqualTo("m_Sprite"));
                foreach (var key in AnimationUtility.GetObjectReferenceCurve(clip, bindings[0]))
                {
                    Assert.That(key.value, Is.TypeOf<Sprite>(), name);
                    string path = AssetDatabase.GetAssetPath(key.value);
                    Assert.That(path, Does.StartWith("Assets/Art/"));
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(24f));
                    Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point));
                }
                if (!new[]{"Idle","Run","Jump","Fall","SlamFall"}.Contains(name))
                {
                    Assert.That(state.timeParameterActive, Is.True, name);
                    Assert.That(state.timeParameter, Is.EqualTo("ActionTime"));
                }
            }
            foreach (var transition in machine.anyStateTransitions)
                Assert.That(transition.conditions.Any(c => c.parameter == "ActionOverride" && c.mode == AnimatorConditionMode.IfNot), Is.True);
            var guide = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/_Game/Cinematics/GuideIdle.controller");
            Assert.That(AssetDatabase.GetAssetPath(guide.animationClips[0]), Is.EqualTo("Assets/_Game/Animations/Player/Idle.anim"));
            var guideBinding = AnimationUtility.GetObjectReferenceCurveBindings(guide.animationClips[0]).Single();
            Assert.That(AssetDatabase.GetAssetPath(AnimationUtility.GetObjectReferenceCurve(guide.animationClips[0], guideBinding)[0].value),
                Does.StartWith("Assets/_Game/Art/Characters/Adventurer/"));
        }
    }
}
