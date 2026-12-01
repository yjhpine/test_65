using ActionPlatformer.Units.Features;
using ActionPlatformer.Units.Fsm;
using NUnit.Framework;
using UnityEditor;

namespace ActionPlatformer.Tests
{
    // Pins what serialized assets depend on across the unit-structure refactor: script GUIDs and enum meanings.
    public sealed class UnitSerializationTests
    {
        private const string Root = "Assets/_Game/Runtime/Units/";
        private static readonly (string path, string guid)[] Scripts =
        {
            ("Unit.cs", "81b0c66ee2653864db7e78b101c14c34"),
            ("UnitDefinition.cs", "ef05a0ffa6ca31840991c73a01676c28"),
            ("Features/UnitHealth.cs", "019b6dc34cd2c8f42b28945ec31d005f"),
            ("Features/UnitDamageFlash.cs", "31a8ada3cc52d1d419dc9e5613fa0079"),
            ("Features/GroundMovement2D.cs", "ddf16bcb54148eb4e9c1acb6040cc41c"),
            ("Features/FlyingMovement2D.cs", "62056523b197df3469ab4acf5c651638"),
            ("Features/UnitCombat2D.cs", "0cb47eb27b42cd0498b29436de66ff4d"),
            ("Features/UnitVisual2D.cs", "a9194990e51bac64593db1cf1ba6cf87"),
            ("Features/EnemyCombat2D.cs", "31733d7a7d73a0747b0c7e8670f4d68e"),
            ("Features/EnemyVisual2D.cs", "3fe5f51a13af27b428ddf2d868a13183"),
            ("Features/EnemyLaserVisual.cs", "2ed168041bce16d4aa4c73953fcb5408"),
            ("Features/EnemyProjectiles.cs", "9941352873cc2754d9752d5510bd78e2"),
            ("Features/EnemyProjectileView.cs", "fb119a01ecaa10f4ea8b6cf12f74e7ee"),
            ("Features/RangedCombat2D.cs", "10f2d355f026bac46ac24b1ee21baf2c"),
            ("Features/RangedVisual2D.cs", "33f31ebdc8b84e74c9c5fda9e30d39a1"),
            ("Features/ShieldSoldierVisual.cs", "d50482c02e7a98946b53e27880f4d503"),
            ("Features/SurveillanceTurretVisual.cs", "c95b8b2dfd8f5f1479c69ccd172c68c5"),
            ("Features/TrainingDummyVisual.cs", "56a890ef18ab49f3aca754da5d67548b"),
            ("Fsm/FsmDefinition.cs", "161b88ed9a86b364c99a0b561a5864b5"),
            ("Fsm/GroundUnitFsmDefinition.cs", "83ae2da28481fe547896970bfe0705c6"),
            ("Fsm/EnemyFsmDefinition.cs", "ff52aceb3cc1ddb409cb2c91d72b1438"),
            ("Fsm/RangedFsmDefinition.cs", "00b748729d47f034abf6ef0abf43b2fc"),
            ("Bosses/BossCombat2D.cs", "cbdd65698940129448b9ec5fdb2c7c5b"),
            ("Bosses/BossVisual2D.cs", "0a7f5488abc3bc845ba2d3cd0adf7d9f"),
            ("Bosses/BossDebugLabel.cs", "4e2e2ce50be4c884bb0ac264d8103092"),
            ("Bosses/BossFsmDefinition.cs", "6e81ed436318f9e47940951a15ebdfe9"),
            ("Bosses/Patterns/BossPatternDefinition.cs", "beb079b98fc85c644b9594a2ec8352f8"),
            ("Bosses/Patterns/BossChargePattern.cs", "4cbc38287d7d0f54da0381a5d12e0590"),
            ("Bosses/Patterns/BossLeapSlamPattern.cs", "3b777337d6a1e0546b32d697980b36f7"),
            ("Bosses/Patterns/BossMeleeAreaPattern.cs", "4ae5418c588eeb84a853e48972b6e111"),
            ("Bosses/Patterns/BossRepositionPattern.cs", "cfb8cd1da22865c4fbf6334219eec358"),
            ("Bosses/Patterns/BossSummonPattern.cs", "e631fbf4e88a7c84095e0f6e18c5f132"),
            ("Bosses/Selection/BossPatternSelector.cs", "427131ad6cc2e2d4199972c2b5b6f4e9"),
        };

        [Test] public void UnitScriptGuidsAreStable()
        {
            Assert.That(Scripts.Length, Is.EqualTo(33));
            foreach (var (path, guid) in Scripts)
                Assert.That(AssetDatabase.AssetPathToGUID(Root + path), Is.EqualTo(guid), path);
        }

        [Test] public void FsmAssetEnumsKeepMeaning()
        {
            Assert.That((int)EnemyPattern.Shield, Is.EqualTo(0)); Assert.That((int)EnemyPattern.Surveillance, Is.EqualTo(1));
            Assert.That((int)EnemyPattern.Drone, Is.EqualTo(2));
            Assert.That((int)ShieldAttack.Rush, Is.EqualTo(0)); Assert.That((int)ShieldAttack.Strike, Is.EqualTo(1));

            var rush = Enemy("ShieldSoldier");
            Assert.That(rush.Pattern, Is.EqualTo(EnemyPattern.Shield)); Assert.That(rush.ShieldAttack, Is.EqualTo(ShieldAttack.Rush));
            var strike = Enemy("ShieldFront");
            Assert.That(strike.Pattern, Is.EqualTo(EnemyPattern.Shield)); Assert.That(strike.ShieldAttack, Is.EqualTo(ShieldAttack.Strike));
            Assert.That(Enemy("SurveillanceTurret").Pattern, Is.EqualTo(EnemyPattern.Surveillance));
            Assert.That(Enemy("FlyingDrone").Pattern, Is.EqualTo(EnemyPattern.Drone));

            var kinds = new (string name, RangedAttack attack, int value)[]
            {
                ("RangedStraight", RangedAttack.Straight, 0), ("RangedShotgun", RangedAttack.Shotgun, 1), ("RangedHeavy", RangedAttack.Heavy, 2),
                ("RangedMortar", RangedAttack.Mortar, 3), ("SweepLaser", RangedAttack.SweepLaser, 4), ("DomainSelf", RangedAttack.SelfDomain, 5),
                ("DomainFixed", RangedAttack.FixedDomain, 6),
            };
            foreach (var (name, attack, value) in kinds)
            {
                var fsm = AssetDatabase.LoadAssetAtPath<RangedFsmDefinition>("Assets/_Game/Data/Fsm/" + name + "Fsm.asset");
                Assert.That(fsm, Is.Not.Null, name);
                Assert.That(fsm.Attack, Is.EqualTo(attack), name);
                Assert.That((int)fsm.Attack, Is.EqualTo(value), name);
            }
        }

        private static EnemyFsmDefinition Enemy(string name)
        {
            var fsm = AssetDatabase.LoadAssetAtPath<EnemyFsmDefinition>("Assets/_Game/Data/Fsm/" + name + "Fsm.asset");
            Assert.That(fsm, Is.Not.Null, name);
            return fsm;
        }
    }
}
