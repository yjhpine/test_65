using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    public sealed class EnemyBeamTests
    {
        [TestCase(0f, 0f, 2f, 2f, 1f, 1f, 2.8284271f, 45f)]
        [TestCase(1f, 2f, 4f, -2f, 2.5f, 0f, 5f, -53.1301f)]
        [TestCase(3f, 1f, -1f, 4f, 1f, 2.5f, 5f, 143.1301f)]
        public void CenterLengthAngleMatchSegment(float sx, float sy, float ex, float ey, float cx, float cy, float length, float angle)
        {
            var beam = new EnemyBeam(new Vector2(sx, sy), new Vector2(ex, ey), 0.2f);
            Assert.AreEqual(cx, beam.Center.x, 1e-3f);
            Assert.AreEqual(cy, beam.Center.y, 1e-3f);
            Assert.AreEqual(length, beam.Length, 1e-3f);
            Assert.AreEqual(angle, beam.AngleDegrees, 1e-3f);
        }
    }
}
