using System.Linq;
using ActionPlatformer.Cinematics;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ActionPlatformer.Tests
{
    // 2026-12-10 (user: 지금 튜닝랩 씬에 있는 플레이어, 카메라 등을 기준으로 만들어줘. 다른 씬에서 다 통일되게):
    // the camera rig and the cutscene cameras of TuningLab are the standard prefabs, and every playable scene uses them,
    // with the Player prefab.
    public sealed class StandardCameraRigTests
    {
        private const string RigPath = "Assets/_Game/Prefabs/Environment/CameraRig.prefab";
        private const string CinematicsPath = "Assets/_Game/Prefabs/Environment/Cinematics.prefab";
        private const string PlayerPath = "Assets/_Game/Prefabs/Player.prefab";
        // TuningLab, the scene the values come from, uses the prefabs too, but it is a tuning scene kept out of commits,
        // so it is not checked here.
        private static readonly string[] Scenes = { "CoreLoopStage", "Stage2", "MovementLab", "BossTest", "EnemyTest" };

        [Test] public void TheStandardRigCarriesTheTuningLabCamera()
        {
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            var camera = rig.GetComponentInChildren<Camera>(true);
            Assert.That(camera.orthographicSize, Is.EqualTo(15f));
            Assert.That(camera.backgroundColor, Is.EqualTo(new Color(.12f, .13f, .15f, 1f)));
            var follow = new SerializedObject(rig.GetComponent<StageCameraFollow>());
            Assert.That(follow.FindProperty("verticalSmoothTime").floatValue, Is.EqualTo(.08f).Within(1e-5f));
            Assert.That(follow.FindProperty("descentSmoothTime").floatValue, Is.EqualTo(.08f).Within(1e-5f));
        }

        [Test] public void EveryPlayableSceneUsesTheStandardPlayerAndCameras([ValueSource(nameof(Scenes))] string name)
        {
            string path = $"Assets/_Game/Scenes/{name}.unity";
            bool wasOpen = SceneManager.GetSceneByPath(path).isLoaded;
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var follow = StageLayout.FindInScene<StageCameraFollow>(scene, true);
                Assert.That(follow, Is.Not.Null, "camera rig");
                Assert.That(SourceOf(follow.gameObject), Is.EqualTo(RigPath), "The camera rig is the standard prefab.");
                var camera = follow.GetComponentInChildren<Camera>(true);
                Assert.That(Cameras(scene), Is.EqualTo(new[] { camera }), "The rig's camera is the scene's only camera.");
                var standard = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath).GetComponentInChildren<Camera>(true);
                Assert.That(camera.orthographicSize, Is.EqualTo(standard.orthographicSize), "No scene keeps its own size.");

                var player = StageLayout.FindInScene<PlayerUnit>(scene, true);
                Assert.That(SourceOf(player.gameObject), Is.EqualTo(PlayerPath));
                Assert.That(player.AimCamera, Is.SameAs(camera));
                Assert.That(new SerializedObject(follow).FindProperty("target").objectReferenceValue, Is.SameAs(player.transform));

                var coordinator = StageLayout.FindInScene<CutsceneCoordinator>(scene, true);
                if (coordinator == null) return;
                Assert.That(SourceOf(coordinator.gameObject), Is.EqualTo(CinematicsPath), "The cutscene cameras are the standard prefab.");
                Assert.That(coordinator.CameraRig.Output, Is.SameAs(camera));
                Assert.That(coordinator.CameraRig.IsConfigured, Is.True);
            }
            finally { if (!wasOpen) EditorSceneManager.CloseScene(scene, true); }
        }

        private static string SourceOf(GameObject go) =>
            PrefabUtility.IsOutermostPrefabInstanceRoot(go) ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) : "(not a prefab instance)";

        private static Camera[] Cameras(Scene scene) =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>(true)).ToArray();
    }
}
