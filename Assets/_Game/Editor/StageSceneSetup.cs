using System.Collections.Generic;
using ActionPlatformer.Cinematics;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ActionPlatformer.Editor
{
    // 2026-12-08: one menu turns any scene into a stage. It adds only what is missing (player, camera rig, cutscene
    // cameras, Stage Layout), wires them to each other and puts the scene in Build Settings. Pressing it again is safe.
    public static class StageSceneSetup
    {
        private const string PlayerPath = "Assets/_Game/Prefabs/Player.prefab";
        private const string CameraRigPath = "Assets/_Game/Prefabs/Environment/CameraRig.prefab";
        private const string CinematicsPath = "Assets/_Game/Prefabs/Environment/Cinematics.prefab";
        private const string LayoutPath = "Assets/_Game/Prefabs/Environment/StageLayout.prefab";
        // CoreLoopStage's player starts 2.58 below its camera rig.
        private static readonly Vector3 CameraAbovePlayer = new Vector3(0, 2.58f, 0);

        [MenuItem("Game/Stage/이 씬을 스테이지로 준비")]
        private static void PrepareActiveScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("Play Mode를 끈 뒤에 하세요."); return; }
            var scene = SceneManager.GetActiveScene();
            var log = Prepare(scene);
            Debug.Log($"스테이지 준비 ({scene.name})\n- " + string.Join("\n- ", log));
            var layout = StageLayout.FindInScene<StageLayout>(scene, true);
            if (layout != null) Selection.activeGameObject = layout.gameObject;
        }

        public static List<string> Prepare(Scene scene)
        {
            var log = new List<string>();
            if (!scene.IsValid() || !scene.isLoaded) { log.Add("열린 씬이 아니에요."); return log; }

            var player = StageLayout.FindInScene<PlayerUnit>(scene, true);
            if (player == null)
            {
                player = Place<PlayerUnit>(PlayerPath, scene, new Vector3(0, 1.32f, 0));
                log.Add("추가: Player (0, 1.32) — 시작 자리로 옮기세요.");
            }

            var follow = StageLayout.FindInScene<StageCameraFollow>(scene, true);
            if (follow == null)
            {
                follow = Place<StageCameraFollow>(CameraRigPath, scene, player.transform.position + CameraAbovePlayer);
                log.Add("추가: 카메라 리그");
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var other in root.GetComponentsInChildren<Camera>(true))
                        if (!other.transform.IsChildOf(follow.transform))
                            log.Add($"확인: 다른 카메라 '{other.name}'가 있어요. 하나만 남기세요.");
            }
            if (Link(follow, "target", player.transform)) log.Add("연결: 카메라 리그가 Player를 따라가요.");

            var camera = follow.GetComponentInChildren<Camera>(true);
            CinemachineBrain brain = null;
            if (camera == null) log.Add("확인: 카메라 리그 안에 Camera가 없어요.");
            else
            {
                if (Link(player, "aimCamera", camera)) log.Add("연결: Player의 Aim Camera");
                brain = camera.GetComponent<CinemachineBrain>();
                if (brain == null)
                {
                    brain = Undo.AddComponent<CinemachineBrain>(camera.gameObject);
                    brain.enabled = false; // a cutscene turns it on
                    log.Add("추가: Camera에 CinemachineBrain");
                }
            }

            var coordinator = StageLayout.FindInScene<CutsceneCoordinator>(scene, true);
            if (coordinator == null)
            {
                coordinator = Place<CutsceneCoordinator>(CinematicsPath, scene, Vector3.zero);
                log.Add("추가: Cinematics (컷신 카메라)");
            }
            var rig = coordinator.CameraRig != null ? coordinator.CameraRig : coordinator.GetComponent<CutsceneCameraRig>();
            if (rig == null) log.Add("확인: Cinematics에 CutsceneCameraRig가 없어요.");
            else
            {
                bool linked = Link(coordinator, "cameraRig", rig);
                if (camera != null) linked |= Link(rig, "output", camera);
                if (brain != null) linked |= Link(rig, "brain", brain);
                linked |= Link(rig, "follow", follow);
                if (linked) log.Add("연결: 컷신 카메라를 이 씬의 카메라에");
            }

            if (StageLayout.FindInScene<StageLayout>(scene, true) == null)
            {
                Place<StageLayout>(LayoutPath, scene, Vector3.zero);
                log.Add("추가: StageLayout — 적을 Enemies 밑에 넣고 Exit를 출구 자리로 옮기세요.");
            }

            if (string.IsNullOrEmpty(scene.path)) log.Add("Build Settings: 씬을 먼저 저장한 뒤 다시 누르면 넣어요.");
            else if (AddToBuildSettings(scene.path)) log.Add("추가: Build Settings에 이 씬");

            if (log.Count == 0) log.Add("이미 준비돼 있어요.");
            else if (!EditorSceneManager.IsPreviewScene(scene)) EditorSceneManager.MarkSceneDirty(scene);
            return log;
        }

        // True when the scene was added (false when it was already there).
        public static bool AddToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int index = scenes.FindIndex(s => s.path == path);
            if (index >= 0)
            {
                if (scenes[index].enabled) return false;
                scenes[index] = new EditorBuildSettingsScene(path, true);
            }
            else scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            return true;
        }

        private static T Place<T>(string path, Scene scene, Vector3 position) where T : Component
        {
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), scene);
            Undo.RegisterCreatedObjectUndo(placed, "Prepare stage scene");
            placed.transform.position = position;
            return placed.GetComponent<T>();
        }

        // Fills an empty reference; a reference already set is left alone.
        private static bool Link(Object owner, string field, Object value)
        {
            var so = new SerializedObject(owner);
            var property = so.FindProperty(field);
            if (property == null || property.objectReferenceValue != null || value == null) return false;
            property.objectReferenceValue = value;
            so.ApplyModifiedProperties();
            return true;
        }
    }
}
