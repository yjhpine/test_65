using ActionPlatformer.Player;
using NUnit.Framework;

namespace ActionPlatformer.Tests
{
    // 2026-12-03 (user: 몸에 닿은 타일 타입을 저장해두고 다른 타일이 닿으면 갱신): the terrain type kept while hanging on a
    // wall or ceiling, which the next terrain teleport is limited to.
    public sealed class TouchedGroupTests
    {
        private static GroupTouch T(int group, float lead, float center) =>
            new GroupTouch { Group = group, FromLead = lead, FromCenter = center };

        [Test] public void ANewlyTouchedGroupTakesOver()
        {
            var touched = new TouchedGroup();
            touched.Begin(1, new[] { T(1, 0f, 0f) });
            touched.Update(new[] { T(1, 1.6f, 0f), T(2, 0f, .5f) });
            Assert.That(touched.Current, Is.EqualTo(2));
        }

        [Test] public void StraddlingWithoutANewTouchKeepsTheGroup()
        {
            var touched = new TouchedGroup();
            var both = new[] { T(1, 0f, .5f), T(2, 0f, .5f) };
            touched.Begin(2, both);
            for (int i = 0; i < 5; i++)
            {
                touched.Update(both);
                Assert.That(touched.Current, Is.EqualTo(2), "no flip-flop while both stay touched");
            }
        }

        [Test] public void TwoNewGroupsTheLeadingOneWins()
        {
            var touched = new TouchedGroup();
            touched.Begin(1, new[] { T(1, 0f, 0f) });
            touched.Update(new[] { T(1, 1f, 0f), T(2, .4f, .4f), T(3, .1f, .9f) });
            Assert.That(touched.Current, Is.EqualTo(3));
        }

        [Test] public void LosingTheStoredGroupTakesTheNearestToTheCenter()
        {
            var touched = new TouchedGroup();
            touched.Begin(1, new[] { T(1, 0f, 0f), T(2, 0f, 0f), T(3, 0f, 0f) });
            touched.Update(new[] { T(3, 0f, .5f), T(2, .2f, .1f) });
            Assert.That(touched.Current, Is.EqualTo(2));
        }

        [Test] public void NothingTouchedKeepsTheGroup()
        {
            var touched = new TouchedGroup();
            touched.Begin(3, new[] { T(3, 0f, 0f) });
            touched.Update(new GroupTouch[0]);
            Assert.That(touched.Current, Is.EqualTo(3));
        }

        // Update says which touch took over (for the touched-tile log), or -1 when the kept type stays.
        [Test] public void UpdateTellsWhichTouchTookOver()
        {
            var touched = new TouchedGroup();
            touched.Begin(1, new[] { T(1, 0f, 0f) });
            Assert.That(touched.Update(new[] { T(1, 1f, 0f), T(2, 0f, .5f) }), Is.EqualTo(1));
            Assert.That(touched.Update(new[] { T(1, 1f, .5f), T(2, 0f, 0f) }), Is.EqualTo(-1), "straddling: no change");
            Assert.That(touched.Update(new[] { T(1, 0f, 0f) }), Is.EqualTo(0), "type 2 lost: the nearest to her middle");
        }

        [Test] public void AReturningGroupCountsAsNew()
        {
            var touched = new TouchedGroup();
            touched.Begin(1, new[] { T(1, 0f, 0f) });
            touched.Update(new[] { T(1, 1f, 0f), T(2, 0f, .5f) });
            Assert.That(touched.Current, Is.EqualTo(2));
            touched.Update(new[] { T(2, 0f, 0f) });
            Assert.That(touched.Current, Is.EqualTo(2));
            touched.Update(new[] { T(2, 1f, 0f), T(1, 0f, .5f) });
            Assert.That(touched.Current, Is.EqualTo(1));
        }
    }
}
