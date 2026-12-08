#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // 2026-12-08 team spec 월드/트리거 · 콘텐츠/적등장: a box on the map; the player's body coming into it the first time
    // brings out enemies placed in the level, where they were placed. Walking in or arriving by teleport counts; a teleport
    // whose path only crosses the box does not. Passing again adds nothing and never brings back a killed enemy.
    public sealed class EnemySpawnTriggerTests
    {
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private GameObject pig;
        private EnemySpawnTrigger trigger;
        private Driver input;
        private const float Floor = 120f;

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Command;
            public PlayerCommand Sample() => Command;
        }

        private IEnumerator Arena()
        {
            var floor = new GameObject("Spawn trigger floor"); created.Add(floor);
            floor.transform.position = new Vector3(10, Floor - .5f, 0);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(60, 1);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0, Floor + 1.32f, 0), Quaternion.identity); created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            pig = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector3(16, Floor + .5f, 0), Quaternion.identity); created.Add(pig);
            var zone = new GameObject("Spawn zone"); created.Add(zone);
            zone.transform.position = new Vector3(7, Floor + 2, 0);
            zone.AddComponent<BoxCollider2D>().size = new Vector2(2, 4);
            trigger = zone.AddComponent<EnemySpawnTrigger>();
            trigger.Configure(new[] { pig }, player);
            yield return null;
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.Destroy(created[i]);
            created.Clear();
            yield return null;
        }

        private IEnumerator Frames(int count) { for (int i = 0; i < count; i++) yield return null; }

        [UnityTest] public IEnumerator HiddenUntilTheBodyWalksInThenNeverAgain()
        {
            yield return Arena();
            Assert.That(pig.activeSelf, Is.False, "Before the entry the enemy is neither seen nor acting.");
            Assert.That(EnemySpawnTrigger.IsHolding(pig.GetComponent<UnitHealth>()), Is.True);
            input.Command.Move = Vector2.right;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!pig.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(pig.activeSelf, Is.True, "Walking in brings it out.");
            Assert.That(pig.transform.position.x, Is.EqualTo(16f).Within(.01f), "Where it was placed.");
            Assert.That(EnemySpawnTrigger.IsHolding(pig.GetComponent<UnitHealth>()), Is.False);
            Assert.That(trigger.HasFired, Is.True);
            input.Command.Move = Vector2.zero;

            var health = pig.GetComponent<UnitHealth>();
            health.ApplyDamage(health.CurrentHealth);
            deadline = Time.realtimeSinceStartup + 3f;
            while (pig.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(pig.activeSelf, Is.False, "The killed enemy goes away.");
            player.Motor.Teleport(new Vector2(2, Floor + 1.32f));
            yield return Frames(3);
            player.Motor.Teleport(new Vector2(7, Floor + 1.32f));
            yield return Frames(3);
            Assert.That(pig.activeSelf, Is.False, "Passing again never brings back a killed enemy.");
        }

        [UnityTest] public IEnumerator ATeleportThatOnlyCrossesTheZoneDoesNotFireButOneArrivingInsideDoes()
        {
            yield return Arena();
            player.Motor.Teleport(new Vector2(11, Floor + 1.32f));
            yield return Frames(4);
            Assert.That(pig.activeSelf, Is.False, "Both ends outside: the path alone does not count.");
            player.Motor.Teleport(new Vector2(7.5f, Floor + 1.32f));
            yield return Frames(4);
            Assert.That(pig.activeSelf, Is.True, "Arriving inside counts.");
        }

        // 2026-12-08 user: easy to place. Drop the prefab, put enemies under its Enemies child, size the box; nothing to wire.
        [UnityTest] public IEnumerator ThePrefabHoldsTheEnemiesPutUnderItsEnemiesChild()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Environment/EnemySpawnTrigger.prefab");
            Assert.That(prefab, Is.Not.Null);
            var box = prefab.GetComponent<BoxCollider2D>();
            Assert.That(box.isTrigger, Is.True);
            Assert.That(prefab.layer, Is.Zero, "Default, like the cutscene entry areas.");
            Assert.That(prefab.transform.Find("Enemies"), Is.Not.Null);

            var floor = new GameObject("Spawn trigger floor"); created.Add(floor);
            floor.transform.position = new Vector3(10, Floor - .5f, 0);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(60, 1);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0, Floor + 1.32f, 0), Quaternion.identity); created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            player.SetInputSource(input = new Driver());
            // Built inactive so the enemy is in place under Enemies before anything wakes, as in a saved scene.
            prefab.SetActive(false);
            GameObject placed;
            try { placed = Object.Instantiate(prefab, new Vector3(7, Floor, 0), Quaternion.identity); }
            finally { prefab.SetActive(true); }
            created.Add(placed);
            pig = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector3(16, Floor + .5f, 0), Quaternion.identity, placed.transform.Find("Enemies"));
            placed.SetActive(true);
            yield return null;
            Assert.That(pig.activeSelf, Is.False, "Enemies under the prefab start hidden.");
            Assert.That(pig.transform.position.x, Is.EqualTo(16f).Within(.01f));
            player.Motor.Teleport(new Vector2(7, Floor + 1.32f));
            yield return Frames(4);
            Assert.That(pig.activeSelf, Is.True);
        }

        // A prefab asset in the list is never switched on or off (that would change the prefab for every level).
        [UnityTest] public IEnumerator APrefabAssetInTheListIsLeftAloneAndReported()
        {
            yield return Arena();
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab");
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("prefab"));
            trigger.Configure(new[] { asset, pig }, player);
            Assert.That(asset.activeSelf, Is.True, "The prefab itself is not hidden.");
            Assert.That(pig.activeSelf, Is.False, "Placed enemies still are.");
            player.Motor.Teleport(new Vector2(7, Floor + 1.32f));
            yield return Frames(4);
            Assert.That(pig.activeSelf, Is.True);
            Assert.That(asset.activeSelf, Is.True);
        }

        // A held enemy is part of its fight: the group is not clear until it has come out and died.
        [UnityTest] public IEnumerator AHeldEnemyCountsAsRemainingUntilItAppears()
        {
            var game = GameManager.Instance;
            int version = game.StageVersion;
            GameObject held = null;
            void HoldOne(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != "CoreLoopStage") return;
                var stage = StageLayout.FindIn(scene);
                held = stage.Encounters[0].Enemies[0].gameObject;
                var zone = new GameObject("Spawn zone");
                SceneManager.MoveGameObjectToScene(zone, scene);
                zone.transform.position = new Vector3(41, 2, 0);
                zone.AddComponent<BoxCollider2D>().size = new Vector2(2, 8);
                zone.AddComponent<EnemySpawnTrigger>().Configure(new[] { held });
            }
            SceneManager.sceneLoaded += HoldOne;
            try
            {
                yield return SceneManager.LoadSceneAsync("CoreLoopStage");
                float until = Time.realtimeSinceStartup + 8f;
                while (game.StageVersion == version && Time.realtimeSinceStartup < until) yield return null;
            }
            finally { SceneManager.sceneLoaded -= HoldOne; }
            Assert.That(game.StageVersion, Is.GreaterThan(version), "The stage registers with a held enemy.");
            Assert.That(held.activeSelf, Is.False);
            int total = game.ActiveEnemies.Count;
            Assert.That(game.RemainingEnemies, Is.EqualTo(total), "The held enemy is still to be beaten.");
            foreach (var enemy in game.ActiveEnemies.Where(e => e.gameObject != held).ToArray()) enemy.ApplyDamage(enemy.CurrentHealth);
            yield return Frames(2);
            Assert.That(game.RemainingEnemies, Is.EqualTo(1), "The group is not clear while one is held.");
            game.Player.Motor.Teleport(new Vector2(41, .82f));
            yield return Frames(4);
            Assert.That(held.activeSelf, Is.True);
            Assert.That(game.RemainingEnemies, Is.EqualTo(1));
            var health = held.GetComponent<UnitHealth>();
            health.ApplyDamage(health.CurrentHealth);
            yield return Frames(2);
            Assert.That(game.RemainingEnemies, Is.Zero);

            var empty = SceneManager.CreateScene("SpawnTriggerCleanup");
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync("CoreLoopStage");
        }
    }
}
#endif
