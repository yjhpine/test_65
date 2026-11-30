using ActionPlatformer.Environment;
using ActionPlatformer.Presentation;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using ActionPlatformer.Units.Fsm;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // Spec 2026-11-30 ch.3 with the new-features page values: block zone, interference shooter, spam sender.
    public sealed class BlinkHazardAssetTests
    {
        private const string ZonePrefab = "Assets/_Game/Prefabs/Environment/GlitchBlockZone.prefab";
        private static RangedFsmDefinition Fsm(string name) => AssetDatabase.LoadAssetAtPath<RangedFsmDefinition>("Assets/_Game/Data/Fsm/" + name + "Fsm.asset");
        private static GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/Ranged/" + name + ".prefab");

        [Test] public void TheBlockZonePrefabIsAPurpleTiledHatchBelowThePlayer()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ZonePrefab);
            Assert.That(prefab, Is.Not.Null);
            var zone = prefab.GetComponent<GlitchBlockZone>();
            Assert.That(zone, Is.Not.Null);
            Assert.That(zone.Size, Is.EqualTo(new Vector2(4f, 4f)));
            var hatch = (SpriteRenderer)new SerializedObject(zone).FindProperty("hatch").objectReferenceValue;
            Assert.That(hatch, Is.Not.Null);
            Assert.That(hatch.drawMode, Is.EqualTo(SpriteDrawMode.Tiled));
            Assert.That(hatch.size, Is.EqualTo(new Vector2(4f, 4f)));
            Assert.That(hatch.sortingOrder, Is.LessThan(50), "under the player (50)");
            Assert.That(hatch.sprite, Is.Not.Null);
            Assert.That(hatch.sprite.texture.wrapMode, Is.EqualTo(TextureWrapMode.Repeat));
            Color sample = PixelAverage(hatch.sprite);
            Assert.That(sample.b, Is.GreaterThan(sample.g), "purple"); Assert.That(sample.r, Is.GreaterThan(sample.g), "purple");
        }

        [Test] public void BothEnemiesHaveTheirDefinitionFsmAndPrefab()
        {
            var shots = AssetDatabase.LoadAssetAtPath<EnemyProjectileProfile>("Assets/_Game/Data/Presentation/EnemyProjectiles.asset");
            var aimLine = AssetDatabase.LoadAssetAtPath<AttackZoneProfile>("Assets/_Game/Data/Presentation/JamAim.asset");
            Assert.That(aimLine, Is.Not.Null); Assert.That(aimLine.Frames, Is.Not.Empty);
            foreach (var (name, attack) in new[] { ("RangedInterference", RangedAttack.Interference), ("RangedSpam", RangedAttack.SpamMail) })
            {
                var prefab = Prefab(name);
                Assert.That(prefab, Is.Not.Null, name);
                Assert.That(prefab.layer, Is.EqualTo(2), name);
                var definition = prefab.GetComponent<Unit>().Definition;
                Assert.That(definition.Kind, Is.EqualTo(UnitKind.Monster), name);
                Assert.That(definition.MaxHealth, Is.EqualTo(30), name);
                Assert.That(definition.AllowGlitchTarget, Is.True, name + ": it can be aimed at and approached");
                var fsm = definition.Fsm as RangedFsmDefinition;
                Assert.That(fsm, Is.SameAs(Fsm(name)), name); Assert.That(fsm.Attack, Is.EqualTo(attack), name);
                Assert.That(fsm.TryValidate(out string error), Is.True, error);
                var visual = prefab.GetComponentInChildren<RangedVisual2D>();
                Assert.That(visual, Is.Not.Null, name);
                var data = new SerializedObject(visual);
                Assert.That(data.FindProperty("projectileLook").objectReferenceValue, Is.SameAs(shots), name);
                Assert.That(data.FindProperty("domainField").objectReferenceValue, Is.Null, name);
                Assert.That(data.FindProperty("aimLine").objectReferenceValue,
                    attack == RangedAttack.Interference ? Is.SameAs(aimLine) : Is.Null, name + ": the purple dotted aim");
                Assert.That(visual.GetComponent<SpriteRenderer>().sortingOrder, Is.LessThan(50), name);
            }
            Assert.That(shots.Frames((int)ProjectileKind.Jam), Is.Not.Empty);
            Assert.That(shots.Frames((int)ProjectileKind.Mail), Is.Not.Empty, "the envelope");
            Assert.That(shots.MailRingFrames, Is.Not.Empty, "the dotted circle");
            Assert.That(shots.MailFillFrames, Has.Length.GreaterThanOrEqualTo(4), "the filling border");
            var ring = shots.MailRingFrames[0];
            Assert.That(ring.rect.width / ring.pixelsPerUnit, Is.EqualTo(3.6f).Within(.1f), "drawn at the 1.8 radius");
        }

        [Test] public void ValuesFollowTheNewFeaturesPage()
        {
            var jam = Fsm("RangedInterference");
            Assert.That(jam.Telegraph, Is.EqualTo(.6f).Within(1e-5f)); Assert.That(jam.AimTracking, Is.EqualTo(.4f).Within(1e-5f), "the last 0.2 s fixed");
            Assert.That(jam.AttackInterval, Is.EqualTo(3f).Within(1e-5f)); Assert.That(jam.Damage, Is.Zero, "no health damage");
            Assert.That(jam.JamDuration, Is.EqualTo(1.2f).Within(1e-5f)); Assert.That(jam.ShotSpeed, Is.EqualTo(10f).Within(1e-5f));
            Assert.That(jam.ShotRadius, Is.EqualTo(.25f).Within(1e-5f)); Assert.That(jam.DetectionRange, Is.EqualTo(12f).Within(1e-5f));
            var spam = Fsm("RangedSpam");
            Assert.That(spam.AttackInterval, Is.EqualTo(4f).Within(1e-5f)); Assert.That(spam.DetectionRange, Is.EqualTo(12f).Within(1e-5f));
            Assert.That(spam.MailFuse, Is.EqualTo(.2f).Within(1e-5f), "dotted circle alone");
            Assert.That(spam.MailFill, Is.EqualTo(.4f).Within(1e-5f), "border filling: blast 0.6 s after the stamp");
            Assert.That(spam.BlastRadius, Is.EqualTo(1.8f).Within(1e-5f)); Assert.That(spam.BlastDuration, Is.EqualTo(.3f).Within(1e-5f), "afterglow");
            Assert.That(spam.Damage, Is.EqualTo(10));
        }

        [Test] public void TheSamplesArePlacedInTheTestScenes()
        {
            string enemyTest = System.IO.File.ReadAllText("Assets/_Game/Scenes/EnemyTest.unity");
            foreach (var path in new[] { ZonePrefab, "Assets/_Game/Prefabs/Enemies/Ranged/RangedInterference.prefab", "Assets/_Game/Prefabs/Enemies/Ranged/RangedSpam.prefab" })
                StringAssert.Contains(AssetDatabase.AssetPathToGUID(path), enemyTest, path);
            StringAssert.Contains(AssetDatabase.AssetPathToGUID(ZonePrefab), System.IO.File.ReadAllText("Assets/_Game/Scenes/TuningLab.unity"));
            foreach (var name in new[] { "CoreLoopStage", "Stage2" })
                StringAssert.DoesNotContain(AssetDatabase.AssetPathToGUID(ZonePrefab), System.IO.File.ReadAllText("Assets/_Game/Scenes/" + name + ".unity"));
        }

        private static Color PixelAverage(Sprite sprite)
        {
            var art = new Texture2D(2, 2);
            try
            {
                Assert.That(art.LoadImage(System.IO.File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite))), Is.True);
                Color sum = Color.clear; int count = 0;
                foreach (var pixel in art.GetPixels()) if (pixel.a > .1f) { sum += pixel; count++; }
                return count == 0 ? Color.clear : sum / count;
            }
            finally { Object.DestroyImmediate(art); }
        }
    }
}
