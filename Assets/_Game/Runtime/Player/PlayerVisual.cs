using UnityEngine;
using ActionPlatformer.Presentation;

namespace ActionPlatformer.Player
{
    [RequireComponent(typeof(SpriteRenderer), typeof(Animator))]
    public sealed class PlayerVisual : MonoBehaviour
    {
        [Tooltip("Overlay the actual hit area while attacking (debug display).")]
        [SerializeField] private bool showAttackArea = true;
        [Tooltip("Draw the glitch's maximum distance around the player (balance testing display).")]
        [SerializeField] private bool showGlitchRange;
        [Header("Movement and contact VFX")]
        private VfxManager effects;
        private EffectOwnerHandle effectOwner;
        public Transform EffectsRoot => effects?.GetSessionRoot(effectOwner);
        private PlayerMovementObserver movementObserver;
        private uint observedGlitch;
        [SerializeField] private ActionPlatformer.Presentation.PlayerVfxProfile vfxProfile;
        [Header("Sound effects")]
        [SerializeField] private PlayerSfxDefinition soundEffects;
        private PlayerSoundEffects audioEffects;
        [Header("Damage protection blink")]
        [Tooltip("Half-period of the blink while enemy hits are ignored after a hit (real time).")]
        [SerializeField, Min(.01f)] private float damageBlinkInterval = .08f;
        [Tooltip("Sprite alpha in the blink's dim half. Reduced motion holds halfway between this and 1 instead.")]
        [SerializeField, Range(0f, 1f)] private float damageBlinkAlpha = .2f;

        private readonly System.Collections.Generic.Queue<PlayerHitPresentation> pendingHits = new System.Collections.Generic.Queue<PlayerHitPresentation>();
        private readonly PlayerAttackAlternation alternation = new PlayerAttackAlternation();
        private MaterialPropertyBlock reactionProperties;
        private Quaternion originalRotation;
        private bool reducedMotion;
        private uint landingVersion, alternationVersion, reactionAttackVersion;
        private uint observedReactionVersion;
        public void SetReducedMotion(bool value) { reducedMotion = value; }
        public void PresentHit(PlayerHitPresentation hit) => pendingHits.Enqueue(hit);
        public void PresentBlock() => audioEffects?.Blocked();
        public void PresentTransferSpark(Vector2 point) => effects?.PlayTransferSpark(effectOwner,point);
        public void PresentTransferSound() => audioEffects?.PlayGlitch();
        public void NotifyDamage()
        {
            observedReactionVersion = actions?.ReactionPresentation.Version ?? 0;
            alternation.Reset(); reactionAttackVersion = actions?.AttackPresentation.Version ?? 0;
            audioEffects?.Hurt();
        }
        private ICharacterMotionState motionState;
        private SpriteRenderer spriteRenderer;
        private Animator animator;
        private IPlayerActionState actions;
        private Vector3 originalPosition;
        private Color originalColor;
        private SpriteRenderer attackShape, groundMarker;
        private SpriteRenderer glitchFill;
        private SpriteRenderer glitchRing;
        private SpriteRenderer lockOnMarker;
        private Sprite previewDiscSprite, previewRingSprite, rangeRingSprite;
        private Texture2D previewDiscTexture, previewRingTexture, rangeRingTexture;
        private SpriteRenderer glitchRange;
        private SpriteRenderer shieldRing, burstRing;
        // The gold aim arrow while holding an enemy was removed (2026-12-03, user: 잡고 던지기할 때 주황색 vfx 제거).
        // The strong strike's charge (2026-11-30): glitch energy drawn into her, then a two-tone glitch outline that glows
        // once releasing would strike (a short white pop and a 2 px rim at the moment it fills).
        private SpriteRenderer chargeGather;
        private bool chargeGlowing;
        // The gold aim arrow restored after the 12-06 spec audit was taken out again the same day (user: 화살표 그냥 없애봐).
        private double chargeReadyAt = double.NegativeInfinity;
        private Color defaultOutlineColor = new Color(1f, .12f, .25f, 1f);
        private static readonly Color GlitchTeal = new Color(.196f, .906f, .855f, 1f);   // #32e7da, the strong slash's teal
        private static readonly Color GlitchRed = new Color(1f, .212f, .361f, 1f);       // #ff365c, its red
        private const float ChargeReadyPop = .12f;
        private uint observedBurst;
        private double burstShownAt = double.NegativeInfinity;
        private Vector2 burstCenter;
        private float burstRadius;
        private const float BurstShowDuration = .2f;
        private Sprite shapeSprite;
        private static readonly int Moving = Animator.StringToHash("Moving");
        private static readonly int Grounded = Animator.StringToHash("Grounded");
        private static readonly int Rising = Animator.StringToHash("Rising");
        private static readonly int ActionOverride = Animator.StringToHash("ActionOverride");
        private static readonly int ActionTime = Animator.StringToHash("ActionTime");
        private static readonly int[] GroundAttacks = { Animator.StringToHash("Base Layer.Attack1"),
            Animator.StringToHash("Base Layer.Attack2"), Animator.StringToHash("Base Layer.Attack3") };
        private static readonly int[] AirAttacks = { Animator.StringToHash("Base Layer.AirAttack1"),
            Animator.StringToHash("Base Layer.AirAttack2"), Animator.StringToHash("Base Layer.AirAttack3") };
        private static readonly int Lift = Animator.StringToHash("Base Layer.Lift");
        private static readonly int Emergence = Animator.StringToHash("Base Layer.Emergence");
        private static readonly int SlamHover = Animator.StringToHash("Base Layer.SlamHover");
        private static readonly int SlamFall = Animator.StringToHash("Base Layer.SlamFall");
        private static readonly int SlamLand = Animator.StringToHash("Base Layer.SlamLand");
        private static readonly int Hit = Animator.StringToHash("Base Layer.Hit");
        private static readonly int Die = Animator.StringToHash("Base Layer.Die");
        // Hanging on a wall or ceiling (39 px set, 2026-11-30).
        private static readonly int WallCling = Animator.StringToHash("Base Layer.WallCling");
        private static readonly int WallSlide = Animator.StringToHash("Base Layer.WallSlide");
        private static readonly int CeilingHang = Animator.StringToHash("Base Layer.CeilingHang");
        // Sprinting up a wall: 8 cuts, each held six 60 fps frames (100 ms, 2026-12-03 user), at that pace whatever the
        // climb speed. (Before, the 80 ms clip was sped up to the real climb, nearly 3x, and read as too fast.)
        private static readonly int WallSprint = Animator.StringToHash("Base Layer.WallSprint");
        // Vaulting over the top (2026-12-03, animation session, px39_ledgevault: 3 cuts 80/80/160 ms, read by the
        // vault's progress). Drawn with the wall on the left: its face at x 54 (11.5 px left of the pivot), its top at
        // row 87 (13 px above the pivot); the climb's own motion is in the frames.
        private static readonly int LedgeVault = Animator.StringToHash("Base Layer.LedgeVault");
        private const float VaultFaceToPivot = 11.5f / 24f, VaultTopAbovePivot = 13f / 24f;
        // Crawling along a ceiling hand over hand (8 frames, 110/90 ms, drawn moving right): the gripping hand slides back
        // about 20 sprite px a step, so it holds still at 2.1 units/s; sped up or slowed to the real crawl the same way.
        private static readonly int CeilingCrawl = Animator.StringToHash("Base Layer.CeilingCrawl");
        private const float CeilingCrawlNativeSpeed = 2.1f;
        // The charged strike (39 px set, 2026-11-30): the windup pose, then the end pose held through active and recovery.
        private static readonly int Strike = Animator.StringToHash("Base Layer.Strike");
        // Bridges between actions (39 px set, 2026-12-01, animation session): played once by time, each cut short the
        // moment she moves, jumps, attacks or is hit. Settling: a ground attack's end into idle (the sword lowers and
        // breaks up), a stop from running, a landing; starting: idle into the run. Entering: idle or run into the first
        // swing of a fresh combo, only within that swing's windup (its first 40 ms), so no attack timing changes.
        // The return after a ground attack, per swing (12-01): legs gather from the lunge, the sword lowers, it breaks up.
        // The second swing's art has its own, the strong strike its own; every other swing uses the first swing's.
        private static readonly int ReturnIdle1 = Animator.StringToHash("Base Layer.ReturnIdle1");
        private static readonly int ReturnIdle2 = Animator.StringToHash("Base Layer.ReturnIdle2");
        private static readonly int ReturnStrike = Animator.StringToHash("Base Layer.ReturnStrike");
        private static readonly int RunStop = Animator.StringToHash("Base Layer.RunStop");
        private static readonly int LandIdle = Animator.StringToHash("Base Layer.LandIdle");
        private static readonly int RunStart = Animator.StringToHash("Base Layer.RunStart");
        private static readonly int IdleToAttack = Animator.StringToHash("Base Layer.IdleToAttack");
        private static readonly int RunToAttack = Animator.StringToHash("Base Layer.RunToAttack");
        // Second bridge set (2026-12-01 evening, animation session): own returns after the slam and the lift, an air swing
        // ending in the air breaking its sword into the fall, and turning round on the ground (drawn turning left to right
        // through the front, played with the new facing's flip). The emergence's own fall (EmergenceFall) is no longer
        // played: since 12-02 the emergence swings the lift's motion and ends like it. The slam's own return (ReturnSlam)
        // is cut to its last two frames (the sword lowered, then gone; 12-02 night, user picked the three frames to drop)
        // and starts as soon as the kneeling landing's recovery does (see UpdateAttackAnimation).
        private static readonly int ReturnSlam = Animator.StringToHash("Base Layer.ReturnSlam");
        private static readonly int ReturnLift = Animator.StringToHash("Base Layer.ReturnLift");
        private static readonly int AirFall1 = Animator.StringToHash("Base Layer.AirFall1");
        private static readonly int AirFall2 = Animator.StringToHash("Base Layer.AirFall2");
        private static readonly int TurnIdle = Animator.StringToHash("Base Layer.TurnIdle");
        private static readonly int TurnRun = Animator.StringToHash("Base Layer.TurnRun");
        // An air swing that ends on the ground lands into its own return (2026-12-02, animation session).
        private static readonly int ReturnAir1 = Animator.StringToHash("Base Layer.ReturnAir1");
        private static readonly int ReturnAir2 = Animator.StringToHash("Base Layer.ReturnAir2");
        // The ground combo's finisher spin (Attack3, 2026-12-02, animation session) has its own return; landing while
        // moving runs out of the landing, the jump's apex breaks into the fall, and turning in the air turns through the
        // front like the ground turns (played with the new facing's flip).
        private static readonly int ReturnSpin = Animator.StringToHash("Base Layer.ReturnSpin");
        private static readonly int LandRun = Animator.StringToHash("Base Layer.LandRun");
        private static readonly int JumpApex = Animator.StringToHash("Base Layer.JumpApex");
        private static readonly int AirTurn = Animator.StringToHash("Base Layer.AirTurn");
        private bool wasRising;
        private float lastFacing;
        // Picking up (once), holding (loop) and throwing (once) an enemy (2026-12-01 night, animation session).
        private static readonly int GrabPose = Animator.StringToHash("Base Layer.Grab");
        private static readonly int HoldPose = Animator.StringToHash("Base Layer.Hold");
        private static readonly int ThrowPose = Animator.StringToHash("Base Layer.Throw");
        // Carrying on the move (user: the run's legs under the holding pose's upper body).
        private static readonly int HoldRunPose = Animator.StringToHash("Base Layer.HoldRun");
        // Backpedaling under a lock-on (2026-12-01 night, animation session): drawn facing right while travelling left,
        // flipped with the facing like every clip; loops at its own pace.
        private static readonly int BackJog = Animator.StringToHash("Base Layer.BackJog");
        private uint observedThrowVersion;
        private double throwShownUntil = double.NegativeInfinity;
        private bool bridgeBegan;   // a bridge (re)started this frame, even the one already showing
        private const float EntryBridgeTime = .04f;
        private readonly System.Collections.Generic.Dictionary<int, float> clipLengths = new System.Collections.Generic.Dictionary<int, float>();
        private int bridge;
        private double bridgeUntil;
        private bool wasGrounded = true, wasMoving, locomotionRestarted;
        private uint entryAttackVersion;
        private int entryBridge;
        private uint previousReactionVersion;
        private int currentAction;
        private uint previousAttackVersion;
        private bool hasActionAnimations;

        public void Initialize(ICharacterMotionState motionState, IPlayerActionState actions = null)
        {
            this.motionState = motionState ?? throw new System.ArgumentNullException(nameof(motionState));
            this.actions = actions;
            observedGlitch = actions?.GlitchPresentation.Version ?? 0;
            effects?.ResetOwner(effectOwner,actions?.GlitchPresentation.Version ?? 0);
        }

        private void Awake()
        {
            reactionProperties = new MaterialPropertyBlock();
            spriteRenderer = GetComponent<SpriteRenderer>();
            animator = GetComponent<Animator>();
            originalPosition = transform.localPosition;
            originalRotation = transform.localRotation;
            originalColor = spriteRenderer.color;
            var material = spriteRenderer.sharedMaterial;
            if (material != null && material.HasProperty("_OutlineColor")) defaultOutlineColor = material.GetColor("_OutlineColor");
            foreach (var parameter in animator.parameters)
                hasActionAnimations |= parameter.nameHash == ActionOverride && parameter.type == AnimatorControllerParameterType.Bool;
            if (animator.runtimeAnimatorController == null)
            {
                Debug.LogError("Player visual needs an Animator Controller.", this);
                enabled = false;
            }
            else
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    clipLengths[Animator.StringToHash("Base Layer." + clip.name)] = clip.length;
        }

        private void Start()
        {
            // PlayerUnit binds the state during Awake, regardless of component Awake order.
            if (motionState == null)
            {
                Debug.LogError("Player visual needs a movement state source.", this);
                enabled = false;
            }
            if (actions != null)
            {
                if (soundEffects != null) audioEffects = new PlayerSoundEffects(transform, soundEffects);
                audioEffects?.Reset(actions);
                movementObserver=new PlayerMovementObserver((kind,point,flip)=> {
                    effects?.PlayDust(effectOwner,kind,point,flip);
                    if(kind==MovementDustKind.Landing)audioEffects?.Land(point,false);
                    else if(kind==MovementDustKind.Jump)audioEffects?.Jump();
                });
                EnsureEffects();
                shapeSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
                attackShape = CreateShape("Attack area", new Color(1f, 0.8f, 0.2f, 0.4f));
                groundMarker = CreateShape("Underground marker", new Color(0.15f, 1f, 1f, 0.9f));
                glitchFill = CreateShape("Glitch preview", Color.white);
                previewDiscSprite = CreatePreviewCircle(false, out previewDiscTexture);
                previewRingSprite = CreatePreviewCircle(true, out previewRingTexture);
                glitchFill.sprite = previewDiscSprite;
                glitchRing = CreateShape("Glitch preview ring", Color.white);
                glitchRing.sprite = previewRingSprite;
                lockOnMarker = CreateShape("Lock-on marker", Color.white);
                // A finer texture keeps the large range ring thin.
                rangeRingSprite = CreatePreviewCircle(true, out rangeRingTexture, 256, 3f);
                glitchRange = CreateShape("Glitch range", new Color(0.15f, 1f, 1f, 0.35f));
                glitchRange.sprite = rangeRingSprite;
                shieldRing = CreateShape("Shield ring", Color.white);
                shieldRing.sprite = rangeRingSprite;
                burstRing = CreateShape("Shield burst", Color.white);
                burstRing.sprite = rangeRingSprite;
                chargeGather = CreateShape("Charge gather", Color.white);
            }
        }

        private void LateUpdate()
        {
            if (motionState == null) return;
            EnsureEffects();
            audioEffects?.Observe(actions);
            bool underground = actions != null && actions.IsUnderground;
            var attack = actions?.AttackPresentation ?? default;
            var reaction = actions?.ReactionPresentation ?? default;
            if (reaction.Kind != PlayerReaction.None && reaction.Version != observedReactionVersion)
            {
                observedReactionVersion = reaction.Version;
                NotifyDamage();
            }
            if (actions != null && actions.AttackPhase != PlayerAttackPhase.Ready && attack.Version != alternationVersion)
            {
                alternationVersion = attack.Version;
                alternation.Begin(attack.Kind, attack.StartedAt, SpinFinisher(attack));
            }
            spriteRenderer.enabled = !underground;
            var cling = actions?.ClingPresentation ?? default;
            if (underground)
                transform.position = new Vector3(actions.UndergroundPosition.x, actions.UndergroundPosition.y, transform.position.z);
            // The ledge vault's drawing carries her motion over the corner, so it is drawn at the corner (the face 11.5
            // px beside the pivot, the top 13 px above it) while the body moves on underneath.
            else if (cling.Vaulting && cling.Normal.x != 0f)
                transform.position = new Vector3(cling.Ledge.x + Mathf.Sign(cling.Normal.x) * VaultFaceToPivot,
                    cling.Ledge.y - VaultTopAbovePivot, transform.position.z);
            else transform.localPosition = originalPosition;
            Vector2 velocity = motionState.Velocity;
            bool moving = Mathf.Abs(velocity.x) > 0.1f;
            // The wall poses are drawn with the wall on the left: flip exactly when the wall is on the right, even
            // if a lock-on has turned the facing.
            if (cling.Clinging && cling.Normal.x != 0f) spriteRenderer.flipX = cling.Normal.x < 0f;
            // The ceiling crawl is drawn moving right: mirrored exactly when she crawls left.
            else if (cling.Clinging && Mathf.Abs(cling.Motion) > 1e-4f) spriteRenderer.flipX = cling.Motion < 0f;
            else if (actions != null) spriteRenderer.flipX = actions.Facing < 0f;
            else if (moving) spriteRenderer.flipX = velocity.x < 0f;
            animator.SetBool(Moving, moving && !underground);
            animator.SetBool(Grounded, motionState.IsGrounded);
            animator.SetBool(Rising, velocity.y > 0.1f);
            UpdateAttackAnimation(underground, moving, velocity.y > 0.1f);
            // Coming up from underground is not a landing, nor is the vault ending on its feet.
            wasGrounded = motionState.IsGrounded || underground || cling.Vaulting;
            wasRising = velocity.y > 0.1f && !motionState.IsGrounded && !underground;
            wasMoving = moving;
            lastFacing = actions != null ? Mathf.Sign(actions.Facing) : 0f;
            UpdateFootsteps(moving && motionState.IsGrounded && !underground);
            // Apply the selected sprite in this display frame, including during a global hit stop.
            // Also the frame an action or bridge hands back to locomotion, so a cut-short bridge never lingers a frame.
            if (hasActionAnimations && (animator.GetBool(ActionOverride) || locomotionRestarted)) animator.Update(0f);
            locomotionRestarted = false;
            spriteRenderer.color = originalColor;
            // Protection after a hit blinks on real time, keeping its rhythm through the hit's slow motion.
            // Reduced motion holds a steady dim instead of flickering. The death pose never blinks.
            if (reaction.Invulnerable && reaction.Kind != PlayerReaction.Die)
            {
                // The flash setting narrows the blink toward that steady dim; at 0 it holds still like reduced motion.
                float depth = reducedMotion ? 0f : ActionPlatformer.Presentation.PresentationSettings.Flash;
                float steady = Mathf.Lerp(damageBlinkAlpha, 1f, .5f);
                bool dim = (int)(Time.unscaledTime / damageBlinkInterval) % 2 == 1;
                var faded = originalColor;
                faded.a *= Mathf.Lerp(steady, dim ? damageBlinkAlpha : 1f, depth);
                spriteRenderer.color = faded;
            }
            bool hurt = reaction.Kind == PlayerReaction.Hit;
            bool newAttack = actions != null && actions.AttackPhase != PlayerAttackPhase.Ready && attack.Version != reactionAttackVersion;
            transform.localRotation = originalRotation;
            spriteRenderer.GetPropertyBlock(reactionProperties);
            float hitFlash = hurt ? Mathf.Clamp01(1 - reaction.Progress * 2) : 0;
            float outlineWidth = hurt ? 1f : 0;
            Color outlineColor = defaultOutlineColor;
            float split = 0f;
            // Full charge: the glitch outline (teal left rim, red right rim, torn bands top and bottom), opened by a short
            // white pop and a 2 px rim, then pulsing. A hit cancels the charge, so its red outline never competes.
            var charge = actions?.ChargePresentation ?? default;
            bool glow = !hurt && !underground && charge.Active && charge.Ready;
            if (glow && !chargeGlowing) chargeReadyAt = Time.unscaledTimeAsDouble;
            chargeGlowing = glow;
            if (glow)
            {
                float since = (float)(Time.unscaledTimeAsDouble - chargeReadyAt);
                float pop = Mathf.Clamp01(1f - since / ChargeReadyPop);
                float flash = reducedMotion ? 0f : ActionPlatformer.Presentation.PresentationSettings.Flash;
                hitFlash = Mathf.Max(hitFlash, pop * .75f * flash);
                outlineWidth = pop > 0f ? 2f : 1f;
                float pulse = reducedMotion ? 1f : .8f + .2f * Mathf.Cos(Mathf.PI * 2f * 4f * since);
                outlineColor = new Color(GlitchTeal.r, GlitchTeal.g, GlitchTeal.b, pulse);
                split = 1f;
            }
            reactionProperties.SetFloat("_HitFlash", hitFlash);
            reactionProperties.SetFloat("_OutlineWidth", outlineWidth);
            reactionProperties.SetColor("_OutlineColor", outlineColor);
            reactionProperties.SetColor("_OutlineColor2", new Color(GlitchRed.r, GlitchRed.g, GlitchRed.b, outlineColor.a));
            reactionProperties.SetFloat("_OutlineSplit", split);
            spriteRenderer.SetPropertyBlock(reactionProperties);
            if (attackShape != null)
            {
                attackShape.enabled = showAttackArea && !underground &&
                    (actions.AttackPhase == PlayerAttackPhase.Active || actions.AttackPhase == PlayerAttackPhase.Descending) &&
                    actions.AttackBounds.size.x > 0f;
                if (attackShape.enabled)
                {
                    var bounds = actions.AttackBounds;
                    attackShape.transform.position = new Vector3(bounds.center.x, bounds.center.y, transform.position.z);
                    attackShape.transform.localScale = new Vector3(bounds.size.x, bounds.size.y, 1f);
                }
                groundMarker.enabled = underground;
                if (underground)
                {
                    groundMarker.color = actions.CanEmerge ? new Color(0.15f, 1f, 1f, 0.9f) : new Color(1f, 0.25f, 0.2f, 0.9f);
                    Vector2 point = actions.GroundMarkerPosition;
                    groundMarker.transform.position = new Vector3(point.x, point.y + 0.04f, transform.position.z);
                    groundMarker.transform.localScale = new Vector3(0.8f, 0.08f, 1f);
                }
            }
            UpdateGlitchPreview(underground);
            UpdateLockOn(underground);
            UpdateShield(underground);
            UpdateChargeGather(underground);
            if (glitchRange != null)
            {
                float range = actions.GlitchMaxDistance;
                glitchRange.enabled = showGlitchRange && !underground && range > 0f;
                if (glitchRange.enabled)
                {
                    glitchRange.transform.position = transform.position;
                    glitchRange.transform.localScale = new Vector3(range * 2f, range * 2f, 1f);
                }
            }
            while (pendingHits.Count > 0) { var hit = pendingHits.Dequeue(); effects?.PlayContact(effectOwner,hit); audioEffects?.Hit(hit); }
            var wave = actions?.Shockwave ?? default;
            bool slamLanding = wave.Visible && wave.Version != landingVersion;
            if (slamLanding)
            {
                landingVersion = wave.Version;
                effects?.PlayDust(effectOwner,wave.Center,true);
                audioEffects?.Land(wave.Center,true);
            }
            Vector2 feet=transform.TransformPoint(vfxProfile!=null?vfxProfile.DustFootOffset:new Vector2(0,-.83f));
            movementObserver?.Tick(feet,velocity,motionState.IsGrounded,
                underground || reaction.Kind!=PlayerReaction.None,actions?.GlitchPresentation.Version??0,
                slamLanding,Time.unscaledTimeAsDouble);
            if(actions!=null && observedGlitch!=actions.GlitchPresentation.Version) {
                observedGlitch=actions.GlitchPresentation.Version;
                effects?.PlayGlitch(effectOwner,actions.GlitchPresentation);
            }
            effects?.SubmitAttack(effectOwner,actions,SwingVariant(actions?.AttackPresentation ?? default),
                reaction.Kind==PlayerReaction.Die || (hurt && !newAttack));
        }

        private void EnsureEffects()
        {
            if(actions==null || vfxProfile==null || (effects!=null && effects.IsValid(effectOwner)))return;
            effects=EffectsRuntime.Vfx;
            if(effects!=null) {
                effectOwner=effects.RegisterOwner(transform,vfxProfile,spriteRenderer);
                effects.ResetOwner(effectOwner,actions.GlitchPresentation.Version);
                observedGlitch=actions.GlitchPresentation.Version;
                audioEffects?.Reset(actions);
            }
        }

        private void UpdateAttackAnimation(bool underground, bool moving, bool rising)
        {
            if (!hasActionAnimations) return;
            animator.speed = 1f;
            var reaction = actions?.ReactionPresentation ?? default;
            bool newAttack = actions != null && actions.AttackPhase != PlayerAttackPhase.Ready &&
                actions.AttackPresentation.Version != reactionAttackVersion;
            if (reaction.Kind == PlayerReaction.Die || (reaction.Kind == PlayerReaction.Hit && !newAttack && reaction.HasDirection))
            {
                bridge = 0;
                int reactionState = reaction.Kind == PlayerReaction.Die ? Die : Hit;
                animator.SetBool(ActionOverride, true);
                animator.SetFloat(ActionTime, Mathf.Min(reaction.Progress, 0.999f));
                if (currentAction != reactionState || reaction.Version != previousReactionVersion)
                    animator.Play(reactionState, 0, 0f);
                currentAction = reactionState;
                previousReactionVersion = reaction.Version;
                return;
            }
            var phase = actions?.AttackPhase ?? PlayerAttackPhase.Ready;
            var attack = actions?.AttackPresentation ?? default;
            // A timed-out descent has no ground impact to display.
            bool airborneSlamRecovery = attack.Kind == PlayerAttack.Slam &&
                phase == PlayerAttackPhase.Recovery && !motionState.IsGrounded;
            bool active = !underground && phase != PlayerAttackPhase.Ready && !airborneSlamRecovery;
            animator.SetBool(ActionOverride, active);
            if (!active)
            {
                int cling = ClingState();
                if (cling != 0)
                {
                    bridge = 0;
                    animator.SetBool(ActionOverride, true);
                    if (currentAction != cling) animator.Play(cling, 0, 0f);
                    currentAction = cling;
                    if (cling == LedgeVault)
                        animator.SetFloat(ActionTime, Mathf.Min(actions.ClingPresentation.VaultProgress, .999f));
                    if (cling == CeilingCrawl)
                    {
                        float speed = Mathf.Abs(actions?.ClingPresentation.Motion ?? 0f) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                        animator.speed = Mathf.Clamp(speed / CeilingCrawlNativeSpeed, .25f, 4f);
                    }
                    return;
                }
                int carry = CarryState(moving, motionState.IsGrounded && !underground, out float carryTime);
                if (carry != 0)
                {
                    bridge = 0;
                    animator.SetBool(ActionOverride, true);
                    if (currentAction != carry) animator.Play(carry, 0, carryTime);
                    currentAction = carry;
                    return;
                }
                // A showing charge (2026-12-06 강타 공중전): until her own charging pose is drawn, the windup frame of the
                // swing the strike will play by its aim (the strike's own, the lift's or the first air swing's), standing
                // or in the air, building or full; running on the ground keeps the run.
                var charge = actions?.ChargePresentation ?? default;
                int chargePose = charge.Active ? StrongPose(charge.Direction, !motionState.IsGrounded) : 0;
                if (chargePose != 0 && !underground && !(moving && motionState.IsGrounded))
                {
                    bridge = 0;
                    animator.SetBool(ActionOverride, true);
                    animator.SetFloat(ActionTime, 0f);
                    if (currentAction != chargePose) animator.Play(chargePose, 0, 0f);
                    currentAction = chargePose;
                    return;
                }
                // Locked on and moving away from the target on the ground: the backward jog instead of the run (and no
                // starting or stopping bridge for it).
                if (actions != null && actions.HasLockOn && motionState.IsGrounded && !underground && moving &&
                    Mathf.Sign(motionState.Velocity.x) != Mathf.Sign(actions.Facing) && clipLengths.ContainsKey(BackJog))
                {
                    bridge = 0;
                    animator.SetBool(ActionOverride, true);
                    if (currentAction != BackJog) animator.Play(BackJog, 0, 0f);
                    currentAction = BackJog;
                    return;
                }
                int settle = LocomotionBridge(moving, motionState.IsGrounded && !underground, rising,
                    IsAttackState(currentAction) ? currentAction : 0);
                if (settle != 0)
                {
                    animator.SetBool(ActionOverride, true);
                    if (currentAction != settle || bridgeBegan) animator.Play(settle, 0, 0f);
                    currentAction = settle;
                    return;
                }
                animator.SetBool(ActionOverride, false);
                if (currentAction != 0)
                {
                    animator.Play(motionState.IsGrounded ? (moving ? "Run" : "Idle") : (rising ? "Jump" : "Fall"), 0, 0f);
                    locomotionRestarted = true;
                }
                currentAction = 0;
                return;
            }
            bridge = 0;
            // A fresh combo's first ground swing from idle or the run opens with its entry bridge, inside the windup.
            if (attack.Version != entryAttackVersion)
            {
                entryAttackVersion = attack.Version;
                bool fromRest = (currentAction == 0 || IsSettleBridge(currentAction)) && motionState.IsGrounded;
                entryBridge = attack.Kind == PlayerAttack.Side && !attack.Airborne && attack.Strike == 1 && fromRest
                    ? (wasMoving ? RunToAttack : IdleToAttack) : 0;
                if (entryBridge != 0 && !animator.HasState(0, entryBridge)) entryBridge = 0;
            }
            if (entryBridge != 0 && phase == PlayerAttackPhase.Windup && Time.timeAsDouble - attack.StartedAt < EntryBridgeTime)
            {
                if (currentAction != entryBridge) animator.Play(entryBridge, 0, 0f);
                currentAction = entryBridge;
                previousAttackVersion = attack.Version;
                return;
            }
            // The slam's kneeling landing shows only while it strikes: its recovery already plays the return (the sword
            // lowered, then gone; 12-02 night, user). Game timing is unchanged; the return carries on past the recovery as
            // a settle bridge (moving cuts it), then idle.
            if (attack.Kind == PlayerAttack.Slam && phase == PlayerAttackPhase.Recovery && motionState.IsGrounded &&
                clipLengths.TryGetValue(ReturnSlam, out float returnLength))
            {
                animator.SetBool(ActionOverride, true);
                if (currentAction != ReturnSlam || attack.Version != previousAttackVersion)
                {
                    animator.Play(ReturnSlam, 0, 0f);
                    bridgeUntil = Time.timeAsDouble + returnLength;
                }
                bridge = ReturnSlam;
                currentAction = ReturnSlam;
                previousAttackVersion = attack.Version;
                return;
            }
            int strike = SwingVariant(attack);
            // The strong strike has its own pose (windup, then the end pose held). Aimed up or (in the air) down it borrows
            // another swing's pose, timed and ended like that swing (2026-12-06, user: 강타 방향에 따른 애니메이션 전환).
            // Without any of them it reuses the first side or air swing.
            int strongPose = attack.Kind == PlayerAttack.Strong ? StrongPose(actions?.StrongDirection ?? default, attack.Airborne) : 0;
            if (strongPose == Strike)
            {
                animator.SetFloat(ActionTime, phase == PlayerAttackPhase.Windup
                    ? Mathf.Lerp(0f, .49f, attack.PhaseProgress)
                    : phase == PlayerAttackPhase.Active ? .5f : Mathf.Lerp(.5f, .999f, attack.PhaseProgress));
                if (currentAction != Strike || attack.Version != previousAttackVersion) animator.Play(Strike, 0, 0f);
                currentAction = Strike;
                previousAttackVersion = attack.Version;
                return;
            }
            int state = attack.Kind == PlayerAttack.Strong ? (strongPose != 0 ? strongPose : attack.Airborne ? AirAttacks[0] : GroundAttacks[0])
                : attack.Kind == PlayerAttack.Slam
                ? (phase == PlayerAttackPhase.Windup ? SlamHover : phase == PlayerAttackPhase.Descending ? SlamFall : SlamLand)
                // The emergence swings the lift's motion (12-02, user: 잠복 후에 튀어 나오는 공격도 띄우기 공격이랑 같은 모션), so it
                // also ends like the lift (its own return on the ground, straight to the fall in the air).
                : attack.Kind == PlayerAttack.Lift || attack.Kind == PlayerAttack.Emergence ? Lift
                : attack.Kind == PlayerAttack.Air ? AirAttacks[strike] : GroundAttacks[strike];
            // Clips place their impact at 0.35 and recovery at 0.6. Combat owns all real timing.
            // The finisher spin winds up through two keys (wind, then turning to the front) inside the windup.
            float progress = phase == PlayerAttackPhase.Windup ? (state == GroundAttacks[2] ? Mathf.Lerp(0f, .34f, attack.PhaseProgress) : 0.35f)
                : phase == PlayerAttackPhase.Active ? Mathf.Lerp(0.35f, 0.6f, attack.PhaseProgress)
                : Mathf.Lerp(0.6f, 0.999f, attack.PhaseProgress);
            if (attack.Kind == PlayerAttack.Slam && phase == PlayerAttackPhase.Active)
                progress = attack.PhaseProgress * 0.6f;
            animator.SetFloat(ActionTime, progress);
            if (state != currentAction || attack.Version != previousAttackVersion)
                animator.Play(state, 0, 0f);
            currentAction = state;
            previousAttackVersion = attack.Version;
        }

        // The settling, starting, turning or falling bridge to show this frame (0 = plain locomotion). A new one begins when
        // a ground attack ends standing still (endedAttack = the swing's state: its own return), when an air swing or
        // emergence ends in the air (its sword breaks into the fall), on landing standing still, on stopping from a run,
        // on starting to run from idle and on turning round on the ground. A glitch ends any of them; leaving the ground
        // ends the ground ones and landing the fall ones; moving ends a settling one, stopping ends the start, and a turn
        // runs its course (turning back restarts it). Attacks, hits and hanging end them before this is reached.
        private int LocomotionBridge(bool moving, bool grounded, bool rising, int endedAttack)
        {
            double now = Time.timeAsDouble;
            int next = 0;
            bridgeBegan = false;
            bool glitched = actions != null && actions.GlitchPresentation.Version != observedGlitch;
            bool turned = actions != null && lastFacing != 0f && Mathf.Sign(actions.Facing) != lastFacing;
            if (glitched) bridge = 0;
            else if (!grounded)
            {
                if (endedAttack != 0) { bridge = 0; next = FallBridge(endedAttack); }
                // Turning in the air (2026-12-02): like the ground turn, a turn back restarts it.
                else if (turned) { bridge = 0; next = AirTurn; }
                else if (!IsAirBridge(bridge)) bridge = 0;
                // The plain jump pose topping out (rising, now not) breaks into the fall.
                if (next == 0 && bridge == 0 && wasRising && !rising && currentAction == 0) next = JumpApex;
            }
            else if (endedAttack != 0)
            {
                bridge = 0;
                if (!moving) next = ReturnBridge(endedAttack);
            }
            else if (!wasGrounded) { bridge = 0; next = moving ? LandRun : LandIdle; }
            else if (turned) { bridge = 0; next = wasMoving ? TurnRun : TurnIdle; }
            else if (bridge == TurnIdle || bridge == TurnRun) { }
            else if (bridge == RunStart || bridge == LandRun) { if (!moving) bridge = 0; }
            else if (bridge != 0) { if (moving) bridge = 0; }
            else if (currentAction == 0 && moving && !wasMoving) next = RunStart;
            else if (currentAction == 0 && !moving && wasMoving) next = RunStop;
            if (next != 0 && animator.HasState(0, next) && clipLengths.TryGetValue(next, out float length))
            {
                bridge = next;
                bridgeBegan = true;
                bridgeUntil = now + length;
            }
            if (bridge != 0 && now >= bridgeUntil) bridge = 0;
            return bridge;
        }

        // Picking up, holding and throwing an enemy on the ground. Holding while moving runs with the enemy held up
        // (HoldRun); in the air there is no carrying art yet, so the usual jump and fall show. Moving or leaving the ground
        // ends a throw's pose. The pick-up and the throw play once from when they began; time = where to start a pose
        // that is just being shown.
        private int CarryState(bool moving, bool grounded, out float time)
        {
            time = 0f;
            var hold = actions?.HoldPresentation ?? default;
            double now = Time.timeAsDouble;
            if (hold.ThrowVersion != observedThrowVersion)
            {
                observedThrowVersion = hold.ThrowVersion;
                throwShownUntil = clipLengths.TryGetValue(ThrowPose, out float throwLength) ? hold.ThrownAt + throwLength
                    : double.NegativeInfinity;
            }
            // A pick-up after the last throw ends what is left of its pose; a throw still winding up (the enemy not yet
            // gone, so still held) keeps it.
            if (hold.Holding && hold.GrabbedAt > hold.ThrownAt) throwShownUntil = double.NegativeInfinity;
            if (!grounded || moving) throwShownUntil = double.NegativeInfinity;
            if (!grounded) return 0;
            if (now < throwShownUntil && clipLengths.TryGetValue(ThrowPose, out float length))
            {
                time = (float)((now - hold.ThrownAt) / length);
                return ThrowPose;
            }
            if (!hold.Holding) return 0;
            if (moving) return clipLengths.ContainsKey(HoldRunPose) ? HoldRunPose : 0;
            if (clipLengths.TryGetValue(GrabPose, out float grabLength) && now - hold.GrabbedAt < grabLength)
            {
                time = (float)((now - hold.GrabbedAt) / grabLength);
                return GrabPose;
            }
            return clipLengths.ContainsKey(HoldPose) ? HoldPose : 0;
        }

        // Each ground swing's own return; the slam's landing (normally already into it during the recovery), a lift that did
        // not rise and an air swing that came down have their own (air 1 and 3 share the first), the rest the first ground
        // swing's.
        private int ReturnBridge(int endedAttack) => endedAttack == Strike ? ReturnStrike
            : endedAttack == GroundAttacks[2] ? ReturnSpin
            : endedAttack == GroundAttacks[1] ? ReturnIdle2
            : endedAttack == SlamLand ? ReturnSlam
            : endedAttack == Lift ? ReturnLift
            : endedAttack == AirAttacks[1] ? ReturnAir2
            : endedAttack == AirAttacks[0] || endedAttack == AirAttacks[2] ? ReturnAir1
            : ReturnIdle1;

        // The pose a strong strike (or its showing charge) plays by its aim: the lift's aimed up, the first air swing's
        // aimed down in the air, else the strike's own (12-06). A borrowed pose the controller lacks falls back to the
        // strike's own; 0 when that is missing too.
        private int StrongPose(Vector2 direction, bool airborne)
        {
            var swing = StrongAim.SwingFor(direction, airborne);
            int pose = swing == StrongSwing.Rising ? Lift : swing == StrongSwing.Falling ? AirAttacks[0] : Strike;
            if (pose != Strike && animator.HasState(0, pose)) return pose;
            return animator.HasState(0, Strike) ? Strike : 0;
        }

        // The sword breaking up into the fall after a swing that ends in the air (0 = straight to the fall).
        private int FallBridge(int endedAttack) => endedAttack == AirAttacks[1] ? AirFall2
            : endedAttack == AirAttacks[0] || endedAttack == AirAttacks[2] ? AirFall1
            : 0;

        // Bridges that play in the air: a swing's sword breaking into the fall, the jump's apex, the air turn.
        private static bool IsAirBridge(int state) => state != 0 && (state == AirFall1 || state == AirFall2 ||
            state == JumpApex || state == AirTurn);

        // The ground combo's finisher, played as its own spin when the controller has that clip (2026-12-02).
        private bool SpinFinisher(PlayerAttackPresentation attack) =>
            attack.Kind == PlayerAttack.Side && attack.Finisher && clipLengths.ContainsKey(GroundAttacks[2]);

        // The swing pose: the combo's own swing (the ground finisher's spin, else the first or second by its strike), so the
        // slash that strikes is the one drawn (12-02, ground then air); other attacks the alternation (unused by them).
        private int SwingVariant(PlayerAttackPresentation attack) =>
            SpinFinisher(attack) ? PlayerAttackAlternation.OwnSlash
            : attack.Kind == PlayerAttack.Side || attack.Kind == PlayerAttack.Air ? (attack.Strike > 0 && attack.Strike % 2 == 0 ? 1 : 0)
            : alternation.Variant;

        private bool IsSettleBridge(int state) => state == ReturnIdle1 || state == ReturnIdle2 || state == ReturnStrike ||
            state == ReturnSlam || state == ReturnLift || state == ReturnAir1 || state == ReturnAir2 || state == ReturnSpin ||
            state == RunStop || state == LandIdle || state == LandRun || state == RunStart ||
            state == TurnIdle || state == TurnRun;

        // Any swing's pose (including its entry bridge), as opposed to locomotion, hanging, bridges and reactions.
        private bool IsAttackState(int state) => state != 0 && (state == Strike || state == Lift || state == Emergence ||
            state == SlamHover || state == SlamFall || state == SlamLand || state == IdleToAttack || state == RunToAttack ||
            System.Array.IndexOf(GroundAttacks, state) >= 0 || System.Array.IndexOf(AirAttacks, state) >= 0);

        // The hanging pose: on a wall still, sliding down or sprinting up, on a ceiling still or crawling along it.
        // 0 = no pose of its own.
        private int ClingState()
        {
            var cling = actions?.ClingPresentation ?? default;
            if (!cling.Clinging) return 0;
            if (cling.Vaulting && cling.Normal.x != 0f && animator.HasState(0, LedgeVault)) return LedgeVault;
            const float still = 1e-4f;
            int state = cling.Normal.x != 0f
                ? (cling.Motion < -still ? WallSlide : cling.Motion > still ? WallSprint : WallCling)
                : Mathf.Abs(cling.Motion) > still ? CeilingCrawl : CeilingHang;
            return state != 0 && animator.HasState(0, state) ? state : 0;
        }

        // Two steps per run loop, where the feet meet the ground (start and middle of the clip).
        private static readonly int RunState = Animator.StringToHash("Base Layer.Run");
        private float stepPhase = -1f;
        private void UpdateFootsteps(bool running)
        {
            var info = animator.GetCurrentAnimatorStateInfo(0);
            if (!running || info.fullPathHash != RunState || animator.IsInTransition(0)) { stepPhase = -1f; return; }
            float phase = info.normalizedTime * 2f;
            if (stepPhase >= 0f && Mathf.FloorToInt(phase) != Mathf.FloorToInt(stepPhase)) audioEffects?.Footstep();
            else if (stepPhase < 0f) audioEffects?.Footstep();
            stepPhase = phase;
        }

        // Reticle round the locked monster: native pixel size, scaled up only so it still encloses a big body.
        private void UpdateLockOn(bool underground)
        {
            if (lockOnMarker == null) return;
            var frames = vfxProfile == null ? null : vfxProfile.LockOnFrames;
            bool visible = actions.HasLockOn && !underground && frames != null && frames.Length > 0;
            lockOnMarker.enabled = visible;
            if (!visible) return;
            var bounds = actions.LockOnBounds;
            lockOnMarker.sprite = frames[(int)(Time.unscaledTimeAsDouble * vfxProfile.LockOnFps) % frames.Length];
            float size = Mathf.Max(1f, Mathf.Max(bounds.size.x, bounds.size.y) / 1.2f);
            SetPreviewShape(lockOnMarker, bounds.center, Vector2.one * size, Color.white);
        }

        private void UpdateGlitchPreview(bool underground)
        {
            if (glitchFill == null) return;
            var preview = actions.GlitchPreview;
            bool visible = preview.Visible && !underground;
            glitchFill.enabled = visible;
            glitchRing.enabled = visible;
            if (!visible) return;

            var bounds = preview.Bounds;
            Vector2 center = bounds.center;
            if (preview.IsUnderground) center.y += 0.04f;
            // Authored glitch marker on the player's pixel grid: one looping renderer at native size.
            // A lethal glitch (into or out of an active domain) is still allowed but shown with the red marker.
            bool safe = preview.CanExecute && !preview.Lethal;
            var frames = vfxProfile == null ? null
                : safe ? vfxProfile.GlitchMarkerReadyFrames : vfxProfile.GlitchMarkerBlockedFrames;
            if (frames != null && frames.Length > 0)
            {
                glitchRing.enabled = false;
                glitchFill.sprite = frames[(int)(Time.unscaledTimeAsDouble * vfxProfile.GlitchMarkerFps) % frames.Length];
                SetPreviewShape(glitchFill, center, Vector2.one, Color.white);
                return;
            }
            glitchFill.sprite = previewDiscSprite;
            Color color = safe ? new Color(0.15f, 1f, 1f, 0.95f) : new Color(1f, 0.25f, 0.2f, 0.95f);
            // A destination marker, not a depiction of the unchanged body collision bounds.
            Vector2 size = Vector2.one * .8f;
            SetPreviewShape(glitchFill, center, size, new Color(color.r, color.g, color.b, 0.12f));
            SetPreviewShape(glitchRing, center, size, color);
        }

        // A cyan ring while the shield is up (fading, blinking for the last 0.4 s) and an expanding ring per burst.
        private void UpdateShield(bool underground)
        {
            if (shieldRing == null || actions == null) return;
            var shield = actions.ShieldPresentation;
            shieldRing.enabled = shield.Active && !underground;
            if (shieldRing.enabled)
            {
                float alpha = Mathf.Lerp(.35f, .9f, shield.Remaining01);
                if (shield.Remaining01 < .2f && Mathf.Repeat(Time.unscaledTime, .12f) < .06f) alpha = .1f;
                SetPreviewShape(shieldRing, transform.position, Vector2.one * 2.2f, new Color(.35f, .95f, 1f, alpha));
            }
            if (shield.BurstVersion != observedBurst)
            {
                observedBurst = shield.BurstVersion;
                burstShownAt = Time.unscaledTimeAsDouble;
                burstCenter = shield.BurstCenter;
                burstRadius = shield.BurstRadius;
            }
            float progress = (float)(Time.unscaledTimeAsDouble - burstShownAt) / BurstShowDuration;
            burstRing.enabled = progress >= 0f && progress < 1f;
            if (burstRing.enabled)
                SetPreviewShape(burstRing, burstCenter, Vector2.one * Mathf.Lerp(.8f, burstRadius * 2f, progress),
                    new Color(.7f, 1f, 1f, 1f - progress));
        }

        // Glitch energy drawn into her while the strike charges, by how far it has filled; gone once it is ready (the
        // outline takes over). Native pixel size on her pivot, mirrored with her facing.
        private void UpdateChargeGather(bool underground)
        {
            if (chargeGather == null || actions == null) return;
            var frames = vfxProfile == null ? null : vfxProfile.ChargeGatherFrames;
            var charge = actions.ChargePresentation;
            bool show = !underground && charge.Active && !charge.Ready && frames != null && frames.Length > 0;
            chargeGather.enabled = show;
            if (!show) return;
            chargeGather.sprite = frames[Mathf.Clamp((int)(charge.Gather * frames.Length), 0, frames.Length - 1)];
            chargeGather.flipX = actions.Facing < 0f;
            SetPreviewShape(chargeGather, transform.position, Vector2.one, Color.white);
        }

        private static Sprite CreatePreviewCircle(bool ring, out Texture2D texture, int resolution = 64, float band = 4f)
        {
            texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
            texture.name = ring ? "Glitch preview ring" : "Glitch preview disc";
            texture.filterMode = FilterMode.Bilinear; texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[resolution * resolution];
            float outer = resolution * .5f - .5f;
            for (int y = 0; y < resolution; y++)
                for (int x = 0; x < resolution; x++)
                {
                    float distance = new Vector2(x + .5f - resolution * .5f, y + .5f - resolution * .5f).magnitude;
                    float alpha = Mathf.Clamp01(outer - distance);
                    if (ring) alpha *= Mathf.Clamp01(distance - (outer - band));
                    pixels[y * resolution + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
                }
            texture.SetPixels32(pixels); texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, resolution, resolution), Vector2.one * .5f, resolution,
                0, SpriteMeshType.FullRect);
        }

        private void SetPreviewShape(SpriteRenderer shape, Vector2 center, Vector2 size, Color color)
        {
            shape.color = color;
            shape.transform.SetPositionAndRotation(new Vector3(center.x, center.y, transform.position.z), Quaternion.identity);
            var scale = transform.lossyScale;
            shape.transform.localScale = new Vector3(size.x / Mathf.Abs(scale.x), size.y / Mathf.Abs(scale.y), 1f);
        }

        private SpriteRenderer CreateShape(string name, Color color)
        {
            var shape = new GameObject(name);
            shape.transform.SetParent(transform, false);
            var renderer = shape.AddComponent<SpriteRenderer>();
            renderer.sprite = shapeSprite;
            renderer.sharedMaterial = spriteRenderer.sharedMaterial;
            renderer.sortingLayerID = spriteRenderer.sortingLayerID;
            renderer.sortingOrder = spriteRenderer.sortingOrder + 2;
            renderer.color = color;
            renderer.enabled = false;
            return renderer;
        }

        public void ResetActions()
        {
            if (spriteRenderer == null || reactionProperties == null) return;
            transform.localPosition = originalPosition;
            transform.localRotation = originalRotation;
            spriteRenderer.enabled = true;
            spriteRenderer.color = originalColor;
            currentAction = 0;
            previousAttackVersion = 0;
            previousReactionVersion = 0;
            observedReactionVersion = 0;
            alternationVersion = actions?.AttackPresentation.Version ?? 0;
            landingVersion = actions?.Shockwave.Version ?? 0;
            alternation.Reset(); pendingHits.Clear(); movementObserver?.Reset(); stepPhase = -1f; observedGlitch=actions?.GlitchPresentation.Version??0;
            audioEffects?.Reset(actions);
            spriteRenderer.GetPropertyBlock(reactionProperties);
            reactionProperties.SetFloat("_HitFlash", 0); reactionProperties.SetFloat("_OutlineWidth", 0);
            reactionProperties.SetColor("_OutlineColor", defaultOutlineColor); reactionProperties.SetFloat("_OutlineSplit", 0);
            spriteRenderer.SetPropertyBlock(reactionProperties);
            effects?.ResetOwner(effectOwner,actions?.GlitchPresentation.Version ?? 0);
            if (hasActionAnimations)
            {
                animator.SetBool(ActionOverride, false);
                animator.SetFloat(ActionTime, 0f);
                animator.speed = 1f;
                if (animator.isActiveAndEnabled) animator.Play("Idle", 0, 0f);
            }
            if (attackShape != null) attackShape.enabled = false;
            if (groundMarker != null) groundMarker.enabled = false;
            if (glitchFill != null) glitchFill.enabled = false;
            if (glitchRing != null) glitchRing.enabled = false;
            if (lockOnMarker != null) lockOnMarker.enabled = false;
            if (shieldRing != null) shieldRing.enabled = false;
            if (burstRing != null) burstRing.enabled = false;
            if (chargeGather != null) chargeGather.enabled = false;
            chargeGlowing = false;
            bridge = entryBridge = 0;
            lastFacing = 0f;
            observedThrowVersion = actions?.HoldPresentation.ThrowVersion ?? 0;
            throwShownUntil = double.NegativeInfinity;
            wasGrounded = true; wasMoving = false;
            observedBurst = actions?.ShieldPresentation.BurstVersion ?? 0;
            burstShownAt = double.NegativeInfinity;
        }

        private void OnDisable()
        {
            ResetActions(); effects?.ReleaseOwner(effectOwner); effectOwner=default; audioEffects?.Release();
        }
        private void OnDestroy()
        {
            if (shapeSprite != null) Destroy(shapeSprite);
            if (previewDiscSprite != null) Destroy(previewDiscSprite);
            if (previewRingSprite != null) Destroy(previewRingSprite);
            if (previewDiscTexture != null) Destroy(previewDiscTexture);
            if (previewRingTexture != null) Destroy(previewRingTexture);
            if (rangeRingSprite != null) Destroy(rangeRingSprite);
            if (rangeRingTexture != null) Destroy(rangeRingTexture);
        }
    }
}
