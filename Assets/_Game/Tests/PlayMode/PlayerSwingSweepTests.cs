#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // 2026-12-02 (user: 공격 범위도 검기에 맞게, then 빨강(상자)은 지워줘): each ground swing strikes the monsters inside the
    // slash it draws and no box: the first and second swing's crescents (ahead, a little past the old box), the finisher
    // spin's ring (all round her at hip height, behind her too, knocking them away from her).
    public sealed class PlayerSwingSweepTests
    {
        private const float FloorY = 400f;
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private PlayerCombatTuning tuning;
        private Driver input;
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Command;
            public PlayerCommand Sample()
            {
                var result = Command;
                Command.AttackPressed = Command.GlitchPressed = Command.JumpPressed = false;
                return result;
            }
        }

        private void Setup(bool sweeps, int comboLength = 3)
        {
            var floor = new GameObject("Sweep floor"); created.Add(floor);
            floor.transform.position = new Vector2(0f, FloorY);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(40f, 1f);
            tuning = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset"));
            created.Add(tuning);
            var data = new SerializedObject(tuning);
            // Standing still, so the reach is measured from where she stands: no ground step, no air hop (2026-12-11).
            data.FindProperty("sideStepDistance").floatValue = 0f;
            data.FindProperty("airHopAttacks").intValue = 0;
            data.FindProperty("swingSweeps").boolValue = sweeps;
            data.FindProperty("comboLength").intValue = comboLength;
            data.ApplyModifiedPropertiesWithoutUndo();
            var parent = new GameObject("Sweep setup"); parent.SetActive(false); created.Add(parent);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0f, FloorY + 1.32f, 0f), Quaternion.identity, parent.transform);
            player = go.GetComponent<PlayerUnit>();
            var unit = new SerializedObject(player); unit.FindProperty("combatTuning").objectReferenceValue = tuning; unit.ApplyModifiedPropertiesWithoutUndo();
            input = new Driver();
            var cameraGo = new GameObject("Sweep camera"); created.Add(cameraGo);
            var camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, FloorY + 1f, -10f); camera.enabled = false;
            parent.SetActive(true);
            player.SetInputSource(input);
            player.SetAimCamera(camera);
        }

        [TearDown] public void Cleanup()
        {
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        // A training dummy whose near edge is `edge` from her body centre, ahead (+) or behind (-).
        private UnitHealth Dummy(float edge)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/TrainingDummy.prefab"));
            created.Add(go);
            var box = go.GetComponent<BoxCollider2D>();
            float x = player.transform.position.x + edge + Mathf.Sign(edge) * box.size.x * .5f - box.offset.x;
            go.transform.position = new Vector3(x, FloorY + .5f + box.size.y * .5f - box.offset.y + .01f, 0f);
            Physics2D.SyncTransforms();
            return go.GetComponent<UnitHealth>();
        }

        private IEnumerator Settle() { yield return null; for (int i = 0; i < 6; i++) yield return Step; }

        // A quick click: the slash goes on the release; then the swing runs to its end.
        private IEnumerator Swing()
        {
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 1f;
            while (!player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.IsAttacking, Is.True, "the click swings");
            until = Time.realtimeSinceStartup + 3f;
            while (player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
        }

        [Test] public void TheLiveTuningCarriesTheDrawnSlashes()
        {
            var live = AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset");
            var first = live.SweepFor(1, false).Value; var second = live.SweepFor(2, false).Value; var spin = live.SweepFor(3, true).Value;
            // Sprite px / 24 from the hero's pivot, which sits 0.033 above her body centre.
            Assert.That(first.radii.x, Is.EqualTo(64f / 24f).Within(.01f)); Assert.That(first.radii.y, Is.EqualTo(64f * .44f / 24f).Within(.01f));
            Assert.That(first.from, Is.EqualTo(122f)); Assert.That(first.to, Is.EqualTo(-95f));
            Assert.That(second.center.y, Is.EqualTo(.033f).Within(.01f)); Assert.That(second.from, Is.EqualTo(95f)); Assert.That(second.to, Is.EqualTo(-122f));
            Assert.That(spin.radii.x, Is.EqualTo(80f / 24f).Within(.01f)); Assert.That(spin.radii.y, Is.EqualTo(80f * .2f / 24f).Within(.01f));
            Assert.That(spin.from - spin.to, Is.EqualTo(360f), "the whole ring");
            Assert.That(live.SweepFor(4, false).Value.from, Is.EqualTo(95f), "even strikes past the third use the second's");
            // The other sword swings (12-02, user: 판정도 맞추기): air 1/3 use ground 1's slash, air 2 its own, the lift, the
            // slam's landing theirs, the emergence the lift's; air swings replace their box, the others add to it.
            Assert.That(live.SweepFor(PlayerAttack.Air, 1, false).Value.from, Is.EqualTo(first.from), "air 1 is ground 1's crescent");
            Assert.That(live.SweepFor(PlayerAttack.Air, 3, true).Value.to, Is.EqualTo(first.to), "so is air 3");
            var air2 = live.SweepFor(PlayerAttack.Air, 2, false).Value;
            Assert.That(air2.from, Is.EqualTo(130f)); Assert.That(air2.to, Is.EqualTo(-150f));
            // The lift's tall arch (user sketch): its top 2.6 above its centre, which sits at her hips.
            var lift = live.SweepFor(PlayerAttack.Lift, 1, false).Value;
            Assert.That(lift.from, Is.EqualTo(180f)); Assert.That(lift.to, Is.EqualTo(0f));
            Assert.That(lift.radii.y, Is.EqualTo(63f / 24f).Within(.01f)); Assert.That(lift.radii.x, Is.EqualTo(21f / 24f).Within(.01f));
            // The emergence swings the lift's motion and strikes its arch (12-02).
            var emergence = live.SweepFor(PlayerAttack.Emergence, 1, false).Value;
            Assert.That(emergence.center, Is.EqualTo(lift.center)); Assert.That(emergence.radii, Is.EqualTo(lift.radii));
            Assert.That(emergence.from, Is.EqualTo(lift.from)); Assert.That(emergence.to, Is.EqualTo(lift.to));
            // The slam's landing blade (user sketch, then lined up with the landing's sword, 내려찍기 검기 칼에 맞춰줘): shooting
            // up from the sword's tip on the floor, 4.65 high, leaning back along the sword's 10-degree tilt.
            var slam = live.SweepFor(PlayerAttack.Slam, 1, false).Value;
            Assert.That(slam.from, Is.EqualTo(95f)); Assert.That(slam.to, Is.EqualTo(0f));
            Assert.That(slam.center.y, Is.EqualTo(-.8f).Within(.01f), "its foot on the floor");
            Assert.That(slam.center.x, Is.EqualTo((70f - 65.5f) / 24f).Within(.01f), "its foot at the sword's tip");
            Assert.That(slam.radii.x, Is.EqualTo(1f).Within(.01f)); Assert.That(slam.radii.y, Is.EqualTo(4.65f).Within(.01f));
            Assert.That(slam.lean, Is.EqualTo(Mathf.Tan(10f * Mathf.Deg2Rad)).Within(.001f), "the sword's tilt");
            Assert.That(first.lean, Is.EqualTo(0f), "the other slashes stand upright");
            Assert.That(live.SweepFor(PlayerAttack.Strong, 1, false).HasValue, Is.False, "the strong strike has its own crescent");
            Assert.That(PlayerCombatTuning.SweepReplacesBox(PlayerAttack.Air) && PlayerCombatTuning.SweepReplacesBox(PlayerAttack.Side), Is.True);
            Assert.That(PlayerCombatTuning.SweepReplacesBox(PlayerAttack.Lift) || PlayerCombatTuning.SweepReplacesBox(PlayerAttack.Slam), Is.False);
        }

        // In the air, the first swing's slash (ground 1's crescent) reaches past where the box ended, like on the ground.
        [UnityTest] public IEnumerator AnAirSwingReachesAsFarAsItsCrescent([Values(true, false)] bool sweeps)
        {
            Setup(sweeps);
            var dummy = Dummy(2.78f);
            var body = dummy.GetComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic;
            yield return Settle();
            // Both well above the floor, level with each other.
            player.Motor.Teleport(new Vector2(player.Motor.Position.x, FloorY + 7f));
            dummy.transform.position = new Vector3(dummy.transform.position.x, FloorY + 7f - .1f, 0f);
            Physics2D.SyncTransforms();
            yield return Step;
            uint before = dummy.DamageVersion;
            yield return Swing();
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Air));
            Assert.That(dummy.DamageVersion != before, Is.EqualTo(sweeps), sweeps ? "the crescent reaches it" : "the box alone does not");
        }

        // The slam strikes its landing blade as she lands (a tall blade rising through her middle, 4.65 high): a monster
        // hanging above where she dove from, which the dive's box (below her as she falls) never reaches, is struck on
        // landing only with the drawn slashes on.
        [UnityTest] public IEnumerator TheSlamStrikesItsLandingCrescent([Values(true, false)] bool sweeps)
        {
            Setup(sweeps);
            var below = Dummy(.0f);   // under her: the slam's target
            var behind = Dummy(.1f);   // just ahead of her middle, lifted above her head: inside the tall blade only
            behind.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            behind.transform.position += Vector3.up * 3.6f;   // its feet 3.6 above the floor, above her head at the start
            below.transform.position += Vector3.right * .3f;
            // Just above the one below, so it is nearer than the one overhead (the slam picks it, not a lift).
            player.Motor.Teleport(new Vector2(player.Motor.Position.x, FloorY + .5f + 1.8f + .85f));
            Physics2D.SyncTransforms();
            yield return Step;
            uint before = behind.DamageVersion;
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 2f;
            while (player.Combat.Attack != PlayerAttack.Slam && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Slam), "a slam at the monster below");
            until = Time.realtimeSinceStartup + 3f;
            while (player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(behind.DamageVersion != before, Is.EqualTo(sweeps), sweeps ? "the landing blade reaches it" : "the dive's box does not");
        }

        // 12-02 night (user: 내려찍기 검기 칼에 맞춰줘): the landing blade rises out of the sword's tip just ahead of her and
        // leans back along the sword, so 4 above the floor it is behind her middle: a monster hanging there just behind her
        // is struck, one just ahead of her is not (an upright blade from the same foot would do the opposite).
        [UnityTest] public IEnumerator TheSlamBladeLeansBackLikeTheSword()
        {
            Setup(true);
            var below = Dummy(.0f);   // under her: the slam's target
            below.transform.position += Vector3.right * .3f;
            var behind = Dummy(-.1f);
            var ahead = Dummy(.15f);
            foreach (var hung in new[] { behind, ahead })
            {
                hung.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
                hung.transform.position += Vector3.up * 4f;   // its feet 4 above the floor
            }
            player.Motor.Teleport(new Vector2(player.Motor.Position.x, FloorY + .5f + 1.8f + .85f));
            Physics2D.SyncTransforms();
            yield return Step;
            uint behindBefore = behind.DamageVersion, aheadBefore = ahead.DamageVersion;
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 2f;
            while (player.Combat.Attack != PlayerAttack.Slam && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Slam), "a slam at the monster below");
            Assert.That(player.Facing, Is.EqualTo(1f));
            until = Time.realtimeSinceStartup + 3f;
            while (player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(behind.DamageVersion != behindBefore, Is.True, "high up, the leaning blade is behind her middle");
            Assert.That(ahead.DamageVersion != aheadBefore, Is.False, "and no longer ahead of it");
        }

        // 12-02 night (user: 방향 유지): a slam at a monster on her other side turns her toward it, and she keeps facing it
        // once the slam is over (before, she snapped back to the way she faced before the slam).
        [UnityTest] public IEnumerator ASlamKeepsTheWayItTurned()
        {
            Setup(true);
            yield return Settle();
            input.Command.Move = Vector2.left;
            yield return null; yield return Step;
            input.Command.Move = Vector2.zero;
            yield return Settle();
            Assert.That(player.Facing, Is.EqualTo(-1f), "facing left first");
            var below = Dummy(.0f);   // below her and to her right
            below.transform.position += Vector3.right * .3f;
            player.Motor.Teleport(new Vector2(player.Motor.Position.x, FloorY + .5f + 1.8f + .85f));
            Physics2D.SyncTransforms();
            yield return Step;
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 2f;
            while (player.Combat.Attack != PlayerAttack.Slam && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            Assert.That(player.Facing, Is.EqualTo(1f), "the slam turns her toward the monster");
            until = Time.realtimeSinceStartup + 3f;
            while (player.Combat.IsAttacking && Time.realtimeSinceStartup < until) yield return Step;
            yield return Settle();
            Assert.That(player.Facing, Is.EqualTo(1f), "and she keeps facing it after");
        }

        // Just past the box's end (2.725 from her centre: half her width + reach 2.4), still inside the first crescent.
        [UnityTest] public IEnumerator TheFirstSwingReachesAsFarAsItsCrescent([Values(true, false)] bool sweeps)
        {
            Setup(sweeps);
            var dummy = Dummy(2.78f);
            yield return Settle();
            uint before = dummy.DamageVersion;
            yield return Swing();
            Assert.That(dummy.DamageVersion != before, Is.EqualTo(sweeps), sweeps ? "the crescent reaches it" : "the box alone does not");
        }

        // Behind her at hip height: the first and second crescents sweep her front, the finisher's ring goes all round.
        [UnityTest] public IEnumerator TheSpinStrikesBehindHerAndKnocksAway()
        {
            Setup(true);
            var behind = Dummy(-2.4f);
            var body = behind.GetComponent<Rigidbody2D>();
            yield return Settle();
            uint before = behind.DamageVersion;
            yield return Swing();
            yield return Swing();
            Assert.That(behind.DamageVersion, Is.EqualTo(before), "the first and second swings cut ahead");
            input.Command.AttackPressed = input.Command.AttackHeld = true;
            yield return null;
            input.Command.AttackHeld = false;
            float until = Time.realtimeSinceStartup + 2f;
            while (behind.DamageVersion == before && Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(player.Combat.Strike, Is.EqualTo(3));
            Assert.That(behind.DamageVersion, Is.Not.EqualTo(before), "the ring strikes behind her");
            yield return Step;
            Assert.That(body.linearVelocity.x, Is.LessThan(-.5f), "knocked away from her, not through her");
        }

        // The old box is gone (user: 빨강은 지워줘): every swing a spin (a one-hit combo), a monster ahead inside the old box
        // but above the ring is not struck, while one behind her on the ground is.
        [UnityTest] public IEnumerator TheSpinStrikesItsRingAndNotTheOldBox()
        {
            Setup(true, 1);
            var high = Dummy(1f);
            high.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            // Its feet 0.7 above her body centre: inside the old box (up to 1.6), over the ring (up to 0.58), under her head
            // (0.8), so the swing stays a side swing and not a lift at it.
            high.transform.position += Vector3.up * 1.5f;
            var behind = Dummy(-1f);
            Physics2D.SyncTransforms();
            yield return Settle();
            uint highBefore = high.DamageVersion, behindBefore = behind.DamageVersion;
            yield return Swing();
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Side));
            Assert.That(behind.DamageVersion, Is.Not.EqualTo(behindBefore), "the ring strikes behind her");
            Assert.That(high.DamageVersion, Is.EqualTo(highBefore), "nothing struck by the old box");
        }

        // Out of the ring's height (above her head) nothing behind her is struck. Far enough back that it is no lift's
        // target (a monster more above her than beside her turns the swing into a lift).
        [UnityTest] public IEnumerator TheRingStaysAtHipHeight()
        {
            Setup(true);
            var high = Dummy(-2.6f);
            high.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            high.transform.position += Vector3.up * 2.2f;
            Physics2D.SyncTransforms();
            yield return Settle();
            uint before = high.DamageVersion;
            for (int i = 0; i < 3; i++) yield return Swing();
            Assert.That(player.Combat.Attack, Is.EqualTo(PlayerAttack.Side), "ordinary swings, not a lift at it");
            Assert.That(high.DamageVersion, Is.EqualTo(before));
        }
    }
}
#endif
