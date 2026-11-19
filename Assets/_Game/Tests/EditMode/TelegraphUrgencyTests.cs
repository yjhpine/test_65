using ActionPlatformer.Presentation;
using NUnit.Framework;

namespace ActionPlatformer.Tests
{
    public sealed class TelegraphUrgencyTests
    {
        [Test] public void PreparingRampsOverPreparationPlusLock()
        {
            float seen = 0f;
            // Preparation 1 s (elapsed .7 at progress .7), lock .4 s: .7 / 1.4.
            Assert.That(TelegraphUrgency.Ramp(true, .7f, .7f, .4f, ref seen), Is.EqualTo(.5f).Within(.0001f));
            Assert.That(seen, Is.EqualTo(1f).Within(.0001f), "The preparation length is remembered for the lock.");
        }
        [Test] public void LockedContinuesFromSeenPreparation()
        {
            float seen = 1f;
            Assert.That(TelegraphUrgency.Ramp(false, .2f, 0f, .4f, ref seen), Is.EqualTo(1.2f / 1.4f).Within(.0001f));
        }
        [Test] public void NoLockFinishesAtPreparationEnd()
        {
            float seen = 0f;
            Assert.That(TelegraphUrgency.Ramp(true, 1f, 1f, 0f, ref seen), Is.EqualTo(1f).Within(.0001f));
            Assert.That(seen, Is.EqualTo(0f), "A finished progress of 1 is not stored.");
        }
    }
}
