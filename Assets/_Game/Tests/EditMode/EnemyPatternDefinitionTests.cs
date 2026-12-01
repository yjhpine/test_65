#if UNITY_EDITOR
using ActionPlatformer.Units;
using ActionPlatformer.Units.Fsm;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    public sealed class EnemyPatternDefinitionTests
    {
        [TestCase("ShieldSoldier",75,1.6f,true)]
        [TestCase("ShieldFront",75,1.6f,true)]
        [TestCase("SurveillanceTurret",90,1.2f,false)]
        [TestCase("FlyingDrone",60,.8f,true)]
        public void PrefabsHaveValidDefinitionsAndAnimationBindings(string name,int hp,float height,bool movable)
        {
            var go=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/"+name+".prefab");
            Assert.That(go,Is.Not.Null);Assert.That(go.transform.localScale,Is.EqualTo(Vector3.one));Assert.That(go.layer,Is.EqualTo(2));
            var definition=go.GetComponent<Unit>().Definition;
            Assert.That(definition.TryValidate(out var error),Is.True,error);Assert.That(definition.MaxHealth,Is.EqualTo(hp));Assert.That(definition.AllowForcedMovement,Is.EqualTo(movable));Assert.That(definition.AllowGlitchTarget,Is.True);
            Assert.That(((EnemyFsmDefinition)definition.Fsm).TryValidate(out error),Is.True,error);
            Assert.That(go.GetComponent<BoxCollider2D>().size,Is.EqualTo(new Vector2(1,height)));
            Assert.That(go.GetComponent<EnemyCombat2D>(),Is.Not.Null);Assert.That(go.GetComponentInChildren<EnemyVisual2D>(),Is.Not.Null);
            // Shields: idle, walk, angry idle, angry walk and angry pose, each drawn for both sides (MonsterArtAssetTests).
            var animator=go.GetComponentInChildren<Animator>();Assert.That(animator.applyRootMotion,Is.False);Assert.That(System.Linq.Enumerable.Count(System.Linq.Enumerable.Distinct(animator.runtimeAnimatorController.animationClips)),Is.EqualTo(name=="SurveillanceTurret"?8:name.StartsWith("Shield")?10:4));
            foreach(var clip in animator.runtimeAnimatorController.animationClips)Assert.That(AnimationUtility.GetObjectReferenceCurveBindings(clip)[0].propertyName,Is.EqualTo("m_Sprite"));
        }
        [Test] public void BothShieldTypesShareTheShieldBodyButDifferInAttack()
        {
            var rush=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/ShieldSoldier.prefab");
            var front=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/ShieldFront.prefab");
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(front),Is.EqualTo(rush),"The front type is a variant of the rush prefab.");
            var rushFsm=(EnemyFsmDefinition)rush.GetComponent<Unit>().Definition.Fsm;var frontFsm=(EnemyFsmDefinition)front.GetComponent<Unit>().Definition.Fsm;
            Assert.That(rushFsm.ShieldAttack,Is.EqualTo(ShieldAttack.Rush));Assert.That(frontFsm.ShieldAttack,Is.EqualTo(ShieldAttack.Strike));
            Assert.That(front.GetComponent<Unit>().Definition.UnitId,Is.EqualTo("enemy.shieldfront"));
            foreach(var go in new[]{rush,front})
                Assert.That(new SerializedObject(go.GetComponent<GroundMovement2D>()).FindProperty("ignoreKnockback").boolValue,Is.True,go.name);
        }
        [Test] public void InvalidTimingAndNonFiniteSettingsAreRejected()
        {
            var s=Object.Instantiate(AssetDatabase.LoadAssetAtPath<EnemyFsmDefinition>("Assets/_Game/Data/Fsm/FlyingDroneFsm.asset"));
            try
            {
                var data=new SerializedObject(s);data.FindProperty("lockDuration").floatValue=2;data.ApplyModifiedPropertiesWithoutUndo();Assert.That(s.TryValidate(out _),Is.False);
                data.FindProperty("lockDuration").floatValue=.4f;data.FindProperty("dashSpeed").floatValue=float.NaN;data.ApplyModifiedPropertiesWithoutUndo();Assert.That(s.TryValidate(out _),Is.False);
            }
            finally{Object.DestroyImmediate(s);}
        }

        [TestCase("SurveillanceTurret", "blue")]
        [TestCase("FlyingDrone", "red")]
        public void RangedLaserSpritesKeepNativePalettePivotsAndPixelImport(string name, string color)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/" + name + ".prefab");
            var view = prefab.GetComponentInChildren<EnemyLaserVisual>(); Assert.That(view.IsConfigured, Is.True);
            var data = new SerializedObject(view.GetComponent<EnemyVisual2D>().EffectsProfile);
            foreach (string part in new[] { "start", "body", "end" })
            {
                var frames = data.FindProperty(part + "Frames");
                Assert.That(frames.arraySize, Is.EqualTo(part == "start" ? 21 : 13));
                for (int i = 0; i < frames.arraySize; i++)
                {
                    var sprite = frames.GetArrayElementAtIndex(i).objectReferenceValue as Sprite;
                    Assert.That(sprite, Is.Not.Null);
                    StringAssert.Contains("laser_" + part + "_32x32_" + color, AssetDatabase.GetAssetPath(sprite));
                    Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(32, 32)));
                    Assert.That(sprite.pivot, Is.EqualTo(new Vector2(part == "start" ? 12 : part == "end" ? 17 : 0, 17)));
                    Assert.That(sprite.texture.filterMode, Is.EqualTo(FilterMode.Point));
                    var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sprite));
                    Assert.That(importer.mipmapEnabled, Is.False);
                    Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed));
                }
            }
        }
    }
}
#endif
