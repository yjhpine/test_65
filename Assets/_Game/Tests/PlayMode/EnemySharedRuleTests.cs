#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Bosses;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ActionPlatformer.Tests
{
    // Builds a floor, optional one-way platforms, player stand-ins (layer 2) and one frozen enemy prefab instance.
    public sealed class EnemyRuleRig
    {
        public readonly List<Object> Created = new List<Object>();
        public Unit Enemy;
        public Vector2 EnemyCenter => Enemy.GetComponent<Collider2D>().bounds.center;

        private static void Set(Object obj, string name, object value)
        {
            var so = new SerializedObject(obj); var p = so.FindProperty(name);
            if (value is Object o) p.objectReferenceValue = o; else if (value is bool b) p.boolValue = b;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public GameObject Block(string name, Vector2 position, Vector2 size, bool oneWay)
        {
            var go = new GameObject(name); Created.Add(go); go.transform.position = position;
            var collider = go.AddComponent<BoxCollider2D>(); collider.size = size;
            if (oneWay) { go.AddComponent<PlatformEffector2D>(); collider.usedByEffector = true; }
            Physics2D.SyncTransforms();
            return go;
        }

        // prefabPath is relative to Assets/_Game/Prefabs/. The FSM is stopped and restarted after the first frame
        // and the body is frozen, so only the test body acts on the enemy.
        public IEnumerator SpawnEnemy(string prefabPath, Vector2 position)
        {
            Block("Rule floor", new Vector2(0, 50), new Vector2(60, 1), false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/" + prefabPath + ".prefab");
            Assert.That(prefab, Is.Not.Null, prefabPath);
            var instance = Object.Instantiate(prefab, position, Quaternion.identity); Created.Add(instance);
            yield return null;
            Enemy = instance.GetComponent<Unit>();
            Enemy.Fsm.Stop(); Enemy.Fsm.Start();
            var body = instance.GetComponent<Rigidbody2D>(); body.linearVelocity = Vector2.zero; body.bodyType = RigidbodyType2D.Kinematic;
            Physics2D.SyncTransforms();
        }

        public UnitHealth AddPlayer(Vector2 center, Vector2? size = null)
        {
            var go = new GameObject("Rule player"); go.SetActive(false); Created.Add(go); go.layer = 2; go.transform.position = center;
            Set(go.AddComponent<Unit>(), "definition", AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/PlayerDefinition.asset"));
            go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            go.AddComponent<BoxCollider2D>().size = size ?? new Vector2(.6f, 1f);
            var health = go.AddComponent<UnitHealth>(); Set(health, "deactivateOnDeath", false);
            go.AddComponent<ViewProbe>();
            go.SetActive(true); Physics2D.SyncTransforms();
            return health;
        }

        // A second, foot-like collider below and beside the body (like the Player prefab's foot box); the body stays the first collider.
        public static readonly Vector2 FootOffset = new Vector2(.25f, -.9f), FootSize = new Vector2(.3f, .1f);
        public UnitHealth AddPlayerWithFoot(Vector2 footCenter, out BoxCollider2D foot)
        {
            var player = AddPlayer(footCenter - FootOffset);
            foot = player.gameObject.AddComponent<BoxCollider2D>(); foot.size = FootSize; foot.offset = FootOffset;
            Physics2D.SyncTransforms();
            return player;
        }

        public Camera AddCamera(Vector2 position)
        {
            var go = new GameObject("Rule camera"); Created.Add(go); go.transform.position = new Vector3(position.x, position.y, -10);
            var camera = go.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 5; camera.enabled = false;
            return camera;
        }

        public void Cleanup()
        {
            for (int i = Created.Count - 1; i >= 0; i--) if (Created[i] != null) Object.DestroyImmediate(Created[i]);
            Created.Clear(); Enemy = null;
        }
    }

    // Behavior the shared enemy code must keep when its duplicated target/sight/strike rules are merged.
    // Each family differs on purpose (one-way sight, what an invulnerable contact uses up); these tests pin today's rules.
    public sealed class EnemySharedRuleTests
    {
        private const string Turret = "Enemies/SurveillanceTurret", Straight = "Enemies/Ranged/RangedStraight", Sweeper = "Enemies/Ranged/SweepLaser";
        private const string Patrol = "Enemies/PatrolEnemy", Shield = "Enemies/ShieldSoldier", TestBoss = "Bosses/TestBoss";
        private const float PlatformOffset = 2.5f, PlayerOffset = 5f;
        private readonly EnemyRuleRig rig = new EnemyRuleRig();

        [TearDown] public void Cleanup() => rig.Cleanup();

        private EnemyCombat2D Pattern => rig.Enemy.GetComponent<EnemyCombat2D>();
        private RangedCombat2D Ranged => rig.Enemy.GetComponent<RangedCombat2D>();
        private BossCombat2D Boss => rig.Enemy.GetComponent<BossCombat2D>();

        // A thin one-way platform between the enemy and a player standing well above it.
        private UnitHealth PlayerBehindPlatform()
        {
            Vector2 center = rig.EnemyCenter;
            rig.Block("Rule one-way platform", center + new Vector2(0, PlatformOffset), new Vector2(6, .2f), true);
            return rig.AddPlayer(center + new Vector2(0, PlayerOffset));
        }

        private void RemovePlatform() { Object.DestroyImmediate(GameObject.Find("Rule one-way platform")); Physics2D.SyncTransforms(); }

        [UnityTest] public IEnumerator PatternEnemySeesThroughOneWayPlatform()
        {
            yield return rig.SpawnEnemy(Turret, new Vector2(0, 52));
            var player = PlayerBehindPlatform();
            Assert.That(Pattern.RefreshTarget(12), Is.True);
            Assert.That(Pattern.Target, Is.SameAs(player));
        }

        [UnityTest] public IEnumerator RangedEnemySeesThroughOneWayPlatform()
        {
            yield return rig.SpawnEnemy(Straight, new Vector2(0, 52));
            var player = PlayerBehindPlatform();
            Assert.That(Ranged.RefreshTarget(12), Is.True);
            Assert.That(Ranged.Target, Is.SameAs(player));
        }

        [UnityTest] public IEnumerator PatrolSightIsBlockedByOneWayPlatform()
        {
            yield return rig.SpawnEnemy(Patrol, new Vector2(0, 52));
            PlayerBehindPlatform();
            var combat = rig.Enemy.GetComponent<UnitCombat2D>();
            combat.RefreshTarget(UnitKind.Player, 12, 16);
            Assert.That(combat.Target, Is.Null, "the patrol's line-of-sight test counts a one-way platform as a wall");
            // Control: the same player is acquired once the platform is gone, so the platform was the only blocker.
            RemovePlatform();
            combat.RefreshTarget(UnitKind.Player, 12, 16);
            Assert.That(combat.Target, Is.Not.Null);
        }

        [UnityTest] public IEnumerator BossSightIsBlockedByOneWayPlatform()
        {
            yield return rig.SpawnEnemy(TestBoss, new Vector2(0, 53));
            var player = PlayerBehindPlatform();
            Vector2 playerCenter = player.GetComponent<Collider2D>().bounds.center;
            Assert.That(Boss.HasSight(rig.EnemyCenter, playerCenter), Is.False);
            RemovePlatform();
            Assert.That(Boss.HasSight(rig.EnemyCenter, playerCenter), Is.True, "control: nothing else blocks the line");
        }

        // The boss's finding and hitting (not only its HasSight helper) count a one-way platform as a wall.
        [UnityTest] public IEnumerator BossFindAndStrikeBlockedByOneWayPlatform()
        {
            yield return rig.SpawnEnemy(TestBoss, new Vector2(0, 53));
            var player = PlayerBehindPlatform();
            Vector2 playerCenter = player.GetComponent<Collider2D>().bounds.center;
            Assert.That(Boss.FindPlayer(12, 12), Is.Null, "the platform hides the player from the boss");
            Assert.That(Boss.HitBox(playerCenter, new Vector2(2, 2), 10, null), Is.EqualTo(0), "the platform stops the boss's strike");
            Assert.That(player.DamageVersion, Is.Zero);
            RemovePlatform();
            Assert.That(Boss.FindPlayer(12, 12), Is.SameAs(player), "control: found without the platform");
            Assert.That(Boss.HitBox(playerCenter, new Vector2(2, 2), 10, null), Is.EqualTo(1), "control: struck without the platform");
            Assert.That(player.DamageVersion, Is.EqualTo(1u));
        }

        // A solid wall above the attack line, between the attack origin and the body's closest point, while the strip
        // itself reaches only the stand-in's foot (4 units along the line). beam is the horizontal attack strip, aimed right.
        private UnitHealth FootInStripBodyBehindWall(System.Func<EnemyBeam> beam)
        {
            Vector2 start = beam().Start;
            var player = rig.AddPlayerWithFoot(start + new Vector2(4, 0), out var foot);
            rig.Block("Rule wall", start + new Vector2(3f, .35f), new Vector2(.2f, .2f), false);
            var body = UnitPhysics2D.Body(player); var hits = new List<RaycastHit2D>();
            Assert.That(UnitPhysics2D.HasSolidSight(start, body.ClosestPoint(start), 1, hits), Is.False, "precondition: the wall hides the body");
            Assert.That(UnitPhysics2D.HasSolidSight(start, foot.bounds.center, 1, hits), Is.True, "precondition: the line to the foot is clear");
            var strip = beam(); var overlaps = new List<Collider2D>();
            Physics2D.OverlapBox(strip.Center, new Vector2(strip.Length, strip.Width), strip.AngleDegrees, UnitPhysics2D.Filter(4), overlaps);
            Assert.That(overlaps.Contains(foot), Is.True, "precondition: the strip (not stopped by the wall) reaches the foot");
            Assert.That(overlaps.Contains(body), Is.False, "precondition: the strip misses the body");
            return player;
        }

        // Pattern damage needs sight to the body, through one-way platforms but not through walls.
        [UnityTest] public IEnumerator PatternFireHitsThroughOneWayPlatform()
        {
            yield return rig.SpawnEnemy(Turret, new Vector2(0, 52));
            Vector2 start = Pattern.CalculateBeam(Vector2.up, false).Start;
            rig.Block("Rule one-way platform", start + new Vector2(0, 2), new Vector2(6, .2f), true);
            var player = rig.AddPlayer(start + new Vector2(0, 4));
            var hits = new List<RaycastHit2D>();
            Assert.That(UnitPhysics2D.HasSight(start, UnitPhysics2D.Body(player).ClosestPoint(start), 1, hits), Is.False,
                "precondition: the platform is on the line to the body");
            Pattern.Fire(Vector2.up, false);
            Assert.That(player.DamageVersion, Is.EqualTo(1u), "the turret beam hits through a one-way platform");
            rig.Cleanup();

            yield return rig.SpawnEnemy(Turret, new Vector2(0, 52));
            var hidden = FootInStripBodyBehindWall(() => Pattern.CalculateBeam(Vector2.right, false));
            Pattern.Fire(Vector2.right, false);
            Assert.That(hidden.DamageVersion, Is.Zero, "the beam touches the foot, but the wall hides the body");
        }

        // The sweep laser has no sight check: whatever its strip overlaps is hit.
        [UnityTest] public IEnumerator SweepHitsThroughOneWayPlatformWithoutSightCheck()
        {
            yield return rig.SpawnEnemy(Sweeper, new Vector2(0, 52));
            Vector2 start = rig.EnemyCenter;
            rig.Block("Rule one-way platform", start + new Vector2(0, 2), new Vector2(6, .2f), true);
            var player = rig.AddPlayer(start + new Vector2(0, 4));
            var hits = new List<RaycastHit2D>();
            Assert.That(UnitPhysics2D.HasSight(start, UnitPhysics2D.Body(player).ClosestPoint(start), 1, hits), Is.False,
                "precondition: the platform is on the line to the body");
            Ranged.BeginSweep(90f);
            Assert.That(player.DamageVersion, Is.EqualTo(1u), "the laser crosses a one-way platform and hits");
            rig.Cleanup();

            yield return rig.SpawnEnemy(Sweeper, new Vector2(0, 52));
            var hidden = FootInStripBodyBehindWall(() => Ranged.BeamAt(0f));
            Ranged.BeginSweep(0f);
            Assert.That(hidden.DamageVersion, Is.EqualTo(1u), "the strip reaches the foot; the wall off the line does not matter");
        }

        [UnityTest] public IEnumerator ShieldDashConsumesHitOnInvulnerableContact()
        {
            yield return rig.SpawnEnemy(Shield, new Vector2(0, 52));
            var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(.5f, 0));
            Vector2 previous = rig.EnemyCenter - new Vector2(1, 0);
            Pattern.BeginDash();
            player.SetInvulnerable(true);
            Pattern.HitDashPath(previous);
            Assert.That(player.DamageVersion, Is.Zero);
            player.SetInvulnerable(false);
            Pattern.HitDashPath(previous);
            Assert.That(player.DamageVersion, Is.Zero, "the contact while invulnerable already used this dash's one hit");
            // Control: a new dash can hit.
            Pattern.BeginDash();
            Pattern.HitDashPath(previous);
            Assert.That(player.DamageVersion, Is.EqualTo(1u));
        }

        [UnityTest] public IEnumerator SweepKeepsHitAfterInvulnerableContact()
        {
            yield return rig.SpawnEnemy(Sweeper, new Vector2(0, 52));
            var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(3, 0));
            player.SetInvulnerable(true);
            Ranged.BeginSweep(0f);
            Assert.That(player.DamageVersion, Is.Zero);
            player.SetInvulnerable(false);
            Ranged.SweepTo(0f);
            Assert.That(player.DamageVersion, Is.EqualTo(1u), "contact while invulnerable does not use the sweep's hit");
        }

        [UnityTest] public IEnumerator BossStrikeRecordsInvulnerableContact()
        {
            yield return rig.SpawnEnemy(TestBoss, new Vector2(0, 53));
            var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(2, 0));
            player.SetInvulnerable(true);
            var struck = new HashSet<UnitHealth>();
            int hit = Boss.HitBox(rig.EnemyCenter + new Vector2(2, 0), new Vector2(4, 4), 10, struck);
            Assert.That(hit, Is.EqualTo(1));
            Assert.That(struck.Count, Is.EqualTo(1));
            Assert.That(player.DamageVersion, Is.Zero);
            // The invulnerable contact used up the hit: once the protection ends, the same struck set still refuses it.
            player.SetInvulnerable(false);
            Assert.That(Boss.HitBox(rig.EnemyCenter + new Vector2(2, 0), new Vector2(4, 4), 10, struck), Is.EqualTo(0));
            Assert.That(player.DamageVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator RangedTargetsUndamageablePlayer()
        {
            yield return rig.SpawnEnemy(Straight, new Vector2(0, 52));
            var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(4, 0));
            player.SetDamageEnabled(false);
            Assert.That(Ranged.RefreshTarget(12), Is.True, "a burrowed player is still recognized");
            Assert.That(Ranged.Target, Is.SameAs(player));
        }

        [UnityTest] public IEnumerator PatternSkipsUndamageablePlayer()
        {
            yield return rig.SpawnEnemy(Turret, new Vector2(0, 52));
            var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(4, 0));
            player.SetDamageEnabled(false);
            Assert.That(Pattern.RefreshTarget(12), Is.False);
            Assert.That(Pattern.Target, Is.Null);
        }

        [UnityTest] public IEnumerator BossFindsUndamageablePlayer()
        {
            yield return rig.SpawnEnemy(TestBoss, new Vector2(0, 53));
            var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(4, 0));
            player.SetDamageEnabled(false);
            Assert.That(Boss.FindPlayer(12, 12), Is.SameAs(player));
        }

        // Equal squared distances: the lower InstanceID wins. The pair is created in both orders and on both sides.
        [UnityTest] public IEnumerator PatternAndBossTieBreakByInstanceId()
        {
            foreach (string prefab in new[] { Turret, TestBoss })
            {
                yield return rig.SpawnEnemy(prefab, new Vector2(0, 53));
                Vector2 center = rig.EnemyCenter;
                for (int round = 0; round < 4; round++)
                {
                    // Even rounds: the left-hand stand-in is created first; odd rounds: the first one stands on the right.
                    bool firstOnRight = (round & 1) != 0;
                    Vector2 first = center + new Vector2(firstOnRight ? 4 : -4, 0), second = center + new Vector2(firstOnRight ? -4 : 4, 0);
                    var one = rig.AddPlayer(first, Vector2.one);
                    var two = rig.AddPlayer(second, Vector2.one);
                    UnitHealth left = firstOnRight ? two : one, right = firstOnRight ? one : two;
                    var lower = left.GetInstanceID() < right.GetInstanceID() ? left : right;
                    float dL = ((Vector2)left.GetComponent<Collider2D>().bounds.center - center).sqrMagnitude;
                    float dR = ((Vector2)right.GetComponent<Collider2D>().bounds.center - center).sqrMagnitude;
                    Assert.That(dL, Is.EqualTo(dR), prefab + " precondition: the two distances are exactly equal in round " + round);
                    UnitHealth picked;
                    if (prefab == Turret) { Assert.That(Pattern.RefreshTarget(12), Is.True); picked = Pattern.Target; }
                    else picked = Boss.FindPlayer(12, 12);
                    Assert.That(picked, Is.SameAs(lower), prefab + " round " + round);
                    Object.DestroyImmediate(left.gameObject); Object.DestroyImmediate(right.gameObject); Physics2D.SyncTransforms();
                }
                rig.Cleanup();
            }
        }

        [UnityTest] public IEnumerator OffScreenEnemyIsNotRecognized()
        {
            // Pattern enemy and ranged enemy: TargetSeesUs follows the player's view.
            foreach (string prefab in new[] { Turret, Straight })
            {
                bool pattern = prefab == Turret;
                yield return rig.SpawnEnemy(prefab, new Vector2(0, 52));
                var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(4, 0));
                var view = player.GetComponent<ViewProbe>();
                Assert.That(pattern ? Pattern.RefreshTarget(12) : Ranged.RefreshTarget(12), Is.True, prefab);
                view.View = rig.AddCamera(rig.EnemyCenter + new Vector2(200, 0));
                Assert.That(pattern ? Pattern.TargetSeesUs() : Ranged.TargetSeesUs(), Is.False, prefab + " off screen");
                view.View = rig.AddCamera(rig.EnemyCenter);
                Assert.That(pattern ? Pattern.TargetSeesUs() : Ranged.TargetSeesUs(), Is.True, prefab + " on screen");
                rig.Cleanup();
            }

            // Boss: the senses write PlayerSeesBoss on the blackboard.
            yield return rig.SpawnEnemy(TestBoss, new Vector2(0, 53));
            var bossPlayer = rig.AddPlayer(rig.EnemyCenter + new Vector2(4, 0));
            var bossView = bossPlayer.GetComponent<ViewProbe>();
            var brain = (BossBrain)Boss.State;
            bossView.View = rig.AddCamera(rig.EnemyCenter + new Vector2(200, 0));
            rig.Enemy.Fsm.Tick(.05f);
            Assert.That(brain.Board.PlayerSeesBoss, Is.EqualTo(false));
            Assert.That(brain.State, Is.EqualTo(BossState.Dormant), "an off-screen boss does not recognize the player (and an idle boss drops its target)");
            bossView.View = rig.AddCamera(rig.EnemyCenter);
            rig.Enemy.Fsm.Tick(.05f);
            Assert.That(brain.Board.PlayerSeesBoss, Is.EqualTo(true));
            Assert.That(brain.Board.Target, Is.SameAs(bossPlayer));
            Assert.That(brain.State, Is.EqualTo(BossState.Approach), "control: on screen it is recognized");
        }
    }
}
#endif
