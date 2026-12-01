using System.Collections.Generic;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEngine;

namespace ActionPlatformer.Tests
{
    public sealed class UnitPhysics2DTests
    {
        // Far from the world origin so other tests' leftovers cannot overlap (mask ~0).
        private const float Y = 200f;
        private readonly List<GameObject> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in created) if (go != null) Object.DestroyImmediate(go);
            created.Clear();
        }

        private GameObject Block(Vector2 position, Vector2 size, bool oneWay)
        {
            var go = new GameObject(oneWay ? "OneWay" : "Wall");
            created.Add(go);
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider2D>();
            box.size = size;
            if (oneWay)
            {
                box.usedByEffector = true;
                go.AddComponent<PlatformEffector2D>();
            }
            return go;
        }

        [Test]
        public void IsSolidFalseForEnabledEffector()
        {
            var oneWay = Block(new Vector2(0, Y), Vector2.one, true);
            var wall = Block(new Vector2(5, Y), Vector2.one, false);
            Assert.IsFalse(UnitPhysics2D.IsSolid(oneWay.GetComponent<Collider2D>()));
            Assert.IsTrue(UnitPhysics2D.IsSolid(wall.GetComponent<Collider2D>()));
            Assert.IsFalse(UnitPhysics2D.IsSolid(null));
            oneWay.GetComponent<PlatformEffector2D>().enabled = false;
            Assert.IsTrue(UnitPhysics2D.IsSolid(oneWay.GetComponent<Collider2D>()));
        }

        [Test]
        public void HasSolidSightIgnoresOneWayButNotWall()
        {
            Block(new Vector2(0, Y), new Vector2(1, 4), true);
            Block(new Vector2(0, Y + 20), new Vector2(1, 4), false);
            Physics2D.SyncTransforms();
            var hits = new List<RaycastHit2D>();
            Assert.IsTrue(UnitPhysics2D.HasSolidSight(new Vector2(-5, Y), new Vector2(5, Y), ~0, hits));
            Assert.IsFalse(UnitPhysics2D.HasSight(new Vector2(-5, Y), new Vector2(5, Y), ~0, hits));
            Assert.IsFalse(UnitPhysics2D.HasSolidSight(new Vector2(-5, Y + 20), new Vector2(5, Y + 20), ~0, hits));
            Physics2D.Linecast(new Vector2(-5, Y + 20), new Vector2(5, Y + 20), UnitPhysics2D.Filter(~0), hits);
            Assert.AreEqual(4.5f, UnitPhysics2D.FirstSolidDistance(hits, 99f), .01f);
            Assert.AreEqual(3f, UnitPhysics2D.FirstSolidDistance(hits, 3f), .0001f);
            Assert.AreEqual(7f, UnitPhysics2D.FirstSolidDistance(new List<RaycastHit2D>(), 7f));
        }

        [Test]
        public void TargetSeesPointTrueWithoutViewSource()
        {
            Assert.IsTrue(UnitPhysics2D.TargetSeesPoint(null, new Vector2(1000, 1000)));
            Assert.AreEqual(new Vector2(3, 4), UnitPhysics2D.BodyCenter(null, new Vector2(3, 4)));
            Assert.IsFalse(UnitPhysics2D.IsHittable(null, ActionPlatformer.Units.UnitKind.Player));
        }

        [Test]
        public void IsInViewportFalseBehindCamera()
        {
            var go = new GameObject("Cam");
            created.Add(go);
            go.transform.position = new Vector3(0, 0, -10);
            var camera = go.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.aspect = 1f;
            Assert.IsTrue(UnitPhysics2D.IsInViewport(camera, new Vector2(0, 0)));
            Assert.IsTrue(UnitPhysics2D.IsInViewport(camera, new Vector2(5, 5)));
            Assert.IsFalse(UnitPhysics2D.IsInViewport(camera, new Vector2(5.1f, 0)));
            go.transform.position = new Vector3(0, 0, 10);
            Assert.IsFalse(UnitPhysics2D.IsInViewport(camera, new Vector2(0, 0)));
        }
    }
}
