using ActionPlatformer.Player;
using NUnit.Framework;

namespace ActionPlatformer.Tests
{
    public sealed class CombatPresentationRuleTests
    {
        [Test] public void AlternationUsesAttackStartsInclusiveBoundaryAndKindNotStrike()
        {
            var spin = new PlayerAttackAlternation();
            // After a ground finisher (its own spin, 12-02) the next swing starts the alternation over, even within 0.4 s.
            Assert.That(spin.Begin(PlayerAttack.Side, 1), Is.Zero);
            Assert.That(spin.Begin(PlayerAttack.Side, 1.2), Is.EqualTo(1));
            spin.Begin(PlayerAttack.Side, 1.4, true);
            Assert.That(spin.Begin(PlayerAttack.Side, 1.6), Is.Zero);
            Assert.That(spin.Begin(PlayerAttack.Side, 1.8), Is.EqualTo(1));
            spin.Begin(PlayerAttack.Air, 2.0, true);   // only the ground finisher spins
            Assert.That(spin.Begin(PlayerAttack.Air, 2.2), Is.EqualTo(1));
            var rule = new PlayerAttackAlternation();
            Assert.That(rule.Begin(PlayerAttack.Side, 1), Is.Zero);
            Assert.That(rule.Begin(PlayerAttack.Side, 1.4), Is.EqualTo(1));
            Assert.That(rule.Begin(PlayerAttack.Side, 1.6), Is.Zero);
            Assert.That(rule.Begin(PlayerAttack.Side, 2.001), Is.Zero);
            Assert.That(rule.Begin(PlayerAttack.Air, 2.1), Is.Zero);
            Assert.That(rule.Begin(PlayerAttack.Air, 2.2), Is.EqualTo(1));
            rule.Begin(PlayerAttack.Lift, 2.3);
            Assert.That(rule.Begin(PlayerAttack.Air, 2.4), Is.Zero);
            rule.Reset();
            Assert.That(rule.Begin(PlayerAttack.Air, 2.5), Is.Zero);
        }
    }
}
