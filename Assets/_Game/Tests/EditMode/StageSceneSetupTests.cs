using System.Linq;
using ActionPlatformer.Cinematics;
using ActionPlatformer.Editor;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // 2026-12-08: one menu turns any scene into a stage: it adds only what is missing (player, camera rig, cutscene
    // cameras, Stage Layout), wires them to each other, and puts the scene in Build Settings.
    public sealed class StageSceneSetupTests
    {
        [Test] public void PreparingAnEmptySceneAddsEverythingOnceAndWiresIt()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var log = StageSceneSetup.Prepare(scene);
                var player = StageLayout.FindInScene<PlayerUnit>(scene, true);
                var follow = StageLayout.FindInScene<StageCameraFollow>(scene, true);
                var coordinator = StageLayout.FindInScene<CutsceneCoordinator>(scene, true);
                Assert.That(player, Is.Not.Null, "player");
                Assert.That(follow, Is.Not.Null, "camera rig");
                Assert.That(coordinator, Is.Not.Null, "cutscene cameras");
                Assert.That(StageLayout.FindInScene<StageLayout>(scene, true), Is.Not.Null, "stage layout");

                var camera = follow.GetComponentInChildren<Camera>(true);
                Assert.That(new SerializedObject(follow).FindProperty("target").objectReferenceValue, Is.SameAs(player.transform));
                Assert.That(player.AimCamera, Is.SameAs(camera));
                Assert.That(coordinator.CameraRig, Is.Not.Null);
                Assert.That(coordinator.CameraRig.IsConfigured, Is.True);
                Assert.That(coordinator.CameraRig.Brain, Is.SameAs(camera.GetComponent<CinemachineBrain>()));
                Assert.That(coordinator.CameraRig.Brain.enabled, Is.False, "The brain waits for a cutscene.");
                Assert.That(log, Has.Some.Contains("Build Settings"), "An unsaved scene is told it must be saved first.");

                int roots = scene.rootCount;
                var again = StageSceneSetup.Prepare(scene);
                Assert.That(scene.rootCount, Is.EqualTo(roots), "Nothing is added twice.");
                Assert.That(again, Has.None.StartsWith("추가"));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test] public void AddingToBuildSettingsAddsTheSceneOnce()
        {
            var saved = EditorBuildSettings.scenes;
            const string path = "Assets/_Game/Scenes/BossTest.unity";
            try
            {
                StageSceneSetup.AddToBuildSettings(path);
                StageSceneSetup.AddToBuildSettings(path);
                Assert.That(EditorBuildSettings.scenes.Count(s => s.path == path && s.enabled), Is.EqualTo(1));
            }
            finally { EditorBuildSettings.scenes = saved; }
        }
    }
}
