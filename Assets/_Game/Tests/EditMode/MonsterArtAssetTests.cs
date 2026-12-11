#if UNITY_EDITOR
using System.Linq;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // User-supplied monster sprite sets (2026-11-29/30). Visual only: clips swap sprites, bodies keep their colliders.
    // 2026-12-10: the barrage (PK_22) and laser (FL_99) sets were redrawn: feet 11 and 10 px up, laser walk 16 frames.
    // 2026-12-11: every unit sheet imports at the hero's 24 PPU.
    public sealed class MonsterArtAssetTests
    {
        private const string Enemies = "Assets/_Game/Prefabs/Enemies/";

        [TestCase("SweepLaser", "FL_99/neutral/Idle", "FL_99/angry/Idle", "FL_99/angry/Pose", "FL_99/neutral/Walk", "FL_99/angry/Walk", 10f, 16)]
        [TestCase("RangedStraight", "PK_22/normal/idle", "PK_22/angry/idle", "PK_22/angry/pose", "PK_22/normal/walk", "PK_22/angry/walk", 11f, 16)]
        [TestCase("RangedShotgun", "PK_22/normal/idle", "PK_22/angry/idle", "PK_22/angry/pose", "PK_22/normal/walk", "PK_22/angry/walk", 11f, 16)]
        [TestCase("RangedHeavy", "PK_22/normal/idle", "PK_22/angry/idle", "PK_22/angry/pose", "PK_22/normal/walk", "PK_22/angry/walk", 11f, 16)]
        public void RangedArtPrefabSwapsSpritesOnly(string name, string idle, string angryIdle, string angryPose, string walk, string angryWalk,
            float pivotY, int walkFrames)
        {
            var prefab = Load(Enemies + "Ranged/" + name + ".prefab");
            var view = prefab.GetComponentInChildren<RangedVisual2D>();
            var animator = CheckBody(prefab, view.transform, idle);
            Assert.That(new SerializedObject(view).FindProperty("spriteFacesRight").boolValue, Is.False, "the source art faces left");
            var states = ((AnimatorController)animator.runtimeAnimatorController).layers[0].stateMachine.states;
            var expected = new (string state, int frames, float seconds, string folder)[]
            {
                ("Idle", 8, .2f, idle), ("AngryIdle", 8, .2f, angryIdle), ("AngryPose", 1, .2f, angryPose),
                ("Walk", walkFrames, .06f, walk), ("AngryWalk", walkFrames, .05f, angryWalk),
            };
            CollectionAssert.AreEquivalent(expected.Select(e => e.state).ToArray(), states.Select(s => s.state.name).ToArray());
            foreach (var (state, frames, seconds, folder) in expected)
                CheckClip((AnimationClip)states.Single(s => s.state.name == state).state.motion, folder, frames, seconds, 24f, pivotY);
        }

        [TestCase("RangedMortar")]
        [TestCase("DomainSelf")]
        [TestCase("DomainFixed")]
        public void TheOtherRangedEnemiesKeepTheirPlaceholders(string name)
        {
            var visual = Load(Enemies + "Ranged/" + name + ".prefab").GetComponentInChildren<RangedVisual2D>();
            Assert.That(visual.GetComponent<Animator>(), Is.Null);
        }

        // Both shield types use the KE-01 drawings for each side (never mirrored). Actions with no drawings hold the angry pose.
        [TestCase("ShieldSoldier")]
        [TestCase("ShieldFront")]
        public void ShieldArtIsDrawnForBothSides(string name)
        {
            var prefab = Load(Enemies + name + ".prefab");
            var animator = CheckBody(prefab, prefab.GetComponentInChildren<EnemyVisual2D>().transform, "KE_01/neutral/idle/left");
            var states = ((AnimatorController)animator.runtimeAnimatorController).layers[0].stateMachine.states;
            var expected = new System.Collections.Generic.Dictionary<string, (string folder, int frames, float seconds)>
            {
                { "Idle", ("neutral/idle", 8, .2f) }, { "Run", ("neutral/walk", 16, .06f) },
                { "AngryIdle", ("angry/idle", 8, .2f) }, { "AngryRun", ("angry/walk", 16, .05f) },
                { "Attack", ("angry/walk", 16, .05f) }, { "Strike", ("angry/pose", 1, .2f) },
                { "GuardEnter", ("angry/pose", 1, .2f) }, { "GuardHold", ("angry/pose", 1, .2f) }, { "GuardExit", ("angry/pose", 1, .2f) },
                { "Block", ("angry/pose", 1, .2f) }, { "Hit", ("angry/pose", 1, .2f) }, { "Death", ("angry/pose", 1, .2f) },
            };
            CollectionAssert.AreEquivalent(expected.Keys.ToArray(), states.Select(s => s.state.name).ToArray());
            foreach (var child in states)
            {
                var (folder, frames, seconds) = expected[child.state.name];
                var tree = (BlendTree)child.state.motion;
                Assert.That(tree.blendParameter, Is.EqualTo("FacingRight"), child.state.name);
                Assert.That(tree.useAutomaticThresholds, Is.False, child.state.name);
                Assert.That(tree.children.Select(c => c.threshold), Is.EqualTo(new[] { 0f, 1f }), child.state.name);
                CheckClip((AnimationClip)tree.children[0].motion, "KE_01/" + folder + "/left", frames, seconds, 24f, 5f);
                CheckClip((AnimationClip)tree.children[1].motion, "KE_01/" + folder + "/right", frames, seconds, 24f, 5f);
            }
        }

        private static GameObject Load(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            return prefab;
        }

        private static Animator CheckBody(GameObject prefab, Transform visual, string defaultFolder)
        {
            var box = prefab.GetComponent<BoxCollider2D>();
            Assert.That(visual.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(visual.localScale, Is.EqualTo(Vector3.one));
            Assert.That(visual.localPosition.x, Is.EqualTo(0f));
            Assert.That(visual.localPosition.y, Is.EqualTo(box.offset.y - box.size.y * .5f).Within(.001f), "feet on the bottom of the body");
            var renderer = visual.GetComponent<SpriteRenderer>();
            Assert.That(renderer.color, Is.EqualTo(Color.white));
            StringAssert.Contains("/Art/Characters/" + defaultFolder + "/", AssetDatabase.GetAssetPath(renderer.sprite));
            var animator = visual.GetComponent<Animator>();
            Assert.That(animator, Is.Not.Null);
            Assert.That(animator.applyRootMotion, Is.False);
            return animator;
        }

        // Frames play the folder's files in name order, change only the sprite, and import as crisp pixel art.
        private static void CheckClip(AnimationClip clip, string folder, int frames, float seconds, float pixelsPerUnit, float pivotY)
        {
            var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single();
            Assert.That(binding.propertyName, Is.EqualTo("m_Sprite"), clip.name);
            Assert.That(AnimationUtility.GetCurveBindings(clip), Is.Empty, clip.name);
            Assert.That(AnimationUtility.GetAnimationEvents(clip), Is.Empty, clip.name);
            Assert.That(clip.length, Is.EqualTo(frames * seconds).Within(.002f), clip.name);
            Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.True, clip.name);
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
            Assert.That(keys.Length, Is.EqualTo(frames), clip.name);
            string previous = "";
            foreach (var key in keys)
            {
                var sprite = (Sprite)key.value;
                string path = AssetDatabase.GetAssetPath(sprite);
                StringAssert.Contains("/Art/Characters/" + folder + "/", path, clip.name);
                Assert.That(string.CompareOrdinal(path, previous), Is.GreaterThan(0), clip.name + " plays the files in order");
                previous = path;
                Assert.That(sprite.pixelsPerUnit, Is.EqualTo(pixelsPerUnit), path);
                Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(128, 128)), path);
                Assert.That(sprite.pivot, Is.EqualTo(new Vector2(64, pivotY)), path);
                Assert.That(sprite.texture.filterMode, Is.EqualTo(FilterMode.Point), path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.mipmapEnabled, Is.False, path);
                Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), path);
            }
        }
    }
}
#endif
