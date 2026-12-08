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
    // The shared player finding (PlayerTargeting) and player hitting (PlayerHitter) parts, and the per-family
    // rules the three enemy combat components feed them. Values marked legacy were measured on the code before the split.
    public sealed class PlayerTargetingTests
    {
        private const string Turret = "Enemies/SurveillanceTurret", Sweeper = "Enemies/Ranged/SweepLaser", TestBoss = "Bosses/TestBoss";
        // Legacy LastDamage.Direction (normalized) with only the foot touching the attack, 4 units right of the attack origin,
        // measured on the code before PlayerTargeting/PlayerHitter (results/task3-char). Body-centered would be
        // normalize(3.75, 0.9); overlap-centered (1, 0).
        private static readonly Vector2 PatternDirection = new Vector2(.9723872f, .233373329f);
        private static readonly Vector2 RangedDirection = new Vector2(1f, 0f);
        private static readonly Vector2 BossDirection = new Vector2(.9723872f, .233373329f);
        private static readonly TargetRules Open = new TargetRules
            { RequireDamageable = false, MaxHeight = float.PositiveInfinity, FacingFilter = 0f, TieBreakById = false, Sight = SightRule.IgnoreOneWay };
        private static readonly Vector2 Origin = new Vector2(0, 100);
        private readonly EnemyRuleRig rig = new EnemyRuleRig();

        [TearDown] public void Cleanup() => rig.Cleanup();

        private UnitHealth AddUnit(string definition, Vector2 center)
        {
            var go = new GameObject("Rule unit"); go.SetActive(false); rig.Created.Add(go); go.layer = 2; go.transform.position = center;
            var so = new SerializedObject(go.AddComponent<Unit>());
            so.FindProperty("definition").objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/" + definition + ".asset");
            so.ApplyModifiedPropertiesWithoutUndo();
            go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            go.AddComponent<BoxCollider2D>().size = new Vector2(.6f, 1f);
            var health = go.AddComponent<UnitHealth>();
            go.SetActive(true); Physics2D.SyncTransforms();
            return health;
        }

        private UnitHealth PlayerWithFootAt(Vector2 footCenter, out BoxCollider2D foot)
        {
            var player = rig.AddPlayerWithFoot(footCenter, out foot);
            Assert.That(UnitPhysics2D.Body(player), Is.Not.Null.And.Not.SameAs(foot), "precondition: the first collider stays the body");
            return player;
        }

        // Precondition: the attack strip touches the foot only, so the body and overlap centers give different directions.
        private static void AssertOnlyFootIn(EnemyBeam beam, UnitHealth player, Collider2D foot, string label)
        {
            var hits = new List<Collider2D>();
            Physics2D.OverlapBox(beam.Center, new Vector2(beam.Length, beam.Width), beam.AngleDegrees, UnitPhysics2D.Filter(4), hits);
            Assert.That(hits.Contains(foot), Is.True, label + " precondition: the foot is in the strip");
            Assert.That(hits.Contains(UnitPhysics2D.Body(player)), Is.False, label + " precondition: the body is outside the strip");
        }

        private static void AssertDirection(UnitHealth player, Vector2 expected, string label)
        {
            Vector2 actual = player.LastDamage.Direction;
            Assert.That(player.DamageVersion, Is.EqualTo(1u), label + " hit once");
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(1e-4f), label + " x");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(1e-4f), label + " y");
        }

        [UnityTest] public IEnumerator DamageDirectionMatchesLegacyPerFamily()
        {
            // Pattern (turret beam): from the muzzle (beam start) to the body center.
            yield return rig.SpawnEnemy(Turret, new Vector2(0, 52));
            var pattern = rig.Enemy.GetComponent<EnemyCombat2D>();
            var patternPlayer = PlayerWithFootAt(pattern.CalculateBeam(Vector2.right, false).Start + new Vector2(4, 0), out var patternFoot);
            AssertOnlyFootIn(pattern.CalculateBeam(Vector2.right, false), patternPlayer, patternFoot, "pattern");
            pattern.Fire(Vector2.right, false);
            AssertDirection(patternPlayer, PatternDirection, "pattern");
            rig.Cleanup();

            // Ranged (sweep laser): from the beam start to the center of the collider the beam overlaps.
            yield return rig.SpawnEnemy(Sweeper, new Vector2(0, 52));
            var ranged = rig.Enemy.GetComponent<RangedCombat2D>();
            var rangedPlayer = PlayerWithFootAt(ranged.Center + new Vector2(4, 0), out var rangedFoot);
            AssertOnlyFootIn(ranged.BeamAt(0f), rangedPlayer, rangedFoot, "ranged");
            ranged.BeginSweep(0f);
            AssertDirection(rangedPlayer, RangedDirection, "ranged");
            rig.Cleanup();

            // Boss (HitBox around the foot): from the boss center to the body center.
            yield return rig.SpawnEnemy(TestBoss, new Vector2(0, 53));
            var boss = rig.Enemy.GetComponent<BossCombat2D>();
            Vector2 footCenter = rig.EnemyCenter + new Vector2(4, 0);
            var bossPlayer = PlayerWithFootAt(footCenter, out var bossFoot);
            var box = new EnemyBeam(footCenter - new Vector2(.25f, 0), footCenter + new Vector2(.25f, 0), .2f);
            AssertOnlyFootIn(box, bossPlayer, bossFoot, "boss");
            Assert.That(boss.HitBox(footCenter, new Vector2(.5f, .2f), 10, null), Is.EqualTo(1));
            AssertDirection(bossPlayer, BossDirection, "boss");
        }

        private static int Hit(PlayerHitter hitter, List<Collider2D> overlaps, ISet<UnitHealth> struck, StruckRule rule,
            HitDirection direction = HitDirection.FromOriginToOverlap, bool requireSight = false, SightRule sight = SightRule.IgnoreOneWay) =>
            hitter.Damage(overlaps, 1, Origin, struck, rule, direction, requireSight, sight); // 1: the stand-in has 3 hearts (12-08)

        [UnityTest] public IEnumerator FacingFilterSkipsTargetBehind()
        {
            var behind = rig.AddPlayer(Origin + new Vector2(-3, 0));
            var targeting = new PlayerTargeting(4, 1);
            var rules = Open; rules.FacingFilter = 1f;
            Assert.That(targeting.Find(Origin, 12, rules), Is.Null, "facing right: a player on the left is not acquired");
            Assert.That(targeting.IsValid(behind, Origin, 12, rules), Is.True, "facing only filters acquisition; IsValid ignores it");
            rules.FacingFilter = -1f;
            Assert.That(targeting.Find(Origin, 12, rules), Is.SameAs(behind));
            rules.FacingFilter = 0f;
            Assert.That(targeting.Find(Origin, 12, rules), Is.SameAs(behind), "0 means no facing filter");
            rig.Cleanup();

            // The turret passes its facing to RefreshTarget; an acquired target stays valid behind it.
            yield return rig.SpawnEnemy(Turret, new Vector2(0, 52));
            var pattern = rig.Enemy.GetComponent<EnemyCombat2D>();
            var player = rig.AddPlayer(rig.EnemyCenter + new Vector2(-4, 0));
            Assert.That(pattern.RefreshTarget(12, float.PositiveInfinity, 1f), Is.False);
            Assert.That(pattern.RefreshTarget(12, float.PositiveInfinity, -1f), Is.True);
            Assert.That(pattern.Target, Is.SameAs(player));
            Assert.That(pattern.ValidTarget(player, 12), Is.True);
        }

        [UnityTest] public IEnumerator MaxHeightRejectsTargetAbove()
        {
            var above = rig.AddPlayer(Origin + new Vector2(1, 3));
            var targeting = new PlayerTargeting(4, 1);
            var rules = Open; rules.MaxHeight = 2f;
            Assert.That(targeting.IsValid(above, Origin, 12, rules), Is.False);
            Assert.That(targeting.Find(Origin, 12, rules), Is.Null);
            rules.MaxHeight = 3.5f;
            Assert.That(targeting.IsValid(above, Origin, 12, rules), Is.True);
            Assert.That(targeting.Find(Origin, 12, Open), Is.SameAs(above), "PositiveInfinity means no height limit");
            rig.Cleanup();

            // Pattern: ValidTarget's height defaults to no limit. Boss: FindPlayer's height is the limit.
            yield return rig.SpawnEnemy(Turret, new Vector2(0, 52));
            var pattern = rig.Enemy.GetComponent<EnemyCombat2D>();
            var patternPlayer = rig.AddPlayer(rig.EnemyCenter + new Vector2(1, 3));
            Assert.That(pattern.ValidTarget(patternPlayer, 12, 2f), Is.False);
            Assert.That(pattern.ValidTarget(patternPlayer, 12), Is.True);
            Assert.That(pattern.RefreshTarget(12, 2f), Is.False);
            Assert.That(pattern.RefreshTarget(12), Is.True);
            rig.Cleanup();

            yield return rig.SpawnEnemy(TestBoss, new Vector2(0, 53));
            var boss = rig.Enemy.GetComponent<BossCombat2D>();
            var bossPlayer = rig.AddPlayer(rig.EnemyCenter + new Vector2(1, 3));
            Assert.That(boss.FindPlayer(12, 2f), Is.Null);
            Assert.That(boss.FindPlayer(12, 3.5f), Is.SameAs(bossPlayer));
        }

        [Test] public void RequireDamageableDecidesWhetherABurrowedPlayerCounts()
        {
            var player = rig.AddPlayer(Origin + new Vector2(3, 0));
            player.SetDamageEnabled(false);
            var targeting = new PlayerTargeting(4, 1);
            var rules = Open;
            Assert.That(targeting.Find(Origin, 12, rules), Is.SameAs(player));
            rules.RequireDamageable = true;
            Assert.That(targeting.Find(Origin, 12, rules), Is.Null);
            Assert.That(targeting.IsValid(player, Origin, 12, rules), Is.False);
        }

        [Test] public void SightRuleDecidesOneWayPlatforms()
        {
            var player = rig.AddPlayer(Origin + new Vector2(0, 5));
            rig.Block("Rule one-way platform", Origin + new Vector2(0, 2.5f), new Vector2(6, .2f), true);
            var targeting = new PlayerTargeting(4, 1);
            Vector2 center = player.GetComponent<Collider2D>().bounds.center;
            Assert.That(targeting.HasSight(Origin, center, SightRule.IgnoreOneWay), Is.True);
            Assert.That(targeting.HasSight(Origin, center, SightRule.BlockedByOneWay), Is.False);
            var rules = Open;
            Assert.That(targeting.Find(Origin, 12, rules), Is.SameAs(player));
            rules.Sight = SightRule.BlockedByOneWay;
            Assert.That(targeting.Find(Origin, 12, rules), Is.Null);

            var hitter = new PlayerHitter(1);
            var overlaps = new List<Collider2D> { player.GetComponent<Collider2D>() };
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody, true, SightRule.BlockedByOneWay), Is.Zero);
            Assert.That(player.DamageVersion, Is.Zero);
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody, true, SightRule.IgnoreOneWay), Is.EqualTo(1));
            Assert.That(player.DamageVersion, Is.EqualTo(1u));
            // A wall blocks only when sight is required.
            rig.Block("Rule wall", Origin + new Vector2(0, 1.5f), new Vector2(6, .2f), false);
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody, true, SightRule.IgnoreOneWay), Is.Zero);
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody, false, SightRule.IgnoreOneWay), Is.EqualTo(1));
            Assert.That(player.DamageVersion, Is.EqualTo(2u));
        }

        [Test] public void OnRealHitKeepsStruckEmptyWhileInvulnerable()
        {
            var player = rig.AddPlayer(Origin + new Vector2(3, 0));
            var overlaps = new List<Collider2D> { player.GetComponent<Collider2D>() };
            var hitter = new PlayerHitter(1);
            var struck = new HashSet<UnitHealth>();
            player.SetInvulnerable(true);
            Assert.That(Hit(hitter, overlaps, struck, StruckRule.OnRealHit), Is.EqualTo(1), "the contact is processed");
            Assert.That(struck, Is.Empty, "a contact while invulnerable leaves an OnRealHit hit for later");
            Assert.That(player.DamageVersion, Is.Zero);
            Assert.That(Hit(hitter, overlaps, struck, StruckRule.OnContact), Is.EqualTo(1));
            Assert.That(struck.Contains(player), Is.True, "OnContact records the contact even without damage");
            Assert.That(player.DamageVersion, Is.Zero);

            struck.Clear();
            player.SetInvulnerable(false);
            Assert.That(Hit(hitter, overlaps, struck, StruckRule.OnRealHit), Is.EqualTo(1));
            Assert.That(struck.Contains(player), Is.True);
            Assert.That(player.DamageVersion, Is.EqualTo(1u));
            Assert.That(Hit(hitter, overlaps, struck, StruckRule.OnRealHit), Is.Zero, "already struck");
            Assert.That(player.DamageVersion, Is.EqualTo(1u));
        }

        [Test] public void HitterCountsAUnitOncePerCallEvenWithoutStruck()
        {
            var player = PlayerWithFootAt(Origin + new Vector2(3, 0), out var foot);
            var overlaps = new List<Collider2D> { foot, player.GetComponent<Collider2D>() };
            var hitter = new PlayerHitter(1);
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody, true), Is.EqualTo(1));
            Assert.That(player.DamageVersion, Is.EqualTo(1u));
            // The per-call set does not carry over: the next call hits again.
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody, true), Is.EqualTo(1));
            Assert.That(player.DamageVersion, Is.EqualTo(2u));
            // Overlap direction uses the first listed collider of the unit.
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnRealHit), Is.EqualTo(1));
            Vector2 toFoot = ((Vector2)foot.bounds.center - Origin).normalized;
            Assert.That(Vector2.Distance(player.LastDamage.Direction, toFoot), Is.LessThan(1e-4f));
        }

        [Test] public void BodyIsNeededOnlyForSightOrBodyDirection()
        {
            var player = rig.AddPlayer(Origin + new Vector2(3, 0));
            var trigger = player.GetComponent<BoxCollider2D>(); trigger.isTrigger = true;
            Assert.That(UnitPhysics2D.Body(player), Is.Null, "precondition: a trigger is not a body");
            var overlaps = new List<Collider2D> { trigger };
            var hitter = new PlayerHitter(1);
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody), Is.Zero);
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToOverlap, true), Is.Zero);
            Assert.That(player.DamageVersion, Is.Zero);
            Assert.That(Hit(hitter, overlaps, null, StruckRule.OnRealHit, HitDirection.FromOriginToOverlap, false), Is.EqualTo(1));
            Assert.That(player.DamageVersion, Is.EqualTo(1u));
        }

        [Test] public void HitterSkipsNonPlayersAndUndamageablePlayers()
        {
            var monster = AddUnit("TrainingDummyDefinition", Origin + new Vector2(3, 0));
            var player = rig.AddPlayer(Origin + new Vector2(-3, 0));
            player.SetDamageEnabled(false);
            var overlaps = new List<Collider2D> { monster.GetComponent<Collider2D>(), player.GetComponent<Collider2D>() };
            Assert.That(Hit(new PlayerHitter(1), overlaps, null, StruckRule.OnContact, HitDirection.FromOriginToBody, true), Is.Zero);
            Assert.That(monster.DamageVersion, Is.Zero);
            Assert.That(player.DamageVersion, Is.Zero);
        }

        [Test] public void IsHittableNeedsAvailableDamageableUnitOfTheKind()
        {
            var player = rig.AddPlayer(new Vector2(0, 100));
            var monster = AddUnit("TrainingDummyDefinition", new Vector2(5, 100));
            Assert.That(UnitPhysics2D.IsHittable(player, UnitKind.Player), Is.True);
            Assert.That(UnitPhysics2D.IsHittable(monster, UnitKind.Monster), Is.True);
            Assert.That(UnitPhysics2D.IsHittable(player, UnitKind.Monster), Is.False, "kind mismatch");
            Assert.That(UnitPhysics2D.IsHittable(monster, UnitKind.Player), Is.False, "kind mismatch");
            player.SetInvulnerable(true);
            Assert.That(UnitPhysics2D.IsHittable(player, UnitKind.Player), Is.True, "invulnerability does not change who can be hit");
            player.SetInvulnerable(false);
            player.SetDamageEnabled(false);
            Assert.That(UnitPhysics2D.IsHittable(player, UnitKind.Player), Is.False, "not damageable (burrowed)");
            player.SetDamageEnabled(true);
            player.gameObject.SetActive(false);
            Assert.That(UnitPhysics2D.IsHittable(player, UnitKind.Player), Is.False, "not available");
        }
    }
}
#endif
