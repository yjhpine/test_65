#if UNITY_EDITOR
using System.Collections;
using ActionPlatformer.Environment;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ActionPlatformer.Tests
{
    // The movement-tuning room: one patrol pig that comes back after it dies.
    public sealed class TuningLabTests
    {
        private const string ScenePath = "Assets/_Game/Scenes/TuningLab.unity";

        [UnitySetUp] public IEnumerator Load()
        {
            Time.timeScale = 1f;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        // The pig would keep chasing the player of a later test, so the scene does not stay loaded.
        [UnityTearDown] public IEnumerator Unload()
        {
            var lab = SceneManager.GetSceneByPath(ScenePath);
            var blank = SceneManager.CreateScene("TuningLabCleanup");
            SceneManager.SetActiveScene(blank);
            if (lab.isLoaded) yield return SceneManager.UnloadSceneAsync(lab);
            Time.timeScale = 1f;
        }

        [UnityTest] public IEnumerator OnePatrolPigSpawnsAndComesBackAfterItDies()
        {
            var respawner = Object.FindFirstObjectByType<UnitRespawner>();
            Assert.That(respawner, Is.Not.Null);
            Unit first = respawner.Current;
            Assert.That(first, Is.Not.Null, "a pig is spawned on start");
            Assert.That(PigCount(), Is.EqualTo(1));

            first.GetComponent<UnitHealth>().ApplyDamage(int.MaxValue);
            float deadline = Time.time + 5f;
            while ((respawner.Current == first || respawner.Current == null) && Time.time < deadline) yield return null;

            Assert.That(respawner.Current, Is.Not.Null.And.Not.SameAs(first), "a new pig replaces the dead one");
            Assert.That(respawner.Current.GetComponent<UnitHealth>().IsAlive, Is.True);
            yield return null;
            Assert.That(PigCount(), Is.EqualTo(1), "the dead pig is removed");
        }

        // Two terrain colours for the terrain teleport: the low floor, left wall and upper floor; the step and right wall.
        [UnityTest] public IEnumerator TerrainHasTwoColours()
        {
            yield return null;
            int Group(string name) => TerrainLink.GroupOf(GameObject.Find(name).GetComponent<Collider2D>());
            Assert.That(Group("Floor"), Is.EqualTo(1));
            Assert.That(Group("Left Wall"), Is.EqualTo(1));
            Assert.That(Group("Floor (1)"), Is.EqualTo(1));
            Assert.That(Group("Step"), Is.EqualTo(2));
            Assert.That(Group("Right Wall"), Is.EqualTo(2));
        }

        [UnityTest] public IEnumerator PlayerAndPigStandOnTheFloor()
        {
            var player = Object.FindFirstObjectByType<PlayerUnit>();
            var respawner = Object.FindFirstObjectByType<UnitRespawner>();
            yield return new WaitForSeconds(1f);
            Assert.That(player.Motor.IsGrounded, Is.True);
            Assert.That(player.transform.position.y, Is.InRange(0f, 1.5f));
            Assert.That(respawner.Current.transform.position.y, Is.InRange(0f, 1f));
        }

        private static int PigCount()
        {
            int count = 0;
            foreach (var unit in Object.FindObjectsByType<Unit>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!(unit is PlayerUnit)) count++;
            return count;
        }
    }
}
#endif
