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
            // In Build Settings since 2026-12-08 (its StageLayout needs a build index); the editor-only path load gives -1.
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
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

        // 2026-11-30 (user request): a temporary tilemap level of three tile types; the player starts on it. The earlier box
        // area (two TerrainLink colours) and its block zone were removed from the scene in the Editor by the user.
        [UnityTest] public IEnumerator TileLevelHasThreeTypesAndThePlayerStartsOnIt()
        {
            yield return new WaitForSeconds(.5f);
            var map = GameObject.Find("Tile Level/Terrain Tiles").GetComponent<UnityEngine.Tilemaps.Tilemap>();
            var groups = new System.Collections.Generic.HashSet<int>();
            foreach (var cell in map.cellBounds.allPositionsWithin) if (map.GetTile(cell) is TerrainTile tile) groups.Add(tile.Group);
            Assert.That(groups, Is.EquivalentTo(new[] { 1, 2, 3 }));
            var player = Object.FindFirstObjectByType<PlayerUnit>();
            Assert.That(player.Motor.Ground, Is.SameAs(map.GetComponent<CompositeCollider2D>()));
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
