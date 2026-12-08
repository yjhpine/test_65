using ActionPlatformer.Flow;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    // 2026-12-08: the Stage Layout lists, before Play, what would stop it from running: each missing piece in words.
    public sealed class StageLayoutCheckTests
    {
        [Test] public void AnEmptyLayoutListsWhatIsMissingAndAnEnemyUnderItClearsTheWave()
        {
            var scene = EditorSceneManager.NewPreviewScene(); // a scene outside Build Settings, apart from what the Editor has open
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Environment/StageLayout.prefab");
                var layout = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<StageLayout>();
                var problems = layout.FindProblems();
                Assert.That(problems, Has.Some.Contains("플레이어"));
                Assert.That(problems, Has.Some.Contains("Build Settings"));
                Assert.That(problems, Has.Some.Contains("웨이브 1에 적이 없어요"));
                Assert.That(problems, Has.None.Contains("목표"), "The prefab's exit is set up.");

                var pig = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab");
                PrefabUtility.InstantiatePrefab(pig, layout.transform.Find("Enemies"));
                Assert.That(layout.FindProblems(), Has.None.Contains("웨이브 1"), "An enemy put under Enemies is the wave.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
