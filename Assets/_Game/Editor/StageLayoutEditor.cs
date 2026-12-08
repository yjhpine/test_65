using ActionPlatformer.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ActionPlatformer.Editor
{
    // 2026-12-08: the Stage Layout shows, before Play, everything that would stop it from starting (the same list a
    // rejected stage logs from), with buttons for the fixes that need no judgement.
    [CustomEditor(typeof(StageLayout))]
    public sealed class StageLayoutEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            if (targets.Length != 1) return;
            var layout = (StageLayout)target;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("스테이지 검사", EditorStyles.boldLabel);
            if (EditorUtility.IsPersistent(layout) || PrefabStageUtility.GetPrefabStage(layout.gameObject) != null)
            {
                EditorGUILayout.HelpBox("씬에 놓으면 검사해요.", MessageType.Info);
                return;
            }
            var problems = layout.FindProblems();
            if (problems.Count == 0) EditorGUILayout.HelpBox("✔ 스테이지를 시작할 수 있어요.", MessageType.Info);
            foreach (string problem in problems) EditorGUILayout.HelpBox("✖ " + problem, MessageType.Warning);
            if (Application.isPlaying) return;
            var scene = layout.gameObject.scene;
            if (scene.buildIndex < 0 && !string.IsNullOrEmpty(scene.path) && GUILayout.Button("Build Settings에 이 씬 추가"))
                StageSceneSetup.AddToBuildSettings(scene.path);
            if (problems.Count > 0 && GUILayout.Button("빠진 것 채우기 (Game > Stage > 이 씬을 스테이지로 준비)"))
                Debug.Log("스테이지 준비\n- " + string.Join("\n- ", StageSceneSetup.Prepare(scene)));
        }
    }
}
