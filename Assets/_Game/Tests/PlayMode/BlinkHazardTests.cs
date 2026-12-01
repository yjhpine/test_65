#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using ActionPlatformer.Units.Fsm;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ActionPlatformer.Tests
{
    // Spec 2026-11-30 ch.3 and the new-features page: the interference shooter (jams teleporting 1.2 s, no damage) and
    // the spam sender (a mail stamped where the player is: dotted 0.2 s, border 0.4 s, blast at 0.6 s).
    public sealed class BlinkHazardTests
    {
        private readonly List<Object> created = new List<Object>();
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();

        [TearDown] public void Cleanup()
        {
            var manager = GameManager.Existing; if (manager != null && manager.IsPaused) manager.Resume();
            if (EnemyProjectiles.Existing != null) Object.DestroyImmediate(EnemyProjectiles.Existing.gameObject);
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        private static void Set(Object obj, string name, object value)
        {
            var so = new SerializedObject(obj); var p = so.FindProperty(name);
            if (value is Object o) p.objectReferenceValue = o; else if (value is float f) p.floatValue = f; else if (value is int i) p.intValue = i; else if (value is bool b) p.boolValue = b;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private GameObject Block(Vector2 position, Vector2 size)
        {
            var go = new GameObject("Hazard test terrain"); created.Add(go); go.transform.position = position;
            go.AddComponent<BoxCollider2D>().size = size; Physics2D.SyncTransforms(); return go;
        }

        private EnemyProjectiles Field => EnemyProjectiles.Instance;

        // ── The enemies, ticked by hand against a stand-in target ─────────

        private Unit enemy; private UnitHealth target;
        private RangedCombat2D Combat => enemy.GetComponent<RangedCombat2D>();
        private IRangedActionState State => Combat.State;
        private const float Floor = 50.5f;

        private IEnumerator Spawn(string name, Vector2 targetAt)
        {
            Block(new Vector2(0, 50), new Vector2(80, 1));
            var settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<RangedFsmDefinition>("Assets/_Game/Data/Fsm/" + name + "Fsm.asset")); created.Add(settings);
            var def = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/" + name + "Definition.asset")); created.Add(def); Set(def, "fsm", settings);
            var parent = new GameObject("Hazard test setup"); parent.SetActive(false); created.Add(parent);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/Ranged/" + name + ".prefab");
            var instance = Object.Instantiate(prefab, new Vector3(0, Floor + prefab.GetComponent<BoxCollider2D>().size.y * .5f + .005f), Quaternion.identity, parent.transform);
            enemy = instance.GetComponent<Unit>(); Set(enemy, "definition", def);
            var playerDefinition = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/PlayerDefinition.asset")); created.Add(playerDefinition);
            Set(playerDefinition, "maxHealth", 1000);
            var player = new GameObject("Hazard test target"); player.SetActive(false); created.Add(player); player.layer = 2; player.transform.position = targetAt;
            Set(player.AddComponent<Unit>(), "definition", playerDefinition); player.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            player.AddComponent<BoxCollider2D>().size = new Vector2(.6f, 1f);
            target = player.AddComponent<UnitHealth>(); Set(target, "deactivateOnDeath", false); player.AddComponent<EnemyRepositionProbe>();
            player.SetActive(true); parent.SetActive(true); yield return null; yield return Step; yield return Step; yield return null;
            enemy.Fsm.Stop(); enemy.Fsm.Start(); Physics2D.SyncTransforms();
        }

        private void Tick(float dt = .01f) => enemy.Fsm.Tick(dt);
        private void MoveTarget(Vector2 p) { target.GetComponent<Rigidbody2D>().position = p; target.transform.position = p; Physics2D.SyncTransforms(); }
        private List<EnemyProjectiles.Shot> Mine()
        {
            var list = new List<EnemyProjectiles.Shot>();
            foreach (var s in Field.Shots) if (s.Owner == Combat.OwnerId) list.Add(s);
            return list;
        }
        private void StepShots(int steps) { for (int i = 0; i < steps; i++) { Field.Step(.02f); Physics2D.SyncTransforms(); } }

        [UnityTest] public IEnumerator InterferenceAimsWhileTrackingThenFiresAJamShot()
        {
            yield return Spawn("RangedInterference", new Vector2(-6, 51));
            Tick(); Tick(.2f);
            Assert.That(State.Phase, Is.EqualTo(RangedPhase.Preparing), "recognized for 0.2 s, then the aim");
            Tick(.18f);
            MoveTarget(new Vector2(-6, 54)); Tick(.2f);
            Vector2 tracked = ((Vector2)target.transform.position - Combat.Center).normalized;
            Assert.That(Vector2.Angle(State.Aim, tracked), Is.LessThan(.05f), "0.38 s: still following");
            MoveTarget(new Vector2(-9, 51)); Tick(.04f);
            Assert.That(Vector2.Angle(State.Aim, tracked), Is.LessThan(.05f), "0.42 s: fixed for the rest");
            Tick(.16f);
            Assert.That(State.Phase, Is.EqualTo(RangedPhase.Preparing), "0.6 s in all");
            Tick(.03f);
            Assert.That(State.Phase, Is.EqualTo(RangedPhase.Idle));
            var shots = Mine(); Assert.That(shots.Count, Is.EqualTo(1));
            Assert.That(shots[0].Kind, Is.EqualTo(ProjectileKind.Jam));
            Assert.That(Vector2.Angle(shots[0].Velocity, tracked), Is.LessThan(.05f));
            Assert.That(shots[0].Damage, Is.Zero);
            Assert.That(shots[0].JamSeconds, Is.EqualTo(1.2f).Within(1e-5f));
        }

        [UnityTest] public IEnumerator SpamStampsAMailWhereThePlayerIsAndItStaysThere()
        {
            yield return Spawn("RangedSpam", new Vector2(-6, 51));
            Tick(); Tick(.2f);
            Assert.That(State.Phase, Is.EqualTo(RangedPhase.Preparing));
            MoveTarget(new Vector2(-4, 51));
            Tick(.21f);
            var mail = Mine(); Assert.That(mail.Count, Is.EqualTo(1));
            Assert.That(mail[0].Kind, Is.EqualTo(ProjectileKind.Mail));
            Assert.That(mail[0].Position, Is.EqualTo(new Vector2(-4, 51)), "the player's body center when stamped");
            MoveTarget(new Vector2(-8, 51));
            StepShots(10);
            Assert.That(Mine()[0].Position, Is.EqualTo(new Vector2(-4, 51)), "it never follows");
        }

        [UnityTest] public IEnumerator SenderDeathLeavesTheMailTicking()
        {
            yield return Spawn("RangedSpam", new Vector2(-6, 51));
            Tick(); Tick(.2f); Tick(.21f);
            Assert.That(Mine().Count, Is.EqualTo(1));
            enemy.GetComponent<UnitHealth>().ApplyDamage(1000); Tick(); Tick(.7f);
            Assert.That(enemy.gameObject.activeSelf, Is.False);
            StepShots(31);
            Assert.That(target.CurrentHealth, Is.EqualTo(990), "it still went off");
        }

        // A mail spawned straight into the field.
        private void Mail(Vector2 at) => Field.Spawn(1, new ProjectileSpec
        {
            Kind = ProjectileKind.Mail, Origin = at, Velocity = Vector2.zero, Radius = .3f, Lifetime = .6f, FuseDelay = .2f,
            BlastRadius = 1.8f, BlastDuration = .3f, Damage = 10, TargetMask = 4, ObstacleMask = 1, LandingY = float.NaN
        });

        [UnityTest] public IEnumerator TheMailGoesOffOnceAtSixTenths()
        {
            yield return Spawn("RangedSpam", new Vector2(-20, 51));
            enemy.gameObject.SetActive(false);
            int hits = 0; target.DamageApplied += _ => hits++;
            MoveTarget(new Vector2(-4, 51));
            Mail(new Vector2(-4, 51));
            StepShots(29);
            Assert.That(target.CurrentHealth, Is.EqualTo(1000), "0.58 s: not yet");
            StepShots(2);
            Assert.That(target.CurrentHealth, Is.EqualTo(990), "0.62 s: gone off");
            Assert.That(Field.Shots.Count, Is.Zero);
            StepShots(30);
            Assert.That(hits, Is.EqualTo(1), "one blast, the afterglow never hurts");
            Assert.That(Field.Blasts.Count, Is.Zero, "the afterglow lasts 0.3 s");
        }

        [UnityTest] public IEnumerator OnlyTheCenterInsideTheCircleOrOnItsEdgeCounts()
        {
            yield return Spawn("RangedSpam", new Vector2(-20, 51));
            enemy.gameObject.SetActive(false);
            MoveTarget(new Vector2(-4, 51));
            Mail(new Vector2(-4 + 1.8f, 51));          // the center on the edge
            Mail(new Vector2(-4 - 1.9f, 51));          // the body overlaps the circle, the center does not
            StepShots(31);
            Assert.That(target.CurrentHealth, Is.EqualTo(990), "the edge counts, a body overlap alone does not");
        }

        [UnityTest] public IEnumerator WalkingIntoTheAfterglowIsHarmless()
        {
            yield return Spawn("RangedSpam", new Vector2(-20, 51));
            enemy.gameObject.SetActive(false);
            MoveTarget(new Vector2(-10, 51));
            Mail(new Vector2(-4, 51));
            StepShots(31);
            Assert.That(Field.Blasts.Count, Is.EqualTo(1), "the afterglow");
            MoveTarget(new Vector2(-4, 51));
            StepShots(5);
            Assert.That(target.CurrentHealth, Is.EqualTo(1000));
        }

        [UnityTest] public IEnumerator TheAfterglowShowsTheWholeBlastCircle()
        {
            yield return Spawn("RangedSpam", new Vector2(-20, 51));
            var look = AssetDatabase.LoadAssetAtPath<ActionPlatformer.Presentation.EnemyProjectileProfile>("Assets/_Game/Data/Presentation/EnemyProjectiles.asset");
            var full = look.MailFillFrames[look.MailFillFrames.Length - 1];
            Mail(new Vector2(-4, 51));
            StepShots(31);
            Assert.That(Field.Blasts.Count, Is.EqualTo(1));
            yield return null;
            bool shown = false;
            foreach (var r in Field.GetComponentsInChildren<SpriteRenderer>()) shown |= r.enabled && r.sprite == full;
            Assert.That(shown, Is.True, "the full circle at the 1.8 radius, not only the small blast");
        }

        [UnityTest] public IEnumerator AClearedRoomTakesJamShotsAndMail()
        {
            yield return Spawn("RangedSpam", new Vector2(-20, 51));
            Mail(new Vector2(10, 60));
            Field.Spawn(1, new ProjectileSpec { Kind = ProjectileKind.Jam, Origin = new Vector2(10, 60), Velocity = Vector2.right, Radius = .25f,
                Lifetime = 6, JamSeconds = 1.2f, TargetMask = 4, ObstacleMask = 1, LandingY = float.NaN });
            EnemyProjectiles.ClearExisting();
            Assert.That(Field.Shots.Count, Is.Zero);
        }

        // ── The jam on the real player ─────────────────────────────────────

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Command;
            public PlayerCommand Sample()
            {
                var result = Command;
                Command.AttackPressed = Command.GlitchPressed = Command.JumpPressed = Command.ShieldPressed = Command.GrabPressed = false;
                return result;
            }
        }

        private PlayerUnit player; private Driver input; private Camera camera;
        private const float FloorTop = 220.5f;
        private Vector2 PlayerCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;

        private IEnumerator Arena()
        {
            Block(new Vector2(0f, 220f), new Vector2(60f, 1f));
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(0f, FloorTop + .82f, 0f), Quaternion.identity);
            created.Add(go);
            player = go.GetComponent<PlayerUnit>();
            input = new Driver();
            player.SetInputSource(input);
            var cameraGo = new GameObject("Hazard test camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 8;
            camera.transform.position = new Vector3(0f, FloorTop + .5f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            yield return null;
            for (int i = 0; i < 5; i++) yield return Step;
        }

        private Unit Patrol(float x)
        {
            var definition = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/PatrolEnemyDefinition.asset"));
            created.Add(definition);
            var so = new SerializedObject(definition); so.FindProperty("fsm").objectReferenceValue = null; so.ApplyModifiedPropertiesWithoutUndo();
            var parent = new GameObject("Hazard test unit"); parent.SetActive(false); created.Add(parent);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector2(x, FloorTop + .51f), Quaternion.identity, parent.transform);
            var unit = instance.GetComponent<Unit>();
            Set(unit, "definition", definition);
            parent.SetActive(true);
            Physics2D.SyncTransforms();
            return unit;
        }

        // A jam shot fired at the player from the right.
        private IEnumerator Jammed(float seconds = 1.2f)
        {
            Field.Spawn(1, new ProjectileSpec { Kind = ProjectileKind.Jam, Origin = PlayerCenter + Vector2.right * 2f, Velocity = Vector2.left * 10f,
                Radius = .25f, Lifetime = 6, JamSeconds = seconds, TargetMask = 4, ObstacleMask = 1, LandingY = float.NaN });
            for (int i = 0; i < 30 && Field.Shots.Count > 0; i++) yield return Step;
            Assert.That(Field.Shots.Count, Is.Zero, "the jam shot met the player");
        }

        private IEnumerator Aim(Vector2 world)
        {
            input.Command.HasAim = true;
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(world);
            yield return null;
        }

        [UnityTest] public IEnumerator AJamLocksTeleportingFor1Point2SecondsWithoutDamage()
        {
            yield return Arena();
            var pig = Patrol(4f);
            yield return Step;
            var health = player.GetComponent<UnitHealth>();
            int before = health.CurrentHealth; uint damage = health.DamageVersion;
            yield return Jammed();
            Assert.That(health.CurrentHealth, Is.EqualTo(before)); Assert.That(health.DamageVersion, Is.EqualTo(damage), "no hit at all");
            Assert.That(player.IsJammed, Is.True);
            Vector2 side = (Vector2)pig.GetComponent<Collider2D>().bounds.center + Vector2.left * .3f;
            yield return Aim(side);
            Assert.That(player.GlitchPreview.CanExecute, Is.False);
            Assert.That(player.GlitchPreview.Reason, Is.EqualTo(GlitchBlockReason.Jammed));
            input.Command.GlitchPressed = true;
            yield return null; yield return Step; yield return Step;
            Assert.That(PlayerCenter.x, Is.EqualTo(0f).Within(.05f), "no teleport while jammed");
            yield return new WaitForSeconds(1.3f);
            Assert.That(player.IsJammed, Is.False);
            yield return Aim(side);
            Assert.That(player.GlitchPreview.CanExecute, Is.True, "free again");
        }

        [UnityTest] public IEnumerator AJammedPlayerStillWalksAttacksAndJumps()
        {
            yield return Arena();
            yield return Jammed(3f);
            input.Command.Move = new Vector2(1f, 0f);
            for (int i = 0; i < 10; i++) yield return Step;
            input.Command.Move = Vector2.zero;
            Assert.That(PlayerCenter.x, Is.GreaterThan(.5f), "walks");
            input.Command.AttackPressed = true;
            yield return null; yield return Step; yield return Step;
            Assert.That(player.Combat.IsAttacking, Is.True, "attacks");
            yield return new WaitForSeconds(.6f);
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; for (int i = 0; i < 6; i++) yield return Step;
            Assert.That(player.IsGrounded, Is.False, "jumps");
            Assert.That(player.IsJammed, Is.True, "still jammed through all of it");
        }

        [UnityTest] public IEnumerator AJamLandsEvenWhileInvulnerable()
        {
            yield return Arena();
            player.GetComponent<UnitHealth>().SetInvulnerable(true);
            yield return Jammed();
            Assert.That(player.IsJammed, Is.True);
        }

        [UnityTest] public IEnumerator TheLongerLockWins()
        {
            yield return Arena();
            player.Glitch.BlockFor(Time.timeAsDouble, 3f);
            yield return Jammed();
            Assert.That(player.Glitch.CooldownRemaining(Time.timeAsDouble), Is.GreaterThan(2.5f), "a longer lock is not shortened");
            player.Glitch.Reset();
            player.Jam(1.2f);
            player.Glitch.BlockFor(Time.timeAsDouble, .2f);   // a light hit's short delay
            Assert.That(player.Glitch.CooldownRemaining(Time.timeAsDouble), Is.GreaterThan(1f), "nor by a shorter one after it");
        }
    }
}
#endif
