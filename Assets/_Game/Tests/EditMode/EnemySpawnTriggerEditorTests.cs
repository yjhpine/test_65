using ActionPlatformer.Cinematics;
using ActionPlatformer.Editor;
using ActionPlatformer.Flow;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // 2026-12-08: a prefab dragged from the Project window into the trigger's Enemies list becomes an enemy placed in the
    // scene under the Enemies child (the trigger only ever holds placed enemies, never the prefab itself).
    public sealed class EnemySpawnTriggerEditorTests
    {
        [Test] public void APrefabInTheListIsPlacedInTheSceneUnderEnemies()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Environment/EnemySpawnTrigger.prefab");
            var pigAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab");
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                placed.transform.position = new Vector3(30, 0, 0);
                var trigger = placed.GetComponent<EnemySpawnTrigger>();
                var so = new SerializedObject(trigger);
                var list = so.FindProperty("enemies");
                list.arraySize = 2;
                list.GetArrayElementAtIndex(0).objectReferenceValue = pigAsset;
                list.GetArrayElementAtIndex(1).objectReferenceValue = pigAsset;
                so.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(EnemySpawnTriggerEditor.PlacePrefabs(trigger), Is.EqualTo(2));
                so.Update();
                Assert.That(so.FindProperty("enemies").arraySize, Is.Zero, "The list keeps no prefab assets.");
                var enemies = placed.transform.Find("Enemies");
                Assert.That(enemies.childCount, Is.EqualTo(2));
                foreach (Transform pig in enemies)
                {
                    Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(pig.gameObject), Is.SameAs(pigAsset), "A linked prefab instance.");
                    Assert.That(Mathf.Abs(pig.position.x - 30f), Is.LessThan(3f), "Placed at the trigger, to be moved where it should appear.");
                }
                Assert.That(enemies.GetChild(0).position.x, Is.Not.EqualTo(enemies.GetChild(1).position.x).Within(.1f), "Side by side, not stacked.");
                Assert.That(pigAsset.activeSelf, Is.True);
            }
            finally { Object.DestroyImmediate(placed); }
        }
            private const string TriggerPath = "Assets/_Game/Prefabs/Environment/EnemySpawnTrigger.prefab";
        private const string CutscenePath = "Assets/_Game/Cinematics/IntroCutscene.prefab";

        private static (EnemySpawnTrigger trigger, SerializedObject so) TriggerWithCutscenePrefab(UnityEngine.SceneManagement.Scene scene)
        {
            var trigger = ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(TriggerPath), scene))
                .GetComponent<EnemySpawnTrigger>();
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(CutscenePath).GetComponent<CutsceneRunner>();
            var so = new SerializedObject(trigger);
            so.FindProperty("beforeFight").objectReferenceValue = asset;
            so.FindProperty("afterFight").objectReferenceValue = asset;
            so.ApplyModifiedPropertiesWithoutUndo();
            return (trigger, so);
        }

        // 2026-12-08: a cutscene prefab dragged from the Project window into a fight slot becomes that cutscene in the scene
        // (the one already there, else one placed for it); an asset can never play.
        [Test] public void ACutscenePrefabInAFightSlotBecomesTheOneInTheScene()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var (trigger, so) = TriggerWithCutscenePrefab(scene);
                Assert.That(EnemySpawnTriggerEditor.UseSceneCutscenes(trigger), Is.EqualTo(2));
                so.Update();
                var before = so.FindProperty("beforeFight").objectReferenceValue as CutsceneRunner;
                Assert.That(before, Is.Not.Null);
                Assert.That(before.gameObject.scene, Is.EqualTo(scene), "The slot holds a scene object.");
                Assert.That(so.FindProperty("afterFight").objectReferenceValue, Is.SameAs(before), "Both slots share the one placed.");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(before.gameObject),
                    Is.SameAs(AssetDatabase.LoadAssetAtPath<GameObject>(CutscenePath)));

                so.FindProperty("beforeFight").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(CutscenePath).GetComponent<CutsceneRunner>();
                so.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(EnemySpawnTriggerEditor.UseSceneCutscenes(trigger), Is.EqualTo(1));
                so.Update();
                Assert.That(so.FindProperty("beforeFight").objectReferenceValue, Is.SameAs(before), "The one already in the scene is used.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        // 2026-12-08: a fight cutscene that also has its own entry trigger would be started twice; the Inspector names it
        // and can switch it off.
        [Test] public void AFightCutscenesOwnEntryTriggerIsFoundAndCanBeSwitchedOff()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var (trigger, _) = TriggerWithCutscenePrefab(scene);
                EnemySpawnTriggerEditor.UseSceneCutscenes(trigger);
                var competing = EnemySpawnTriggerEditor.CompetingTriggers(trigger);
                Assert.That(competing, Has.Count.EqualTo(1));
                Assert.That(competing[0].name, Is.EqualTo("Entry Area"));
                EnemySpawnTriggerEditor.DisableCompeting(trigger);
                Assert.That(competing[0].enabled, Is.False, "The component is switched off, not its object.");
                Assert.That(EnemySpawnTriggerEditor.CompetingTriggers(trigger), Is.Empty);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
