#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using ActionPlatformer.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ActionPlatformer.Tests
{
    public sealed class PlayerVisualTests
    {
        private readonly List<Object> created = new List<Object>();
        private sealed class State : IPlayerActionState, ICharacterMotionState
        {
            public Vector2 Velocity { get; set; }
            public bool IsGrounded { get; set; } = true;
            public GlitchPreview GlitchPreview => default;
            public float GlitchMaxDistance => 0f;
            public bool IsUnderground { get; set; }
            public bool CanEmerge { get; set; } = true;
            public Vector2 UndergroundPosition => Vector2.down;
            public Vector2 GroundMarkerPosition => Vector2.zero;
            public float Facing { get; set; } = 1f;
            public PlayerAttackPhase AttackPhase { get; set; }
            public PlayerAttackPresentation AttackPresentation { get; set; }
            public PlayerReactionPresentation ReactionPresentation { get; set; }
            public PlayerGlitchPresentation GlitchPresentation { get; set; }
            public Bounds AttackBounds { get; set; } = new Bounds(Vector3.right, Vector3.one);
            public PlayerShockwave Shockwave => default;
            public ShieldPresentation ShieldPresentation { get; set; }
            public ChargePresentation ChargePresentation { get; set; }
            public HoldPresentation HoldPresentation { get; set; }
            public Vector2 StrongDirection { get; set; }
            public ClingPresentation ClingPresentation { get; set; }
            public bool HasLockOn { get; set; }
        }

        private PlayerVisual Visual(State state, Vector3 position = default)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player.prefab");
            var holder = new GameObject("Player visual test"); holder.SetActive(false); created.Add(holder);
            var go = Object.Instantiate(prefab.transform.Find("Visual").gameObject, holder.transform);
            go.transform.localPosition = Vector3.zero;
            holder.transform.position = position;
            var visual = go.GetComponent<PlayerVisual>(); visual.Initialize(state, state);
            holder.SetActive(true);
            return visual;
        }
        private static void Attack(State state, PlayerAttack kind, int strike, bool airborne, PlayerAttackPhase phase, float progress = 0f)
        {
            state.IsGrounded = !airborne;
            state.AttackPhase = phase;
            state.AttackPresentation = new PlayerAttackPresentation { Kind = kind, Strike = strike,
                Airborne = airborne, PhaseProgress = progress,
                Version = state.AttackPresentation.Version + (phase == PlayerAttackPhase.Windup ||
                    state.AttackPresentation.Kind != kind || state.AttackPresentation.Version == 0 ? 1u : 0u),
                StartedAt = state.AttackPresentation.StartedAt + (phase == PlayerAttackPhase.Windup ? .6 : 0) };
        }
        private static IEnumerator RenderFrame() { yield return null; yield return null; }
        private static void AssertFrame(PlayerVisual visual, string animation, string sprite)
        {
            Assert.That(visual.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName(animation), Is.True, animation);
            Assert.That(visual.GetComponent<SpriteRenderer>().sprite.name, Is.EqualTo(sprite));
        }
        // The sprite keys of a player clip (reaction clips are 1 s long, so a key's time is its progress).
        private static ObjectReferenceKeyframe[] SpriteKeys(PlayerVisual visual, string clipName)
        {
            foreach (var clip in visual.GetComponent<Animator>().runtimeAnimatorController.animationClips)
                if (clip.name == clipName)
                    return AnimationUtility.GetObjectReferenceCurve(clip, AnimationUtility.GetObjectReferenceCurveBindings(clip)[0]);
            Assert.Fail("No clip " + clipName); return null;
        }
        [TearDown] public void Cleanup()
        {
            for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        private static SpriteRenderer Ring(PlayerVisual visual, string name)
        {
            foreach (var renderer in visual.GetComponentsInChildren<SpriteRenderer>(true))
                if (renderer.name == name) return renderer;
            Assert.Fail("no renderer " + name);
            return null;
        }

        [UnityTest] public IEnumerator ShieldRingShowsOnlyWhileActive()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            var ring = Ring(visual, "Shield ring");
            Assert.That(ring.enabled, Is.False);
            state.ShieldPresentation = new ShieldPresentation { Active = true, Remaining01 = 1f };
            yield return RenderFrame();
            Assert.That(ring.enabled, Is.True);
            state.ShieldPresentation = default;
            yield return RenderFrame();
            Assert.That(ring.enabled, Is.False);
        }

        [UnityTest] public IEnumerator BurstRingAppearsOnceAndDisappears()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            var ring = Ring(visual, "Shield burst");
            Assert.That(ring.enabled, Is.False);
            state.ShieldPresentation = new ShieldPresentation { BurstVersion = 1u, BurstCenter = Vector2.zero, BurstRadius = 2.5f };
            yield return null;
            yield return null;
            Assert.That(ring.enabled, Is.True);
            yield return new WaitForSecondsRealtime(.3f);
            yield return RenderFrame();
            Assert.That(ring.enabled, Is.False);
        }

        private static ActionPlatformer.Presentation.PlayerVfxProfile Profile =>
            AssetDatabase.LoadAssetAtPath<ActionPlatformer.Presentation.PlayerVfxProfile>("Assets/_Game/Data/Presentation/PlayerVfx.asset");

        // 2026-11-30 (user): no charge arrow any more. Glitch energy is drawn into her as the charge fills, then her outline
        // glows in the glitch colors (teal and red) once releasing would strike.
        [UnityTest] public IEnumerator ChargeGathersEnergyThenTheOutlineGlows()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            var gather = Ring(visual, "Charge gather");
            var sprite = visual.GetComponent<SpriteRenderer>();
            var frames = Profile.ChargeGatherFrames;
            var block = new MaterialPropertyBlock();
            Assert.That(gather.enabled, Is.False);
            state.ChargePresentation = new ChargePresentation { Active = true, Progress = .5f, Gather = .2f, Direction = Vector2.right };
            yield return RenderFrame();
            Assert.That(gather.enabled, Is.True, "energy gathers while it charges");
            Assert.That(gather.sprite, Is.SameAs(frames[(int)(.2f * frames.Length)]));
            sprite.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_OutlineWidth"), Is.EqualTo(0f), "no outline before it is full");
            state.ChargePresentation = new ChargePresentation { Active = true, Progress = .95f, Gather = .9f, Direction = Vector2.right };
            yield return RenderFrame();
            Assert.That(gather.sprite, Is.SameAs(frames[(int)(.9f * frames.Length)]), "picked by how far it filled");
            state.ChargePresentation = new ChargePresentation { Active = true, Ready = true, Progress = 1f, Gather = 1f, Direction = Vector2.up };
            yield return RenderFrame();
            Assert.That(gather.enabled, Is.False, "the outline takes over");
            sprite.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_OutlineWidth"), Is.GreaterThan(0f));
            Assert.That(block.GetFloat("_OutlineSplit"), Is.EqualTo(1f), "two-tone");
            Color first = block.GetColor("_OutlineColor"), second = block.GetColor("_OutlineColor2");
            Assert.That(first.g > first.r && first.b > first.r, Is.True, "teal");
            Assert.That(second.r > second.g && second.r > second.b, Is.True, "red");
            yield return new WaitForSecondsRealtime(.2f);
            yield return RenderFrame();
            sprite.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_OutlineWidth"), Is.EqualTo(1f), "the 2 px pop settles into a 1 px rim");
            state.ChargePresentation = default;
            yield return RenderFrame();
            sprite.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_OutlineWidth"), Is.EqualTo(0f));
            Assert.That(block.GetFloat("_OutlineSplit"), Is.EqualTo(0f));
        }

        // 2026-12-06 (user: 화살표 그냥 없애봐): the gold aim arrow restored after the spec audit was taken out again; a
        // ready charge shows the glitch outline only, nothing drawn toward where the strike throws.
        [UnityTest] public IEnumerator TheReadyChargeDrawsNoAimArrow()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            state.ChargePresentation = new ChargePresentation { Active = true, Ready = true, Progress = 1f, Gather = 1f,
                Direction = new Vector2(.866f, .5f) };
            yield return RenderFrame();
            foreach (var renderer in visual.GetComponentsInChildren<SpriteRenderer>(true))
                Assert.That(renderer.name, Does.Not.StartWith("Charge arrow"), "no aim arrow on a ready charge");
        }

        // 2026-12-03 (user: 잡고 던지기할 때 기존에 주황색 vfx 제거): holding and throwing an enemy draw no gold aim
        // arrow any more; nothing is drawn toward where a click throws.
        [UnityTest] public IEnumerator HoldingAndThrowingDrawNoAimArrow()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            state.HoldPresentation = new HoldPresentation { Holding = true, Direction = Vector2.up };
            yield return RenderFrame();
            foreach (var renderer in visual.GetComponentsInChildren<SpriteRenderer>(true))
                Assert.That(renderer.name, Does.Not.StartWith("Throw arrow"), "no aim arrow while holding");
            state.HoldPresentation = new HoldPresentation { Holding = false, ThrowVersion = 1, ThrownAt = Time.timeAsDouble };
            yield return RenderFrame();
            foreach (var renderer in visual.GetComponentsInChildren<SpriteRenderer>(true))
                Assert.That(renderer.name, Does.Not.StartWith("Throw arrow"), "nor when it is thrown");
        }

        private static bool InAnimation(PlayerVisual visual, string name) =>
            visual.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName(name);

        // 2026-12-01 (animation session): settling and starting bridges play once, then give way; moving cuts a settling
        // one short straight into the run, stopping cuts the start, and landing while moving runs out of its own landing
        // frame (12-02) into the run.
        [UnityTest] public IEnumerator SettleAndStartBridgesPlayOnceAndGiveWayToMovement()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "Idle"), Is.True);
            state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "RunStart"), Is.True, "idle into the run");
            yield return new WaitForSeconds(.1f); yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True);
            state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "RunStop"), Is.True, "stopping from a run");
            yield return new WaitForSeconds(.2f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");
            state.Velocity = new Vector2(5f, 0f);
            yield return new WaitForSeconds(.1f); yield return null;
            state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "RunStop"), Is.True);
            state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True, "moving again cuts the stop straight into the run");
            state.Velocity = Vector2.zero;
            yield return new WaitForSeconds(.25f); yield return null;
            state.IsGrounded = false;
            yield return RenderFrame();   // plain locomotion changes through the animator's own transitions
            Assert.That(InAnimation(visual, "Fall"), Is.True);
            state.IsGrounded = true;
            yield return null;
            Assert.That(InAnimation(visual, "LandIdle"), Is.True, "landing standing still");
            state.IsGrounded = false;
            yield return null;
            Assert.That(InAnimation(visual, "Fall"), Is.True, "a jump or fall cuts it");
            yield return RenderFrame();
            state.Velocity = new Vector2(5f, 0f); state.IsGrounded = true;
            yield return null;
            Assert.That(InAnimation(visual, "LandRun"), Is.True, "landing while moving");
            yield return new WaitForSeconds(.1f); yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True, "then runs");
        }

        // 2026-12-01: a ground attack that ends standing still gathers the legs and lowers the sword (it breaks up), with
        // the return of the swing it was (the first swing's for the others); moving goes to the run.
        [UnityTest] public IEnumerator AGroundSwingEndsWithTheSwordReturnUnlessMoving()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            uint version = 50;
            // Ground swings show the combo's own swing (12-02): strike 1 the first, strike 2 the second.
            int strike = 0;
            IEnumerator EndSwing(PlayerAttack kind, double startedAt, string pose, string settle)
            {
                state.IsGrounded = true;
                state.AttackPhase = PlayerAttackPhase.Recovery;
                strike = strike % 2 + 1;
                state.AttackPresentation = new PlayerAttackPresentation { Kind = kind, Strike = strike, Version = ++version,
                    StartedAt = startedAt, PhaseProgress = .9f };
                yield return RenderFrame();
                Assert.That(InAnimation(visual, pose), Is.True, pose);
                state.AttackPhase = PlayerAttackPhase.Ready;
                yield return null;
                Assert.That(InAnimation(visual, settle), Is.True, settle + " after " + pose);
            }
            double now = Time.timeAsDouble;
            yield return EndSwing(PlayerAttack.Side, now, "Attack1", "ReturnIdle1");
            yield return EndSwing(PlayerAttack.Side, now + .2, "Attack2", "ReturnIdle2");   // the combo's second swing
            yield return new WaitForSeconds(.35f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");
            yield return EndSwing(PlayerAttack.Strong, Time.timeAsDouble, "Strike", "ReturnStrike");
            yield return new WaitForSeconds(.35f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True);
            Attack(state, PlayerAttack.Side, 2, false, PlayerAttackPhase.Recovery, .9f);
            yield return RenderFrame();
            state.AttackPhase = PlayerAttackPhase.Ready;
            yield return null;
            state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True, "moving cuts the return");
            Attack(state, PlayerAttack.Side, 2, false, PlayerAttackPhase.Recovery, .9f);
            yield return RenderFrame();
            state.AttackPhase = PlayerAttackPhase.Ready;
            yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True, "ending while moving runs at once");
        }

        // 2026-12-02 (animation session, user: 1·2·3타 휘두르기): a quick 1-2-3 on the ground plays Attack1, Attack2 and the
        // finisher's own spin (wind and turn in the windup, ring slash on the hit, no trail over it), which returns through
        // its own return; the next combo opens on the first swing again.
        [UnityTest] public IEnumerator TheGroundFinisherSpinsAndReturnsThroughItsOwnReturn()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            var slash = visual.EffectsRoot.Find("Basic attack slash").GetComponent<SpriteRenderer>();
            double t = Time.timeAsDouble;
            void Swing(int strike, PlayerAttackPhase phase, float progress, uint version, double at)
            {
                state.IsGrounded = true; state.AttackPhase = phase;
                state.AttackPresentation = new PlayerAttackPresentation { Kind = PlayerAttack.Side, Strike = strike, Finisher = strike == 3,
                    Version = version, StartedAt = at, PhaseProgress = progress };
            }
            Swing(1, PlayerAttackPhase.Active, .5f, 300, t); yield return RenderFrame();
            Assert.That(InAnimation(visual, "Attack1"), Is.True);
            Swing(2, PlayerAttackPhase.Active, .5f, 301, t + .2); yield return RenderFrame();
            Assert.That(InAnimation(visual, "Attack2"), Is.True);
            Swing(3, PlayerAttackPhase.Windup, .2f, 302, t + .4); yield return RenderFrame();
            AssertFrame(visual, "Attack3", "hero_smear_ground3_01");
            Swing(3, PlayerAttackPhase.Windup, .8f, 302, t + .4); yield return RenderFrame();
            AssertFrame(visual, "Attack3", "hero_smear_ground3_02");
            // The ring is an effect (12-02, like the first and second swings): the sprite holds its end pose from the hit.
            Swing(3, PlayerAttackPhase.Active, .1f, 302, t + .4); yield return RenderFrame();
            AssertFrame(visual, "Attack3", "hero_smear_ground3_05");
            Assert.That(slash.enabled, Is.False, "no trail");
            bool ring = false;
            foreach (var renderer in visual.EffectsRoot.GetComponentsInChildren<SpriteRenderer>())
                ring |= renderer.enabled && renderer.name.StartsWith("Ground arc") && renderer.sprite.name.StartsWith("hero-slash-ground3-arc-");
            Assert.That(ring, Is.True, "the spin's ring");
            Swing(3, PlayerAttackPhase.Active, .9f, 302, t + .4); yield return RenderFrame();
            AssertFrame(visual, "Attack3", "hero_smear_ground3_05");
            Swing(3, PlayerAttackPhase.Recovery, .5f, 302, t + .4); yield return RenderFrame();
            AssertFrame(visual, "Attack3", "hero_smear_ground3_05");
            state.AttackPhase = PlayerAttackPhase.Ready;
            yield return null;
            Assert.That(InAnimation(visual, "ReturnSpin"), Is.True, "its own return");
            yield return new WaitForSeconds(.35f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");
            // Within 0.4 s of the spin the next combo still opens on the first swing (the alternation starts over).
            Swing(1, PlayerAttackPhase.Active, .5f, 303, t + .6); yield return RenderFrame();
            Assert.That(InAnimation(visual, "Attack1"), Is.True, "a new combo opens on the first swing");
            bool firstArc = false;
            foreach (var renderer in visual.EffectsRoot.GetComponentsInChildren<SpriteRenderer>())
                firstArc |= renderer.enabled && renderer.name.StartsWith("Ground arc") && renderer.sprite.name.StartsWith("hero-slash-ground1-arc-");
            Assert.That(firstArc, Is.True, "and draws the first swing's crescent");
        }

        // 2026-12-02 (animation session): landing on the move runs out of the landing (one frame) into the run; the jump's
        // pose topping out breaks into the fall through the apex; turning in the air turns through the front.
        [UnityTest] public IEnumerator LandingOnTheMoveRunsOutOfTheLanding()
        {
            var state = new State { IsGrounded = false, Velocity = new Vector2(5f, -6f) }; var visual = Visual(state);
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "Fall"), Is.True);
            state.IsGrounded = true; state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "LandRun"), Is.True, "landing on the move");
            yield return new WaitForSeconds(.1f); yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True, "then the run");
            state.IsGrounded = false; state.Velocity = new Vector2(5f, -6f);
            yield return RenderFrame();
            state.IsGrounded = true; state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "LandRun"), Is.True);
            state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "LandRun"), Is.False, "stopping cuts it");
            state.IsGrounded = false; state.Velocity = new Vector2(0f, -6f);
            yield return RenderFrame();
            state.IsGrounded = true; state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "LandIdle"), Is.True, "landing standing still keeps its own landing");
        }

        [UnityTest] public IEnumerator TheJumpTopsOutThroughTheApex()
        {
            var state = new State { IsGrounded = false, Velocity = new Vector2(0f, 8f) }; var visual = Visual(state);
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "Jump"), Is.True);
            state.Velocity = new Vector2(0f, -.5f);
            yield return null;
            Assert.That(InAnimation(visual, "JumpApex"), Is.True, "topping out");
            yield return new WaitForSeconds(.16f); yield return null;
            Assert.That(InAnimation(visual, "Fall"), Is.True, "then the fall");
            // Landing cuts it.
            state.Velocity = new Vector2(0f, 8f); yield return RenderFrame();
            state.Velocity = new Vector2(0f, -.5f); yield return null;
            Assert.That(InAnimation(visual, "JumpApex"), Is.True);
            state.IsGrounded = true; state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "LandIdle"), Is.True, "landing cuts the apex");
            // A fall that never rose has no apex.
            state.IsGrounded = false; state.Velocity = new Vector2(0f, -3f);
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "JumpApex"), Is.False);
        }

        // 2026-12-02 (user: vfx도 따라가야함): the lift's arch, drawn by the lift and the emergence, rides on her as she rises;
        // the other crescents stay where their swing struck.
        [UnityTest] public IEnumerator TheLiftArchRidesOnHerWhileOtherCrescentsStay()
        {
            var state = new State(); var visual = Visual(state, new Vector3(0f, 50f, 0f));
            var holder = visual.transform.parent;
            yield return RenderFrame();
            SpriteRenderer Playing() => System.Array.Find(new[] { visual.EffectsRoot.Find("Ground arc 0").GetComponent<SpriteRenderer>(),
                visual.EffectsRoot.Find("Ground arc 1").GetComponent<SpriteRenderer>() }, a => a.enabled);
            foreach (var (kind, rides) in new[] { (PlayerAttack.Lift, true), (PlayerAttack.Emergence, true), (PlayerAttack.Side, false) })
            {
                yield return new WaitForSeconds(.5f);   // the last crescent plays out
                holder.position = new Vector3(0f, 50f, 0f);
                Attack(state, kind, 1, false, PlayerAttackPhase.Windup, .5f);
                yield return RenderFrame();
                Attack(state, kind, 1, false, PlayerAttackPhase.Active, .2f);
                yield return RenderFrame();
                var arc = Playing();
                Assert.That(arc, Is.Not.Null, kind + " draws its crescent");
                float startY = arc.transform.position.y;
                holder.position = new Vector3(0f, 52f, 0f);
                yield return null;
                Assert.That(arc.transform.position.y - startY, Is.EqualTo(rides ? 2f : 0f).Within(.01f),
                    rides ? kind + ": the arch rises with her" : kind + ": the crescent stays where it struck");
                Attack(state, kind, 1, false, PlayerAttackPhase.Ready);
            }
        }

        // 2026-12-02 (front-on kneeling landing): the slam's landing blade rises through her middle and is drawn in front of
        // everything, covering her (12-02 night, user: vfx가 제일 앞단에 보이게); the other crescents just in front of her.
        [UnityTest] public IEnumerator TheSlamBladeIsDrawnInFrontOfEverything()
        {
            var state = new State(); var visual = Visual(state);
            var sprite = visual.GetComponent<SpriteRenderer>();
            yield return RenderFrame();
            SpriteRenderer Playing() => System.Array.Find(new[] { visual.EffectsRoot.Find("Ground arc 0").GetComponent<SpriteRenderer>(),
                visual.EffectsRoot.Find("Ground arc 1").GetComponent<SpriteRenderer>() }, a => a.enabled);
            Attack(state, PlayerAttack.Slam, 1, true, PlayerAttackPhase.Windup);
            yield return RenderFrame();
            Attack(state, PlayerAttack.Slam, 1, true, PlayerAttackPhase.Descending);
            yield return RenderFrame();
            Attack(state, PlayerAttack.Slam, 1, false, PlayerAttackPhase.Active, .2f);
            yield return RenderFrame();
            AssertFrame(visual, "SlamLand", "hero_slam_land_front");
            var blade = Playing();
            Assert.That(blade, Is.Not.Null, "the landing blade");
            Assert.That(blade.sortingOrder, Is.GreaterThan(sprite.sortingOrder), "in front of her");
            int bladeOrder = blade.sortingOrder;
            Attack(state, PlayerAttack.Slam, 1, false, PlayerAttackPhase.Ready);
            yield return new WaitForSeconds(.5f);   // the blade plays out
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Windup, .5f);
            yield return RenderFrame();
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Active, .2f);
            yield return RenderFrame();
            var crescent = Playing();
            Assert.That(crescent, Is.Not.Null);
            Assert.That(crescent.sortingOrder, Is.GreaterThan(sprite.sortingOrder), "a ground swing's crescent in front of her");
            Assert.That(bladeOrder, Is.GreaterThan(crescent.sortingOrder), "the slam's blade above even the other crescents");
        }

        [UnityTest] public IEnumerator TurningInTheAirPlaysTheAirTurn()
        {
            var state = new State { IsGrounded = false, Velocity = new Vector2(0f, -3f) }; var visual = Visual(state);
            var sprite = visual.GetComponent<SpriteRenderer>();
            var animator = visual.GetComponent<Animator>();
            yield return RenderFrame();
            state.Facing = -1f;
            yield return null;
            Assert.That(InAnimation(visual, "AirTurn"), Is.True, "turning in the air");
            Assert.That(sprite.flipX, Is.True, "with the new facing's flip");
            yield return new WaitForSeconds(.12f); yield return null;
            Assert.That(InAnimation(visual, "Fall"), Is.True, "then the fall");
            state.Facing = 1f;
            yield return null;
            yield return new WaitForSeconds(.04f);
            state.Facing = -1f;
            yield return null;
            Assert.That(InAnimation(visual, "AirTurn"), Is.True);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.LessThan(.5f), "turning back restarts it");
            state.IsGrounded = true; state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "LandIdle"), Is.True, "landing cuts it");
            state.IsGrounded = false; state.Velocity = new Vector2(0f, -3f);
            yield return RenderFrame();
            state.Facing = 1f;
            state.GlitchPresentation = new PlayerGlitchPresentation { Version = state.GlitchPresentation.Version + 1 };
            yield return null;
            Assert.That(InAnimation(visual, "AirTurn"), Is.False, "a glitch's arrival facing is no turn");
            Attack(state, PlayerAttack.Air, 1, true, PlayerAttackPhase.Windup);
            state.Facing = -1f;
            yield return null;
            Assert.That(InAnimation(visual, "AirTurn"), Is.False, "an attack's facing is no turn");
        }

        // 2026-12-01: a fresh combo's first ground swing opens with an entry bridge from idle or the run, only in the first
        // 40 ms of its windup; later combo hits and air swings never do.
        [UnityTest] public IEnumerator EntryBridgesOpenOnlyAFreshFirstGroundSwing()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            uint version = 10;
            void Swing(int strike, bool airborne, double startedAt)
            {
                state.IsGrounded = !airborne;
                state.AttackPhase = PlayerAttackPhase.Windup;
                state.AttackPresentation = new PlayerAttackPresentation { Kind = airborne ? PlayerAttack.Air : PlayerAttack.Side,
                    Strike = strike, Airborne = airborne, Version = version, StartedAt = startedAt };
            }
            Swing(1, false, Time.timeAsDouble);
            yield return null;
            Assert.That(InAnimation(visual, "IdleToAttack"), Is.True, "from idle");
            Swing(1, false, Time.timeAsDouble - .05);
            yield return null;
            Assert.That(InAnimation(visual, "Attack1"), Is.True, "past 40 ms: the swing's own windup");
            state.AttackPhase = PlayerAttackPhase.Ready; state.Velocity = new Vector2(5f, 0f);
            yield return new WaitForSeconds(.2f); yield return null;
            version++; Swing(1, false, Time.timeAsDouble);
            yield return null;
            Assert.That(InAnimation(visual, "RunToAttack"), Is.True, "from the run");
            state.AttackPhase = PlayerAttackPhase.Ready; state.Velocity = Vector2.zero;
            yield return new WaitForSeconds(.3f); yield return null;
            version++; Swing(2, false, Time.timeAsDouble);
            yield return null;
            Assert.That(InAnimation(visual, "IdleToAttack") || InAnimation(visual, "RunToAttack"), Is.False, "not a combo's later hit");
            state.AttackPhase = PlayerAttackPhase.Ready;
            yield return new WaitForSeconds(.3f); yield return null;
            version++; Swing(1, true, Time.timeAsDouble);
            yield return null;
            Assert.That(InAnimation(visual, "IdleToAttack") || InAnimation(visual, "RunToAttack"), Is.False, "not in the air");
        }

        // 2026-12-01 evening (animation session): a lift that never rose ends with its own return. The slam's kneeling landing
        // shows only while it strikes: its recovery already plays its return (two frames, the sword lowered then gone; 12-02
        // night, user), which runs on into idle.
        [UnityTest] public IEnumerator TheSlamAndTheLiftEndWithTheirOwnReturns()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            Attack(state, PlayerAttack.Slam, 1, false, PlayerAttackPhase.Active, .5f);
            yield return RenderFrame();
            AssertFrame(visual, "SlamLand", "hero_slam_land_front");
            Attack(state, PlayerAttack.Slam, 1, false, PlayerAttackPhase.Recovery, .1f);
            yield return RenderFrame();
            AssertFrame(visual, "ReturnSlam", "hero_bridge_return_slam_03");
            state.AttackPhase = PlayerAttackPhase.Ready;
            yield return new WaitForSeconds(.35f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");
            foreach (var (kind, pose, settle) in new[] { (PlayerAttack.Lift, "Lift", "ReturnLift") })
            {
                Attack(state, kind, 1, false, PlayerAttackPhase.Recovery, .9f);
                yield return RenderFrame();
                Assert.That(InAnimation(visual, pose), Is.True, pose);
                state.AttackPhase = PlayerAttackPhase.Ready;
                yield return null;
                Assert.That(InAnimation(visual, settle), Is.True, settle + " after " + pose);
                yield return new WaitForSeconds(.35f); yield return null;
                Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");
            }
        }

        // 2026-12-02 (animation session): an air swing that ends on the ground lands into its own return (AirAttack1 and 3
        // share the first, AirAttack2 its own) instead of the ground lunge's; moving cuts it into the run.
        [UnityTest] public IEnumerator AirSwingsEndingOnTheGroundLandIntoTheirOwnReturn()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            uint version = 90;
            // Air swings show the combo's own swing (12-02): strike 2 the second, the others the first.
            IEnumerator EndOnGround(double startedAt, string pose, string settle, int strike = 1)
            {
                state.IsGrounded = true; state.Velocity = Vector2.zero;
                state.AttackPhase = PlayerAttackPhase.Recovery;
                state.AttackPresentation = new PlayerAttackPresentation { Kind = PlayerAttack.Air, Strike = strike, Airborne = true,
                    Version = ++version, StartedAt = startedAt, PhaseProgress = .9f };
                yield return RenderFrame();
                Assert.That(InAnimation(visual, pose), Is.True, pose);
                state.AttackPhase = PlayerAttackPhase.Ready;
                yield return null;
                Assert.That(InAnimation(visual, settle), Is.True, settle + " after " + pose);
            }
            double now = Time.timeAsDouble;
            yield return EndOnGround(now, "AirAttack1", "ReturnAir1");
            yield return EndOnGround(now + .2, "AirAttack2", "ReturnAir2", 2);   // the combo's second swing
            yield return new WaitForSeconds(.35f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");
            yield return new WaitForSeconds(.5f);
            yield return EndOnGround(Time.timeAsDouble, "AirAttack1", "ReturnAir1");
            state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True, "moving cuts it");
        }

        // 2026-12-01 evening: an air swing that ends in the air breaks its sword into the fall (AirAttack1 and 3 share the
        // first, AirAttack2 its own), then falls; landing, a glitch, an attack or hanging cut it. Since 12-02 the emergence
        // swings the lift's motion and, like the lift, goes straight to the fall.
        [UnityTest] public IEnumerator SwingsEndingInTheAirBreakTheirSwordIntoTheFall()
        {
            var state = new State { IsGrounded = false }; var visual = Visual(state);
            yield return RenderFrame();
            uint version = 70;
            IEnumerator EndInAir(PlayerAttack kind, double startedAt, string pose, string fall, int strike = 1)
            {
                state.IsGrounded = false; state.Velocity = new Vector2(0f, -3f);
                state.AttackPhase = PlayerAttackPhase.Recovery;
                state.AttackPresentation = new PlayerAttackPresentation { Kind = kind, Strike = strike, Airborne = true,
                    Version = ++version, StartedAt = startedAt, PhaseProgress = .9f };
                yield return RenderFrame();
                Assert.That(InAnimation(visual, pose), Is.True, pose);
                state.AttackPhase = PlayerAttackPhase.Ready;
                yield return null;
                Assert.That(InAnimation(visual, fall), Is.True, fall + " after " + pose);
            }
            double now = Time.timeAsDouble;
            yield return EndInAir(PlayerAttack.Air, now, "AirAttack1", "AirFall1");
            yield return EndInAir(PlayerAttack.Air, now + .2, "AirAttack2", "AirFall2", 2);   // the combo's second swing
            yield return new WaitForSeconds(.2f); yield return null;
            Assert.That(InAnimation(visual, "Fall"), Is.True, "then the fall");
            yield return EndInAir(PlayerAttack.Emergence, Time.timeAsDouble, "Lift", "Fall");
            yield return new WaitForSeconds(.12f); yield return null;
            Assert.That(InAnimation(visual, "Fall"), Is.True);

            yield return new WaitForSeconds(.5f);
            yield return EndInAir(PlayerAttack.Air, Time.timeAsDouble, "AirAttack1", "AirFall1");
            state.IsGrounded = true; state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "LandIdle"), Is.True, "landing cuts it into the landing");
            yield return new WaitForSeconds(.5f);
            yield return EndInAir(PlayerAttack.Air, Time.timeAsDouble, "AirAttack1", "AirFall1");
            state.GlitchPresentation = new PlayerGlitchPresentation { Version = state.GlitchPresentation.Version + 1 };
            yield return null;
            Assert.That(InAnimation(visual, "Fall"), Is.True, "a glitch cuts it");
            yield return new WaitForSeconds(.5f);
            yield return EndInAir(PlayerAttack.Air, Time.timeAsDouble, "AirAttack1", "AirFall1");
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.right };
            yield return null;
            Assert.That(InAnimation(visual, "WallCling"), Is.True, "hanging cuts it");
            state.ClingPresentation = default;
            yield return new WaitForSeconds(.5f);
            yield return EndInAir(PlayerAttack.Air, Time.timeAsDouble, "AirAttack1", "AirFall1");
            Attack(state, PlayerAttack.Air, 1, true, PlayerAttackPhase.Windup);
            yield return null;
            Assert.That(InAnimation(visual, "AirFall1"), Is.False, "an attack cuts it");
        }

        // 2026-12-01 evening: turning round on the ground plays the turn (standing or running, by the previous frame),
        // with the new facing's flip; turning back restarts it, and a jump or glitch cuts it. Never in the air.
        [UnityTest] public IEnumerator TurningRoundOnTheGroundPlaysTheTurn()
        {
            var state = new State(); var visual = Visual(state);
            var sprite = visual.GetComponent<SpriteRenderer>();
            var animator = visual.GetComponent<Animator>();
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "Idle"), Is.True);
            state.Facing = -1f;
            yield return null;
            Assert.That(InAnimation(visual, "TurnIdle"), Is.True, "standing still");
            Assert.That(sprite.flipX, Is.True, "with the new facing's flip");
            yield return new WaitForSeconds(.15f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");

            state.Velocity = new Vector2(-5f, 0f);
            yield return new WaitForSeconds(.15f); yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True);
            state.Facing = 1f;
            yield return null;
            Assert.That(InAnimation(visual, "TurnRun"), Is.True, "reversing a run");
            state.Velocity = new Vector2(5f, 0f);
            yield return new WaitForSeconds(.05f); yield return null;
            Assert.That(InAnimation(visual, "TurnRun"), Is.True, "the run carries on under it");
            state.Facing = -1f;
            yield return null;
            Assert.That(InAnimation(visual, "TurnRun"), Is.True);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.LessThan(.35f), "turning back restarts it");
            yield return new WaitForSeconds(.15f); yield return null;
            Assert.That(InAnimation(visual, "Run"), Is.True, "then the run");

            state.Velocity = Vector2.zero;
            yield return new WaitForSeconds(.3f); yield return null;
            state.Facing = 1f;
            yield return null;
            Assert.That(InAnimation(visual, "TurnIdle"), Is.True);
            state.IsGrounded = false;
            yield return null;
            Assert.That(InAnimation(visual, "TurnIdle"), Is.False, "a jump cuts it");
            state.Facing = -1f;
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "TurnIdle") || InAnimation(visual, "TurnRun"), Is.False, "never in the air");
            state.IsGrounded = true;
            yield return new WaitForSeconds(.3f); yield return null;
            state.Facing = 1f;
            state.GlitchPresentation = new PlayerGlitchPresentation { Version = state.GlitchPresentation.Version + 1 };
            yield return null;
            Assert.That(InAnimation(visual, "TurnIdle"), Is.False, "a glitch's arrival facing is no turn");
        }

        // 2026-12-01 night (animation session): on the ground, picking up an enemy plays once into the holding loop, and
        // a throw plays once into idle, from the click (through its wind-up, while the enemy is still held). Holding on
        // the move runs with it held up (user: run legs + holding upper body); in the air the usual jump and fall show.
        // Moving or leaving the ground ends a throw's pose.
        [UnityTest] public IEnumerator PickingUpHoldingAndThrowingShowTheirPoses()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            state.HoldPresentation = new HoldPresentation { Holding = true, GrabbedAt = Time.timeAsDouble };
            yield return null;
            Assert.That(InAnimation(visual, "Grab"), Is.True, "picking up");
            yield return new WaitForSeconds(.4f); yield return null;
            Assert.That(InAnimation(visual, "Hold"), Is.True, "then holding");
            yield return new WaitForSeconds(.7f); yield return null;
            Assert.That(InAnimation(visual, "Hold"), Is.True, "the hold loops");
            state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "HoldRun"), Is.True, "running while holding");
            state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "Hold"), Is.True, "standing again holds");
            state.IsGrounded = false;
            yield return null;
            Assert.That(InAnimation(visual, "Hold"), Is.False, "not in the air");
            state.IsGrounded = true;
            yield return null;

            double grabbed = state.HoldPresentation.GrabbedAt;
            state.HoldPresentation = new HoldPresentation { Holding = true, GrabbedAt = grabbed, ThrowVersion = 1,
                ThrownAt = Time.timeAsDouble };
            yield return null;
            Assert.That(InAnimation(visual, "Throw"), Is.True, "the throw winds up while the enemy is still in hand");
            state.HoldPresentation = new HoldPresentation { GrabbedAt = grabbed, ThrowVersion = 1,
                ThrownAt = state.HoldPresentation.ThrownAt };
            yield return null;
            Assert.That(InAnimation(visual, "Throw"), Is.True, "and goes on once it has left"); 
            yield return new WaitForSeconds(.6f); yield return null;
            Assert.That(InAnimation(visual, "Idle"), Is.True, "then idle");
            state.HoldPresentation = new HoldPresentation { ThrowVersion = 2, ThrownAt = Time.timeAsDouble };
            yield return null;
            Assert.That(InAnimation(visual, "Throw"), Is.True);
            state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "Throw"), Is.False, "moving ends it");
            state.Velocity = Vector2.zero;
            yield return null;
            Assert.That(InAnimation(visual, "Throw"), Is.False, "and it does not come back");
        }

        // 2026-12-01 night (animation session): locked on and moving against the facing on the ground plays the backward
        // jog, flipped with the facing; moving the way she faces, without a lock-on or in the air, it does not.
        [UnityTest] public IEnumerator BackpedalingUnderALockOnPlaysTheBackwardJog()
        {
            var state = new State(); var visual = Visual(state);
            var sprite = visual.GetComponent<SpriteRenderer>();
            yield return RenderFrame();
            state.HasLockOn = true; state.Facing = 1f; state.Velocity = new Vector2(-5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "BackJog"), Is.True, "backpedaling to the left, facing right");
            Assert.That(sprite.flipX, Is.False, "drawn facing right");
            state.Facing = -1f; state.Velocity = new Vector2(5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "BackJog"), Is.True, "the other way");
            Assert.That(sprite.flipX, Is.True, "flipped with the facing");
            state.Velocity = new Vector2(-5f, 0f);
            yield return null;
            Assert.That(InAnimation(visual, "BackJog"), Is.False, "moving the way she faces runs");
            state.Velocity = new Vector2(5f, 0f); state.HasLockOn = false;
            yield return null;
            Assert.That(InAnimation(visual, "BackJog"), Is.False, "no lock-on, no backward jog");
            state.HasLockOn = true; state.IsGrounded = false;
            yield return null;
            Assert.That(InAnimation(visual, "BackJog"), Is.False, "not in the air");
        }

        // 2026-11-30 (user): the charged strike has its own pose: the windup frame, then the end pose held through the hit
        // and recovery. 2026-12-06 (user: 강타 방향에 따른 애니메이션 전환): aimed 25° or more up it borrows the lift's rising
        // cut, aimed 25° or more down in the air the first air swing's downward cut (down on the ground keeps its own), and
        // ends like the swing it borrowed.
        [UnityTest] public IEnumerator TheStrongStrikePoseFollowsItsAim()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            var down = new Vector2(1f, -1f).normalized; var up = new Vector2(1f, 1.5f).normalized;
            foreach (var (direction, airborne, pose, windup, hit) in new[] {
                (Vector2.right, false, "Strike", "hero_strike_01", "hero_strike_02"),
                (Vector2.right, true, "Strike", "hero_strike_01", "hero_strike_02"),
                (down, false, "Strike", "hero_strike_01", "hero_strike_02"),
                (up, false, "Lift", "hero_smear_lift_01", "hero_smear_lift_04"),
                (up, true, "Lift", "hero_smear_lift_01", "hero_smear_lift_04"),
                (down, true, "AirAttack1", "hero_smear_air1_01", "hero_smear_air1_04") })
            {
                string because = $" ({direction}, {(airborne ? "air" : "ground")})";
                state.StrongDirection = direction;
                Attack(state, PlayerAttack.Strong, 1, airborne, PlayerAttackPhase.Windup, .5f);
                yield return RenderFrame();
                Assert.That(InAnimation(visual, pose), Is.True, pose + " windup" + because);
                Assert.That(visual.GetComponent<SpriteRenderer>().sprite.name, Is.EqualTo(windup), "windup" + because);
                Attack(state, PlayerAttack.Strong, 1, airborne, PlayerAttackPhase.Active, .5f);
                yield return RenderFrame();
                Assert.That(visual.GetComponent<SpriteRenderer>().sprite.name, Is.EqualTo(hit), "hit" + because);
                Attack(state, PlayerAttack.Strong, 1, airborne, PlayerAttackPhase.Recovery, .9f);
                yield return RenderFrame();
                Assert.That(InAnimation(visual, pose), Is.True, pose + " recovery" + because);
                Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Ready);
                yield return RenderFrame();
            }
            // Ending standing on the ground, each returns like the swing it borrowed.
            foreach (var (direction, airborne, settle) in new[] {
                (Vector2.right, false, "ReturnStrike"), (up, false, "ReturnLift"), (down, true, "ReturnAir1") })
            {
                yield return new WaitForSeconds(.4f);
                state.StrongDirection = direction;
                Attack(state, PlayerAttack.Strong, 1, airborne, PlayerAttackPhase.Windup, .5f);
                Attack(state, PlayerAttack.Strong, 1, airborne, PlayerAttackPhase.Recovery, .9f);
                yield return RenderFrame();
                state.IsGrounded = true; state.AttackPhase = PlayerAttackPhase.Ready;
                yield return null;
                Assert.That(InAnimation(visual, settle), Is.True, settle + " after a strike " + direction);
            }
        }

        // 2026-12-06 강타 공중전 (Task 8): until her own charging pose is drawn, a showing charge holds the strike's windup
        // frame, standing or in the air, building or full. A swing still running keeps its own pose and running on the
        // ground keeps the run; when the charge goes, so does the pose.
        [UnityTest] public IEnumerator ChargingShowsTheStrikeWindup()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            state.ChargePresentation = new ChargePresentation { Active = true, Progress = .4f, Gather = .3f, Direction = Vector2.right };
            yield return RenderFrame();
            AssertFrame(visual, "Strike", "hero_strike_01");
            state.ChargePresentation = new ChargePresentation { Active = true, Ready = true, Progress = 1f, Gather = 1f, Direction = Vector2.right };
            yield return RenderFrame();
            AssertFrame(visual, "Strike", "hero_strike_01");
            state.IsGrounded = false;
            yield return RenderFrame();
            AssertFrame(visual, "Strike", "hero_strike_01");
            Attack(state, PlayerAttack.Air, 1, true, PlayerAttackPhase.Recovery, .5f);
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "AirAttack1"), Is.True, "the swing still running keeps its pose");
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Ready);
            state.Velocity = new Vector2(5f, 0f);
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "Strike"), Is.False, "running on the ground keeps the run");
            state.Velocity = Vector2.zero;
            yield return RenderFrame();
            AssertFrame(visual, "Strike", "hero_strike_01");
            state.ChargePresentation = default;
            yield return RenderFrame();
            Assert.That(InAnimation(visual, "Strike"), Is.False, "the charge over, the pose goes");
            // 12-06 (강타 방향에 따른 애니메이션 전환): the windup of the swing the aim will borrow.
            state.ChargePresentation = new ChargePresentation { Active = true, Ready = true, Progress = 1f, Gather = 1f,
                Direction = new Vector2(1f, 1.5f).normalized };
            yield return RenderFrame();
            AssertFrame(visual, "Lift", "hero_smear_lift_01");
            state.IsGrounded = false;
            state.ChargePresentation = new ChargePresentation { Active = true, Ready = true, Progress = 1f, Gather = 1f,
                Direction = new Vector2(1f, -1f).normalized };
            yield return RenderFrame();
            AssertFrame(visual, "AirAttack1", "hero_smear_air1_01");
            state.IsGrounded = true;
            yield return RenderFrame();
            AssertFrame(visual, "Strike", "hero_strike_01");
        }

        // 2026-11-30: hanging on a wall (still / sliding down / sprinting up) and on a ceiling (still / crawling) has its
        // own pose.
        [UnityTest] public IEnumerator ClingingShowsTheWallAndCeilingPoses()
        {
            var state = new State { IsGrounded = false }; var visual = Visual(state);
            var animator = visual.GetComponent<Animator>();
            yield return RenderFrame();
            bool InState(string name) => animator.GetCurrentAnimatorStateInfo(0).IsName(name);
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.right };
            yield return RenderFrame();
            Assert.That(InState("WallCling"), Is.True, "still on a wall");
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.right, Motion = -.1f };
            yield return RenderFrame();
            Assert.That(InState("WallSlide"), Is.True, "sliding down");
            var sprite = visual.GetComponent<SpriteRenderer>();
            Assert.That(sprite.flipX, Is.False, "wall on the left: as drawn");
            state.Facing = 1f;
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.left };
            yield return RenderFrame();
            Assert.That(sprite.flipX, Is.True, "wall on the right: mirrored, whatever the facing");
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.right, Motion = .1f };
            yield return RenderFrame();
            Assert.That(InState("WallSprint"), Is.True, "sprinting up");
            Assert.That(animator.speed, Is.EqualTo(1f), "six frames a cut, whatever the climb speed");
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.right, Motion = .3f };
            yield return RenderFrame();
            Assert.That(animator.speed, Is.EqualTo(1f), "a faster climb does not speed it up");
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.down };
            yield return RenderFrame();
            Assert.That(InState("CeilingHang"), Is.True, "still on a ceiling");
            Assert.That(animator.speed, Is.EqualTo(1f), "other poses at their own pace");
            state.Facing = 1f;
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.down, Motion = -.1f };
            yield return RenderFrame();
            Assert.That(InState("CeilingCrawl"), Is.True, "crawling along the ceiling");
            Assert.That(sprite.flipX, Is.True, "drawn moving right: mirrored crawling left, whatever the facing");
            Assert.That(animator.speed, Is.EqualTo(.1f / Time.fixedDeltaTime / 2.1f).Within(.01f), "played at the real crawl");
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.down, Motion = .1f };
            yield return RenderFrame();
            Assert.That(sprite.flipX, Is.False, "crawling right: as drawn");
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.down };
            yield return RenderFrame();
            Assert.That(InState("CeilingHang"), Is.True, "stopped: hanging again");
            state.ClingPresentation = default;
            yield return RenderFrame(); yield return RenderFrame();
            Assert.That(InState("Fall"), Is.True, "let go");
        }

        // 2026-12-03 (animation session, user: 벽타기 중 끝에서 위로 올라가는 애님): climbing over the top of a wall plays
        // the one-hand ledge vault by the climb's progress. Its body motion is drawn in the frames, so the sprite stays
        // pinned to the corner (the wall face 11.5 px beside the pivot, the top 13 px above it) while the body moves on
        // underneath, mirrored for a wall on the right, and is put back on the body afterwards without a landing crouch.
        [UnityTest] public IEnumerator TheLedgeVaultPlaysPinnedToTheCorner()
        {
            var state = new State { IsGrounded = false, Facing = -1f }; var visual = Visual(state, new Vector3(10f, 5f, 0f));
            var animator = visual.GetComponent<Animator>(); var sprite = visual.GetComponent<SpriteRenderer>();
            var holder = visual.transform.parent;
            yield return RenderFrame();
            bool InState(string name) => animator.GetCurrentAnimatorStateInfo(0).IsName(name);
            void AssertAt(Vector2 expected, string because)
            {
                Assert.That(visual.transform.position.x, Is.EqualTo(expected.x).Within(1e-4f), because);
                Assert.That(visual.transform.position.y, Is.EqualTo(expected.y).Within(1e-4f), because);
            }
            // The wall on her left (its face at x 9.5, its top at y 5.6).
            var ledge = new Vector2(9.5f, 5.6f);
            var pinned = new Vector2(ledge.x + 11.5f / 24f, ledge.y - 13f / 24f);
            foreach (var (progress, cut) in new[] { (.1f, 1), (.4f, 2), (.99f, 3) })
            {
                state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.right, Motion = .1f,
                    Vaulting = true, VaultProgress = progress, Ledge = ledge };
                holder.position += new Vector3(-.2f, .4f, 0f);   // the body moves on underneath
                yield return RenderFrame();
                Assert.That(InState("LedgeVault"), Is.True, "vaulting at " + progress);
                Assert.That(animator.GetFloat("ActionTime"), Is.EqualTo(progress).Within(1e-4f));
                Assert.That(sprite.sprite.name, Is.EqualTo($"hero_ledge_vault_{cut:00}"), "the cut at " + progress);
                Assert.That(sprite.flipX, Is.False, "the wall on the left: as drawn");
                AssertAt(pinned, "pinned to the corner at " + progress);
            }
            // Done: standing on the top, the sprite back on the body, straight into idle.
            state.ClingPresentation = default;
            state.IsGrounded = true;
            yield return RenderFrame();
            Assert.That(visual.transform.localPosition, Is.EqualTo(Vector3.zero), "back on the body");
            Assert.That(InState("LandIdle"), Is.False, "no landing crouch after the vault");
            Assert.That(InAnimation(visual, "Idle"), Is.True, "idle");
            // The wall on her right: mirrored, pinned on the other side of the face.
            state.IsGrounded = false;
            state.Facing = 1f;
            state.ClingPresentation = new ClingPresentation { Clinging = true, Normal = Vector2.left, Motion = .1f,
                Vaulting = true, VaultProgress = .3f, Ledge = new Vector2(12f, 5.6f) };
            yield return RenderFrame();
            Assert.That(sprite.flipX, Is.True, "the wall on the right: mirrored");
            AssertAt(new Vector2(12f - 11.5f / 24f, 5.6f - 13f / 24f), "pinned to the right-hand corner");
        }

        // 2026-11-30 (user): the charged strike draws its own long crescent from the end of the windup. It stays where it
        // was cut, faces the way she struck, and plays to its end even after the attack is over.
        [UnityTest] public IEnumerator StrongStrikeDrawsItsLongCrescentPastTheAttack()
        {
            var state = new State(); var visual = Visual(state, new Vector3(3f, 0f, 0f));
            yield return RenderFrame();
            var strong = visual.EffectsRoot.Find("Strong slash").GetComponent<SpriteRenderer>();
            var slash = visual.EffectsRoot.Find("Basic attack slash").GetComponent<SpriteRenderer>();
            var frames = Profile.StrongSlashFrames;
            state.Facing = -1f; state.StrongDirection = Vector2.left;
            Attack(state, PlayerAttack.Strong, 1, false, PlayerAttackPhase.Windup, .5f);
            yield return RenderFrame();
            Assert.That(strong.enabled, Is.False, "nothing while she winds up");
            Attack(state, PlayerAttack.Strong, 1, false, PlayerAttackPhase.Active, .3f);
            yield return RenderFrame();
            Assert.That(strong.enabled, Is.True);
            CollectionAssert.Contains(frames, strong.sprite);
            Assert.That(strong.flipX, Is.True, "faces the way she struck");
            Assert.That(slash.enabled, Is.False, "the swing's own trail is not drawn");
            Vector2 cut = strong.transform.position;
            Assert.That(Vector2.Distance(cut, visual.transform.position), Is.LessThan(.001f), "on her pivot");
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Ready);
            visual.transform.parent.position += Vector3.right * 2f;   // she moves on (a glitch chase)
            yield return RenderFrame();
            Assert.That(strong.enabled, Is.True, "outlasts the attack");
            Assert.That(Vector2.Distance(strong.transform.position, cut), Is.LessThan(.001f), "stays where it was cut");
            yield return new WaitForSeconds(frames.Length / Profile.StrongSlashFps + .1f);
            yield return RenderFrame();
            Assert.That(strong.enabled, Is.False, "gone after its frames");
        }

        // 2026-12-06 (user: 강타 방향에 따른 애니메이션 전환, 검기도 같이): aimed down in the air the strike borrows the first
        // air swing's pose and draws that swing's crescent. Aimed up it borrows the lift's pose but draws its own rising
        // crescent (user, same day: 위쪽 강타 검기 vfx를 어울리게 새로 만들어봐), like the level one: on the strike's renderer,
        // where she stood, facing as she faced, not the lift's arch. (Its hit area stays the strike's own.)
        [UnityTest] public IEnumerator AStrikeAimedUpOrDownDrawsTheCrescentOfItsCut()
        {
            var state = new State(); var visual = Visual(state, new Vector3(3f, 0f, 0f));
            yield return RenderFrame();
            var strong = visual.EffectsRoot.Find("Strong slash").GetComponent<SpriteRenderer>();
            var slash = visual.EffectsRoot.Find("Basic attack slash").GetComponent<SpriteRenderer>();
            var arcs = new[] { visual.EffectsRoot.Find("Ground arc 0").GetComponent<SpriteRenderer>(),
                visual.EffectsRoot.Find("Ground arc 1").GetComponent<SpriteRenderer>() };
            SpriteRenderer Drawing(string swing) => System.Array.Find(arcs, a => a.enabled && a.sprite.name.StartsWith("hero-slash-" + swing + "-arc-"));
            void Strike(Vector2 direction, bool airborne, PlayerAttackPhase phase, float progress)
            {
                state.StrongDirection = direction;
                Attack(state, PlayerAttack.Strong, 1, airborne, phase, progress);
            }
            // Aimed up, facing left: the rising crescent, mirrored, where she struck.
            var up = new Vector2(-1f, 1.5f).normalized;
            state.Facing = -1f;
            Strike(up, false, PlayerAttackPhase.Windup, .5f);
            yield return RenderFrame();
            Strike(up, false, PlayerAttackPhase.Active, .3f);
            yield return RenderFrame();
            Assert.That(strong.enabled, Is.True, "the strike draws its own crescent aimed up");
            CollectionAssert.Contains(Profile.StrongUpSlashFrames, strong.sprite, "the rising one");
            Assert.That(strong.flipX, Is.True, "faces the way she struck");
            Assert.That(Vector2.Distance(strong.transform.position, visual.transform.position), Is.LessThan(.001f), "on her pivot");
            Assert.That(Drawing("lift"), Is.Null, "not the lift's arch");
            Assert.That(slash.enabled, Is.False, "nor a trail");
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Ready);
            yield return new WaitForSeconds(Profile.StrongUpSlashFrames.Length / Profile.StrongSlashFps + .1f);
            yield return RenderFrame();
            Assert.That(strong.enabled, Is.False, "played out");
            // Aimed down in the air: the first air swing's crescent.
            var down = new Vector2(1f, -1f).normalized;
            state.Facing = 1f;
            Strike(down, true, PlayerAttackPhase.Windup, .5f);
            yield return RenderFrame();
            Strike(down, true, PlayerAttackPhase.Active, .3f);
            yield return RenderFrame();
            Assert.That(Drawing("ground1"), Is.Not.Null, "the first air swing's crescent");
            Assert.That(strong.enabled, Is.False, "not the strike's own");
            Assert.That(slash.enabled, Is.False, "nor a trail");
        }

        // 2026-12-02 (animation session, user: 강타처럼, 절반 크기): the ground combo's first and second swings draw their
        // crescent like the strong strike (from the end of the windup, where she stood, facing as she faced, played out
        // there past the swing), at half its size; their sprites hold the windup frame, then the end pose. No trail.
        [UnityTest] public IEnumerator GroundSwingsDrawTheirCrescentInsteadOfATrail()
        {
            var state = new State(); var visual = Visual(state, new Vector3(3f, 0f, 0f));
            yield return RenderFrame();
            var slash = visual.EffectsRoot.Find("Basic attack slash").GetComponent<SpriteRenderer>();
            var arcs = new[] { visual.EffectsRoot.Find("Ground arc 0").GetComponent<SpriteRenderer>(),
                visual.EffectsRoot.Find("Ground arc 1").GetComponent<SpriteRenderer>() };
            int Showing() => (arcs[0].enabled ? 1 : 0) + (arcs[1].enabled ? 1 : 0);
            SpriteRenderer Drawing(string swing) => System.Array.Find(arcs, a => a.enabled && a.sprite.name.StartsWith("hero-slash-" + swing + "-arc-"));
            double t = Time.timeAsDouble - 1;   // past the entry bridge's 40 ms
            void Swing(int strike, PlayerAttackPhase phase, float progress, uint version, double at)
            {
                state.IsGrounded = true; state.AttackPhase = phase;
                state.AttackPresentation = new PlayerAttackPresentation { Kind = PlayerAttack.Side, Strike = strike, Finisher = strike == 3,
                    Version = version, StartedAt = at, PhaseProgress = progress };
            }
            state.Facing = -1f;
            Swing(1, PlayerAttackPhase.Windup, .5f, 500, t);
            yield return RenderFrame();
            AssertFrame(visual, "Attack1", "hero_smear_ground1_01");
            Assert.That(Showing(), Is.Zero, "nothing while she winds up");
            Swing(1, PlayerAttackPhase.Active, .3f, 500, t);
            yield return RenderFrame();
            AssertFrame(visual, "Attack1", "hero_smear_ground1_04");
            var first = Drawing("ground1");
            Assert.That(first, Is.Not.Null, "the first swing's crescent");
            Assert.That(first.flipX, Is.True, "faces the way she struck");
            Assert.That(Vector2.Distance(first.transform.position, visual.transform.position), Is.LessThan(.001f), "on her pivot");
            Assert.That(first.transform.lossyScale.x, Is.EqualTo(1f).Within(1e-4f), "drawn at its own pixel size");
            Assert.That(first.sprite.pixelsPerUnit, Is.EqualTo(48f));
            Assert.That(slash.enabled, Is.False, "no trail over it");
            Vector2 cut = first.transform.position;
            visual.transform.parent.position += Vector3.right * .45f;   // the next swing steps forward
            Swing(2, PlayerAttackPhase.Active, .3f, 501, t + .2);
            yield return RenderFrame();
            AssertFrame(visual, "Attack2", "hero_smear_ground2_04");
            var second = Drawing("ground2");
            Assert.That(second, Is.Not.Null, "the second swing's crescent");
            Assert.That(first.enabled && first.sprite.name.StartsWith("hero-slash-ground1-arc-"), Is.True, "the first plays on");
            Assert.That(Vector2.Distance(first.transform.position, cut), Is.LessThan(.001f), "where it was cut");
            Assert.That(slash.enabled, Is.False);
            Swing(3, PlayerAttackPhase.Active, .3f, 502, t + .4);
            yield return RenderFrame();
            Assert.That(Drawing("ground3"), Is.Not.Null, "the finisher's spin draws its ring");
            Assert.That(slash.enabled, Is.False);
            state.AttackPhase = PlayerAttackPhase.Ready;
            yield return new WaitForSeconds(Profile.GroundArcFrames(0).Length / Profile.GroundArcFps + .1f);
            yield return RenderFrame();
            Assert.That(Showing(), Is.Zero, "gone after their frames");
            // A hit clears a running crescent.
            Swing(1, PlayerAttackPhase.Active, .3f, 503, t + 5);
            yield return RenderFrame();
            Assert.That(Showing(), Is.EqualTo(1));
            state.AttackPhase = PlayerAttackPhase.Ready;
            state.ReactionPresentation = new PlayerReactionPresentation { Kind = PlayerReaction.Hit, Version = 7 };
            yield return RenderFrame();
            Assert.That(Showing(), Is.Zero, "a hit clears it");
        }

        // 2026-12-02 (user: 검기 없는 공격모션들에 이제 검기 추가하자): every other sword swing draws its crescent like the ground
        // combo, instead of the traced trail: the air swings (the first swing's art and a quick second's), the lift, the
        // emergence and the slam's landing (nothing while it hovers and dives). It starts with the hit, faces the way she
        // struck, sits on her pivot at its own pixel size, outlasts the swing, and a hit clears it.
        [UnityTest] public IEnumerator EverySwingDrawsItsCrescentInsteadOfATrail()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            var slash = visual.EffectsRoot.Find("Basic attack slash").GetComponent<SpriteRenderer>();
            var arcs = new[] { visual.EffectsRoot.Find("Ground arc 0").GetComponent<SpriteRenderer>(),
                visual.EffectsRoot.Find("Ground arc 1").GetComponent<SpriteRenderer>() };
            SpriteRenderer Drawing(string label) => System.Array.Find(arcs, a => a.enabled && a.sprite.name.StartsWith("hero-slash-" + label + "-arc-"));
            uint version = 1000;
            double at = 100;
            foreach (float facing in new[] { -1f, 1f })
            // Air swings 1 and 3 draw ground 1's crescent (user: 공중 1,3타는 지상 1타꺼 써); the second its own.
            foreach (var (kind, label, quick) in new[] { (PlayerAttack.Air, "ground1", false), (PlayerAttack.Air, "air2", true),
                (PlayerAttack.Lift, "lift", false), (PlayerAttack.Emergence, "lift", false), (PlayerAttack.Slam, "slam", false) })
            {
                state.Facing = facing;
                bool airborne = kind == PlayerAttack.Air || kind == PlayerAttack.Slam;
                // The combo's second air swing plays the second swing's art and draws its crescent.
                at += quick ? .2 : 5;
                version++;
                void Phase(PlayerAttackPhase phase, float progress)
                {
                    state.IsGrounded = !airborne || phase == PlayerAttackPhase.Active || phase == PlayerAttackPhase.Recovery && kind == PlayerAttack.Slam;
                    if (kind == PlayerAttack.Air) state.IsGrounded = false;
                    state.AttackPhase = phase;
                    state.AttackPresentation = new PlayerAttackPresentation { Kind = kind, Strike = quick ? 2 : 1, Airborne = kind == PlayerAttack.Air,
                        Version = version, StartedAt = at, PhaseProgress = progress };
                }
                if (!quick)
                {
                    // The emergence draws the lift's arch (12-02): let the lift's own arch play out before it winds up.
                    float waited = 0f;
                    while (Drawing(label) != null && waited < 1f) { yield return null; waited += Time.deltaTime; }
                    Phase(PlayerAttackPhase.Windup, .5f);
                    yield return RenderFrame();
                    Assert.That(Drawing(label), Is.Null, label + ": nothing while she winds up");
                }
                if (kind == PlayerAttack.Slam)
                {
                    Phase(PlayerAttackPhase.Descending, .5f);
                    yield return RenderFrame();
                    Assert.That(Drawing(label), Is.Null, "the dive draws none");
                }
                Phase(PlayerAttackPhase.Active, .3f);
                yield return RenderFrame();
                var arc = Drawing(label);
                Assert.That(arc, Is.Not.Null, label + "'s crescent");
                Assert.That(arc.flipX, Is.EqualTo(facing < 0f), "faces the way she struck");
                Assert.That(Vector2.Distance(arc.transform.position, visual.transform.position), Is.LessThan(.001f), "on her pivot");
                Assert.That(arc.transform.lossyScale.x, Is.EqualTo(1f).Within(1e-4f), "at its own pixel size");
                Assert.That(arc.sprite.pixelsPerUnit, Is.EqualTo(48f));
                Assert.That(slash.enabled, Is.False, "no traced trail");
                Phase(PlayerAttackPhase.Recovery, .5f);
                yield return RenderFrame();
                Assert.That(slash.enabled, Is.False);
                state.AttackPhase = PlayerAttackPhase.Ready;
                yield return RenderFrame();
                Assert.That(Drawing(label), Is.Not.Null, "it outlasts the swing");
            }
            // A hit clears the running crescents.
            state.ReactionPresentation = new PlayerReactionPresentation { Kind = PlayerReaction.Hit, Version = 1 };
            yield return RenderFrame();
            Assert.That(arcs[0].enabled || arcs[1].enabled, Is.False, "a hit clears them");
            state.ReactionPresentation = default; state.IsUnderground = true;
            yield return RenderFrame(); Assert.That(slash.enabled, Is.False);
        }

        // 2026-12-03 (user: 글리치 시 시작 -> 끝 위치로 이어지는 선 vfx 제거): a teleport bursts at the departure and the
        // arrival at once and draws nothing between them (no streak, no row of sparks along the path). The bursts finish
        // even during a pause and clear when the visual is disabled or she dies.
        [UnityTest] public IEnumerator AGlitchBurstsAtBothEndsWithNoLineBetween()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            var root = visual.EffectsRoot;
            Assert.That(root.Find("Glitch streak"), Is.Null, "no streak renderer");
            var sparks = new List<SpriteRenderer>();
            foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
                if (renderer.name.StartsWith("Glitch spark ")) sparks.Add(renderer);
            Assert.That(sparks.Count, Is.EqualTo(2), "one burst for each end");
            foreach (var spark in sparks) Assert.That(spark.enabled, Is.False);
            state.IsUnderground = true;
            visual.transform.parent.position = new Vector3(20, 10, 0);
            visual.transform.parent.localScale = Vector3.one * 1.25f;
            visual.transform.parent.rotation = Quaternion.Euler(0, 0, 17);
            var from = new Vector2(-3, 2);
            foreach (var to in new[] { new Vector2(3, 4.5f), new Vector2(-3, 5), new Vector2(-4.8f, -.4f) })
            {
                state.GlitchPresentation = new PlayerGlitchPresentation {
                    Version = state.GlitchPresentation.Version + 1, From = from, To = to };
                visual.SendMessage("LateUpdate"); ActionPlatformer.Presentation.EffectsRuntime.Vfx.SendMessage("LateUpdate");
                Assert.That(sparks[0].enabled && sparks[1].enabled, Is.True, "both ends burst at once");
                Assert.That(Vector2.Distance(sparks[0].transform.position, from), Is.LessThan(.001f), "at the departure");
                Assert.That(Vector2.Distance(sparks[1].transform.position, to), Is.LessThan(.001f), "at the arrival");
                float until = Time.realtimeSinceStartup + .3f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>())
                    {
                        if (!renderer.enabled || !renderer.name.StartsWith("Glitch")) continue;
                        Assert.That(renderer.name, Does.StartWith("Glitch spark "), "nothing else drawn for the teleport");
                        float atFrom = Vector2.Distance(renderer.transform.position, from), atTo = Vector2.Distance(renderer.transform.position, to);
                        Assert.That(Mathf.Min(atFrom, atTo), Is.LessThan(.001f), "only at the two ends, nothing along the path");
                    }
                }
            }
            float savedTime = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                yield return new WaitForSecondsRealtime(1f);
                foreach (var spark in sparks) Assert.That(spark.enabled, Is.False, "the bursts finish even during hit stop or pause");
            }
            finally { Time.timeScale = savedTime; }
            state.GlitchPresentation = new PlayerGlitchPresentation { Version = 10, From = from, To = from };
            visual.SendMessage("LateUpdate"); ActionPlatformer.Presentation.EffectsRuntime.Vfx.SendMessage("LateUpdate");
            Assert.That(sparks[0].enabled, Is.True, "a zero-length teleport plays one local burst");
            Assert.That(sparks[1].enabled, Is.False);
            state.GlitchPresentation = new PlayerGlitchPresentation { Version = 11, From = from, To = Vector2.right };
            yield return RenderFrame(); Assert.That(sparks[0].enabled, Is.True);
            visual.gameObject.SetActive(false); visual.gameObject.SetActive(true);
            yield return RenderFrame();
            foreach (var spark in sparks) Assert.That(spark.enabled, Is.False, "disabling the visual clears them");
            state.GlitchPresentation = new PlayerGlitchPresentation { Version = 12, From = Vector2.left, To = Vector2.right };
            yield return RenderFrame(); Assert.That(sparks[0].enabled, Is.True);
            state.ReactionPresentation = new PlayerReactionPresentation { Kind = PlayerReaction.Die, Version = 1 };
            yield return RenderFrame();
            foreach (var spark in sparks) Assert.That(spark.enabled, Is.False, "death clears them");
        }

        [UnityTest] public IEnumerator GroundComboAndOrdinaryAirAttacksSampleImpactAndRecovery()
        {
            var state = new State(); var visual = Visual(state);
            yield return RenderFrame();
            for (int strike = 1; strike <= 3; strike++)
            {
                // Ground swings show the combo's own swing (12-02): strike 2 the second, the others (not finishers) the first.
                string pose = strike == 2 ? "Attack2" : "Attack1", art = strike == 2 ? "hero_smear_ground2_0" : "hero_smear_ground1_0";
                Attack(state, PlayerAttack.Side, strike, false, PlayerAttackPhase.Windup);
                yield return RenderFrame(); AssertFrame(visual, pose, art + "1");
                Attack(state, PlayerAttack.Side, strike, false, PlayerAttackPhase.Active);
                yield return RenderFrame(); AssertFrame(visual, pose, art + "1");
                Attack(state, PlayerAttack.Side, strike, false, PlayerAttackPhase.Recovery, .99f);
                yield return RenderFrame(); AssertFrame(visual, pose, art + "4");
                state.Velocity = new Vector2(8f, -4f);
                string airPose = strike == 2 ? "AirAttack2" : "AirAttack1", airArt = strike == 2 ? "hero_smear_air2_0" : "hero_smear_air1_0";
                Attack(state, PlayerAttack.Air, strike, true, PlayerAttackPhase.Windup);
                yield return RenderFrame(); AssertFrame(visual, airPose, airArt + "1");
                Attack(state, PlayerAttack.Air, strike, true, PlayerAttackPhase.Active);
                yield return RenderFrame(); AssertFrame(visual, airPose, airArt + "1");
                Attack(state, PlayerAttack.Air, strike, true, PlayerAttackPhase.Recovery, .99f);
                state.IsGrounded = true; // Landing cannot restart the swing as a ground animation.
                yield return RenderFrame(); AssertFrame(visual, airPose, airArt + "4");
                state.AttackPhase = PlayerAttackPhase.Ready;
                yield return RenderFrame();
                Assert.That(visual.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True);
            }
            Assert.That(visual.transform.Find("Attack area").GetComponent<SpriteRenderer>().enabled, Is.False);
            Assert.That(visual.transform.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(visual.GetComponent<Animator>().applyRootMotion, Is.False);
        }

        [UnityTest] public IEnumerator SlamUsesHoldLoopLandingAndInterruptionsRestoreLocomotion()
        {
            var state = new State(); var visual = Visual(state); var animator = visual.GetComponent<Animator>();
            Attack(state, PlayerAttack.Slam, 1, true, PlayerAttackPhase.Windup, .8f);
            yield return RenderFrame(); AssertFrame(visual, "SlamHover", "hero_slam_hover_01");
            Attack(state, PlayerAttack.Slam, 1, true, PlayerAttackPhase.Descending);
            yield return RenderFrame();
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("SlamFall"), Is.True);
            // Pixel hero (user decision 2026-11-24): she dives holding one wind-up pose, so the looping clip has one frame.
            for (int i=0; i<15; i++) { yield return new WaitForFixedUpdate(); AssertFrame(visual, "SlamFall", "hero_slam_fall_01"); }
            Attack(state, PlayerAttack.Slam, 1, false, PlayerAttackPhase.Active);
            // The landing crescent is an effect now (12-02): the sprite lands straight into its landed pose, one kneeling
            // frame held to the end (front-on landing, same day).
            yield return RenderFrame(); AssertFrame(visual, "SlamLand", "hero_slam_land_front");
            // Its recovery plays the return (12-02 night): the sword lowered first.
            Attack(state, PlayerAttack.Slam, 1, false, PlayerAttackPhase.Recovery, .8f);
            yield return RenderFrame(); AssertFrame(visual, "ReturnSlam", "hero_bridge_return_slam_03");
            Attack(state, PlayerAttack.Slam, 1, true, PlayerAttackPhase.Recovery);
            yield return RenderFrame();
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Fall"), Is.True, "No landing pose when descent timed out in midair.");
            Assert.That(animator.GetBool("ActionOverride"), Is.False);
            // The emergence swings the lift's motion (12-02, user: 띄우기 공격이랑 같은 모션).
            Attack(state, PlayerAttack.Emergence, 2, false, PlayerAttackPhase.Active);
            yield return RenderFrame(); AssertFrame(visual, "Lift", "hero_smear_lift_01");
            Attack(state, PlayerAttack.Lift, 3, false, PlayerAttackPhase.Active);
            yield return RenderFrame(); AssertFrame(visual, "Lift", "hero_smear_lift_01");
            state.IsUnderground = true;
            yield return RenderFrame(); Assert.That(visual.GetComponent<SpriteRenderer>().enabled, Is.False);
            Assert.That(animator.GetBool("ActionOverride"), Is.False);
            state.IsUnderground = false; state.AttackPhase = PlayerAttackPhase.Ready;
            yield return RenderFrame(); Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Recovery, .9f);
            yield return RenderFrame();
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Windup);
            yield return RenderFrame(); AssertFrame(visual, "Attack1", "hero_smear_ground1_01");
            visual.gameObject.SetActive(false); state.AttackPhase = PlayerAttackPhase.Ready;
            visual.gameObject.SetActive(true); yield return RenderFrame();
            Assert.That(animator.GetBool("ActionOverride"), Is.False);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
            Assert.That(visual.GetComponent<SpriteRenderer>().enabled, Is.True);
        }

        [UnityTest] public IEnumerator HitAndDieFramesOverrideAttacksAndResetCleanly()
        {
            var state = new State(); var visual = Visual(state);
            Attack(state, PlayerAttack.Side, 1, false, PlayerAttackPhase.Active);
            foreach (var kind in new[] { PlayerReaction.Hit, PlayerReaction.Die })
            {
                // Every key of the clip shows at the middle of its own progress span (36 px pixel hero: hit 2, die 3 frames).
                var keys = SpriteKeys(visual, kind.ToString());
                Assert.That(keys.Length, Is.EqualTo(kind == PlayerReaction.Hit ? 2 : 3));
                for (int i = 0; i < keys.Length; i++)
                {
                    float end = i + 1 < keys.Length ? keys[i + 1].time : 1f;
                    state.ReactionPresentation = new PlayerReactionPresentation { Kind = kind, Version = 1, HasDirection = true, Direction = Vector2.right,
                        Progress = (keys[i].time + end) / 2f };
                    yield return RenderFrame();
                    AssertFrame(visual, kind.ToString(), (kind == PlayerReaction.Hit ? "hero_hit_" : "hero_die_") + (i + 1).ToString("00"));
                }
            }
            visual.gameObject.SetActive(false);
            state.ReactionPresentation = default; state.AttackPhase = PlayerAttackPhase.Ready;
            visual.gameObject.SetActive(true); yield return RenderFrame();
            Assert.That(visual.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
            Assert.That(visual.GetComponent<Animator>().GetBool("ActionOverride"), Is.False);
        }

        [UnityTest] public IEnumerator InvulnerabilityBlinksTheSpriteButNeverWhileDying()
        {
            var state = new State(); var visual = Visual(state);
            var renderer = visual.GetComponent<SpriteRenderer>();
            state.ReactionPresentation = new PlayerReactionPresentation { Invulnerable = true };
            bool dim = false, bright = false; float until = Time.realtimeSinceStartup + .4f;
            while (Time.realtimeSinceStartup < until) { yield return RenderFrame(); dim |= renderer.color.a < .5f; bright |= renderer.color.a > .95f; }
            Assert.That(dim && bright, Is.True, "Alternates between dim and fully visible.");
            visual.SetReducedMotion(true);
            until = Time.realtimeSinceStartup + .3f; float low = 1f, high = 0f;
            while (Time.realtimeSinceStartup < until) { yield return RenderFrame(); low = Mathf.Min(low, renderer.color.a); high = Mathf.Max(high, renderer.color.a); }
            Assert.That(high - low, Is.LessThan(.001f), "Reduced motion holds a steady dim instead of flickering.");
            Assert.That(high, Is.InRange(.3f, .9f));
            visual.SetReducedMotion(false);
            state.ReactionPresentation = default; yield return RenderFrame();
            Assert.That(renderer.color.a, Is.EqualTo(1f).Within(.001f), "Fully visible once protection ends.");
            state.ReactionPresentation = new PlayerReactionPresentation { Kind = PlayerReaction.Die, Version = 1, Invulnerable = true };
            until = Time.realtimeSinceStartup + .3f; float lowest = 1f;
            while (Time.realtimeSinceStartup < until) { yield return RenderFrame(); lowest = Mathf.Min(lowest, renderer.color.a); }
            Assert.That(lowest, Is.EqualTo(1f).Within(.001f), "The death pose never blinks.");
        }

        [UnityTest] public IEnumerator AlternatingFramesSurviveTeleportAndNewAttacksOverrideHitPose()
        {
            var state = new State(); var visual = Visual(state);
            state.AttackPhase = PlayerAttackPhase.Active;
            state.AttackPresentation = new PlayerAttackPresentation { Kind = PlayerAttack.Side, Strike = 1, Version = 1, StartedAt = 10 };
            yield return RenderFrame(); AssertFrame(visual, "Attack1", "hero_smear_ground1_01");
            state.GlitchPresentation = new PlayerGlitchPresentation { Version = 1, From = Vector2.left, To = Vector2.right };
            state.AttackPresentation = new PlayerAttackPresentation { Kind = PlayerAttack.Side, Strike = 2, Version = 2, StartedAt = 10.2 };
            yield return RenderFrame(); AssertFrame(visual, "Attack2", "hero_smear_ground2_01");
            Assert.That(visual.EffectsRoot.Find("Basic attack slash").GetComponent<SpriteRenderer>().flipY, Is.False,
                "Combo VFX uses authored strike directions independently of animation A/B.");
            state.ReactionPresentation = new PlayerReactionPresentation { Kind = PlayerReaction.Hit, Version = 1,
                HasDirection = true, Direction = Vector2.right, Progress = .4f };
            yield return RenderFrame(); Assert.That(visual.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Hit"), Is.True);
            Assert.That(Quaternion.Angle(visual.transform.localRotation, Quaternion.identity), Is.LessThan(.01f), "Hits never tilt the player.");
            visual.SetReducedMotion(true); yield return RenderFrame();
            state.AttackPresentation = new PlayerAttackPresentation { Kind = PlayerAttack.Side, Strike = 1, Version = 3, StartedAt = 10.3 };
            yield return RenderFrame(); AssertFrame(visual, "Attack1", "hero_smear_ground1_01");
            var properties = new MaterialPropertyBlock(); visual.GetComponent<SpriteRenderer>().GetPropertyBlock(properties);
            Assert.That(properties.GetFloat("_OutlineWidth"), Is.GreaterThan(0), "Reduced motion preserves the damage outline.");
            state.ReactionPresentation = new PlayerReactionPresentation { Kind = PlayerReaction.Die, Version = 2 };
            yield return RenderFrame(); Assert.That(visual.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Die"), Is.True);
        }

        [UnityTest] public IEnumerator CapturePresentationAtReferenceAndFullHdWithReducedMotion()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Graphics device required.");
            var states = new State[6]; var visuals = new PlayerVisual[6];
            for (int i = 0; i < 6; i++)
            {
                states[i] = new State();
                var kind = i == 2 ? PlayerAttack.Lift : i == 3 ? PlayerAttack.Slam : PlayerAttack.Side;
                states[i].AttackPhase = i == 3 ? PlayerAttackPhase.Descending : i == 4 ? PlayerAttackPhase.Ready : PlayerAttackPhase.Active;
                states[i].AttackPresentation = new PlayerAttackPresentation { Kind = kind, Version = 1, StartedAt = 10, PhaseProgress = .2f };
                if (i == 4) states[i].ReactionPresentation = new PlayerReactionPresentation {
                    Kind = PlayerReaction.Hit, Version = 1, Progress = .2f, HasDirection = true, Direction = Vector2.left };
                visuals[i] = Visual(states[i], new Vector3((i % 3) * 4 - 4, 103 - (i / 3) * 3, 0));
            }
            yield return RenderFrame();
            states[1].AttackPresentation = new PlayerAttackPresentation { Kind = PlayerAttack.Side, Version = 2, StartedAt = 10.2, PhaseProgress = .2f };
            var victim = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/PatrolEnemy.prefab"),
                new Vector3(5.1f, 100, 0), Quaternion.identity); created.Add(victim);
            victim.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            var health = victim.GetComponent<ActionPlatformer.Units.Features.UnitHealth>();
            var go = new GameObject("Presentation acceptance camera"); created.Add(go);
            var camera = go.AddComponent<Camera>(); camera.enabled = false; camera.orthographic = true;
            camera.orthographicSize = 4.1f; camera.transform.position = new Vector3(.4f, 101.5f, -10);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .1f, .15f);
            var tuning = AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/PlayerCombatTuning.asset");
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/PlayerDamageScreen.mat");
            var feedback = new PlayerImpactFeedback(tuning, camera, material);
            float savedTime = Time.timeScale, savedStep = Time.fixedDeltaTime;
            try
            {
                foreach (bool reduced in new[] { false, true })
                foreach (var size in new[] { new Vector2Int(1120, 660), new Vector2Int(1920, 1080) })
                {
                    foreach (var visual in visuals) visual.SetReducedMotion(reduced);
                    health.ApplyDamage(1);
                    visuals[5].PresentHit(new PlayerHitPresentation(1, PlayerAttack.Side, health,
                        health.GetComponent<Collider2D>().ClosestPoint(visuals[5].transform.position), Vector2.right, 1, 1, false));
                    yield return null;
                    int victimOrder = victim.GetComponentInChildren<SpriteRenderer>().sortingOrder;
                    foreach (var effect in visuals[5].GetComponentsInChildren<SpriteRenderer>())
                        if (effect.name.StartsWith("Contact ") && effect.enabled)
                            Assert.That(effect.sortingOrder, Is.EqualTo(victimOrder + 1), "Contacts must appear above the victim and below telegraphs.");
                    feedback.Reset(); feedback.ReducedMotion = reduced;
                    var basePosition = camera.transform.position;
                    double now = Time.unscaledTimeAsDouble; feedback.PlayDamage(Vector2.left, now); feedback.LateTick(now);
                    float screenPixels = Vector3.Distance(basePosition, camera.transform.position) * size.y / (2 * camera.orthographicSize);
                    Assert.That(screenPixels, Is.EqualTo(reduced ? 0 : 8f * size.y / 660f).Within(.001f), "Player damage shakes 8 reference pixels.");
                    var rt = new RenderTexture(size.x, size.y, 24); var texture = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                    var previous = RenderTexture.active;
                    try
                    {
                        camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
                        texture.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); texture.Apply();
                        System.IO.Directory.CreateDirectory("Library/PrototypeValidation");
                        System.IO.File.WriteAllBytes("Library/PrototypeValidation/GlitchPresentation-" + size.x + "-" + (reduced ? "reduced" : "normal") + ".png", texture.EncodeToPNG());
                        Vector2 cursor = camera.WorldToScreenPoint(victim.transform.position);
                        feedback.Tick(now);
                        var ray = feedback.ScreenPointToRay(cursor); var plane = new Plane(Vector3.forward, Vector3.zero);
                        Assert.That(plane.Raycast(ray, out float distance), Is.True);
                        Assert.That(Vector3.Distance(ray.GetPoint(distance), victim.transform.position), Is.LessThan(.001f));
                    }
                    finally { RenderTexture.active = previous; camera.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(texture); }
                }
            }
            finally { feedback.Dispose(); Time.timeScale = savedTime; Time.fixedDeltaTime = savedStep; }
        }

        [UnityTest] public IEnumerator CapturePlayerHitAndDieFrames()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Graphics device required.");
            for (int i=0; i<12; i++)
            {
                bool hit = i < 8; int frame = hit ? i : i-8;
                var state = new State { ReactionPresentation = new PlayerReactionPresentation {
                    Kind = hit ? PlayerReaction.Hit : PlayerReaction.Die, Version = 1, HasDirection = true, Direction = Vector2.right,
                    Progress = (frame + .1f) / (hit ? 8f : 4f) } };
                Visual(state,new Vector3(frame*1.8f-6.3f,hit?103f:100f,0f));
            }
            yield return RenderFrame();
            var go = new GameObject("Reaction capture camera"); created.Add(go);
            var camera = go.AddComponent<Camera>(); camera.enabled=false; camera.orthographic=true;
            camera.orthographicSize=3.7f; camera.transform.position=new Vector3(0f,102f,-10f);
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.08f,.1f,.15f);
            var target=new RenderTexture(1400,640,24); var texture=new Texture2D(1400,640,TextureFormat.RGB24,false);
            created.Add(target); created.Add(texture); var previous=RenderTexture.active;
            try
            {
                camera.targetTexture=target; camera.Render(); RenderTexture.active=target;
                texture.ReadPixels(new Rect(0,0,1400,640),0,0); texture.Apply();
                System.IO.Directory.CreateDirectory("Library/PrototypeValidation");
                System.IO.File.WriteAllBytes("Library/PrototypeValidation/PlayerReactions.png",texture.EncodeToPNG());
            }
            finally { RenderTexture.active=previous; camera.targetTexture=null; target.Release(); }
        }

        [UnityTest] public IEnumerator CapturePlayerAttackPresentation()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Graphics device required.");
            var kinds = new[]{PlayerAttack.Side,PlayerAttack.Side,PlayerAttack.Side,PlayerAttack.Air,PlayerAttack.Emergence,PlayerAttack.Slam,PlayerAttack.Slam,PlayerAttack.Slam};
            for (int i=0; i<8; i++)
            {
                var state = new State();
                Attack(state,kinds[i],i<3?i+1:1,i==3||i==5||i==6,
                    i==5?PlayerAttackPhase.Windup:i==6?PlayerAttackPhase.Descending:PlayerAttackPhase.Active);
                Visual(state,new Vector3((i%4)*6f-9f,102f-(i/4)*4.5f,0f));
            }
            yield return RenderFrame();
            var go = new GameObject("Player capture camera"); created.Add(go);
            var camera = go.AddComponent<Camera>(); camera.enabled=false; camera.orthographic=true;
            camera.orthographicSize=6f; camera.transform.position=new Vector3(0f,99.75f,-10f);
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.08f,.1f,.15f);
            var target = new RenderTexture(1800,900,24); var texture = new Texture2D(1800,900,TextureFormat.RGB24,false);
            created.Add(target); created.Add(texture); var previous = RenderTexture.active;
            try
            {
                camera.targetTexture=target; camera.Render(); RenderTexture.active=target;
                texture.ReadPixels(new Rect(0,0,1800,900),0,0); texture.Apply();
                System.IO.Directory.CreateDirectory("Library/PrototypeValidation");
                System.IO.File.WriteAllBytes("Library/PrototypeValidation/PlayerArtAttacks.png",texture.EncodeToPNG());
            }
            finally { RenderTexture.active=previous; camera.targetTexture=null; target.Release(); }
        }
    }
}
#endif
