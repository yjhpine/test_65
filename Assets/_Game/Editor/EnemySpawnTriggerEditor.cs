using System.Collections.Generic;
using ActionPlatformer.Cinematics;
using ActionPlatformer.Flow;
using UnityEditor;
using UnityEngine;

namespace ActionPlatformer.Editor
{
    // 2026-12-08: placing a spawn trigger should take no wiring. A prefab dragged from the Project window into the
    // Enemies list becomes an enemy placed in the scene under the Enemies child, next to the trigger, ready to be moved to
    // where it should appear. The list itself then only keeps enemies already in the scene.
    [CustomEditor(typeof(EnemySpawnTrigger))]
    public sealed class EnemySpawnTriggerEditor : UnityEditor.Editor
    {
        private const float Spacing = 1.5f;

        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            if (Application.isPlaying) return;
            foreach (var t in targets)
                if (t is EnemySpawnTrigger trigger && (PlacePrefabs(trigger) + UseSceneCutscenes(trigger)) > 0) GUIUtility.ExitGUI();
            if (targets.Length != 1 || !(target is EnemySpawnTrigger one)) return;
            var competing = CompetingTriggers(one);
            if (competing.Count == 0) return;
            var names = new List<string>();
            foreach (var other in competing) names.Add(other.name);
            EditorGUILayout.HelpBox($"'{string.Join("', '", names)}'도 이 컷신을 재생해요. 둘이 먼저 시작하려고 다투면 " +
                "적이 컷신 없이 나올 수 있어요.", MessageType.Warning);
            if (GUILayout.Button("겹치는 컷신 트리거 끄기")) DisableCompeting(one);
        }

        // Returns how many prefab assets were turned into placed enemies.
        public static int PlacePrefabs(EnemySpawnTrigger trigger)
        {
            if (trigger == null || !trigger.gameObject.scene.IsValid()) return 0;
            var so = new SerializedObject(trigger);
            var list = so.FindProperty("enemies");
            var rootProp = so.FindProperty("enemyRoot");
            int assets = 0;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue is GameObject g && !g.scene.IsValid()) assets++;
            if (assets == 0) return 0;

            var root = rootProp.objectReferenceValue as Transform;
            if (root == null)
            {
                var made = new GameObject("Enemies");
                Undo.RegisterCreatedObjectUndo(made, "Place spawn enemies");
                made.transform.SetParent(trigger.transform, false);
                root = made.transform;
                rootProp.objectReferenceValue = root;
            }
            var box = trigger.GetComponent<BoxCollider2D>();
            // From the transform: in edit mode the collider bounds lag a move until physics syncs.
            Vector3 center = box != null ? trigger.transform.TransformPoint(box.offset) : trigger.transform.position;
            int placed = 0;
            for (int i = list.arraySize - 1; i >= 0; i--)
            {
                var element = list.GetArrayElementAtIndex(i);
                if (!(element.objectReferenceValue is GameObject asset) || asset.scene.IsValid()) continue;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, trigger.gameObject.scene);
                Undo.RegisterCreatedObjectUndo(instance, "Place spawn enemies");
                instance.transform.SetParent(root, true);
                float x = center.x + (root.childCount - 1 - (assets - 1) * .5f) * Spacing;
                instance.transform.position = new Vector3(x, center.y, asset.transform.position.z);
                element.objectReferenceValue = null;
                list.DeleteArrayElementAtIndex(i);
                placed++;
            }
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(trigger);
            return placed;
        }
        // A cutscene prefab dragged from the Project window into Before/After Fight becomes that cutscene in the scene:
        // the instance already there, else one placed at the trigger. An asset in the slot could never play.
        public static int UseSceneCutscenes(EnemySpawnTrigger trigger)
        {
            if (trigger == null || !trigger.gameObject.scene.IsValid()) return 0;
            var so = new SerializedObject(trigger);
            int swapped = 0;
            foreach (string slot in FightSlots)
            {
                var property = so.FindProperty(slot);
                if (!(property.objectReferenceValue is CutsceneRunner asset) || asset.gameObject.scene.IsValid()) continue;
                property.objectReferenceValue = SceneInstance(asset, trigger);
                swapped++;
            }
            if (swapped == 0) return 0;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(trigger);
            return swapped;
        }

        private static readonly string[] FightSlots = { "beforeFight", "afterFight" };

        private static CutsceneRunner SceneInstance(CutsceneRunner asset, EnemySpawnTrigger trigger)
        {
            var scene = trigger.gameObject.scene;
            var found = FindInstance(scene, asset);
            if (found != null) return found;
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(asset.transform.root.gameObject, scene);
            Undo.RegisterCreatedObjectUndo(placed, "Place fight cutscene");
            placed.transform.position = trigger.transform.position;
            return FindInstance(scene, asset);
        }

        private static CutsceneRunner FindInstance(UnityEngine.SceneManagement.Scene scene, CutsceneRunner asset)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var runner in root.GetComponentsInChildren<CutsceneRunner>(true))
                    if (PrefabUtility.GetCorrespondingObjectFromSource(runner) == asset) return runner;
            return null;
        }

        // Other cutscene triggers in the scene that would also start this trigger's fight cutscenes on their own.
        public static List<CutsceneTrigger> CompetingTriggers(EnemySpawnTrigger trigger)
        {
            var found = new List<CutsceneTrigger>();
            if (trigger == null || !trigger.gameObject.scene.IsValid()) return found;
            var so = new SerializedObject(trigger);
            var runners = new List<CutsceneRunner>();
            foreach (string slot in FightSlots)
                if (so.FindProperty(slot).objectReferenceValue is CutsceneRunner runner) runners.Add(runner);
            if (runners.Count == 0) return found;
            foreach (var root in trigger.gameObject.scene.GetRootGameObjects())
                foreach (var other in root.GetComponentsInChildren<CutsceneTrigger>(false))
                    if (other.enabled && runners.Contains(other.Runner)) found.Add(other);
            return found;
        }

        public static void DisableCompeting(EnemySpawnTrigger trigger)
        {
            foreach (var other in CompetingTriggers(trigger))
            {
                Undo.RecordObject(other, "Turn off competing cutscene trigger");
                other.enabled = false;
                EditorUtility.SetDirty(other);
            }
        }
    }
}
