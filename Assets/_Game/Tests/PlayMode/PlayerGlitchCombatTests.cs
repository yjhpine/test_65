#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Flow;
using ActionPlatformer.Player;
using ActionPlatformer.Units;
using ActionPlatformer.Units.Features;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ActionPlatformer.Tests
{
    public sealed class PlayerGlitchCombatTests
    {
        private readonly List<Object> created = new List<Object>();
        private PlayerUnit player;
        private UnitHealth enemy;
        private Camera camera;
        private Driver input;
        private GlitchTuning glitchSettings;
        private PlayerCombatTuning combatSettings;
        private UnitDefinition enemyDefinition;
        private PlayerGlitch Glitch => player.Glitch;
        private PlayerCombat Combat => player.Combat;
        private UnitHealth Health => player.GetComponent<UnitHealth>();
        private GroundMovement2D Movement => enemy.GetComponent<GroundMovement2D>();
        private static readonly WaitForFixedUpdate Step = new WaitForFixedUpdate();

        private sealed class Driver : IPlayerInputSource
        {
            public PlayerCommand Command;
            public int Samples;
            public PlayerCommand Sample()
            {
                Samples++;
                var result = Command;
                Command.GlitchPressed = Command.AttackPressed = Command.JumpPressed = Command.JumpReleased = false;
                return result;
            }
        }

        [UnitySetUp] public IEnumerator Setup()
        {
            Block(new Vector2(0f, 60f), new Vector2(40f, 1f));
            glitchSettings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GlitchTuning>("Assets/_Game/Data/GlitchTuning.asset"));
            combatSettings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset"));
            created.Add(glitchSettings); created.Add(combatSettings);
            // These deterministic timing/geometry tests own their cloned fixture values, not the live tuning asset.
            Set(combatSettings, "windup", .12f); Set(combatSettings, "activeDuration", .06f);
            Set(combatSettings, "recovery", .18f); Set(combatSettings, "slamHoverDuration", .5f);
            Set(combatSettings, "reach", 1.2f); Set(combatSettings, "width", 1.6f);
            // The enemies here sit by this box's reach; the drawn-slash reach (12-02) has its own PlayerSwingSweepTests.
            Set(combatSettings, "swingSweeps", false);
            // The recoil checks need a push to measure (12-01 the live asset turned the plain hits' recoil off).
            Set(combatSettings, "recoilSpeed", 4f); Set(combatSettings, "recoilDuration", .1f);
            Set(combatSettings, "finisherRecoilSpeed", 7f); Set(combatSettings, "finisherRecoilDuration", .12f);
            // Positions and holds here assume a swing stands still; the 12-01 forward step has its own PlayerAttackStepTests.
            Set(combatSettings, "sideStepDistance", 0f); Set(combatSettings, "strongStepDistance", 0f);
            Set(glitchSettings, "undergroundMoveSpeed", 3f);
            var parent = new GameObject("Glitch test setup"); parent.SetActive(false); created.Add(parent);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(-3f, 61.32f), Quaternion.identity, parent.transform);
            player = go.GetComponent<PlayerUnit>();
            // These fixture checks deliberately exercise the optional hit-box overlay.
            Set(go.GetComponentInChildren<PlayerVisual>(), "showAttackArea", true);
            Set(player, "glitchTuning", glitchSettings); Set(player, "combatTuning", combatSettings);
            var cameraGo = new GameObject("Glitch test camera"); created.Add(cameraGo);
            camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 6;
            camera.transform.position = new Vector3(0f, 61f, -10f); camera.enabled = false;
            player.SetAimCamera(camera);
            enemyDefinition = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnitDefinition>("Assets/_Game/Data/Units/PatrolEnemyDefinition.asset"));
            created.Add(enemyDefinition); Set(enemyDefinition, "fsm", (Object)null); Set(enemyDefinition, "maxHealth", 200);
            enemy = CreateEnemy(0f, parent.transform);
            input = new Driver();
            parent.SetActive(true); player.SetInputSource(input);
            yield return null;
            for (int i = 0; i < 5; i++) yield return Step;
            Physics2D.SyncTransforms();
        }

        [TearDown] public void Cleanup()
        {
            foreach (var hazard in hazards) GlitchHazards.Remove(hazard);
            hazards.Clear();
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        // A stand-in active domain: a world rectangle, edges inside.
        private sealed class BoxHazard : IGlitchHazard
        {
            public Rect Area;
            public bool ContainsPoint(Vector2 p) => p.x >= Area.xMin && p.x <= Area.xMax && p.y >= Area.yMin && p.y <= Area.yMax;
        }
        private readonly List<IGlitchHazard> hazards = new List<IGlitchHazard>();
        private void Domain(Vector2 center, Vector2 size)
        {
            var hazard = new BoxHazard { Area = new Rect(center - size * .5f, size) };
            hazards.Add(hazard); GlitchHazards.Add(hazard);
        }
        private Vector2 BodyCenter => player.GetComponent<CapsuleCollider2D>().bounds.center;
        // Aims at the enemy's right side (arrival about one unit right of it) and presses glitch, optionally with attack.
        private IEnumerator PressGlitchRight(bool attack = false)
        {
            input.Command = new PlayerCommand { GlitchPressed = true, AttackPressed = attack, HasAim = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.right * .35f) };
            yield return null; yield return Step; yield return null;
        }

        [UnityTest] public IEnumerator GlitchLocksOnAndFacesTheTargetWhateverTheCursorOrMovementUntilFourAway()
        {
            yield return PressGlitchRight();
            Assert.That(player.HasLockOn, Is.True, "A successful glitch locks onto its target.");
            Assert.That(player.LockOnTarget, Is.SameAs(enemy));
            // The cursor is far on the player's right and the player walks right, away from the target: still faces the target.
            input.Command = new PlayerCommand { HasAim = true, Move = Vector2.right,
                AimScreenPosition = camera.WorldToScreenPoint(player.transform.position + Vector3.right * 6f) };
            yield return null; yield return Step; yield return null;
            Assert.That(player.HasLockOn, Is.True);
            Assert.That(player.Facing, Is.EqualTo(-1f), "Backpedals: faces the target on its left, not the cursor or movement.");
            float deadline = Time.realtimeSinceStartup + 3f;
            while (player.HasLockOn && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.HasLockOn, Is.False, "Walking farther than the break distance releases the lock.");
            Assert.That(Vector2.Distance(BodyCenter, enemy.GetComponent<Collider2D>().bounds.center), Is.GreaterThan(glitchSettings.LockOnBreakDistance));
            yield return null; yield return null;
            Assert.That(player.Facing, Is.EqualTo(1f), "Free again: movement decides the facing.");
        }

        [UnityTest] public IEnumerator LockOnEndsWhenTheTargetDiesOrLockOnIsDisabled()
        {
            yield return PressGlitchRight();
            Assert.That(player.HasLockOn, Is.True);
            enemy.ApplyDamage(enemy.CurrentHealth);
            yield return null; yield return Step; yield return null;
            Assert.That(player.HasLockOn, Is.False, "A dead target cannot stay locked.");
        }

        [UnityTest] public IEnumerator LockOnShowsTheReticleOnTheTargetOnlyWhileLocked()
        {
            Transform Find() { foreach (var r in player.GetComponentsInChildren<SpriteRenderer>(true)) if (r.name == "Lock-on marker") return r.transform; return null; }
            Assert.That(Find(), Is.Not.Null, "PlayerVisual owns the reticle renderer.");
            yield return PressGlitchRight();
            yield return null; yield return null;
            var marker = Find().GetComponent<SpriteRenderer>();
            Assert.That(marker.enabled, Is.True);
            Assert.That(marker.sprite.name, Does.StartWith("lock-on-"));
            Assert.That(Vector2.Distance(marker.transform.position, enemy.GetComponent<Collider2D>().bounds.center), Is.LessThan(0.01f));
            enemy.ApplyDamage(enemy.CurrentHealth);
            yield return null; yield return Step; yield return null; yield return null;
            Assert.That(marker.enabled, Is.False, "The reticle goes with the lock.");
        }

        [UnityTest] public IEnumerator ZeroBreakDistanceTurnsLockOnOff()
        {
            Set(glitchSettings, "lockOnBreakDistance", 0f);
            yield return PressGlitchRight();
            Assert.That(player.HasLockOn, Is.False);
        }

        [UnityTest] public IEnumerator GlitchStartedInsideAnActiveDomainKillsWithoutMoving()
        {
            Vector2 start = player.Motor.Position;
            Domain(BodyCenter, new Vector2(2f, 2f));
            Health.SetInvulnerable(true);
            yield return PressGlitchRight();
            Assert.That(Health.IsAlive, Is.False, "invulnerability and remaining health do not matter");
            Assert.That(Glitch.SuccessVersion, Is.Zero, "the glitch never runs");
            Assert.That(Vector2.Distance(player.Motor.Position, start), Is.LessThan(.05f));
        }

        [UnityTest] public IEnumerator GlitchArrivingInsideAnActiveDomainKillsBeforeTheKeptAttack()
        {
            Domain(new Vector2(enemy.transform.position.x + 1f, BodyCenter.y), new Vector2(1.4f, 3f));
            yield return PressGlitchRight(true);
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1), "it arrives");
            Assert.That(Health.IsAlive, Is.False);
            yield return Step; yield return Step;
            Assert.That(enemy.DamageVersion, Is.Zero, "the attack pressed with it never lands");
        }

        [UnityTest] public IEnumerator GlitchAcrossADomainBetweenTwoOutsidePointsIsSafe()
        {
            // Covers the path between the start (x -3) and the arrival (about x +1), neither endpoint.
            Domain(new Vector2(-1.5f, BodyCenter.y), new Vector2(1.6f, 4f));
            yield return PressGlitchRight();
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
            Assert.That(Health.IsAlive, Is.True, "only the two points are checked, never the path");
        }

        [UnityTest] public IEnumerator LethalGlitchIsMarkedButNotBlockedAndAFailedGlitchDoesNotKill()
        {
            Domain(new Vector2(enemy.transform.position.x + 1f, BodyCenter.y), new Vector2(1.4f, 3f));
            input.Command = new PlayerCommand { HasAim = true, AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.right * .35f) };
            yield return null;
            Assert.That(player.GlitchPreview.CanExecute, Is.True, "a domain is no barrier");
            Assert.That(player.GlitchPreview.Lethal, Is.True);
            // Inside a field with nothing to glitch to: the key alone never kills.
            Domain(BodyCenter, new Vector2(2f, 2f));
            input.Command = new PlayerCommand { GlitchPressed = true, HasAim = true, AimScreenPosition = camera.WorldToScreenPoint(new Vector3(-8f, 66f)) };
            yield return null; yield return Step; yield return null;
            Assert.That(Health.IsAlive, Is.True);
        }

        [UnityTest] public IEnumerator EmergingInsideAnActiveDomainKillsBeforeTheEmergenceAttack()
        {
            EnterUnderground(Time.timeAsDouble);
            Domain(new Vector2(enemy.transform.position.x, 61.3f), new Vector2(2f, 2f));
            input.Command = new PlayerCommand { AttackPressed = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Health.IsAlive, Is.False);
            Assert.That(enemy.DamageVersion, Is.Zero);
        }

        // Straight and shotgun shots: damage without knockback, freeze or interrupting the swing; only the next glitch waits.
        [UnityTest] public IEnumerator LightHitKeepsTheSwingAndComboButHoldsTheNextGlitch()
        {
            Set(combatSettings, "windup", .5f);
            Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble), Is.True);
            yield return Step;
            Health.ApplyDirectedDamage(10, Vector2.left, true);
            yield return null; yield return Step;
            Assert.That(Health.CurrentHealth, Is.EqualTo(Health.MaxHealth - 1));
            Assert.That(Combat.IsAttacking, Is.True, "the swing goes on");
            Assert.That(Time.timeScale, Is.EqualTo(1f), "no hit freeze");
            Assert.That(Mathf.Abs(player.Motor.Velocity.x), Is.LessThan(.01f), "no knockback");
            Assert.That(Health.Invulnerable, Is.True, "the usual protection still follows the hit");
            Assert.That(player.ReactionPresentation.Kind, Is.EqualTo(PlayerReaction.None), "no hit pose");
            Assert.That(Glitch.CooldownRemaining(Time.timeAsDouble), Is.GreaterThan(.1f).And.LessThanOrEqualTo(.2f));
            float until = Time.time + .25f;
            while (Time.time < until) yield return null;
            Assert.That(Glitch.CooldownRemaining(Time.timeAsDouble), Is.Zero);
        }

        private static void Set(Object target, string name, Object value)
        {
            var data = new SerializedObject(target); data.FindProperty(name).objectReferenceValue = value; data.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void Set(Object target, string name, float value)
        {
            var data = new SerializedObject(target); data.FindProperty(name).floatValue = value; data.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void Set(Object target, string name, int value)
        {
            var data = new SerializedObject(target); data.FindProperty(name).intValue = value; data.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void Set(Object target, string name, bool value)
        {
            var data = new SerializedObject(target); data.FindProperty(name).boolValue = value; data.ApplyModifiedPropertiesWithoutUndo();
        }
        private UnitHealth CreateEnemy(float x, Transform parent = null)
        {
            var holder = new GameObject("Inactive enemy setup"); holder.SetActive(false); created.Add(holder);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector3(x, 61.01f), Quaternion.identity, holder.transform);
            Set(go.GetComponent<Unit>(), "definition", enemyDefinition);
            if (parent != null) holder.transform.SetParent(parent, true);
            holder.SetActive(true);
            return go.GetComponent<UnitHealth>();
        }
        private GameObject Block(Vector2 point, Vector2 size)
        {
            var go = new GameObject("Glitch test obstacle"); created.Add(go);
            go.transform.position = point; go.AddComponent<BoxCollider2D>().size = size;
            Physics2D.SyncTransforms(); return go;
        }
        private StageGate Gate(Vector2 point, Vector2 size)
        {
            var go = new GameObject("Glitch test gate"); created.Add(go);
            go.transform.position = point;
            var barrier = go.AddComponent<BoxCollider2D>(); barrier.size = size;
            var gate = go.AddComponent<StageGate>();
            Set(gate, "barrier", barrier); Set(gate, "marker", go.AddComponent<SpriteRenderer>());
            Physics2D.SyncTransforms(); return gate;
        }
        // A slam starts only above a target in reach; a floating target lets one begin from any height.
        private UnitHealth FloatingTarget(Vector2 point, UnitHealth target = null)
        {
            target = target != null ? target : CreateEnemy(point.x);
            var body = target.GetComponent<Rigidbody2D>(); body.gravityScale = 0f; body.position = point; body.linearVelocity = Vector2.zero;
            Physics2D.SyncTransforms(); return target;
        }
        // Only the combo's finishing slam lands with a shockwave. A one-strike combo makes every attack the finisher.
        private void FinishEveryAttack()
        {
            Set(combatSettings, "comboLength", 1); Set(combatSettings, "finisherDamageMultiplier", 1f);
            RebuildPlayer(true, true);
        }
        private GlitchRequest Request(GlitchDirection direction) => new GlitchRequest { Target = enemy, Direction = direction };
        private void PlacePlayer(Vector2 point) { player.Motor.Teleport(point); Physics2D.SyncTransforms(); }
        private void EnterUnderground(double now = 0)
        {
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Down), now), Is.True, "Grounded below-target request enters underground.");
            Assert.That(Glitch.IsUnderground, Is.True);
        }

        [UnityTest] public IEnumerator GlitchPresentationRecordsOnlySuccessfulMovesAndEmergence()
        {
            Set(glitchSettings, "cooldown", .5f);
            Assert.That(Glitch.TryExecute(default, 0), Is.False);
            Assert.That(player.GlitchPresentation.Version, Is.Zero);
            Vector2 origin = player.GetComponent<CapsuleCollider2D>().bounds.center;
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0), Is.True);
            Physics2D.SyncTransforms();
            Assert.That(player.GlitchPresentation.Version, Is.EqualTo(1));
            Assert.That(player.GlitchPresentation.From, Is.EqualTo(origin));
            Assert.That(Vector2.Distance(player.GlitchPresentation.To, player.GetComponent<CapsuleCollider2D>().bounds.center), Is.LessThan(.001f));
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Left), .1), Is.False);
            Assert.That(player.GlitchPresentation.Version, Is.EqualTo(1));
            EnterUnderground(1);
            Assert.That(player.GlitchPresentation.Version, Is.EqualTo(2));
            Assert.That(player.GlitchPresentation.To, Is.EqualTo(Glitch.GroundMarkerPosition));
            Glitch.MoveUnderground(.5f, .1f);
            Vector2 marker = Glitch.GroundMarkerPosition;
            Assert.That(Glitch.TryEmerge(), Is.True);
            Physics2D.SyncTransforms();
            Assert.That(player.GlitchPresentation.Version, Is.EqualTo(3));
            Assert.That(player.GlitchPresentation.From, Is.EqualTo(marker));
            Assert.That(Vector2.Distance(player.GlitchPresentation.To, player.GetComponent<CapsuleCollider2D>().bounds.center), Is.LessThan(.001f));
            yield return null;
        }

        private void RebuildPlayer(bool withGlitch, bool withCombat)
        {
            Object.DestroyImmediate(player.gameObject);
            var parent = new GameObject("Optional player actions"); parent.SetActive(false); created.Add(parent);
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab"),
                new Vector3(-3f, 61.32f), Quaternion.identity, parent.transform);
            player = go.GetComponent<PlayerUnit>();
            Set(player, "glitchTuning", withGlitch ? glitchSettings : null);
            Set(player, "combatTuning", withCombat ? combatSettings : null);
            player.SetAimCamera(camera);
            parent.SetActive(true); player.SetInputSource(input);
            Physics2D.SyncTransforms();
            Assert.That(player.isActiveAndEnabled, Is.True);
        }

        [UnityTest] public IEnumerator CombatWithoutGlitchProcessesInputDamageAndLifecycle()
        {
            RebuildPlayer(false, true);
            Assert.That(Glitch, Is.Null); Assert.That(Combat, Is.Not.Null);
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 2f;
            while (enemy.DamageVersion == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            Health.ApplyDamage(1); yield return Step; yield return null;
            Assert.That(Combat.CanAttack(Time.timeAsDouble), Is.False);
            player.enabled = false;
            Assert.That(Combat.Strike, Is.Zero);
            player.enabled = true;
            input.Command = new PlayerCommand { JumpPressed = true, JumpHeld = true };
            yield return null; yield return Step; yield return null;
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0));
        }

        [UnityTest] public IEnumerator RepositionVersionCountsSuccessEntryAndEmergenceOnly()
        {
            input.Command = new PlayerCommand { GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.left * .35f) };
            yield return null; yield return Step; yield return null;
            Assert.That(player.RepositionVersion, Is.EqualTo(1));
            input.Command = new PlayerCommand { GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(new Vector3(100, 100)) };
            yield return null; yield return Step; yield return null;
            Assert.That(player.RepositionVersion, Is.EqualTo(1), "Failed request must not reset surveillance.");
            input.Command = new PlayerCommand { GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.down * .35f) };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.IsUnderground, Is.True); Assert.That(player.RepositionVersion, Is.EqualTo(2));
            input.Command = new PlayerCommand { Move = Vector2.right };
            yield return null; yield return Step; yield return null;
            Assert.That(player.RepositionVersion, Is.EqualTo(2));
            input.Command = new PlayerCommand { AttackPressed = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.IsUnderground, Is.False); Assert.That(player.RepositionVersion, Is.EqualTo(3));
        }

        [UnityTest] public IEnumerator GlitchWithoutCombatCanRepositionAndLeaveUnderground()
        {
            RebuildPlayer(true, false);
            Assert.That(Combat, Is.Null); Assert.That(Glitch, Is.Not.Null);
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Left), Time.timeAsDouble), Is.True);
            input.Command = new PlayerCommand { GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.down * 0.35f) };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.IsUnderground, Is.True);
            input.Command = new PlayerCommand { AttackPressed = true };
            yield return null; yield return Step; yield return null;
            AssertRestored();
            Assert.That(enemy.DamageVersion, Is.Zero);
        }

        [UnityTest] public IEnumerator MovementWithoutEitherActionSystemRemainsUsable()
        {
            RebuildPlayer(false, false);
            Assert.That(Glitch, Is.Null); Assert.That(Combat, Is.Null);
            input.Command = new PlayerCommand { Move = Vector2.right, JumpPressed = true, JumpHeld = true,
                AttackPressed = true, GlitchPressed = true };
            yield return null; yield return Step; yield return null;
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0));
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0));
        }

        [TestCase(false, true, true)]
        [TestCase(true, false, true)]
        [TestCase(true, true, false)]
        [TestCase(false, false, false)]
        public void RemovingEachLinkPreservesBasicDamage(bool comboEnabled, bool positionEnabled, bool reactionsEnabled)
        {
            Set(combatSettings, "enableCombo", comboEnabled);
            Set(combatSettings, "enablePositionAttacks", positionEnabled);
            Set(combatSettings, "enableHitReactions", reactionsEnabled);
            RebuildPlayer(true, true);
            enemy.GetComponent<Rigidbody2D>().position = new Vector2(0f, 64f); Physics2D.SyncTransforms();
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Down), 0), Is.True);
            Assert.That(Combat.TryAttack(enemy, 1, false, 0), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(positionEnabled ? PlayerAttack.Lift : PlayerAttack.Side));
            enemy.GetComponent<Rigidbody2D>().position = new Vector2(0f, 61.01f); Physics2D.SyncTransforms();
            Combat.Reset(); PlacePlayer(new Vector2(-0.975f, 61.32f));
            for (int i = 0; i < 3; i++)
            {
                double now = i * 0.4;
                Assert.That(Combat.TryAttack(enemy, 1, false, now), Is.True);
                Assert.That(Combat.Strike, Is.EqualTo(comboEnabled ? i + 1 : 1));
                Combat.Tick(now + 0.13); Combat.Tick(now + 0.2); Combat.Tick(now + 0.4);
            }
            // With the combo enabled the third hit is its finisher and carries the finisher damage multiplier.
            int finisher = comboEnabled ? Mathf.RoundToInt(10 * combatSettings.FinisherDamageMultiplier) : 10;
            Assert.That(enemy.CurrentHealth, Is.EqualTo(200 - 10 - 10 - finisher));
            Assert.That(Movement.IsForcedMoving, Is.EqualTo(reactionsEnabled));
        }

        private sealed class FixedBoxSelector : IPlayerAttackSelector
        {
            public PlayerAttackSelection Select(Bounds body, UnitHealth target, float facing, bool emergence, bool grounded) =>
                new PlayerAttackSelection(PlayerAttack.Side, -1, new Vector2(0.975f, 0), Vector2.one);
        }
        private sealed class CountingReaction : IPlayerHitReaction
        {
            public int Count, Strike, HealthAfterHit;
            public bool Finisher;
            public void Apply(UnitHealth target, PlayerAttackSelection attack, PlayerComboStep combo)
            { Count++; Strike = combo.Strike; Finisher = combo.IsFinisher; HealthAfterHit = target.CurrentHealth; }
        }

        [Test] public void ReplacedRulesControlGeometryFinisherAndReaction()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            var reaction = new CountingReaction();
            var rule = new SequentialComboRule(2);
            var combat = new PlayerCombat(player, player.GetComponent<Collider2D>(), combatSettings, rule, new FixedBoxSelector(), reaction);
            for (int i = 0; i < 2; i++)
            {
                double now = i * 0.4;
                Assert.That(combat.TryAttack(enemy, 1, false, now), Is.True);
                Assert.That(combat.Strike, Is.EqualTo(i + 1));
                Assert.That(combat.Facing, Is.EqualTo(-1));
                Assert.That(combat.AttackBounds.center.x, Is.Zero.Within(0.01f));
                combat.Tick(now + 0.13); combat.Tick(now + 0.14); combat.Tick(now + 0.2); combat.Tick(now + 0.4);
                if (i == 0)
                {
                    var independent = new PlayerCombat(player, player.GetComponent<Collider2D>(), combatSettings, rule);
                    Assert.That(independent.TryAttack(enemy, 1, false, 0.4), Is.True);
                    Assert.That(independent.Strike, Is.EqualTo(1), "Shared rules must not inherit another combat's next strike.");
                }
            }
            // The replacement rule's second strike is its finisher, so it carries the finisher damage.
            int expected = 200 - 10 - Mathf.RoundToInt(10 * combatSettings.FinisherDamageMultiplier);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(expected));
            Assert.That(reaction.Count, Is.EqualTo(2));
            Assert.That(reaction.Strike, Is.EqualTo(2));
            Assert.That(reaction.Finisher, Is.True);
            Assert.That(reaction.HealthAfterHit, Is.EqualTo(expected));
            Assert.That(Movement.IsForcedMoving, Is.False);
            var another = new PlayerCombat(player, player.GetComponent<Collider2D>(), combatSettings, rule);
            Assert.That(another.TryAttack(enemy, 1, false, 0.8), Is.True);
            Assert.That(another.Strike, Is.EqualTo(1), "Sharing a rule must not share combo progress.");
            Assert.That(combat.TryAttack(enemy, 1, false, 0.8), Is.True);
            Assert.That(combat.Strike, Is.EqualTo(1), "The replacement rule has two strikes.");
        }

        [Test] public void DifferentComboLengthMovesFinisherReactionWithoutHardcodedThirdHit()
        {
            Set(combatSettings, "comboLength", 2);
            Set(combatSettings, "retainComboOnTargetChange", false);
            RebuildPlayer(true, true); PlacePlayer(new Vector2(-0.975f, 61.32f));
            var other = CreateEnemy(-2.2f); // Behind the player but within reach, so it can be the attack's target.
            Combat.TryAttack(enemy, 1, false, 0); Combat.Tick(0.13); Combat.Tick(0.2); Combat.Tick(0.4);
            Assert.That(Movement.IsForcedMoving, Is.True);
            Assert.That(Movement.Velocity.x, Is.EqualTo(combatSettings.LightKnockbackSpeed));
            Combat.TryAttack(other, 1, false, 0.4);
            Assert.That(Combat.Strike, Is.EqualTo(1), "Replacement retention rule resets on target change.");
            Combat.Interrupt(0.4);
            Combat.TryAttack(enemy, 1, false, 1); Combat.Tick(1.13); Combat.Tick(1.2); Combat.Tick(1.4);
            Combat.TryAttack(enemy, 1, false, 1.4); Combat.Tick(1.53);
            Assert.That(Combat.Strike, Is.EqualTo(2));
            Assert.That(Movement.IsForcedMoving, Is.True, "Reaction follows the finisher data, not Strike == 3.");
            Assert.That(Movement.Velocity.x, Is.EqualTo(combatSettings.KnockbackSpeed));
        }

        [Test] public void AirAttackAboveATargetSlamsAndLaterKindsShareTheCombo()
        {
            PlacePlayer(new Vector2(0f, 62.6f));
            Assert.That(Combat.TryAttack(null, 1, false, 0, false), Is.True, "The nearest enemy below decides the kind.");
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            Combat.Tick(0.5);
            Assert.That(Combat.IsDescending, Is.True);
            Assert.That(Combat.AttackBounds.max.y, Is.LessThanOrEqualTo(player.GetComponent<Collider2D>().bounds.min.y + 0.01f),
                "The descending hitbox covers the column below the player.");
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Combat.LandSlam(new Vector2(0f, 60.5f), 0.51); Combat.Tick(0.6); Combat.Tick(0.8);
            PlacePlayer(new Vector2(-1.6f, 61.32f));
            Assert.That(Combat.TryAttack(null, 1, false, 0.8, false), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Air), "Beside a target an airborne attack is a basic swing.");
            Assert.That(Combat.Strike, Is.EqualTo(2), "Changing attack kind must not reset the combo.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LiftComesFromBelowATargetOnTheGroundOrInTheAir(bool grounded)
        {
            FloatingTarget(new Vector2(0f, 63.6f), enemy);
            PlacePlayer(new Vector2(0f, 61.32f));
            Assert.That(Combat.TryAttack(null, 1, false, 0, grounded), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Lift));
            PlacePlayer(new Vector2(0f, 65.5f)); Combat.Reset();
            Assert.That(Combat.TryAttack(null, 1, false, 1, false), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam), "The same target slams from above.");
            PlacePlayer(new Vector2(0f, 75f)); Combat.Reset();
            Assert.That(Combat.TryAttack(null, 1, false, 2, false), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Air), "Out of reach there is no position attack.");
        }

        [UnityTest] public IEnumerator MouseFacingChangesOnlyWhenAttackStartsWithoutGlitch()
        {
            RebuildPlayer(false, true);
            PlacePlayer(new Vector2(-10f, 61.32f));
            input.Command = new PlayerCommand { HasAim = true, Move = Vector2.left,
                AimScreenPosition = camera.WorldToScreenPoint(new Vector3(-6f, 68f, 0f)) };
            yield return null; yield return Step; yield return null;
            Assert.That(player.Facing, Is.EqualTo(-1f), "Walking ignores the cursor.");
            input.Command.Move = Vector2.zero;
            yield return null; yield return null;
            Assert.That(player.Facing, Is.EqualTo(-1f), "Idle ignores the cursor too.");
            input.Command.AttackPressed = true;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.Facing, Is.EqualTo(1f), "Only execution reads the cursor X, regardless of Y.");
            // Moving the cursor alone never turns the player; only an attack that starts reads it.
            input.Command.AimScreenPosition = camera.WorldToScreenPoint(new Vector3(-15f, 55f, 0f));
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            yield return null; yield return null;
            Assert.That(player.Facing, Is.EqualTo(1f), "Recovery does not turn toward a moved cursor.");
            input.Command.AimScreenPosition = camera.WorldToScreenPoint((Vector3)player.Motor.Position + new Vector3(-.05f, 8f, 0f));
            input.Command.AttackPressed = true;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.IsAttacking, Is.True);
            Assert.That(Combat.Facing, Is.EqualTo(1f), "Center dead zone preserves the previous facing at execution.");
        }

        [UnityTest] public IEnumerator MouseFacingCommitsPerSwingAndGroundedSwingsHoldPosition()
        {
            RebuildPlayer(false, true);
            PlacePlayer(new Vector2(-10f, 61.32f));
            input.Command = new PlayerCommand { HasAim = true, Move = Vector2.left, AttackPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(new Vector3(-6f, 61f, 0f)) };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.Facing, Is.EqualTo(1f));
            uint first = player.AttackPresentation.Version;
            float origin = player.Motor.Position.x;
            input.Command = new PlayerCommand { HasAim = true, Move = Vector2.right,
                AimScreenPosition = camera.WorldToScreenPoint(new Vector3(-15f, 65f, 0f)) };
            while ((Combat.Phase != PlayerAttackPhase.Recovery || player.AttackPresentation.PhaseProgress < .65f) &&
                Time.realtimeSinceStartup < deadline)
            {
                Assert.That(player.Facing, Is.EqualTo(1f));
                Assert.That(Combat.BlocksMovement(player.Motor.IsGrounded), Is.True);
                yield return null;
            }
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
            input.Command.AttackPressed = true;
            while (player.AttackPresentation.Version == first && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Combat.BlocksMovement(player.Motor.IsGrounded), Is.True);
                yield return null;
            }
            Assert.That(player.AttackPresentation.Version, Is.EqualTo(first + 1));
            Assert.That(Combat.Facing, Is.EqualTo(-1f));
            Assert.That(player.Motor.Position.x, Is.EqualTo(origin).Within(0.01f), "Grounded swings hold the player in place.");
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Combat.BlocksMovement(player.Motor.IsGrounded), Is.True);
                yield return null;
            }
            yield return Step; yield return null;
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
            Assert.That(player.Motor.IsGrounded, Is.True, "No jump input was sent.");
            Assert.That(player.Facing, Is.EqualTo(1f), "After recovery, held movement owns facing again.");
        }

        [UnityTest] public IEnumerator GroundedBasicAttackHoldsPositionAndJumpUntilReady()
        {
            RebuildPlayer(false, true);
            PlacePlayer(new Vector2(-10f, 61.32f));
            input.Command = new PlayerCommand { Move = Vector2.right, AttackPressed = true, JumpPressed = true, JumpHeld = true };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            input.Command = new PlayerCommand { Move = Vector2.left, JumpHeld = true };
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Combat.BlocksMovement(player.Motor.IsGrounded), Is.True);
                Assert.That(player.Motor.Velocity.x, Is.Zero.Within(0.001f));
                Assert.That(player.Motor.IsGrounded, Is.True, "A jump pressed with the swing does not escape it.");
                Assert.That(player.Facing, Is.EqualTo(1f));
                yield return null;
            }
            Assert.That(Combat.IsAttacking, Is.False);
            for (int i = 0; i < 3; i++) yield return Step;
            Assert.That(player.Motor.Velocity.x, Is.LessThan(0f));
        }

        [UnityTest] public IEnumerator EmergenceAttackBlocksHorizontalInputButKeepsItsLaunch()
        {
            EnterUnderground(Time.timeAsDouble);
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
            float startX = player.Motor.Position.x;
            float startY = player.Motor.Position.y;
            input.Command = new PlayerCommand { Move = Vector2.right, JumpPressed = true, JumpHeld = true };
            bool rose = false;
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(player.Motor.Velocity.x, Is.Zero);
                Assert.That(player.Motor.Position.x, Is.EqualTo(startX).Within(0.001f));
                rose |= player.Motor.Velocity.y > 0f;
                yield return null;
            }
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            Assert.That(rose, Is.True);
            Assert.That(player.Motor.Position.y, Is.GreaterThan(startY + 0.5f));
        }

        [UnityTest] public IEnumerator NormalAirInputUsesBasicDamageWithoutHoverOrDownwardReaction()
        {
            // Use the authored windup with authored movement: the fixture's slow .12s windup
            // would let a full-speed swing pass this nearby stationary target before becoming active.
            Set(combatSettings, "windup", AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>(
                "Assets/_Game/Data/PlayerCombatTuning.asset").Windup);
            for (int configuration = 0; configuration < 2; configuration++)
            {
                RebuildPlayer(configuration == 0, true);
                var enemyBody = enemy.GetComponent<Rigidbody2D>();
                enemyBody.gravityScale = 0f; enemyBody.linearVelocity = Vector2.zero;
                enemyBody.position = new Vector2(1f, 65f);
                PlacePlayer(new Vector2(0f, 65f));
                uint oldVersion = enemy.DamageVersion;
                input.Command = new PlayerCommand { AttackPressed = true, Move = Vector2.right };
                float deadline = Time.realtimeSinceStartup + 2f;
                while (enemy.DamageVersion == oldVersion && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(enemy.DamageVersion, Is.EqualTo(oldVersion + 1));
                Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Air));
                Assert.That(Combat.IsPreparingSlam || Combat.IsDescending, Is.False);
                // The brief hold at the swing's start is PlayerAirHoverTests'; with the 0.04 s windup (12-01) this hit can land
                // just after it, so only check that a basic air hit never lifts her.
                Assert.That(player.Motor.Velocity.y, Is.LessThanOrEqualTo(.001f), "A basic air hit does not lift her.");
                Assert.That(Movement.IsForcedMoving, Is.True, "Ordinary air side attacks also use light knockback.");
                Assert.That(Movement.Velocity.y, Is.Zero.Within(.001f), "Light side hits must not become a downward reaction.");
                Assert.That(player.Shockwave.Visible, Is.False);
            }
        }

        // With the air hover off (2026-11-30: on by default, PlayerAirHoverTests), an air swing keeps steering and gravity.
        [UnityTest] public IEnumerator AirSwingWithoutHoverAllowsHorizontalMovementAndGravityAcrossAllPhases()
        {
            RebuildPlayer(false, true);
            Set(combatSettings, "airHoverAttacks", 0);
            Set(combatSettings, "windup", .18f); Set(combatSettings, "activeDuration", .18f);
            PlacePlayer(new Vector2(0f, 85f));
            player.Motor.Relocate(player.Motor.Position, new Vector2(6f, 0f));
            input.Command = new PlayerCommand { Move = Vector2.right, AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            float startX = player.Motor.Position.x;
            var phases = new HashSet<PlayerAttackPhase>();
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline)
            {
                phases.Add(Combat.Phase);
                Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Air));
                Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
                Assert.That(player.Motor.Velocity.y, Is.LessThan(0f));
                Assert.That(Combat.BlocksMovement(false), Is.False);
                yield return null;
            }
            CollectionAssert.AreEquivalent(new[] { PlayerAttackPhase.Windup, PlayerAttackPhase.Active, PlayerAttackPhase.Recovery }, phases);
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            input.Command = new PlayerCommand { Move = Vector2.left };
            yield return null;
            // Recovery can already have applied one rightward step; allow normal air braking/reversal.
            for (int i = 0; i < 8; i++) yield return Step;
            Assert.That(player.Motor.Velocity.x, Is.LessThan(0f));
        }

        // With the air hover off (on by default since 2026-11-30, which holds her still instead).
        [UnityTest] public IEnumerator AirSwingWithoutHoverJumpReleaseCutsRiseAndHitOrDisableClearsAttack()
        {
            Set(combatSettings, "airHoverAttacks", 0);
            PlacePlayer(new Vector2(0f, 80f));
            player.Motor.Relocate(player.Motor.Position, new Vector2(6f, 0f));
            // A real jump: letting go slows only a jump's rise, and keeps its speed (2026-12-02 jump spec).
            player.Motor.Jump();
            input.Command = new PlayerCommand { Move = Vector2.right, JumpHeld = true, AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            input.Command = new PlayerCommand { Move = Vector2.right, JumpReleased = true };
            yield return null; yield return Step;
            float released = player.Motor.Velocity.y;
            Assert.That(released, Is.GreaterThan(6f), "still rising after letting go");
            yield return Step;
            // One step of the released rise slows by the release gravity (261 × 0.02 ≈ 5.2); held it would be about 1.35.
            Assert.That(released - player.Motor.Velocity.y, Is.GreaterThan(4f));
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
            // The hit reaction shows at once (real time); no physics step runs until the hit's freeze ends.
            Health.ApplyDamage(1); yield return null;
            Assert.That(Combat.IsAttacking, Is.False);
            Assert.That(player.ReactionPresentation.Kind, Is.EqualTo(PlayerReaction.Hit));
            yield return Step;
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
            while (!Combat.CanAttack(Time.timeAsDouble) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble, false), Is.True);
            player.enabled = false;
            Assert.That(Combat.IsAttacking, Is.False);
            Assert.That(Combat.Strike, Is.Zero);
            player.enabled = true;
            Assert.That(Combat.BlocksMovement(false), Is.False);
        }

        // A swing that lands (with the air hover off, or past its swings) keeps movement and allows a jump.
        [UnityTest] public IEnumerator AirSwingWithoutHoverLandingKeepsMovementAndAllowsJump()
        {
            Set(combatSettings, "airHoverAttacks", 0);
            Set(combatSettings, "activeDuration", .4f);
            PlacePlayer(new Vector2(-10f, 62f));
            player.Motor.Relocate(player.Motor.Position, new Vector2(6f, -6f));
            input.Command = new PlayerCommand { Move = Vector2.right, AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            while (!player.Motor.IsGrounded && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.IsAttacking, Is.True);
            Assert.That(Combat.BlocksMovement(true), Is.False);
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
            input.Command.JumpPressed = input.Command.JumpHeld = true;
            yield return null; yield return Step; yield return null;
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0f));
        }

        [UnityTest] public IEnumerator SideAndBelowGlitchesFollowUpWithAirSwingAndLiftNotSlam()
        {
            enemy.GetComponent<Rigidbody2D>().gravityScale = 0f;
            enemy.GetComponent<Rigidbody2D>().position = new Vector2(0f, 64f);
            yield return Step; yield return null;
            var directions = new[] { Vector3.left, Vector3.right, Vector3.down };
            var kinds = new[] { PlayerAttack.Air, PlayerAttack.Air, PlayerAttack.Lift };
            for (int i = 0; i < directions.Length; i++)
            {
                RebuildPlayer(true, true);
                input.Command = new PlayerCommand { GlitchPressed = true, AttackPressed = true,
                    AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + directions[i] * 0.35f) };
                yield return null; yield return Step; yield return null;
                Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
                Assert.That(Combat.Attack, Is.EqualTo(kinds[i]), directions[i].ToString());
                Assert.That(Combat.IsPreparingSlam, Is.False);
            }
        }

        [UnityTest] public IEnumerator TopGlitchLeavesNoSlamStateForALaterJumpBesideTheTarget()
        {
            input.Command = new PlayerCommand { GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.up * 0.35f) };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!player.Motor.IsGrounded && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.Motor.IsGrounded, Is.True);
            // Only the position when the attack starts matters, so a jump beside the target swings.
            PlacePlayer(new Vector2(enemy.transform.position.x - 1.8f, 61.32f));
            yield return Step;
            input.Command = new PlayerCommand { JumpPressed = true, JumpHeld = true };
            yield return null; yield return Step; yield return null;
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0));
            input.Command = new PlayerCommand { AttackPressed = true, JumpHeld = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Air));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SlamHitsTheColumnBelowOnceAndOnlyAFinisherAddsTheLandingShockwave(bool finisher)
        {
            if (finisher) FinishEveryAttack();
            var beside = CreateEnemy(1.4f);
            enemy.gameObject.AddComponent<BoxCollider2D>(); Physics2D.SyncTransforms();
            PlacePlayer(new Vector2(0f, 62.6f));
            Combat.TryAttack(enemy, 1, false, 0, false);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            Combat.Tick(0.49);
            Assert.That(enemy.DamageVersion, Is.Zero, "Hover has no attack hitbox.");
            Combat.Tick(0.5);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(Movement.Velocity.y, Is.EqualTo(-combatSettings.SlamKnockdownSpeed));
            Assert.That(beside.CurrentHealth, Is.EqualTo(200), "The descending hitbox covers only the column below.");
            Combat.Tick(0.52);
            Combat.LandSlam(new Vector2(0f, 60.5f), 0.54);
            Assert.That(enemy.DamageVersion, Is.EqualTo(1), "Descent and landing hits share one attack's hit history.");
            Assert.That(Combat.GetShockwave(0.55).Visible, Is.EqualTo(finisher));
            Assert.That(beside.CurrentHealth, Is.EqualTo(finisher ? 190 : 200), "Only a finishing slam's landing reaches beside it.");
            Assert.That(beside.GetComponent<GroundMovement2D>().IsForcedMoving, Is.False, "The shockwave retains its damage-only reaction.");
        }

        [Test] public void SlamHitChecksTerrainAndTargetDamagePermission()
        {
            PlacePlayer(new Vector2(0f, 62.6f));
            Combat.TryAttack(enemy, 1, false, 0, false);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            var shelf = Block(new Vector2(0f, 61.6f), new Vector2(2f, 0.06f));
            Combat.Tick(0.5);
            Assert.That(enemy.DamageVersion, Is.Zero);
            Object.DestroyImmediate(shelf); enemy.SetDamageEnabled(false);
            Combat.Tick(0.52); Assert.That(enemy.DamageVersion, Is.Zero);
            enemy.SetDamageEnabled(true); Combat.Tick(0.54);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(Movement.Velocity.y, Is.EqualTo(-combatSettings.SlamKnockdownSpeed));
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void SlamDamageWorksWithoutKnockdownReaction(bool reactionsEnabled, bool allowForcedMovement)
        {
            Set(combatSettings, "enableHitReactions", reactionsEnabled);
            Set(enemyDefinition, "allowForcedMovement", allowForcedMovement);
            RebuildPlayer(false, true); PlacePlayer(new Vector2(0f, 62.6f));
            Combat.TryAttack(enemy, 1, false, 0, false); Combat.Tick(0.5);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(Movement.IsForcedMoving, Is.False);
        }

        [UnityTest] public IEnumerator SlamKnocksAirborneEnemyBelowDownToFloorBeforePlayerLanding()
        {
            var enemyBody = FloatingTarget(new Vector2(0f, 63.6f), enemy).GetComponent<Rigidbody2D>();
            PlacePlayer(new Vector2(0f, 65.4f));
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (enemy.DamageVersion == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.IsDescending, Is.True);
            Assert.That(player.Shockwave.Visible, Is.False);
            Assert.That(enemyBody.linearVelocity.y, Is.LessThan(-30f));
            yield return null;
            Assert.That(player.transform.Find("Visual/Attack area").GetComponent<SpriteRenderer>().enabled, Is.True);
            while ((Combat.IsDescending || !player.Motor.IsGrounded) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.Shockwave.Visible, Is.False, "A basic slam lands without a shockwave.");
            Assert.That(enemy.GetComponent<Collider2D>().bounds.min.y, Is.EqualTo(60.5f).Within(0.04f));
            Assert.That(enemy.DamageVersion, Is.EqualTo(1));
        }

        [Test] public void SlamHoverUsesItsOwnDurationAndSupportsImmediateDescent()
        {
            Assert.That(combatSettings.SlamHoverDuration, Is.EqualTo(0.5f));
            PlacePlayer(new Vector2(0f, 62.6f));
            Combat.TryAttack(null, 1, false, 0, false);
            Combat.Tick(0.499);
            Assert.That(Combat.IsPreparingSlam, Is.True);
            Combat.Tick(0.5);
            Assert.That(Combat.IsDescending, Is.True);
            Combat.Reset();
            Combat.TryAttack(null, 1, false, 1);
            Combat.Tick(1.13);
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Active), "Ground attacks retain their 0.12-second windup.");
            Combat.Reset(); Set(combatSettings, "slamHoverDuration", 0f);
            Combat.TryAttack(null, 1, false, 2, false); Combat.Tick(2);
            Assert.That(Combat.IsDescending, Is.True);
        }

        [UnityTest] public IEnumerator AirAttackHoversAtItsStartPositionThenDescendsAndHits()
        {
            FloatingTarget(new Vector2(0f, 64.5f), enemy);
            player.Motor.Relocate(new Vector2(0f, 66f), new Vector2(3f, 8f));
            input.Command = new PlayerCommand { AttackPressed = true, Move = Vector2.right, JumpHeld = true };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!Combat.IsPreparingSlam && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.IsPreparingSlam, Is.True);
            Vector2 hoverPoint = player.Motor.Position;
            double observedStart = Time.timeAsDouble;
            while (Time.timeAsDouble - observedStart < 0.35 && Time.realtimeSinceStartup < deadline)
            {
                input.Command = new PlayerCommand { Move = Vector2.right, JumpPressed = true, JumpHeld = true, AttackPressed = true };
                yield return Step;
                Assert.That(Combat.IsPreparingSlam, Is.True);
                Assert.That(Vector2.Distance(player.Motor.Position, hoverPoint), Is.LessThan(0.001f));
                Assert.That(player.Motor.Velocity, Is.EqualTo(Vector2.zero));
                Assert.That(Health.CanReceiveDamage, Is.True);
                Assert.That(Combat.CanReposition(Time.timeAsDouble), Is.False);
                Assert.That(enemy.DamageVersion, Is.Zero);
            }
            while (!Combat.IsDescending && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.IsDescending, Is.True);
            Assert.That(Time.timeAsDouble - observedStart, Is.InRange(0.45, 0.58));
            Assert.That(player.Motor.Velocity.y, Is.EqualTo(-combatSettings.SlamSpeed).Within(0.01f));
            input.Command = default;
            while ((Combat.IsDescending || !player.Motor.IsGrounded) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.Shockwave.Visible, Is.False, "A basic slam lands without a shockwave.");
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
        }

        [UnityTest] public IEnumerator HoverCancellationByHitDisableOrDeathLeavesNoFrozenState()
        {
            FloatingTarget(new Vector2(0f, 66.4f), enemy);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Combat.Reset(); player.enabled = true; PlacePlayer(new Vector2(0f, 68f));
                input.Command = new PlayerCommand { AttackPressed = true };
                float deadline = Time.realtimeSinceStartup + 2f;
                while (!Combat.IsPreparingSlam && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(Combat.IsPreparingSlam, Is.True);
                if (attempt == 0) { Health.ApplyDamage(1); yield return Step; yield return null; }
                else if (attempt == 1) player.enabled = false;
                else { Health.ApplyDamage(Health.CurrentHealth); yield return Step; yield return null; }
                Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
                Assert.That(Combat.Strike, Is.Zero);
                Assert.That(player.Motor.IsHeld, Is.False);
                Assert.That(player.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
                Assert.That(player.Shockwave.Visible, Is.False);
                Assert.That(enemy.DamageVersion, Is.Zero);
                if (attempt == 0)
                {
                    yield return Step; yield return Step;
                    Assert.That(player.Motor.Velocity.y, Is.LessThan(0f), "Normal gravity resumes after interruption.");
                }
            }
        }

        [UnityTest] public IEnumerator UnitsOverlapWithoutPhysicalContactsAndStillStandOnTerrain()
        {
            Assert.That(Physics2D.GetIgnoreLayerCollision(2, 2), Is.True);
            Assert.That(Physics2D.GetIgnoreLayerCollision(2, 0), Is.False);
            var other = CreateEnemy(0f);
            PlacePlayer(new Vector2(0f, 61.32f));
            for (int i = 0; i < 8; i++) yield return Step;
            var playerBody = player.GetComponent<Collider2D>();
            var enemyBody = enemy.GetComponent<Collider2D>();
            Assert.That(playerBody.Distance(enemyBody).isOverlapped, Is.True);
            Assert.That(playerBody.IsTouching(enemyBody), Is.False);
            Assert.That(enemyBody.IsTouching(other.GetComponent<Collider2D>()), Is.False);
            Assert.That(player.Motor.Position.x, Is.EqualTo(0f).Within(0.01f));
            Assert.That(playerBody.bounds.min.y, Is.EqualTo(60.5f).Within(0.04f));
            Assert.That(enemyBody.bounds.min.y, Is.EqualTo(60.5f).Within(0.04f));
        }

        [UnityTest] public IEnumerator FinishingSlamDivesThenShockwaveHitsBothSidesOnce()
        {
            Set(combatSettings, "shockwaveDuration", 0.6f);
            Set(combatSettings, "enableHitReactions", false); FinishEveryAttack();
            var left = CreateEnemy(-1.4f); var right = CreateEnemy(1.4f); var outside = CreateEnemy(4.5f);
            var anchor = FloatingTarget(new Vector2(0f, 64.5f));
            enemy.gameObject.AddComponent<BoxCollider2D>();
            PlacePlayer(new Vector2(0f, 66.2f));
            input.Command = new PlayerCommand { AttackPressed = true, Move = Vector2.right, JumpHeld = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            float deadline = Time.realtimeSinceStartup + 2f;
            bool descended = false;
            while (!player.Shockwave.Visible && Time.realtimeSinceStartup < deadline)
            {
                if (Combat.IsPreparingSlam) Assert.That(enemy.DamageVersion, Is.Zero, "Hover has no contact damage.");
                if (Combat.IsDescending)
                {
                    descended = true;
                    Assert.That(player.Motor.Velocity.x, Is.Zero.Within(0.01f));
                    Assert.That(player.Motor.Velocity.y, Is.EqualTo(-combatSettings.SlamSpeed).Within(0.1f));
                    Assert.That(Combat.CanReposition(Time.timeAsDouble), Is.False);
                }
                yield return null;
            }
            Assert.That(descended, Is.True); Assert.That(player.Shockwave.Visible, Is.True);
            Assert.That(Vector2.Distance(outside.GetComponent<Collider2D>().ClosestPoint(player.Shockwave.Center),
                player.Shockwave.Center), Is.GreaterThan(combatSettings.ShockwaveRadius));
            Assert.That(anchor.CurrentHealth, Is.EqualTo(190), "The target below is hit on the way down.");
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(left.CurrentHealth, Is.EqualTo(190)); Assert.That(right.CurrentHealth, Is.EqualTo(190));
            Assert.That(outside.CurrentHealth, Is.EqualTo(200));
            input.Command = default;
            while (player.Shockwave.Progress < 0.45f && Time.realtimeSinceStartup < deadline) yield return null;
            float previousTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                yield return null;
                Assert.That(player.transform.Find("Visual/Shockwave 0"), Is.Null, "The gameplay shockwave does not create the old debug semicircle.");
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) yield return Capture("Shockwave");
            }
            finally { Time.timeScale = previousTimeScale; }
            for (int i = 0; i < 24; i++) yield return Step;
            Assert.That(enemy.DamageVersion, Is.EqualTo(1), "Multiple colliders and the visual duration must not repeat damage.");
            Assert.That(player.Shockwave.Visible, Is.False);
        }

        [UnityTest] public IEnumerator SlamStopsAtNearestThinPlatformWithoutHittingThroughItsFloor()
        {
            Set(combatSettings, "slamSpeed", 100f);
            Block(new Vector2(0f, 63f), new Vector2(6f, 0.06f));
            var elevated = CreateEnemy(1.1f);
            elevated.GetComponent<Rigidbody2D>().position = new Vector2(1.1f, 63.55f);
            PlacePlayer(new Vector2(1.1f, 65.4f)); Physics2D.SyncTransforms();
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 2f;
            // A fast slam can start and land within one frame; wait for the hover to end, then for the landing.
            while ((!Combat.IsAttacking || Combat.IsPreparingSlam) && Time.realtimeSinceStartup < deadline) yield return null;
            while ((Combat.IsDescending || !player.Motor.IsGrounded) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.GetComponent<Collider2D>().bounds.min.y, Is.EqualTo(63.03f).Within(0.04f));
            Assert.That(elevated.CurrentHealth, Is.EqualTo(190));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(200));
        }

        [UnityTest] public IEnumerator ShockwaveDoesNotDamageThroughWalls()
        {
            FinishEveryAttack();
            enemy.GetComponent<Rigidbody2D>().position = new Vector2(1.3f, 61.01f);
            Block(new Vector2(0.7f, 61.5f), new Vector2(0.1f, 2f));
            FloatingTarget(new Vector2(0f, 63.3f));
            PlacePlayer(new Vector2(0f, 65f));
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!player.Shockwave.Visible && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.Shockwave.Visible, Is.True);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(200));
        }

        [Test] public void PresentationReportsCombatTimingWithoutAdvancingOrConsumingAnAttack()
        {
            Assert.That(Combat.TryAttack(null, -1f, false, 10, false), Is.True);
            var first = Combat.GetPresentation(10.06);
            Assert.That(first.Kind, Is.EqualTo(PlayerAttack.Air));
            Assert.That(first.Airborne, Is.True); Assert.That(first.Strike, Is.EqualTo(1));
            Assert.That(first.PhaseProgress, Is.EqualTo(.5f).Within(.001f));
            Combat.GetPresentation(100);
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Windup), "Reading visual facts cannot advance combat.");
            Combat.Tick(10.13);
            Assert.That(Combat.GetPresentation(10.16).PhaseProgress, Is.EqualTo(.5f).Within(.001f));
            Combat.Tick(10.2); Combat.Tick(10.39);
            Assert.That(Combat.TryAttack(null, 1f, false, 10.39), Is.True);
            var second = Combat.GetPresentation(10.39);
            Assert.That(second.Version, Is.EqualTo(first.Version + 1));
            Assert.That(second.Strike, Is.EqualTo(2), "Every executed swing advances the combo, even a miss.");
            Assert.That(second.Airborne, Is.False);
            Combat.Interrupt(10.22);
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
        }

        [Test] public void AirAttackKindFollowsRelativePositionAndIgnoresAnAirborneEmergenceRequest()
        {
            var positions = new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
            var kinds = new[] { PlayerAttack.Air, PlayerAttack.Air, PlayerAttack.Slam, PlayerAttack.Lift };
            for (int i = 0; i < positions.Length; i++)
            {
                Combat.Reset();
                PlacePlayer((Vector2)enemy.transform.position + positions[i] * 1.5f);
                Assert.That(Combat.TryAttack(enemy, 1, false, 0, false), Is.True);
                Assert.That(Combat.Attack, Is.EqualTo(kinds[i]), positions[i].ToString());
            }
            Combat.Reset(); PlacePlayer(new Vector2(0f, 75f));
            Combat.TryAttack(null, 1, true, 0, false);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Air));
        }

        [UnityTest] public IEnumerator DamageAndDisableCancelDescentWithoutLeavingMotionOrDamage()
        {
            var anchor = FloatingTarget(new Vector2(0f, 67.6f));
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Combat.Reset(); PlacePlayer(new Vector2(0f, 70f)); FloatingTarget(new Vector2(0f, 67.6f), anchor);
                input.Command = new PlayerCommand { AttackPressed = true };
                float deadline = Time.realtimeSinceStartup + 2f;
                while (!Combat.IsDescending && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(Combat.IsDescending, Is.True);
                if (attempt == 0)
                {
                    Health.ApplyDamage(1); yield return Step; yield return null;
                    Assert.That(Combat.CanAttack(Time.timeAsDouble), Is.False);
                }
                else player.enabled = false;
                Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
                Assert.That(Combat.Strike, Is.Zero);
                Assert.That(player.Shockwave.Visible, Is.False);
                Assert.That(player.Motor.Velocity.y, Is.GreaterThan(-combatSettings.SlamSpeed * 0.5f));
                Assert.That(Health.DamageEnabled, Is.True);
                Assert.That(Health.CanReceiveDamage, Is.EqualTo(attempt == 0));
                Assert.That(player.Motor.IsHeld, Is.False);
                Assert.That(enemy.DamageVersion, Is.Zero);
            }
        }

        [UnityTest] public IEnumerator MissingFloorTimesOutAndRestoresNormalMovementWithoutShockwave()
        {
            Set(combatSettings, "slamTimeout", 0.15f);
            FloatingTarget(new Vector2(30f, 64.5f));
            PlacePlayer(new Vector2(30f, 66f));
            input.Command = new PlayerCommand { AttackPressed = true, Move = Vector2.right };
            yield return null; yield return Step; yield return null;
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            Assert.That(player.Shockwave.Visible, Is.False);
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
            Assert.That(Combat.CanReposition(Time.timeAsDouble), Is.True);
        }

        [TestCase(GlitchDirection.Left)]
        [TestCase(GlitchDirection.Right)]
        [TestCase(GlitchDirection.Up)]
        [TestCase(GlitchDirection.Down)]
        public void PreviewMatchesExecutionWithoutChangingGameplayState(GlitchDirection direction)
        {
            Set(glitchSettings, "cooldown", 2f);
            Vector2 original = player.Motor.Position;
            player.GetComponent<Rigidbody2D>().linearVelocity = new Vector2(2f, 3f);
            var preview = Glitch.Preview(Request(direction), 0);
            Assert.That(preview.Visible && preview.CanExecute, Is.True);
            Assert.That(player.Motor.Position, Is.EqualTo(original));
            Assert.That(player.Motor.Velocity, Is.EqualTo(new Vector2(2f, 3f)));
            Assert.That(Glitch.SuccessVersion, Is.Zero);
            Assert.That(Glitch.IsUnderground, Is.False);
            Assert.That(Health.CanReceiveDamage, Is.True);
            Assert.That(Glitch.CooldownRemaining(0), Is.Zero);
            Assert.That(Glitch.TryExecute(Request(direction), 0), Is.True);
            Assert.That(preview.IsUnderground, Is.EqualTo(Glitch.IsUnderground));
            Assert.That(Vector2.Distance(preview.Destination,
                Glitch.IsUnderground ? Glitch.UndergroundPosition : player.Motor.Position), Is.LessThan(0.001f));
        }

        private void Aim(Vector2 direction)
        {
            input.Command = new PlayerCommand { HasAim = true, AimScreenPosition =
                camera.WorldToScreenPoint((Vector2)enemy.transform.position + direction * 0.35f) };
        }

        [UnityTest] public IEnumerator PreviewFollowsFourDirectionsShowsBlockedAndUndergroundDestinations()
        {
            var fill = player.transform.Find("Visual/Glitch preview").GetComponent<SpriteRenderer>();
            Vector2 original = player.Motor.Position;
            foreach (Vector2 direction in new[] { Vector2.left, Vector2.up, Vector2.down, Vector2.right })
            {
                Aim(direction); yield return null; yield return null;
                var preview = player.GlitchPreview;
                Assert.That(preview.Visible && preview.CanExecute, Is.True);
                Assert.That(fill.enabled, Is.True);
                Assert.That(fill.sprite.name, Does.StartWith("glitch-marker-ready-"));
                Assert.That(fill.bounds.size.x, Is.EqualTo(32f / 18f).Within(.01f), "Drawn at the player art's pixel size.");
                Assert.That(player.transform.Find("Visual/Glitch preview ring").GetComponent<SpriteRenderer>().enabled, Is.False,
                    "The authored marker replaces the plain ring.");
                Assert.That(preview.IsUnderground, Is.EqualTo(direction == Vector2.down));
                Assert.That(Vector2.Distance(fill.transform.position, (Vector2)preview.Bounds.center +
                    (preview.IsUnderground ? Vector2.up * 0.04f : Vector2.zero)), Is.LessThan(0.01f));
            }
            Assert.That(Vector2.Distance(original, player.Motor.Position), Is.LessThan(0.05f));
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return Capture("PreviewRight", (Vector2)enemy.transform.position + Vector2.right * 0.35f);
            var wall = Block(new Vector2(1.1f, 61.5f), new Vector2(0.4f, 2f));
            Aim(Vector2.right); yield return null; yield return null;
            Assert.That(player.GlitchPreview.Visible, Is.True);
            Assert.That(player.GlitchPreview.CanExecute, Is.False);
            Assert.That(fill.sprite.name, Does.StartWith("glitch-marker-blocked-"));
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return Capture("PreviewBlocked", (Vector2)enemy.transform.position + Vector2.right * 0.35f);
            Object.DestroyImmediate(wall); Aim(Vector2.down); yield return null; yield return null;
            Assert.That(player.GlitchPreview.IsUnderground && player.GlitchPreview.CanExecute, Is.True);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return Capture("PreviewUnderground", (Vector2)enemy.transform.position + Vector2.down * 0.35f);
            EnterUnderground(Time.timeAsDouble); yield return null; yield return null;
            Assert.That(fill.enabled, Is.False);
        }

        [UnityTest] public IEnumerator PreviewReflectsCombatCooldownAndClearsWithAimTargetAndDisable()
        {
            var fill = player.transform.Find("Visual/Glitch preview").GetComponent<SpriteRenderer>();
            Aim(Vector2.right); yield return null; yield return null;
            Assert.That(player.GlitchPreview.CanExecute, Is.True);
            Set(combatSettings, "windup", 1f);
            Combat.TryAttack(enemy, 1, false, Time.timeAsDouble);
            yield return null; yield return null;
            Assert.That(player.GlitchPreview.CanExecute, Is.False);
            Combat.Reset();
            Set(glitchSettings, "cooldown", 1f);
            Glitch.TryExecute(Request(GlitchDirection.Left), Time.timeAsDouble);
            yield return null; yield return null;
            Assert.That(player.GlitchPreview.Visible && !player.GlitchPreview.CanExecute, Is.True);
            Set(glitchSettings, "cooldown", 0f);
            input.Command = default; yield return null; yield return null;
            Assert.That(fill.enabled, Is.False);
            Aim(Vector2.right); yield return null; yield return null;
            Assert.That(fill.enabled, Is.True);
            Vector2 atEnemy = player.GlitchPreview.Bounds.center;
            enemy.gameObject.SetActive(false); yield return null; yield return null;
            // The gone enemy's arrival is cleared; the floor near the cursor may now be the (terrain) target instead.
            Assert.That(!player.GlitchPreview.Visible || Vector2.Distance(player.GlitchPreview.Bounds.center, atEnemy) > .2f, Is.True);
            enemy.gameObject.SetActive(true); yield return null; yield return null;
            player.enabled = false;
            Assert.That(player.GlitchPreview.Visible, Is.False);
            Assert.That(fill.enabled, Is.False);
        }

        [Test] public void DirectAimWinsAssistCanBeDisabledAndUnavailableTargetsAreIgnored()
        {
            var other = CreateEnemy(1.4f); Physics2D.SyncTransforms();
            Vector2 cursor = (Vector2)enemy.transform.position + new Vector2(0.45f, 0f);
            Assert.That(Glitch.Select(cursor).Target, Is.SameAs(enemy));
            Set(glitchSettings, "aimAssistRadius", 0f);
            Assert.That(Glitch.Select(cursor).Target, Is.SameAs(enemy));
            Assert.That(Glitch.Select((Vector2)enemy.transform.position + Vector2.up * 1f).Target, Is.Null);
            enemy.gameObject.SetActive(false);
            Assert.That(Glitch.Select(cursor).Target, Is.Null);
            Assert.That(other.IsAlive, Is.True);
        }

        [TestCase(GlitchDirection.Left)]
        [TestCase(GlitchDirection.Right)]
        [TestCase(GlitchDirection.Up)]
        public void OrdinaryPlacementFitsCapsuleAndClearsVelocity(GlitchDirection direction)
        {
            player.GetComponent<Rigidbody2D>().linearVelocity = new Vector2(3f, 5f);
            Assert.That(Glitch.TryExecute(Request(direction), 0), Is.True);
            Assert.That(Glitch.IsUnderground, Is.False);
            Assert.That(player.Motor.Velocity, Is.EqualTo(Vector2.zero));
            Physics2D.SyncTransforms();
            Assert.That(player.GetComponent<Collider2D>().Distance(enemy.GetComponent<Collider2D>()).isOverlapped, Is.False);
            Assert.That(player.GetComponent<Collider2D>().bounds.min.y, Is.GreaterThanOrEqualTo(60.5f));
        }

        [Test] public void AirborneBelowPlacementDoesNotEnterUnderground()
        {
            enemy.GetComponent<Rigidbody2D>().position = new Vector2(0f, 64f); Physics2D.SyncTransforms();
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Down), 0), Is.True);
            Assert.That(Glitch.IsUnderground, Is.False);
        }

        [Test] public void TerrainBetweenDoesNotBlockButClosedGateDoes()
        {
            Block(new Vector2(-1.5f, 62f), new Vector2(0.2f, 4f));
            Assert.That(Glitch.Select(enemy.transform.position).Target, Is.SameAs(enemy));
            Assert.That(Glitch.Preview(Request(GlitchDirection.Right), 0).CanExecute, Is.True);
            var gate = Gate(new Vector2(-2.2f, 62f), new Vector2(0.2f, 4f));
            var preview = Glitch.Preview(Request(GlitchDirection.Right), 0);
            Assert.That(preview.Visible, Is.True);
            Assert.That(preview.Reason, Is.EqualTo(GlitchBlockReason.GateClosed));
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0), Is.False);
            gate.SetLocked(false); Physics2D.SyncTransforms();
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0), Is.True);
            Assert.That(player.Motor.Position.x, Is.GreaterThan(enemy.transform.position.x));
        }

        [Test] public void TargetOutsideTheViewIsExplainedAndRejected()
        {
            camera.transform.position = new Vector3(40f, 61f, -10f);
            var preview = Glitch.Preview(Request(GlitchDirection.Right), 0);
            Assert.That(preview.Visible, Is.True);
            Assert.That(preview.Reason, Is.EqualTo(GlitchBlockReason.OffScreen));
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0), Is.False);
            camera.transform.position = new Vector3(0f, 61f, -10f);
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0), Is.True);
        }

        [Test] public void UnusableTargetsUnderTheCursorExplainWhileUsableOnesWin()
        {
            // The positions below put the far target just past an 8-unit reach.
            Set(glitchSettings, "maxDistance", 8f);
            PlacePlayer(new Vector2(-7.5f, 61.32f));
            var far = CreateEnemy(1f); Physics2D.SyncTransforms();
            Vector2 cursor = (Vector2)far.transform.position + new Vector2(0.1f, 0f);
            Assert.That(Glitch.Select(cursor).Target, Is.SameAs(enemy), "A usable target in the assist radius wins.");
            var request = new GlitchRequest { Target = far, Direction = GlitchDirection.Right };
            var preview = Glitch.Preview(request, 0);
            Assert.That(preview.Visible, Is.True);
            Assert.That(preview.CanExecute, Is.False);
            Assert.That(preview.Reason, Is.EqualTo(GlitchBlockReason.OutOfRange));
            Assert.That(Glitch.TryExecute(request, 0), Is.False);
            enemy.gameObject.SetActive(false);
            Assert.That(Glitch.Select(cursor).Target, Is.SameAs(far), "With no usable target, the unusable one is explained.");
        }

        [Test] public void OccupiedArrivalCancelsButNoncollidingUnitDoesNotBlockDestination()
        {
            Set(glitchSettings, "cooldown", 1f);
            Vector2 original = player.Motor.Position;
            var wall = Block(new Vector2(0.975f, 61.3f), new Vector2(0.5f, 1.5f));
            Assert.That(Glitch.Preview(Request(GlitchDirection.Right), 0).Reason, Is.EqualTo(GlitchBlockReason.NoSpace));
            player.GetComponent<Rigidbody2D>().linearVelocity = new Vector2(2f, 3f);
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0), Is.False);
            Assert.That(player.Motor.Position, Is.EqualTo(original));
            Assert.That(player.Motor.Velocity, Is.EqualTo(new Vector2(2f, 3f)));
            Assert.That(Glitch.CooldownRemaining(0), Is.Zero);
            Object.DestroyImmediate(wall);
            var blocker = CreateEnemy(1f); Physics2D.SyncTransforms();
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0), Is.True);
            Assert.That(player.GetComponent<Collider2D>().Distance(blocker.GetComponent<Collider2D>()).isOverlapped, Is.True);
        }

        [Test] public void CeilingAndDisappearingTargetCancel()
        {
            Block(new Vector2(0f, 62.3f), new Vector2(2f, 0.2f));
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Up), 0), Is.False);
            var request = Request(GlitchDirection.Left);
            enemy.gameObject.SetActive(false);
            Assert.That(Glitch.TryExecute(request, 0), Is.False);
        }

        [Test] public void UndergroundPreservesRootBlocksDamageAndEnemyTargetingThenRestores()
        {
            PlacePlayer(new Vector2(-1.1f, 61.32f));
            var enemyCombat = enemy.GetComponent<UnitCombat2D>();
            enemyCombat.RefreshTarget(UnitKind.Player, 6f, 8f);
            Assert.That(enemyCombat.Target, Is.SameAs(Health));
            Vector2 original = player.Motor.Position;
            EnterUnderground();
            Assert.That(player.Motor.Position, Is.EqualTo(original));
            Assert.That(player.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Kinematic));
            Assert.That(Health.ApplyDamage(20), Is.Zero);
            enemyCombat.RefreshTarget(UnitKind.Player, 6f, 8f);
            Assert.That(enemyCombat.Target, Is.Null);
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Up), 0.5), Is.False);
            Glitch.Tick(2.01);
            AssertRestored();
            Assert.That(player.Motor.Position, Is.EqualTo(original));
            Assert.That(Health.ApplyDamage(1), Is.EqualTo(1));
        }

        private void AssertRestored()
        {
            Assert.That(Glitch.IsUnderground, Is.False);
            Assert.That(Health.DamageEnabled, Is.True);
            Assert.That(player.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
        }

        [UnityTest] public IEnumerator UndergroundInputMovesMarkerThenEmergesAtAdjustedColumn()
        {
            EnterUnderground(Time.timeAsDouble);
            Vector2 parked = player.Motor.Position;
            float startX = Glitch.GroundMarkerPosition.x;
            input.Command = new PlayerCommand { Move = Vector2.left };
            for (int i = 0; i < 8; i++) { yield return null; yield return Step; }
            float leftX = Glitch.GroundMarkerPosition.x;
            Assert.That(leftX, Is.LessThan(startX - .2f));
            input.Command = new PlayerCommand { Move = Vector2.right };
            for (int i = 0; i < 12; i++) { yield return null; yield return Step; }
            Assert.That(Glitch.GroundMarkerPosition.x, Is.GreaterThan(leftX + .3f));
            Assert.That(player.Motor.Position, Is.EqualTo(parked));
            Assert.That(player.Motor.Velocity, Is.EqualTo(Vector2.zero));
            Assert.That(Health.CanReceiveDamage, Is.False);
            Assert.That(player.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Kinematic));
            input.Command = default; yield return null; yield return Step;
            float chosenX = Glitch.GroundMarkerPosition.x;
            for (int i = 0; i < 3; i++) { yield return null; yield return Step; }
            Assert.That(Glitch.GroundMarkerPosition.x, Is.EqualTo(chosenX));
            var marker = player.transform.Find("Visual/Underground marker");
            Assert.That(marker.position.x, Is.EqualTo(chosenX).Within(.001f));
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 1f;
            while (Glitch.IsUnderground && Time.realtimeSinceStartup < deadline) yield return null;
            AssertRestored();
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
            Assert.That(player.GetComponent<Collider2D>().bounds.center.x, Is.EqualTo(chosenX).Within(.001f));
            while (player.Motor.Velocity.y <= 0f && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0f));
            Assert.That(player.Motor.Velocity.x, Is.Zero.Within(.001f));
        }

        // A missed swing, then a below-target glitch through the player's input while that swing is in Recovery.
        private IEnumerator BurrowDuringRecovery()
        {
            Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble), Is.True);
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Combat.Phase != PlayerAttackPhase.Recovery && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
            input.Command = new PlayerCommand { GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.down * .35f) };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.IsUnderground, Is.True, "Recovery allows repositioning.");
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
        }

        [UnityTest] public IEnumerator BurrowDuringRecoveryStillEmergesOnALaterPress()
        {
            yield return BurrowDuringRecovery();
            // The swing's recovery keeps running underground, so a press after it ends emerges at once.
            double until = Time.timeAsDouble + combatSettings.Recovery + .05;
            while (Time.timeAsDouble < until) yield return Step;
            Assert.That(Glitch.IsUnderground, Is.True);
            input.Command = new PlayerCommand { AttackPressed = true };
            yield return null; yield return Step; yield return null;
            AssertRestored();
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
            Assert.That(player.RepositionVersion, Is.EqualTo(2));
        }

        [UnityTest] public IEnumerator UndergroundPressDuringRecoveryWaitsAsTheFollowUpThenEmerges()
        {
            Set(combatSettings, "recovery", .6f);
            yield return BurrowDuringRecovery();
            double burrowedAt = Time.timeAsDouble;
            input.Command = new PlayerCommand { AttackPressed = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.IsUnderground, Is.True, "Repositioning never shortens the recovery.");
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
            Assert.That(Combat.HasBufferedAttack, Is.True, "The press waits as the single follow-up.");
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Glitch.IsUnderground && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Combat.IsAttacking, Is.True, "Emergence waits for Ready.");
                yield return Step;
            }
            AssertRestored();
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
            Assert.That(Time.timeAsDouble - burrowedAt, Is.LessThan(glitchSettings.UndergroundDuration),
                "The follow-up emerged before the stay timed out.");
            Assert.That(Combat.HasBufferedAttack, Is.False);
        }

        [UnityTest] public IEnumerator CancellingTheBurrowDropsTheEmergenceWaitingForRecovery()
        {
            Set(combatSettings, "recovery", .6f);
            yield return BurrowDuringRecovery();
            input.Command = new PlayerCommand { AttackPressed = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Combat.HasBufferedAttack, Is.True);
            uint swings = player.AttackPresentation.Version;
            input.Command = new PlayerCommand { JumpPressed = true };
            yield return null; yield return Step; yield return null;
            AssertRestored();
            Assert.That(Combat.HasBufferedAttack, Is.False, "Space cancel takes priority over the waiting emergence.");
            double until = Time.timeAsDouble + .7;
            while (Time.timeAsDouble < until) yield return Step;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            Assert.That(player.AttackPresentation.Version, Is.EqualTo(swings), "No swing follows at the parked position.");
            Assert.That(player.RepositionVersion, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator AttackPressedWithTheBurrowingGlitchEmergesOnTheNextStep()
        {
            input.Command = new PlayerCommand { GlitchPressed = true, AttackPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.down * .35f) };
            yield return null; yield return Step;
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
            Assert.That(Glitch.IsUnderground, Is.True, "The burrow itself happens first.");
            Assert.That(Combat.IsAttacking, Is.False);
            yield return Step;
            AssertRestored();
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
            Assert.That(player.RepositionVersion, Is.EqualTo(2));
        }

        [Test] public void UndergroundMovementUsesConfiguredSpeedAndPhysicsDeltaWithoutExtendingStay()
        {
            Set(glitchSettings, "undergroundMoveSpeed", 4f);
            Set(glitchSettings, "cooldown", 1f);
            EnterUnderground(0); Vector2 parked = player.Motor.Position;
            float startX = Glitch.GroundMarkerPosition.x;
            Glitch.MoveUnderground(1f, .25f);
            Assert.That(Glitch.GroundMarkerPosition.x, Is.EqualTo(startX + 1f).Within(.001f));
            for (int i = 0; i < 25; i++) Glitch.MoveUnderground(-1f, .01f);
            Assert.That(Glitch.GroundMarkerPosition.x, Is.EqualTo(startX).Within(.001f));
            Assert.That(Glitch.UndergroundPosition.x, Is.EqualTo(Glitch.GroundMarkerPosition.x));
            Assert.That(Glitch.CooldownRemaining(.5), Is.EqualTo(.5f).Within(.001f));
            Glitch.Tick(2.01);
            AssertRestored(); Assert.That(player.Motor.Position, Is.EqualTo(parked));
            Assert.That(Glitch.CanEmerge, Is.False);
            Glitch.MoveUnderground(1f, 1f);
            Assert.That(Glitch.GroundMarkerPosition.x, Is.EqualTo(startX).Within(.001f));
        }

        [Test] public void UndergroundMovementStopsAtFloorEdgesWithRoomForEntireBody()
        {
            EnterUnderground();
            float halfWidth = player.GetComponent<Collider2D>().bounds.extents.x;
            Glitch.MoveUnderground(-1f, 100f);
            Assert.That(Glitch.GroundMarkerPosition.x, Is.EqualTo(-20f + halfWidth).Within(.001f));
            Assert.That(Glitch.CanEmerge, Is.True);
            Glitch.MoveUnderground(1f, 100f);
            Assert.That(Glitch.GroundMarkerPosition.x, Is.EqualTo(20f - halfWidth).Within(.001f));
            Assert.That(Glitch.TryEmerge(), Is.True); AssertRestored();
            Assert.That(player.GetComponent<Collider2D>().bounds.max.x, Is.EqualTo(20f).Within(.001f));
        }

        [UnityTest] public IEnumerator UndergroundMarkerShowsBlockedColumnAndRecoversWhenMovedClear()
        {
            EnterUnderground(Time.timeAsDouble);
            Block(new Vector2(1.5f, 62f), new Vector2(.4f, .2f));
            Glitch.MoveUnderground(1f, .5f);
            Assert.That(Glitch.CanEmerge, Is.False);
            yield return null; yield return null;
            var marker = player.transform.Find("Visual/Underground marker").GetComponent<SpriteRenderer>();
            Assert.That(marker.color.r, Is.GreaterThan(marker.color.g));
            Glitch.MoveUnderground(-1f, .25f);
            Assert.That(Glitch.CanEmerge, Is.True);
            yield return null; yield return null;
            Assert.That(marker.color.g, Is.GreaterThan(marker.color.r));
            Assert.That(Glitch.TryEmerge(), Is.True); AssertRestored();
            Assert.That(player.Motor.Position.x, Is.EqualTo(.75f).Within(.001f));
        }

        [Test] public void BlockedAdjustedEmergenceFindsNearbySpaceAndDisablingClearsAvailability()
        {
            EnterUnderground(); Vector2 parked = player.Motor.Position;
            Glitch.MoveUnderground(1f, .5f);
            Block(new Vector2(1.5f, 62f), new Vector2(.4f, .2f));
            Assert.That(Glitch.TryEmerge(), Is.True, "Space is rechecked even before the marker refreshes.");
            AssertRestored(); Assert.That(player.Motor.Position.x, Is.GreaterThan(1.5f));
            Assert.That(Glitch.CanEmerge, Is.False);
            PlacePlayer(parked);
            EnterUnderground(3); Glitch.MoveUnderground(-1f, .2f);
            player.gameObject.SetActive(false);
            Assert.That(Glitch.IsUnderground || Glitch.CanEmerge, Is.False);
            Assert.That(Health.DamageEnabled, Is.True);
            Assert.That(player.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
        }

        [Test] public void UndergroundSpeedCanBeDisabledAndRejectsInvalidSettings()
        {
            Set(glitchSettings, "undergroundMoveSpeed", 0f);
            Assert.That(glitchSettings.TryValidate(), Is.True);
            EnterUnderground(); Vector2 marker = Glitch.GroundMarkerPosition;
            Glitch.MoveUnderground(1f, 1f); Assert.That(Glitch.GroundMarkerPosition, Is.EqualTo(marker));
            foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                Set(glitchSettings, "undergroundMoveSpeed", invalid);
                Assert.That(glitchSettings.TryValidate(), Is.False);
            }
        }

        [TestCase(1f)]
        [TestCase(2.6f)]
        [TestCase(4.2f)]
        public void OverlappingEnemyUsesSideAttackWithoutLaunching(float targetHeight)
        {
            enemy.GetComponent<BoxCollider2D>().size = new Vector2(1f, targetHeight);
            enemy.GetComponent<Rigidbody2D>().position = new Vector2(0f, 60.5f + targetHeight * .5f);
            PlacePlayer(new Vector2(0f, 61.32f)); Physics2D.SyncTransforms();
            Assert.That(Combat.TryAttack(enemy, 1f, false, 0), Is.True);
            Combat.Tick(.13);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Side), "A higher center inside overlapping bodies is not a target above the player.");
            Assert.That(Movement.Velocity.y, Is.LessThanOrEqualTo(.01f));
        }

        [TestCase(-1.5f)]
        [TestCase(0f)]
        [TestCase(1.5f)]
        public void EmergenceKeepsBurrowColumnWhenTargetMoves(float targetShift)
        {
            EnterUnderground();
            Vector2 marker = Glitch.GroundMarkerPosition;
            enemy.GetComponent<Rigidbody2D>().position += Vector2.right * targetShift;
            Physics2D.SyncTransforms();
            Assert.That(Glitch.TryEmerge(), Is.True);
            AssertRestored();
            var bounds = player.GetComponent<Collider2D>().bounds;
            Assert.That(bounds.center.x, Is.EqualTo(marker.x).Within(.001f));
            Assert.That(bounds.min.y, Is.EqualTo(marker.y + .02f).Within(.001f));
        }

        [Test] public void BlockedBurrowColumnFindsNearestSpaceTowardOriginalSide()
        {
            EnterUnderground();
            // A narrow ceiling blocks only the burrow column; both old side candidates are clear.
            var ceiling = Block(new Vector2(0f, 62f), new Vector2(.2f, .2f));
            Assert.That(Glitch.TryEmerge(), Is.True); AssertRestored();
            Assert.That(player.Motor.Position.x, Is.InRange(-.5f, -.1f));
            Assert.That(player.GetComponent<Collider2D>().Distance(ceiling.GetComponent<Collider2D>()).isOverlapped, Is.False);
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void EquallyNearEmergenceCandidatesPreferLastBurrowMovement(float direction)
        {
            EnterUnderground();
            Glitch.MoveUnderground(-direction, .1f); Glitch.MoveUnderground(direction, .1f);
            Block(new Vector2(0f, 62f), new Vector2(.2f, .2f));
            Assert.That(Glitch.TryEmerge(), Is.True);
            Assert.That(player.Motor.Position.x * direction, Is.InRange(.1f, .5f));
            Assert.That(Glitch.GroundMarkerPosition.x, Is.EqualTo(player.GetComponent<Collider2D>().bounds.center.x).Within(.001f));
        }

        [Test] public void NearestEmergenceWinsOverPreferredDirectionAndMultipleObstacles()
        {
            EnterUnderground();
            var center = Block(new Vector2(0f, 62f), new Vector2(.2f, .2f));
            var left = Block(new Vector2(-.5f, 62f), new Vector2(.4f, .2f));
            Assert.That(Glitch.TryEmerge(), Is.True);
            Assert.That(player.Motor.Position.x, Is.InRange(.1f, .5f), "Right is closer despite the original body being on the left.");
            var collider = player.GetComponent<Collider2D>();
            Assert.That(collider.Distance(center.GetComponent<Collider2D>()).isOverlapped, Is.False);
            Assert.That(collider.Distance(left.GetComponent<Collider2D>()).isOverlapped, Is.False);
        }

        [Test] public void NearestEmergenceAtFloorEdgeStaysOnSameFloorAndSupportsOffsetBody()
        {
            player.GetComponent<CapsuleCollider2D>().offset = new Vector2(.2f, .1f);
            Physics2D.SyncTransforms(); EnterUnderground();
            Glitch.MoveUnderground(1f, 100f);
            float desired = Glitch.GroundMarkerPosition.x;
            var ceiling = Block(new Vector2(desired, 62f), new Vector2(.8f, .2f));
            Assert.That(Glitch.TryEmerge(), Is.True);
            var collider = player.GetComponent<Collider2D>();
            Assert.That(collider.bounds.center.x, Is.InRange(desired - 1f, desired - .1f));
            Assert.That(collider.bounds.max.x, Is.LessThanOrEqualTo(20f));
            Assert.That(collider.Distance(ceiling.GetComponent<Collider2D>()).isOverlapped, Is.False);
        }

        [UnityTest] public IEnumerator BlockedMarkerAttackEmergesNearbyAndLaunchesWithoutRestartingCooldown()
        {
            Set(glitchSettings, "cooldown", 1f);
            double entered = Time.timeAsDouble;
            EnterUnderground(entered); Glitch.MoveUnderground(1f, .5f);
            Block(new Vector2(1.5f, 62f), new Vector2(.4f, .2f));
            Glitch.MoveUnderground(0f, Time.fixedDeltaTime);
            Assert.That(Glitch.CanEmerge, Is.False);
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 1f;
            while (Glitch.IsUnderground && Time.realtimeSinceStartup < deadline) yield return null;
            AssertRestored(); Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
            Assert.That(player.Motor.Position.x, Is.InRange(1.6f, 2.1f));
            Assert.That(Glitch.CooldownRemaining(entered + .5), Is.EqualTo(.5f).Within(.001f));
            while (player.Motor.Velocity.y <= 0f && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.Motor.Velocity.y, Is.GreaterThan(0f));
        }

        [Test] public void EmergenceCentersOffsetCapsuleAndHitsBothSidesOfBurrow()
        {
            player.GetComponent<CapsuleCollider2D>().offset = new Vector2(.2f, .1f);
            Physics2D.SyncTransforms();
            EnterUnderground(); Vector2 marker = Glitch.GroundMarkerPosition;
            var left = CreateEnemy(-1f); var right = CreateEnemy(1f);
            Physics2D.SyncTransforms();
            Assert.That(Glitch.TryEmerge(), Is.True);
            Physics2D.SyncTransforms();
            var bounds = player.GetComponent<Collider2D>().bounds;
            Assert.That(bounds.center.x, Is.EqualTo(marker.x).Within(.001f));
            Assert.That(bounds.min.y, Is.EqualTo(marker.y + .02f).Within(.001f));
            Assert.That(Combat.TryAttack(enemy, -1f, true, 0), Is.True);
            Assert.That(Combat.AttackBounds.center.x, Is.EqualTo(marker.x).Within(.001f));
            Combat.Tick(.13);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(left.CurrentHealth, Is.EqualTo(190)); Assert.That(right.CurrentHealth, Is.EqualTo(190));
            Assert.That(left.GetComponent<GroundMovement2D>().Velocity.y, Is.EqualTo(combatSettings.LaunchSpeed));
            Assert.That(right.GetComponent<GroundMovement2D>().Velocity.y, Is.EqualTo(combatSettings.LaunchSpeed));
        }

        [Test] public void EmergenceKeepsCooldownAndFailureReturnsToOrigin()
        {
            Set(glitchSettings, "cooldown", 1f);
            EnterUnderground();
            Assert.That(Glitch.TryEmerge(), Is.True);
            AssertRestored();
            Assert.That(Glitch.CooldownRemaining(0.5), Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(player.GetComponent<Collider2D>().bounds.center.x, Is.EqualTo(Glitch.GroundMarkerPosition.x).Within(.001f));
            PlacePlayer(new Vector2(-3f, 61.32f)); EnterUnderground(2);
            Vector2 original = player.Motor.Position;
            Block(new Vector2(0f, 62.1f), new Vector2(44f, 0.4f));
            Assert.That(Glitch.TryEmerge(), Is.False);
            AssertRestored(); Assert.That(player.Motor.Position, Is.EqualTo(original));
        }

        // A boss keeps acting on a burrowed player: it leaps off the floor and steps away. The emergence column is the marker on
        // the burrow floor, so where the target went afterwards never sends the player back to the parked body.
        [Test] public void EmergenceAtMarkerSurvivesTargetLeavingTheFloor()
        {
            EnterUnderground(); Vector2 marker = Glitch.GroundMarkerPosition;
            FloatingTarget(new Vector2(enemy.transform.position.x, 65f), enemy);
            Glitch.MoveUnderground(0f, Time.fixedDeltaTime);
            Assert.That(Glitch.CanEmerge, Is.True, "An airborne target does not turn the marker red.");
            Assert.That(Glitch.TryEmerge(), Is.True);
            AssertRestored();
            Assert.That(player.GetComponent<Collider2D>().bounds.center.x, Is.EqualTo(marker.x).Within(.001f));
        }

        [Test] public void EmergenceAtMarkerSurvivesTargetMovingOutOfGlitchRange()
        {
            EnterUnderground(); Vector2 marker = Glitch.GroundMarkerPosition; Vector2 parked = player.Motor.Position;
            var body = enemy.GetComponent<Rigidbody2D>();
            body.position = new Vector2(parked.x + glitchSettings.MaxDistance + 3f, body.position.y);
            Physics2D.SyncTransforms();
            Glitch.MoveUnderground(0f, Time.fixedDeltaTime);
            Assert.That(Glitch.CanEmerge, Is.True, "Range and view are judged when the glitch is chosen, not at emergence.");
            Assert.That(Glitch.TryEmerge(), Is.True);
            AssertRestored();
            Assert.That(player.GetComponent<Collider2D>().bounds.center.x, Is.EqualTo(marker.x).Within(.001f));
        }

        [Test] public void ClosedGateBetweenParkedBodyAndEmergenceStillReturnsToOrigin()
        {
            EnterUnderground(); Vector2 original = player.Motor.Position;
            Gate(new Vector2(-1.5f, 62f), new Vector2(.2f, 4f));
            Glitch.MoveUnderground(0f, Time.fixedDeltaTime);
            Assert.That(Glitch.CanEmerge, Is.False);
            Assert.That(Glitch.TryEmerge(), Is.False);
            AssertRestored(); Assert.That(player.Motor.Position, Is.EqualTo(original));
        }

        [UnityTest] public IEnumerator AttackPressEmergesAtMarkerWhileTheTargetIsAirborne()
        {
            input.Command = new PlayerCommand { GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.down * .35f) };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.IsUnderground, Is.True);
            float markerX = Glitch.GroundMarkerPosition.x;
            FloatingTarget(new Vector2(enemy.transform.position.x, 65f), enemy);
            yield return Step;
            input.Command = new PlayerCommand { AttackPressed = true };
            yield return null; yield return Step; yield return null;
            AssertRestored();
            Assert.That(player.RepositionVersion, Is.EqualTo(2), "The press emerges instead of returning to the parked body.");
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Emergence));
            Assert.That(player.GetComponent<Collider2D>().bounds.center.x, Is.EqualTo(markerX).Within(.001f));
        }

        [Test] public void TargetLossAndDisableRestoreUndergroundAndCooldown()
        {
            Vector3 originalVisualPosition = player.transform.Find("Visual").localPosition;
            Set(glitchSettings, "cooldown", 2f); EnterUnderground();
            enemy.gameObject.SetActive(false); Glitch.Tick(0.1); AssertRestored();
            Assert.That(Glitch.CooldownRemaining(0.1), Is.GreaterThan(0));
            enemy.gameObject.SetActive(true); EnterUnderground(3);
            player.enabled = false; AssertRestored();
            Assert.That(Glitch.CooldownRemaining(3), Is.Zero);
            player.enabled = true;
            Assert.That(player.transform.Find("Visual").localPosition, Is.EqualTo(originalVisualPosition));
        }

        [Test] public void ZeroCooldownOverridesAndClearsPreviouslyRunningTimer()
        {
            Set(glitchSettings, "cooldown", 3f);
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Up), 0), Is.True);
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Right), 0.1), Is.False);
            Set(glitchSettings, "cooldown", 0f); Glitch.Tick(0.2);
            Assert.That(Glitch.CooldownRemaining(0.2), Is.Zero);
            Set(glitchSettings, "cooldown", 3f);
            Assert.That(Glitch.CooldownRemaining(0.2), Is.Zero);
        }

        [Test] public void ComboCrossesTargetsAndHitsEachVictimOnce()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            Assert.That(Combat.TryAttack(enemy, 1f, false, 0), Is.True);
            Assert.That(Combat.CanReposition(0), Is.False);
            Combat.Tick(0.13); Combat.Tick(0.14);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Combat.Tick(0.2);
            Assert.That(Combat.CanReposition(0.2), Is.True);
            var other = CreateEnemy(3f); Physics2D.SyncTransforms();
            Assert.That(Glitch.TryExecute(new GlitchRequest { Target = other, Direction = GlitchDirection.Left }, 0.2), Is.True);
            Physics2D.SyncTransforms();
            Assert.That(Combat.TryAttack(Glitch.ArrivalTarget, 1f, false, 0.21), Is.False, "Repositioning keeps the recovery.");
            Combat.Tick(0.39);
            Assert.That(Combat.TryAttack(Glitch.ArrivalTarget, 1f, false, 0.39), Is.True);
            Assert.That(Combat.Strike, Is.EqualTo(2)); Combat.Tick(0.52);
            Assert.That(other.CurrentHealth, Is.EqualTo(190));
        }

        [Test] public void LiftRaisesThePlayerOnlyWithATargetItHitsAndStopsItsAttack()
        {
            FloatingTarget(new Vector2(0f, 63.6f), enemy);
            PlacePlayer(new Vector2(0f, 61.32f));
            Assert.That(Combat.TryAttack(null, 1, false, 0), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Lift));
            enemy.SetDamageEnabled(false);
            Assert.That(Combat.Tick(0.13), Is.False, "A lift that hits nothing does not raise the player.");
            Combat.Tick(0.2); Combat.Tick(0.39);
            enemy.SetDamageEnabled(true);
            uint interrupts = enemy.InterruptVersion;
            Assert.That(Combat.TryAttack(null, 1, false, 0.39), Is.True);
            Assert.That(Combat.Tick(0.52), Is.True, "A landed lift raises the player.");
            Assert.That(Combat.LaunchSpeed, Is.EqualTo(combatSettings.LaunchSpeed));
            Assert.That(Movement.Velocity.y, Is.EqualTo(combatSettings.LaunchSpeed).Within(0.01f), "Player and target share the launch speed.");
            Assert.That(enemy.InterruptVersion, Is.EqualTo(interrupts + 1), "A lift stops the target's attack in progress.");
        }

        [Test] public void BasicSwingsLeaveTheTargetsAttackRunning()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            uint interrupts = enemy.InterruptVersion;
            Combat.TryAttack(enemy, 1f, false, 0); Combat.Tick(0.13);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(enemy.InterruptVersion, Is.EqualTo(interrupts));
        }

        [Test] public void OnlyLandedBasicSwingsRecoilAwayFromTheTargetScaledForFinisherAndAir()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            Assert.That(Combat.TryAttack(null, -1f, false, 0), Is.True); Combat.Tick(0.13);
            Assert.That(Combat.ConsumeRecoil(out _, out _), Is.False, "A miss has nothing to push against.");
            Combat.Tick(0.2); Combat.Tick(0.4);
            Assert.That(Combat.TryAttack(enemy, 1f, false, 0.5), Is.True); Combat.Tick(0.63);
            Assert.That(Combat.ConsumeRecoil(out float velocity, out float duration), Is.True);
            Assert.That(velocity, Is.EqualTo(-combatSettings.RecoilSpeed), "Pushed back, away from the struck side.");
            Assert.That(duration, Is.EqualTo(combatSettings.RecoilDuration));
            Assert.That(Combat.ConsumeRecoil(out _, out _), Is.False, "Once per swing.");
            Combat.Tick(0.7); Combat.Tick(0.9);
            Assert.That(Combat.TryAttack(enemy, 1f, false, 1.0, false), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Air));
            Assert.That(Combat.GetPresentation(1.0).Finisher, Is.True);
            Combat.Tick(1.13);
            Assert.That(Combat.ConsumeRecoil(out velocity, out duration), Is.True);
            Assert.That(velocity, Is.EqualTo(-combatSettings.FinisherRecoilSpeed * combatSettings.AirRecoilMultiplier).Within(.0001f),
                "The strong strike pushes farther; air swings less.");
            Assert.That(duration, Is.EqualTo(combatSettings.FinisherRecoilDuration));
            Combat.Tick(1.2); Combat.Tick(1.4);
            FloatingTarget(new Vector2(-0.975f, 63.6f), enemy);
            Assert.That(Combat.TryAttack(null, 1f, false, 1.5), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Lift));
            Combat.Tick(1.63);
            Assert.That(Combat.ConsumeRecoil(out _, out _), Is.False, "A lift rises with its target instead.");
        }

        [UnityTest] public IEnumerator LandedSwingPushesThePlayerBackOnlyAfterTheHitStop()
        {
            PlacePlayer(new Vector2(-1f, 61.32f));
            yield return Step; yield return Step;
            float start = player.Motor.Position.x;
            int health = enemy.CurrentHealth;
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (enemy.CurrentHealth == health && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(enemy.CurrentHealth, Is.LessThan(health));
            Assert.That(player.Motor.Position.x, Is.EqualTo(start).Within(.005f), "Nothing moves while the hit stop holds.");
            while (Time.timeScale == 0f && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < 12; i++) yield return Step;
            float pushed = start - player.Motor.Position.x;
            Assert.That(pushed, Is.EqualTo(combatSettings.RecoilSpeed * combatSettings.RecoilDuration * .5f).Within(.07f));
            Assert.That(player.Motor.IsGrounded, Is.True);
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            float rest = player.Motor.Position.x;
            for (int i = 0; i < 5; i++) yield return Step;
            Assert.That(player.Motor.Position.x, Is.EqualTo(rest).Within(.005f), "The push ends; the swing still holds position.");
        }

        [UnityTest] public IEnumerator RecoilStopsAgainstAWallAndAtAPlatformEdge()
        {
            // A wall right behind the player takes the push.
            float face = -1f - 0.325f - 0.05f;
            Block(new Vector2(face - 0.2f, 61.5f), new Vector2(0.4f, 2f));
            PlacePlayer(new Vector2(-1f, 61.32f));
            yield return Step; yield return Step;
            int health = enemy.CurrentHealth;
            input.Command = new PlayerCommand { AttackPressed = true };
            float deadline = Time.realtimeSinceStartup + 3f;
            while (enemy.CurrentHealth == health && Time.realtimeSinceStartup < deadline) yield return null;
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.GetComponent<Collider2D>().bounds.min.x, Is.GreaterThanOrEqualTo(face - .01f), "The wall stops the push.");

            // On a narrow ledge the push ends at the edge instead of carrying the player off.
            Block(new Vector2(-30f, 60f), new Vector2(2f, 1f));
            var ledgeTarget = CreateEnemy(-29.9f);
            for (int i = 0; i < 10; i++) yield return Step;
            PlacePlayer(new Vector2(-30.9f, 61.32f));
            yield return Step; yield return Step;
            health = ledgeTarget.CurrentHealth;
            input.Command = new PlayerCommand { AttackPressed = true };
            deadline = Time.realtimeSinceStartup + 3f;
            while (ledgeTarget.CurrentHealth == health && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ledgeTarget.CurrentHealth, Is.LessThan(health));
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < 10; i++) yield return Step;
            Assert.That(player.Motor.IsGrounded, Is.True, "Still standing on the ledge.");
            Assert.That(player.Motor.Position.x, Is.GreaterThan(-31f), "Its center never passes the edge.");
        }

        [Test] public void FinisherStrengthensWhicheverKindCarriesIt()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            for (int i = 0; i < 2; i++)
            {
                double now = i * 0.5;
                Assert.That(Combat.TryAttack(enemy, 1f, false, now), Is.True);
                Combat.Tick(now + 0.13); Combat.Tick(now + 0.2); Combat.Tick(now + 0.4);
            }
            Assert.That(enemy.CurrentHealth, Is.EqualTo(180));
            Assert.That(Combat.ComboCount(1.0), Is.EqualTo(2));
            FloatingTarget(new Vector2(-0.975f, 63.6f), enemy);
            Assert.That(Combat.TryAttack(null, 1f, false, 1.0), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Lift));
            Assert.That(Combat.GetPresentation(1.0).Finisher, Is.True);
            Assert.That(Combat.Tick(1.13), Is.True);
            float strong = combatSettings.LaunchSpeed * combatSettings.FinisherLaunchMultiplier;
            Assert.That(Combat.LaunchSpeed, Is.EqualTo(strong).Within(0.01f));
            Assert.That(Movement.Velocity.y, Is.EqualTo(strong).Within(0.01f));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(180 - Mathf.RoundToInt(10 * combatSettings.FinisherDamageMultiplier)));
            Assert.That(Combat.ComboCount(1.2), Is.Zero, "The landed finisher completes the combo.");
        }

        [Test] public void ComboExpiresButRepositioningKeepsALiveChainGoing()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            Combat.TryAttack(enemy, 1f, false, 0); Combat.Tick(0.13); Combat.Tick(0.2); Combat.Tick(0.4);
            Assert.That(Combat.ComboCount(0.5), Is.EqualTo(1));
            Assert.That(Combat.ComboCount(1.21), Is.Zero, "The chain expires one combo window after recovery starts.");
            Combat.ExtendCombo(1.0);
            Assert.That(Combat.ComboCount(1.9), Is.EqualTo(1), "A glitch keeps a live chain going.");
            Combat.ExtendCombo(3.0);
            Assert.That(Combat.ComboCount(3.0), Is.Zero, "An expired chain is not revived.");
        }

        [Test] public void MissConsumesStrikeAndInterruptedWindupDoesNotDamage()
        {
            Assert.That(Combat.TryAttack(null, -1f, false, 0), Is.True);
            Combat.Tick(0.13); Combat.Tick(0.2); Combat.Tick(0.4);
            Assert.That(Combat.TryAttack(null, -1f, false, 0.41), Is.True);
            Assert.That(Combat.Strike, Is.EqualTo(2));
            Combat.Interrupt(0.42); Combat.Tick(0.6);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(200));
            Assert.That(Combat.CanAttack(0.6), Is.False);
            Assert.That(Combat.TryAttack(null, 1f, false, 0.7), Is.True);
            Assert.That(Combat.Strike, Is.EqualTo(1));
        }

        [Test] public void ThirdStrikePushesAndFixedEnemyDeclinesForcedMovement()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            for (int i = 0; i < 3; i++)
            {
                double now = i * 0.5;
                Assert.That(Combat.TryAttack(enemy, 1f, false, now), Is.True);
                Combat.Tick(now + 0.13); Combat.Tick(now + 0.2); Combat.Tick(now + 0.4);
            }
            Assert.That(Movement.IsForcedMoving, Is.True);
            Assert.That(Movement.Velocity.x, Is.EqualTo(combatSettings.KnockbackSpeed).Within(0.01f));
            Movement.Stop(); Assert.That(Movement.Velocity.x, Is.EqualTo(combatSettings.KnockbackSpeed).Within(0.01f));
            Movement.CancelForcedMovement(); Set(enemyDefinition, "allowForcedMovement", false);
            Movement.ApplyForcedMovement(Vector2.up * 10f, 0.35f);
            Assert.That(Movement.IsForcedMoving, Is.False);
            Movement.ApplyKnockback(6f, 24f, .35f);
            Assert.That(Movement.IsForcedMoving, Is.False);
        }

        [Test] public void EmergenceHitsLaunchesAndConsumesComboStrike()
        {
            EnterUnderground(); Assert.That(Glitch.TryEmerge(), Is.True); Physics2D.SyncTransforms();
            Assert.That(Combat.TryAttack(Glitch.ArrivalTarget, -1f, true, 0), Is.True);
            Assert.That(Combat.Tick(0.13), Is.True);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(Movement.Velocity.y, Is.EqualTo(combatSettings.LaunchSpeed).Within(0.01f));
            Combat.Tick(0.2); Combat.Tick(0.39);
            Assert.That(Combat.TryAttack(null, 1f, false, 0.39), Is.True);
            Assert.That(Combat.Strike, Is.EqualTo(2));
        }

        [UnityTest] public IEnumerator InputGlitchThenAttackAndJumpBufferReset()
        {
            Vector2 aim = camera.WorldToScreenPoint(enemy.transform.position + Vector3.left * 0.3f);
            input.Command = new PlayerCommand { AimScreenPosition = aim, GlitchPressed = true, AttackPressed = true, JumpPressed = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
            Assert.That(player.Motor.Position.x, Is.GreaterThan(-1.1f));
            Assert.That(player.Motor.Velocity.y, Is.LessThanOrEqualTo(0.01f), "Old jump buffer cannot fire after relocation.");
            for (int i = 0; i < 12; i++) yield return Step;
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator SpaceCancelsUndergroundBeforeSimultaneousAttack()
        {
            EnterUnderground(Time.timeAsDouble);
            yield return null;
            Vector2 marker = Glitch.GroundMarkerPosition;
            input.Command = new PlayerCommand { Move = Vector2.right, JumpPressed = true, AttackPressed = true };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.GroundMarkerPosition, Is.EqualTo(marker), "Space cancel takes priority over burrow movement and emergence.");
            AssertRestored(); Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(200));
            Assert.That(player.transform.Find("Visual").GetComponent<SpriteRenderer>().enabled, Is.True);
        }

        [UnityTest] public IEnumerator PlayerHitAnimationRestartsOnDamageThenReturnsToMovementAndClearsOnDisable()
        {
            Health.SetMaxHealth(5); // three blows land below; the player has 3 hearts since 12-08
            var animator = player.GetComponentInChildren<Animator>();
            var sprite = player.GetComponentInChildren<SpriteRenderer>();
            Combat.TryAttack(enemy, 1f, false, Time.timeAsDouble);
            Health.ApplyDirectedDamage(1, Vector2.left);
            input.Command = new PlayerCommand { Move = Vector2.right };
            yield return null; yield return null;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Hit"), Is.True,
                "Reaction=" + player.ReactionPresentation.Kind + " progress=" + player.ReactionPresentation.Progress +
                " direction=" + player.ReactionPresentation.HasDirection + " sprite=" + sprite.sprite.name);
            Assert.That(sprite.sprite.name, Does.StartWith("hero_hit_"));
            uint version = player.ReactionPresentation.Version;
            float hitAt = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(.1f);
            Assert.That(player.ReactionPresentation.Progress, Is.GreaterThan(.05f), "the hit pose plays on");
            Assert.That(Health.ApplyDirectedDamage(1, Vector2.right), Is.Zero, "A second enemy hit lands in the invulnerability.");
            yield return null; yield return null;
            Assert.That(player.ReactionPresentation.Version, Is.EqualTo(version));
            // 12-01: the pose plays on game time through the hit's slow motion, so it lasts well past its 0.12 s.
            float poseDeadline = Time.realtimeSinceStartup + 2f;
            while (player.ReactionPresentation.Kind != PlayerReaction.None && Time.realtimeSinceStartup < poseDeadline) yield return null;
            Assert.That(player.ReactionPresentation.Kind, Is.EqualTo(PlayerReaction.None));
            Assert.That(Time.realtimeSinceStartup - hitAt, Is.GreaterThan(.2f), "the hit pose is slowed with the world");
            Assert.That(Combat.CanAttack(Time.timeAsDouble), Is.False, "Short visuals must not shorten gameplay hit stun.");
            yield return new WaitForSeconds(combatSettings.HitStun + .05f);
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True);
            Health.ApplyDamage(1); yield return null; yield return null;
            Assert.That(player.ReactionPresentation.HasDirection, Is.False);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Hit"), Is.False, "Unknown damage must not invent a directional pose.");
            float deadline = Time.realtimeSinceStartup + 3f;
            while (player.ReactionPresentation.Invulnerable && Time.realtimeSinceStartup < deadline) yield return null;
            version = player.ReactionPresentation.Version;
            Assert.That(Health.ApplyDirectedDamage(1, Vector2.right), Is.EqualTo(1));
            yield return null; yield return null;
            Assert.That(player.ReactionPresentation.Version, Is.GreaterThan(version), "Once protection ends the reaction restarts.");
            Assert.That(player.ReactionPresentation.HasDirection, Is.True);
            Assert.That(player.ReactionPresentation.Direction, Is.EqualTo(Vector2.right));
            Assert.That(sprite.sprite.name, Does.StartWith("hero_hit_"));
            player.enabled = false; player.enabled = true;
            yield return null; yield return null;
            Assert.That(player.ReactionPresentation.Kind, Is.EqualTo(PlayerReaction.None));
            Assert.That(player.ReactionPresentation.Invulnerable, Is.False, "Disabling clears the protection.");
        }

        [UnityTest] public IEnumerator PlayerDeathPlaysEveryFrameBlocksActionsThenDeactivatesWithoutRevival()
        {
            var animator = player.GetComponentInChildren<Animator>();
            var sprite = player.GetComponentInChildren<SpriteRenderer>();
            Combat.TryAttack(enemy, 1f, false, Time.timeAsDouble);
            Health.ApplyDamage(Health.CurrentHealth);
            input.Command = new PlayerCommand { Move = Vector2.right, JumpHeld = true,
                JumpPressed = true, AttackPressed = true, GlitchPressed = true,
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.up * .35f) };
            Assert.That(player.gameObject.activeSelf, Is.True, "Leave time for the death animation.");
            float startX = player.Motor.Position.x;
            var frames = new HashSet<string>();
            float deadline = Time.realtimeSinceStartup + 2f;
            yield return Step; yield return null;
            while (player.gameObject.activeSelf && Time.realtimeSinceStartup < deadline)
            {
                if (animator.GetCurrentAnimatorStateInfo(0).IsName("Die")) frames.Add(sprite.sprite.name);
                Assert.That(player.ReactionPresentation.Kind, Is.EqualTo(PlayerReaction.Die));
                Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
                Assert.That(player.Motor.Velocity.x, Is.Zero);
                Assert.That(player.Motor.Position.x, Is.EqualTo(startX).Within(.001f));
                Assert.That(Health.CanReceiveDamage, Is.False);
                Assert.That(Glitch.SuccessVersion, Is.Zero);
                yield return null;
            }
            Assert.That(player.gameObject.activeSelf, Is.False);
            // Pixel hero death (36 px, 3 keys): the blow, the fall back and the lying pose all show.
            foreach (int i in new[] { 1, 2, 3 }) Assert.That(frames, Does.Contain("hero_die_" + i.ToString("00")));
            Assert.That(enemy.DamageVersion, Is.Zero);
            player.gameObject.SetActive(true);
            yield return null; yield return Step; yield return null;
            Assert.That(player.gameObject.activeSelf, Is.False, "Re-enabling does not revive or restart a finished death.");
        }

        [UnityTest] public IEnumerator PlayerDeathRestoresBurrowBodyAndZeroDurationSkipsPresentation()
        {
            EnterUnderground(Time.timeAsDouble);
            Health.SetDamageEnabled(true); // Force a lethal external effect through the otherwise invulnerable burrow.
            Health.ApplyDamage(Health.CurrentHealth);
            yield return Step; yield return null; yield return null;
            Assert.That(Glitch.IsUnderground, Is.False);
            Assert.That(player.Motor.IsHeld, Is.False);
            Assert.That(player.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Dynamic));
            Assert.That(player.GetComponentInChildren<SpriteRenderer>().enabled, Is.True);
            Assert.That(player.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Die"), Is.True);
            player.gameObject.SetActive(false);
            RebuildPlayer(true, true);
            Set(player, "deathDuration", 0f);
            Health.ApplyDamage(Health.CurrentHealth);
            yield return Step; yield return null;
            Assert.That(player.gameObject.activeSelf, Is.False);
        }

        [Test] public void AttackBufferKeepsOnePressFromAnyAttackPhaseAndConsumesOnceAcrossTargets()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            Assert.That(Combat.BufferAttack(0), Is.False, "Nothing follows before an attack starts.");
            Combat.TryAttack(enemy, 1f, false, 0);
            Assert.That(Combat.BufferAttack(.01), Is.True, "A press during the windup is kept.");
            Combat.Tick(.13);
            Assert.That(Combat.BufferAttack(.14), Is.True);
            Combat.Tick(.2);
            Assert.That(Combat.BufferAttack(.21), Is.True);
            Assert.That(Combat.BufferAttack(.31), Is.True);
            Assert.That(Combat.ConsumeBufferedAttack(.37), Is.False);
            Combat.Tick(.39);
            Assert.That(Combat.ConsumeBufferedAttack(.39), Is.True);
            Assert.That(Combat.ConsumeBufferedAttack(.39), Is.False, "Repeated presses keep a single follow-up.");
            var second = CreateEnemy(2f);
            Assert.That(Combat.TryAttack(second,1f,false,.39), Is.True);
            Assert.That(Combat.Strike, Is.EqualTo(2));
        }

        [TestCase("hit")]
        [TestCase("reset")]
        public void AttackBufferClearsOnInterruptionAndCanBeDisabled(string reason)
        {
            Combat.TryAttack(enemy,1f,false,0); Combat.Tick(.13); Combat.Tick(.2);
            Assert.That(Combat.BufferAttack(.3), Is.True);
            if(reason=="hit") Combat.Interrupt(.31);
            else Combat.Reset();
            Assert.That(Combat.HasBufferedAttack, Is.False);
            Assert.That(Combat.ConsumeBufferedAttack(1), Is.False);
            Combat.Reset(); Set(combatSettings,"attackBufferTime",0f);
            Combat.TryAttack(enemy,1f,false,2); Combat.Tick(2.13); Combat.Tick(2.2);
            Assert.That(Combat.BufferAttack(2.37), Is.False);
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void MeleeImpactIsDirectionalOncePerSwingIncludingMultipleAndLethalTargets(float direction)
        {
            PlacePlayer(new Vector2(-direction,61.32f));
            var second=CreateEnemy(.1f*direction);
            second.ApplyDamage(second.CurrentHealth-10);
            Combat.TryAttack(enemy,direction,false,0); Combat.Tick(.13);
            Assert.That(second.IsAlive, Is.False);
            Assert.That(Combat.ConsumeImpact(out var impact), Is.True);
            Assert.That(impact.Direction, Is.EqualTo(Vector2.right*direction));
            Assert.That(impact.Strength, Is.EqualTo(PlayerImpactStrength.Normal));
            Assert.That(Combat.ConsumeImpact(out _), Is.False);
            var lateTarget=CreateEnemy(.2f*direction);
            Combat.Tick(.14);
            Assert.That(lateTarget.DamageVersion, Is.EqualTo(1));
            Assert.That(Combat.ConsumeImpact(out _), Is.False, "A new victim in the same swing must not restart hit stop.");
            Combat.Tick(.2); Combat.Tick(.4);
            Combat.TryAttack(enemy,direction,false,.41); Combat.Tick(.54); Combat.ConsumeImpact(out _);
            Combat.Tick(.61); Combat.Tick(.81);
            Combat.TryAttack(enemy,direction,false,.82); Combat.Tick(.95);
            Assert.That(Combat.ConsumeImpact(out impact), Is.True);
            Assert.That(impact.Strength, Is.EqualTo(PlayerImpactStrength.Heavy));
        }

        [Test] public void MissAndInvulnerabilityProduceNoImpactWhileEmergenceAndSlamUseVerticalImpacts()
        {
            Combat.TryAttack(enemy,1f,false,0); Combat.Tick(.13);
            Assert.That(Combat.ConsumeImpact(out _), Is.False);
            PlacePlayer(new Vector2(-1f,61.32f)); enemy.SetDamageEnabled(false);
            Combat.Reset(); Combat.TryAttack(enemy,1f,false,1); Combat.Tick(1.13);
            Assert.That(Combat.ConsumeImpact(out _), Is.False);
            enemy.SetDamageEnabled(true); PlacePlayer(new Vector2(0f,61.32f));
            Combat.Reset(); Combat.TryAttack(enemy,1f,true,2); Combat.Tick(2.13);
            Assert.That(Combat.ConsumeImpact(out var impact), Is.True);
            Assert.That(impact.Direction, Is.EqualTo(Vector2.up));
            Assert.That(impact.Strength, Is.EqualTo(PlayerImpactStrength.Heavy));
            Combat.Reset(); PlacePlayer(new Vector2(0f,62.6f));
            Combat.TryAttack(enemy,1f,false,3,false);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            Combat.Tick(3.49);
            Assert.That(Combat.ConsumeImpact(out _), Is.False, "Hover deals no damage.");
            Combat.Tick(3.5);
            Assert.That(Combat.ConsumeImpact(out impact), Is.True);
            Assert.That(impact.Direction, Is.EqualTo(Vector2.down));
            Assert.That(impact.Strength, Is.EqualTo(PlayerImpactStrength.Slam));
        }

        [UnityTest] public IEnumerator LateRecoveryInputDuringHitStopQueuesOneAttackAndHoldsPosition()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            input.Command=new PlayerCommand { AttackPressed=true, Move=Vector2.right };
            float deadline=Time.realtimeSinceStartup+3f;
            while ((Combat.Phase!=PlayerAttackPhase.Recovery || player.AttackPresentation.PhaseProgress<.65f) &&
                Time.realtimeSinceStartup<deadline) yield return null;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
            uint version=player.AttackPresentation.Version;
            Set(combatSettings,"heavyHitStopDuration",.1f);
            player.Feedback.Play(new PlayerImpact(Vector2.right,PlayerImpactStrength.Heavy),Time.unscaledTimeAsDouble);
            int samples=input.Samples;
            input.Command=new PlayerCommand { AttackPressed=true, Move=Vector2.right };
            yield return null; yield return null;
            Assert.That(input.Samples, Is.GreaterThan(samples));
            Assert.That(Combat.HasBufferedAttack, Is.True);
            while (player.AttackPresentation.Version==version && Time.realtimeSinceStartup<deadline) yield return null;
            Assert.That(player.AttackPresentation.Version, Is.EqualTo(version+1));
            Assert.That(Combat.Strike, Is.EqualTo(2));
            Assert.That(player.Motor.Velocity.x, Is.Zero.Within(0.001f), "A grounded follow-up also holds position.");
            Assert.That(Combat.HasBufferedAttack, Is.False);
            while(Combat.IsAttacking && Time.realtimeSinceStartup<deadline) yield return null;
            yield return new WaitForSeconds(.15f);
            Assert.That(player.AttackPresentation.Version, Is.EqualTo(version+1), "One press cannot auto-repeat.");
        }

        [UnityTest] public IEnumerator RealHitStopFreezesPhysicsAndCombatThenRestoresAndDisableCleansCamera()
        {
            Set(combatSettings,"hitStopDuration",.12f);
            PlacePlayer(new Vector2(-1f,61.32f));
            input.Command=new PlayerCommand { AttackPressed=true };
            float deadline=Time.realtimeSinceStartup+3f;
            while(!player.Feedback.IsHitStopped && Time.realtimeSinceStartup<deadline) yield return null;
            Assert.That(player.Feedback.IsHitStopped, Is.True);
            Assert.That(enemy.DamageVersion, Is.EqualTo(1));
            yield return null;
            double gameTime=Time.timeAsDouble;
            Vector2 playerPosition=player.Motor.Position;
            Vector2 enemyPosition=Movement.Position;
            float progress=player.AttackPresentation.PhaseProgress;
            yield return new WaitForSecondsRealtime(.04f);
            Assert.That(Time.timeAsDouble, Is.EqualTo(gameTime).Within(.001));
            Assert.That(player.Motor.Position, Is.EqualTo(playerPosition));
            Assert.That(Movement.Position, Is.EqualTo(enemyPosition));
            Assert.That(player.AttackPresentation.PhaseProgress, Is.EqualTo(progress).Within(.001));
            while(player.Feedback.IsHitStopped && Time.realtimeSinceStartup<deadline) yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return new WaitForSecondsRealtime(.18f);
            Vector3 cameraOrigin=camera.transform.position;
            player.Feedback.Play(new PlayerImpact(Vector2.down,PlayerImpactStrength.Slam),Time.unscaledTimeAsDouble);
            player.Feedback.LateTick(Time.unscaledTimeAsDouble);
            Assert.That(camera.transform.position.y, Is.LessThan(cameraOrigin.y));
            player.enabled=false;
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(Vector3.Distance(camera.transform.position,cameraOrigin), Is.LessThan(.00001f));
            player.enabled=true; yield return null;
            Assert.That(Combat.HasBufferedAttack, Is.False);
        }

        // Since 12-01 (user: 히트 애니메이션이 슬로우모션으로 나온 다음 풀리게) a hit slows the world (0.25x) for its hold,
        // then eases back; the physics step shrinks with it so motion stays smooth. (A full stop 11-05 ~ 11-30.)
        [UnityTest] public IEnumerator ActualDamageSlowsMovingPlayerThenRestoresAndDisableClearsTime()
        {
            float originalScale = Time.timeScale;
            float originalStep = Time.fixedDeltaTime;
            input.Command = new PlayerCommand { Move = Vector2.right };
            yield return Step; yield return Step;
            Health.ApplyDamage(1);
            yield return null;
            float x = player.transform.position.x;
            yield return null; yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(originalScale * combatSettings.DamageSlowTimeScale).Within(.0001f),
                "The hit slows the world.");
            Assert.That(Time.fixedDeltaTime, Is.LessThan(originalStep), "Slow motion shrinks the physics step with it.");
            Assert.That(player.Feedback.IsHitStopped, Is.False);
            yield return Step; yield return Step;
            Assert.That(player.transform.position.x, Is.GreaterThan(x), "She keeps moving, slowly.");
            // The slow motion lasts as long as its tuning says (0.2 s hold + 0.1 s recovery since 12-01).
            float deadline = Time.realtimeSinceStartup + 3f;
            while (player.Feedback.IsTimeEffectActive && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(originalScale));
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(originalStep).Within(.0000001f));
            Health.ApplyDamage(1);
            yield return null; yield return null;
            Assert.That(Time.timeScale, Is.LessThan(originalScale));
            player.enabled = false;
            Assert.That(Time.timeScale, Is.EqualTo(originalScale));
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(originalStep).Within(.0000001f));
        }

        [UnityTest] public IEnumerator TakingDamageCancelsAttackAndBlocksGlitchButAllowsWalking()
        {
            Combat.TryAttack(enemy, 1f, false, Time.timeAsDouble);
            Health.ApplyDamage(1);
            input.Command = new PlayerCommand { Move = Vector2.right };
            yield return null; yield return Step;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Ready));
            Assert.That(Combat.CanReposition(Time.timeAsDouble), Is.False);
            Assert.That(player.Motor.Velocity.x, Is.GreaterThan(0f));
        }

        [Test] public void GroundedPositionSelectionRetainsLiftAndTerrainBlocksDamage()
        {
            enemy.GetComponent<Rigidbody2D>().position = new Vector2(0f, 64f); Physics2D.SyncTransforms();
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Down), 0), Is.True); Physics2D.SyncTransforms();
            Assert.That(Combat.TryAttack(enemy, 1f, false, 0), Is.True);
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Lift)); Combat.Tick(0.13);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190)); Assert.That(Movement.Velocity.y, Is.EqualTo(combatSettings.LaunchSpeed));
            Combat.Reset(); Movement.CancelForcedMovement();
            Block(new Vector2(0f, 63.4f), new Vector2(3f, 0.1f));
            Assert.That(Combat.TryAttack(enemy, 1f, false, 2), Is.True); Combat.Tick(2.13);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190), "Terrain blocks damage even when the attack box overlaps.");
        }

        [UnityTest] public IEnumerator SlamAfterSimultaneousTopGlitchInputHitsGroundOnLanding()
        {
            yield return TopGlitchSlam(true);
        }

        [UnityTest] public IEnumerator SlamAfterSeparateTopGlitchInputHitsGroundOnLanding()
        {
            yield return TopGlitchSlam(false);
        }

        [UnityTest] public IEnumerator SlamAfterRecoveryCancelTopGlitchPreservesSameFrameAttack()
        {
            yield return TopGlitchSlam(true, true);
        }

        [UnityTest] public IEnumerator FailedGlitchDoesNotLetSameFrameAttackBypassRecovery()
        {
            Set(combatSettings, "recovery", 1f);
            Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble), Is.True);
            float readyDeadline = Time.realtimeSinceStartup + 2f;
            while (Combat.Phase != PlayerAttackPhase.Recovery && Time.realtimeSinceStartup < readyDeadline) yield return null;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
            Block(new Vector2(0f, 62.3f), new Vector2(2f, 0.2f));
            input.Command = new PlayerCommand
            {
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.up * 0.35f),
                GlitchPressed = true, AttackPressed = true
            };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.SuccessVersion, Is.Zero);
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
            Assert.That(Combat.Strike, Is.EqualTo(1));
            Assert.That(enemy.DamageVersion, Is.Zero);
        }

        // Shift during a swing is kept like the attack follow-up: the latest press, aimed when it was pressed,
        // runs as soon as the swing allows repositioning (its recovery), without shortening that recovery.
        [UnityTest] public IEnumerator GlitchPressedMidSwingIsKeptAndRunsAtRecovery()
        {
            Set(combatSettings, "windup", .5f);
            Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble), Is.True);
            Vector3 enemyAt = enemy.transform.position;
            input.Command = new PlayerCommand { GlitchPressed = true, AimScreenPosition = camera.WorldToScreenPoint(enemyAt + Vector3.right * .35f) };
            yield return null; yield return Step;
            input.Command = new PlayerCommand { GlitchPressed = true, AimScreenPosition = camera.WorldToScreenPoint(enemyAt + Vector3.left * .35f) };
            yield return null; yield return Step;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Windup));
            Assert.That(Glitch.SuccessVersion, Is.Zero, "not during the windup");
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Combat.Phase != PlayerAttackPhase.Recovery && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
            yield return Step; yield return Step;
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1), "the kept press runs once the swing reaches its recovery");
            Assert.That(player.Motor.Position.x, Is.LessThan(enemyAt.x), "the latest press (left side) wins");
            Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery), "the recovery is not shortened");
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Step; yield return Step;
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1), "a kept press runs once");
        }

        [UnityTest] public IEnumerator HitDropsAGlitchKeptDuringTheSwing()
        {
            Set(combatSettings, "windup", .5f);
            Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble), Is.True);
            input.Command = new PlayerCommand { GlitchPressed = true, AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.left * .35f) };
            yield return null; yield return Step;
            Health.ApplyDamage(1);
            float until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until) yield return Step;
            Assert.That(Combat.CanReposition(Time.timeAsDouble), Is.True);
            Assert.That(Glitch.SuccessVersion, Is.Zero, "being hit cancels the swing and the press kept with it");
        }

        [UnityTest] public IEnumerator ZeroAttackBufferTimeKeepsNoGlitchEither()
        {
            Set(combatSettings, "windup", .5f); Set(combatSettings, "attackBufferTime", 0f);
            Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble), Is.True);
            input.Command = new PlayerCommand { GlitchPressed = true, AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.left * .35f) };
            yield return null; yield return Step;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Combat.IsAttacking && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Step; yield return Step;
            Assert.That(Glitch.SuccessVersion, Is.Zero);
        }

        private IEnumerator TopGlitchSlam(bool simultaneous, bool recovery = false)
        {
            var enemyBody = enemy.GetComponent<Rigidbody2D>();
            enemyBody.gravityScale = 0;
            enemyBody.position = new Vector2(0, 64); Physics2D.SyncTransforms();
            var groundedTarget = CreateEnemy(1.6f); // Beside the descent column, within a finishing shockwave's radius.
            // Settle the fixture's interpolated Transform before converting its aim point to screen coordinates.
            yield return Step; yield return null;
            if (recovery)
            {
                // The follow-up waits out the recovery while falling; keep the authored short recovery.
                Set(combatSettings, "recovery", .08f);
                Assert.That(Combat.TryAttack(null, 1f, false, Time.timeAsDouble), Is.True);
                float readyDeadline = Time.realtimeSinceStartup + 2f;
                while (Combat.Phase != PlayerAttackPhase.Recovery && Time.realtimeSinceStartup < readyDeadline) yield return null;
                Assert.That(Combat.Phase, Is.EqualTo(PlayerAttackPhase.Recovery));
                Assert.That(Combat.CanReposition(Time.timeAsDouble), Is.True);
            }
            input.Command = new PlayerCommand
            {
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.up * 0.35f),
                GlitchPressed = true, AttackPressed = simultaneous
            };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
            if (!simultaneous)
            {
                input.Command = new PlayerCommand { AttackPressed = true };
                yield return null; yield return Step; yield return null;
            }
            float deadline = Time.realtimeSinceStartup + 2f;
            // Repositioning keeps the recovery, so a press made during it waits as the single follow-up.
            while (recovery && Combat.Attack != PlayerAttack.Slam && Time.realtimeSinceStartup < deadline) yield return null;
            TestContext.WriteLine($"simultaneous={simultaneous}, recovery={recovery}, phase={Combat.Phase}, attack={Combat.Attack}, player={player.Motor.Position}, enemy={enemyBody.position}");
            Assert.That(Combat.Attack, Is.EqualTo(PlayerAttack.Slam));
            Assert.That(Combat.Strike, Is.EqualTo(recovery ? 2 : 1), "The missed first swing still counted.");
            while ((!Combat.IsAttacking || Combat.IsPreparingSlam) && Time.realtimeSinceStartup < deadline) yield return null;
            while ((Combat.IsDescending || !player.Motor.IsGrounded) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(player.Shockwave.Visible, Is.False, "A basic slam lands without a shockwave.");
            Assert.That(groundedTarget.CurrentHealth, Is.EqualTo(200), "Only a finishing slam's landing reaches beside it.");
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190), "The descending hit catches the target below the player.");
            Assert.That(enemy.DamageVersion, Is.EqualTo(1));
            Assert.That(player.GetComponent<Collider2D>().bounds.min.y, Is.EqualTo(60.5f).Within(0.04f));
        }

        [Test] public void ExpiredComboRestartsAndGlitchEligibilityDoesNotPreventDamage()
        {
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            Set(enemyDefinition, "allowGlitchTarget", false);
            Assert.That(Glitch.Select(enemy.transform.position).Target, Is.Null);
            Assert.That(Combat.TryAttack(null, 1f, false, 0), Is.True);
            Combat.Tick(0.13); Combat.Tick(0.2); Combat.Tick(0.4);
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(Combat.TryAttack(null, 1f, false, 2), Is.True);
            Assert.That(Combat.Strike, Is.EqualTo(1));
        }

        [Test] public void UndergroundRejectsSlopedMovingAndLayeredGround()
        {
            var floor = Physics2D.Raycast(enemy.transform.position, Vector2.down, 2f, 1).collider;
            floor.transform.rotation = Quaternion.Euler(0f, 0f, 2f); Physics2D.SyncTransforms();
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Down), 0), Is.False);
            floor.transform.rotation = Quaternion.identity;
            var moving = floor.gameObject.AddComponent<Rigidbody2D>(); moving.bodyType = RigidbodyType2D.Kinematic;
            Physics2D.SyncTransforms(); Assert.That(Glitch.TryExecute(Request(GlitchDirection.Down), 0), Is.False);
            Object.DestroyImmediate(moving);
            Block(new Vector2(0f, 59.2f), new Vector2(20f, 0.2f));
            Assert.That(Glitch.TryExecute(Request(GlitchDirection.Down), 0), Is.False);
        }

        [UnityTest] public IEnumerator LightFirstAndSecondHitsStayShortAndFinisherTravelsFarInBothDirections()
        {
            var reaction = new GroundHitReaction(combatSettings);
            foreach(float direction in new[]{-1f,1f})
            {
                float[] distances = new float[3];
                for(int strike=1;strike<=3;strike++)
                {
                    Movement.CancelForcedMovement();
                    enemy.GetComponent<Rigidbody2D>().position=new Vector2(0f,61.01f);
                    Physics2D.SyncTransforms();
                    float origin=Movement.Position.x;
                    reaction.Apply(enemy,new PlayerAttackSelection(PlayerAttack.Side,direction,Vector2.zero,Vector2.one),
                        new PlayerComboStep(strike,strike==3?1:strike+1,strike==3));
                    Assert.That(Movement.Velocity.x, Is.EqualTo(direction*(strike==3?combatSettings.KnockbackSpeed:combatSettings.LightKnockbackSpeed)));
                    float deadline=Time.realtimeSinceStartup+2f;
                    while(Movement.IsForcedMoving && Time.realtimeSinceStartup<deadline) yield return Step;
                    Assert.That(Movement.IsForcedMoving, Is.False);
                    distances[strike-1]=(Movement.Position.x-origin)*direction;
                    Assert.That(Movement.Velocity.x, Is.Zero.Within(.001f));
                }
                Assert.That(distances[0], Is.InRange(.02f,.35f));
                Assert.That(distances[1], Is.EqualTo(distances[0]).Within(.08f));
                Assert.That(distances[2], Is.GreaterThan(2.5f));
                Assert.That(distances[2], Is.GreaterThan(distances[0]*10f));
            }
        }

        [Test] public void LightKnockbackSettingsRejectInvalidValuesAndAllowZeroSpeed()
        {
            foreach(float value in new[]{-1f,float.NaN,float.PositiveInfinity})
            {
                Set(combatSettings,"lightKnockbackSpeed",value);
                Assert.That(combatSettings.TryValidate(), Is.False);
            }
            Set(combatSettings,"lightKnockbackSpeed",0f);
            Assert.That(combatSettings.TryValidate(), Is.True);
            foreach(float value in new[]{0f,-1f,float.NaN,float.PositiveInfinity})
            {
                Set(combatSettings,"lightKnockbackDeceleration",value);
                Assert.That(combatSettings.TryValidate(), Is.False);
            }
            Set(combatSettings,"lightKnockbackDeceleration",30f);
            Assert.That(combatSettings.TryValidate(), Is.True);
            new GroundHitReaction(combatSettings).Apply(enemy,
                new PlayerAttackSelection(PlayerAttack.Side,1f,Vector2.zero,Vector2.one),PlayerComboStep.Basic);
            Assert.That(Movement.Velocity.x, Is.Zero);
        }

        [UnityTest] public IEnumerator KnockbackDecaysInBothDirectionsWithoutAiOverwriteAndRetainsMinimumLock()
        {
            foreach(float direction in new[]{-1f,1f})
            {
                Movement.CancelForcedMovement();
                var origin=Movement.Position;
                Movement.ApplyKnockback(direction*6f,24f,.5f);
                Assert.That(Movement.Velocity.x, Is.EqualTo(direction*6f));
                float previous=6f;
                for(int i=0;i<16;i++)
                {
                    Movement.MoveTo(origin.x-direction*10f,2f); Movement.Stop();
                    yield return Step;
                    float current=Mathf.Abs(Movement.Velocity.x);
                    Assert.That(current, Is.LessThanOrEqualTo(previous+.001f));
                    Assert.That(Movement.Velocity.x*direction, Is.GreaterThanOrEqualTo(0f));
                    previous=current;
                }
                Assert.That(Movement.Velocity.x, Is.Zero.Within(.001f));
                Assert.That((Movement.Position.x-origin.x)*direction, Is.InRange(.1f,1.1f));
                Assert.That(Movement.IsForcedMoving, Is.True, "Settling early does not cancel the minimum action lock.");
                for(int i=0;i<12;i++) yield return Step;
                Assert.That(Movement.IsForcedMoving, Is.False);
            }
        }

        [UnityTest] public IEnumerator KnockbackWallStopDoesNotRestartWhenWallIsRemoved()
        {
            foreach(float direction in new[]{-1f,1f})
            {
                Movement.CancelForcedMovement();
                enemy.GetComponent<Rigidbody2D>().position=new Vector2(0f,61.01f);
                var wall=Block(new Vector2(direction*.85f,62f),new Vector2(.2f,4f));
                Movement.ApplyKnockback(direction*6f,12f,.5f);
                for(int i=0;i<7;i++) yield return Step;
                Assert.That(Movement.Velocity.x, Is.Zero.Within(.001f));
                Assert.That(Mathf.Abs(Movement.Position.x), Is.LessThan(.3f));
                Vector2 stopped=Movement.Position;
                Object.DestroyImmediate(wall); Physics2D.SyncTransforms();
                for(int i=0;i<4;i++) yield return Step;
                Assert.That(Movement.Position.x, Is.EqualTo(stopped.x).Within(.001f));
                Assert.That(Movement.Velocity.x, Is.Zero.Within(.001f));
            }
        }

        [UnityTest] public IEnumerator KnockbackDecayCanOutlastLockAndRepeatedHitsReplaceItsDirection()
        {
            Movement.ApplyKnockback(3f,6f,.04f);
            for(int i=0;i<5;i++) yield return Step;
            Assert.That(Movement.IsForcedMoving, Is.True);
            Assert.That(Movement.Velocity.x, Is.InRange(.1f,2.99f));
            Movement.Stop();
            Assert.That(Movement.Velocity.x, Is.GreaterThan(0f));
            Movement.ApplyKnockback(-4f,20f,.1f);
            Assert.That(Movement.Velocity.x, Is.EqualTo(-4f), "A new hit replaces the kick instead of stacking stored speed.");
            for(int i=0;i<15;i++) yield return Step;
            Assert.That(Movement.IsForcedMoving, Is.False);
            Assert.That(Movement.Velocity.x, Is.Zero.Within(.001f));
            Movement.ApplyKnockback(6f,24f,.35f);
            enemy.gameObject.SetActive(false); enemy.gameObject.SetActive(true);
            Assert.That(Movement.IsForcedMoving, Is.False);
            yield return Step;
            Assert.That(Movement.Velocity.x, Is.Zero);
        }

        [UnityTest] public IEnumerator KnockbackPreservesVerticalVelocityAndNewLaunchReplacesHorizontalReaction()
        {
            enemy.GetComponent<Rigidbody2D>().position=new Vector2(0f,65f);
            Movement.ApplyForcedMovement(new Vector2(0f,10f),.35f);
            Movement.ApplyKnockback(6f,24f,.35f);
            Assert.That(Movement.Velocity.y, Is.EqualTo(10f));
            yield return Step; yield return Step;
            Assert.That(Movement.Velocity.y, Is.GreaterThan(0f));
            Assert.That(Movement.Velocity.x, Is.InRange(0.1f,5.99f));
            Movement.ApplyForcedMovement(new Vector2(0f,-12f),.35f);
            Assert.That(Movement.Velocity.y, Is.EqualTo(-12f));
            yield return Step;
            Assert.That(Movement.Velocity.x, Is.Zero);
            Assert.That(Movement.Velocity.y, Is.LessThan(0f));
        }

        [UnityTest] public IEnumerator ActualEnemyFsmDefersItsMovementDuringKnockbackAndDeathCancelsIt()
        {
            Set(enemyDefinition,"fsm",AssetDatabase.LoadAssetAtPath<ActionPlatformer.Units.Fsm.GroundUnitFsmDefinition>(
                "Assets/_Game/Data/Fsm/PatrolEnemyFsm.asset"));
            var actor=CreateEnemy(8f); yield return null;
            var movement=actor.GetComponent<GroundMovement2D>();
            movement.ApplyKnockback(6f,24f,.35f); actor.ApplyDamage(1);
            yield return null; yield return Step; yield return null;
            Assert.That(movement.IsForcedMoving, Is.True);
            Assert.That(movement.Velocity.x, Is.InRange(.1f,5.99f));
            Assert.That(actor.Owner.Fsm.CurrentState.GetType().Name, Is.EqualTo("HitState"));
            actor.ApplyDamage(actor.CurrentHealth); yield return null; yield return null;
            Assert.That(movement.IsForcedMoving, Is.False);
            Assert.That(movement.Velocity.x, Is.Zero);
        }

        [UnityTest] public IEnumerator LiveTuningThreeHitComboAppliesDecayingFinisherKnockback()
        {
            var live=AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset");
            Set(combatSettings,"windup",live.Windup); Set(combatSettings,"activeDuration",live.ActiveDuration);
            Set(combatSettings,"recovery",live.Recovery); Set(combatSettings,"slamHoverDuration",live.SlamHoverDuration);
            PlacePlayer(new Vector2(-.975f,61.32f));
            float finisherOrigin = 0f;
            for(int strike=1;strike<=3;strike++)
            {
                float origin = Movement.Position.x;
                if (strike == 3) finisherOrigin = origin;
                input.Command=new PlayerCommand { AttackPressed=true };
                float deadline=Time.realtimeSinceStartup+3f;
                while(enemy.DamageVersion<strike && Time.realtimeSinceStartup<deadline) yield return null;
                Assert.That(enemy.DamageVersion, Is.EqualTo(strike));
                Assert.That(Combat.Strike, Is.EqualTo(strike));
                if(strike<3)
                {
                    Assert.That(Mathf.Abs(Movement.Velocity.x), Is.InRange(.01f, combatSettings.LightKnockbackSpeed));
                    while(Combat.IsAttacking && Time.realtimeSinceStartup<deadline) yield return null;
                    Assert.That(Movement.Position.x-origin, Is.InRange(.02f,.35f), "Light hits leave the target in combo reach.");
                }
            }
            Assert.That(Movement.IsForcedMoving, Is.True);
            float first=Mathf.Abs(Movement.Velocity.x);
            Assert.That(first, Is.GreaterThan(0f));
            for(int i=0;i<4;i++) yield return Step;
            Assert.That(Mathf.Abs(Movement.Velocity.x), Is.LessThan(first));
            float stopDeadline = Time.realtimeSinceStartup + 2f;
            while (Movement.IsForcedMoving && Time.realtimeSinceStartup < stopDeadline) yield return null;
            Assert.That(Movement.IsForcedMoving, Is.False);
            Assert.That(Movement.Position.x-finisherOrigin, Is.InRange(2.5f,4.5f), "The finisher sends the enemy well beyond basic attack reach.");
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void KnockbackRejectsInvalidDeceleration(float value)
        {
            Set(combatSettings,"knockbackDeceleration",value);
            Assert.That(combatSettings.TryValidate(), Is.False);
            Assert.Throws<System.ArgumentOutOfRangeException>(()=>Movement.ApplyKnockback(6f,value,.35f));
        }

        [UnityTest] public IEnumerator ForcedMovementSurvivesFixedUpdatesAndStopsAfterDuration()
        {
            Movement.ApplyForcedMovement(new Vector2(6f, 10f), 0.35f);
            Vector2 before = Movement.Position;
            Movement.MoveTo(-10f, 2f); Movement.Stop();
            for (int i = 0; i < 5; i++) yield return Step;
            Assert.That(Movement.Position.x, Is.GreaterThan(before.x + 0.3f));
            Assert.That(Movement.Position.y, Is.GreaterThan(before.y + 0.3f));
            for (int i = 0; i < 18; i++) yield return Step;
            Assert.That(Movement.IsForcedMoving, Is.False);
            Assert.That(Movement.Velocity.x, Is.Zero.Within(0.01f));
        }

        [UnityTest] public IEnumerator EmergenceThroughInputLaunchesPlayerAndAllowsAirFollowup()
        {
            EnterUnderground(Time.timeAsDouble);
            float burrowX = Glitch.GroundMarkerPosition.x;
            input.Command = new PlayerCommand { AttackPressed = true };
            for (int i = 0; i < 12; i++) { yield return null; yield return Step; }
            AssertRestored();
            Assert.That(enemy.CurrentHealth, Is.EqualTo(190));
            Assert.That(player.Motor.Position.y, Is.GreaterThan(61.5f));
            Assert.That(player.GetComponent<Collider2D>().bounds.center.x, Is.EqualTo(burrowX).Within(.001f));
            Assert.That(player.Motor.Velocity.x, Is.Zero.Within(.001f));
            Assert.That(enemy.transform.position.y, Is.GreaterThan(61.2f));
            Assert.That(Combat.CanReposition(Time.timeAsDouble), Is.True);
            input.Command = new PlayerCommand
            {
                AimScreenPosition = camera.WorldToScreenPoint(enemy.transform.position + Vector3.left * 0.3f),
                GlitchPressed = true
            };
            yield return null; yield return Step; yield return null;
            Assert.That(Glitch.SuccessVersion, Is.EqualTo(2));
            Assert.That(Glitch.IsUnderground, Is.False);
        }

        [UnityTest] public IEnumerator ShiftBindingHoldFiresOnceAndDisabledInputIsEmpty()
        {
            var background = InputSystem.settings.backgroundBehavior;
            var editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            Keyboard keyboard = null; Mouse mouse = null;
            var reader = new PlayerInputReader(player.GetComponent<PlayerInput>());
            try
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                // Devices added before IgnoreFocus can start disabled in a background Editor.
                keyboard = InputSystem.AddDevice<Keyboard>(); mouse = InputSystem.AddDevice<Mouse>();
                Assert.That(keyboard.enabled, Is.True);
                var component = player.GetComponent<PlayerInput>();
                component.enabled = false; component.enabled = true;
                component.SwitchCurrentControlScheme("Keyboard&Mouse", keyboard, mouse);
                var action = component.actions.FindAction("Glitch", true);
                Assert.That(action.enabled, Is.True);
                Assert.That(action.controls.Count, Is.GreaterThan(0));
                // Flush synthetic modifier events explicitly, just as the existing binding tests do.
                // Feed the sampled command through the normal PlayerUnit input-source boundary.
                InputSystem.QueueStateEvent(mouse, new MouseState { position = camera.WorldToScreenPoint(enemy.transform.position + Vector3.left * 0.3f) });
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
                InputSystem.Update();
                Assert.That(keyboard.leftShiftKey.isPressed, Is.True);
                input.Command = reader.Sample();
                Assert.That(input.Command.HasAim, Is.True);
                Assert.That(input.Command.GlitchPressed, Is.True);
                // A held key in subsequent input updates must not become another request.
                for (int i = 0; i < 8; i++)
                {
                    InputSystem.Update();
                    Assert.That(reader.Sample().GlitchPressed, Is.False);
                }
                yield return null; yield return Step; yield return null;
                Assert.That(Glitch.SuccessVersion, Is.EqualTo(1));
                component.DeactivateInput();
                Assert.That(new PlayerInputReader(component).Sample(), Is.EqualTo(default(PlayerCommand)));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); InputSystem.Update();
                component.ActivateInput();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
                InputSystem.Update(); input.Command = reader.Sample();
                Assert.That(input.Command.GlitchPressed, Is.True);
                yield return null; yield return Step; yield return null;
                Assert.That(Glitch.SuccessVersion, Is.EqualTo(2));
            }
            finally
            {
                player.SetInputSource(input);
                if (mouse != null) InputSystem.RemoveDevice(mouse);
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        [UnityTest] public IEnumerator VisualShowsAttackAreaAndUndergroundMarkerAndRestores()
        {
            var visual = player.transform.Find("Visual");
            Vector3 originalVisualPosition = visual.localPosition;
            Set(combatSettings, "activeDuration", 0.4f);
            PlacePlayer(new Vector2(-0.975f, 61.32f));
            Assert.That(Combat.TryAttack(enemy, 1f, false, Time.timeAsDouble), Is.True);
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Combat.Phase != PlayerAttackPhase.Active && Time.realtimeSinceStartup < deadline) yield return null;
            yield return null;
            Assert.That(visual.Find("Attack area").GetComponent<SpriteRenderer>().enabled, Is.True);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return Capture("Attack");
            Combat.Reset(); PlacePlayer(new Vector2(-3f, 61.32f));
            EnterUnderground(Time.timeAsDouble); yield return null; yield return null;
            Assert.That(visual.GetComponent<SpriteRenderer>().enabled, Is.False);
            Assert.That(visual.Find("Underground marker").GetComponent<SpriteRenderer>().enabled, Is.True);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return Capture("Underground");
            Glitch.CancelUnderground(); yield return null; yield return null;
            Assert.That(visual.GetComponent<SpriteRenderer>().enabled, Is.True);
            Assert.That(visual.Find("Underground marker").GetComponent<SpriteRenderer>().enabled, Is.False);
            Assert.That(visual.localPosition, Is.EqualTo(originalVisualPosition));
        }

        private IEnumerator Capture(string name, Vector2? aimWorld = null)
        {
            foreach (var item in created)
            {
                if (!(item is GameObject go) || go == null || go.name != "Glitch test obstacle" || go.transform.childCount != 0) continue;
                var drawing = new GameObject("Test floor drawing"); drawing.transform.SetParent(go.transform, false);
                var sprite = drawing.AddComponent<SpriteRenderer>();
                sprite.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/Block.png");
                sprite.sharedMaterial = player.transform.Find("Visual").GetComponent<SpriteRenderer>().sharedMaterial;
                sprite.color = new Color(0.25f, 0.3f, 0.4f);
                Vector2 size = go.GetComponent<BoxCollider2D>().size;
                drawing.transform.localScale = new Vector3(size.x / sprite.sprite.bounds.size.x, size.y / sprite.sprite.bounds.size.y, 1f);
            }
            var texture = new RenderTexture(800, 450, 24);
            var image = new Texture2D(800, 450, TextureFormat.RGB24, false);
            camera.transform.position = new Vector3(0f, 61.6f, -10f); camera.orthographicSize = 2.6f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.07f, 0.09f, 0.14f);
            camera.targetTexture = texture; camera.enabled = true;
            if (aimWorld.HasValue)
                input.Command = new PlayerCommand { HasAim = true, AimScreenPosition = camera.WorldToScreenPoint(aimWorld.Value) };
            yield return null; yield return null;
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = texture;
                image.ReadPixels(new Rect(0, 0, 800, 450), 0, 0); image.Apply();
                string directory = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Library/PrototypeValidation"));
                System.IO.Directory.CreateDirectory(directory);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, "Glitch" + name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous; camera.targetTexture = null; camera.enabled = false;
                texture.Release(); Object.Destroy(texture); Object.Destroy(image);
            }
        }
    }
}
#endif
