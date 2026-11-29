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
        private SpriteRenderer chargeArrow, chargeArrowHead;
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
            foreach (var parameter in animator.parameters)
                hasActionAnimations |= parameter.nameHash == ActionOverride && parameter.type == AnimatorControllerParameterType.Bool;
            if (animator.runtimeAnimatorController == null)
            {
                Debug.LogError("Player visual needs an Animator Controller.", this);
                enabled = false;
            }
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
                chargeArrow = CreateShape("Charge arrow", Color.white);
                chargeArrowHead = CreateShape("Charge arrow head", Color.white);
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
                alternation.Begin(attack.Kind, attack.StartedAt);
            }
            spriteRenderer.enabled = !underground;
            if (underground)
                transform.position = new Vector3(actions.UndergroundPosition.x, actions.UndergroundPosition.y, transform.position.z);
            else transform.localPosition = originalPosition;
            Vector2 velocity = motionState.Velocity;
            bool moving = Mathf.Abs(velocity.x) > 0.1f;
            if (actions != null) spriteRenderer.flipX = actions.Facing < 0f;
            else if (moving) spriteRenderer.flipX = velocity.x < 0f;
            animator.SetBool(Moving, moving && !underground);
            animator.SetBool(Grounded, motionState.IsGrounded);
            animator.SetBool(Rising, velocity.y > 0.1f);
            UpdateAttackAnimation(underground, moving, velocity.y > 0.1f);
            // Apply the selected sprite in this display frame, including during a global hit stop.
            if (hasActionAnimations && animator.GetBool(ActionOverride)) animator.Update(0f);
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
            reactionProperties.SetFloat("_HitFlash", hurt ? Mathf.Clamp01(1 - reaction.Progress * 2) : 0);
            reactionProperties.SetFloat("_OutlineWidth", hurt ? 1f : 0);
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
            UpdateCharge(underground);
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
            effects?.SubmitAttack(effectOwner,actions,alternation.Variant,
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
            var reaction = actions?.ReactionPresentation ?? default;
            bool newAttack = actions != null && actions.AttackPhase != PlayerAttackPhase.Ready &&
                actions.AttackPresentation.Version != reactionAttackVersion;
            if (reaction.Kind == PlayerReaction.Die || (reaction.Kind == PlayerReaction.Hit && !newAttack && reaction.HasDirection))
            {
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
                if (currentAction != 0)
                    animator.Play(motionState.IsGrounded ? (moving ? "Run" : "Idle") : (rising ? "Jump" : "Fall"), 0, 0f);
                currentAction = 0;
                return;
            }
            int strike = alternation.Variant;
            // The strong strike reuses the side swing, or the lift when thrown upward.
            bool upwardStrong = attack.Kind == PlayerAttack.Strong && (actions?.StrongDirection.y ?? 0f) > .7f;
            int state = attack.Kind == PlayerAttack.Strong ? (upwardStrong ? Lift : attack.Airborne ? AirAttacks[0] : GroundAttacks[0])
                : attack.Kind == PlayerAttack.Slam
                ? (phase == PlayerAttackPhase.Windup ? SlamHover : phase == PlayerAttackPhase.Descending ? SlamFall : SlamLand)
                : attack.Kind == PlayerAttack.Lift ? Lift : attack.Kind == PlayerAttack.Emergence ? Emergence
                : attack.Kind == PlayerAttack.Air ? AirAttacks[strike] : GroundAttacks[strike];
            // Clips place their impact at 0.35 and recovery at 0.6. Combat owns all real timing.
            float progress = phase == PlayerAttackPhase.Windup ? 0.35f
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

        // An arrow toward the cursor while charging: cyan and growing, gold once releasing would strike.
        // While carrying an enemy it is gold and shows where a click throws.
        private void UpdateCharge(bool underground)
        {
            if (chargeArrow == null || actions == null) return;
            var charge = actions.ChargePresentation;
            var hold = actions.HoldPresentation;
            bool holding = hold.Holding && hold.Direction.sqrMagnitude > .01f;
            bool show = !underground && (holding || (charge.Active && charge.Direction.sqrMagnitude > .01f));
            chargeArrow.enabled = chargeArrowHead.enabled = show;
            if (!show) return;
            Vector2 direction = (holding ? hold.Direction : charge.Direction).normalized;
            float length = holding ? 1.2f : Mathf.Lerp(.6f, 1.6f, charge.Progress);
            Color color = holding || charge.Ready ? new Color(.95f, .76f, .31f, .95f) : new Color(.35f, .95f, 1f, .8f);
            Vector2 start = (Vector2)transform.position + direction * .6f;
            PlaceArrow(chargeArrow, start + direction * (length * .5f), direction, new Vector2(length, .08f), color, 0f);
            PlaceArrow(chargeArrowHead, start + direction * length, direction, Vector2.one * .22f, color, 45f);
        }

        private void PlaceArrow(SpriteRenderer shape, Vector2 center, Vector2 direction, Vector2 size, Color color, float turn)
        {
            SetPreviewShape(shape, center, size, color);
            shape.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + turn);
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
            alternation.Reset(); pendingHits.Clear(); movementObserver?.Reset(); observedGlitch=actions?.GlitchPresentation.Version??0;
            audioEffects?.Reset(actions);
            spriteRenderer.GetPropertyBlock(reactionProperties);
            reactionProperties.SetFloat("_HitFlash", 0); reactionProperties.SetFloat("_OutlineWidth", 0);
            spriteRenderer.SetPropertyBlock(reactionProperties);
            effects?.ResetOwner(effectOwner,actions?.GlitchPresentation.Version ?? 0);
            if (hasActionAnimations)
            {
                animator.SetBool(ActionOverride, false);
                animator.SetFloat(ActionTime, 0f);
                if (animator.isActiveAndEnabled) animator.Play("Idle", 0, 0f);
            }
            if (attackShape != null) attackShape.enabled = false;
            if (groundMarker != null) groundMarker.enabled = false;
            if (glitchFill != null) glitchFill.enabled = false;
            if (glitchRing != null) glitchRing.enabled = false;
            if (lockOnMarker != null) lockOnMarker.enabled = false;
            if (shieldRing != null) shieldRing.enabled = false;
            if (burstRing != null) burstRing.enabled = false;
            if (chargeArrow != null) chargeArrow.enabled = chargeArrowHead.enabled = false;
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
