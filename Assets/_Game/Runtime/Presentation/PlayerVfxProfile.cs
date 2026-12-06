using UnityEngine;
namespace ActionPlatformer.Presentation
{
    [CreateAssetMenu(menuName="Action Platformer/Presentation/Player VFX")]
    public sealed class PlayerVfxProfile : ScriptableObject
    {
        [SerializeField] private Sprite[] basicAttackEffectFrames;
        public Sprite[] BasicAttackEffectFrames => basicAttackEffectFrames;
        [SerializeField] private Sprite[] comboSlash1Frames;
        [SerializeField] private Sprite[] comboSlash2Frames;
        [SerializeField] private Sprite[] comboSlash3Frames;
        public Sprite[] ComboSlash1Frames => comboSlash1Frames;
        public Sprite[] ComboSlash2Frames => comboSlash2Frames;
        public Sprite[] ComboSlash3Frames => comboSlash3Frames;
        public Sprite[] ComboSlashFrames(int strike) => strike == 3 ? comboSlash3Frames :
            strike == 2 ? comboSlash2Frames : comboSlash1Frames;
        // Glitch slashes traced on the 36 px hero's own sword trails (Tools/PixelFx hero-slash-*): drawn at their own
        // size with the pivot on the hero's pivot, facing right. The trail follows the sprite, so it is picked like the
        // sprite: by the alternating swing (variant 0 = Attack1 art, 1 = Attack2 art), with a heavier cut for the finisher.
        // Lift, emergence and the slam's landing have one art each.
        [SerializeField] private Sprite[] groundSlash1Frames;
        [SerializeField] private Sprite[] groundSlash2Frames;
        [SerializeField] private Sprite[] groundFinisher1Frames;
        [SerializeField] private Sprite[] groundFinisher2Frames;
        [SerializeField] private Sprite[] airSlash1Frames;
        [SerializeField] private Sprite[] airSlash2Frames;
        [SerializeField] private Sprite[] airFinisher1Frames;
        [SerializeField] private Sprite[] airFinisher2Frames;
        [SerializeField] private Sprite[] liftSlashFrames;
        [SerializeField] private Sprite[] liftFinisherFrames;
        [SerializeField] private Sprite[] emergenceSlashFrames;
        [SerializeField] private Sprite[] emergenceFinisherFrames;
        [SerializeField] private Sprite[] slamSlashFrames;
        [SerializeField] private Sprite[] slamFinisherFrames;
        public Sprite[] TrailSlashFrames(ActionPlatformer.Player.PlayerAttack kind, int variant, bool finisher)
        {
            switch (kind)
            {
                case ActionPlatformer.Player.PlayerAttack.Side:
                    return finisher ? (variant == 1 ? groundFinisher2Frames : groundFinisher1Frames) : variant == 1 ? groundSlash2Frames : groundSlash1Frames;
                case ActionPlatformer.Player.PlayerAttack.Air:
                    return finisher ? (variant == 1 ? airFinisher2Frames : airFinisher1Frames) : variant == 1 ? airSlash2Frames : airSlash1Frames;
                case ActionPlatformer.Player.PlayerAttack.Lift: return finisher ? liftFinisherFrames : liftSlashFrames;
                case ActionPlatformer.Player.PlayerAttack.Emergence: return finisher ? emergenceFinisherFrames : emergenceSlashFrames;
                case ActionPlatformer.Player.PlayerAttack.Slam: return finisher ? slamFinisherFrames : slamSlashFrames;
                default: return null;
            }
        }
        // The charged strike (2026-11-30, Tools/PixelFx hero-slash-strong): one long crescent drawn at its own size with
        // the pivot on the hero's pivot, facing right, from the end of the windup on (time-based, it outlasts the attack).
        [SerializeField] private Sprite[] strongSlashFrames;
        public Sprite[] StrongSlashFrames => strongSlashFrames;
        [SerializeField, Min(1f)] private float strongSlashFps = 60f;
        public float StrongSlashFps => strongSlashFps;
        // The charged strike aimed up (2026-12-06, Tools/PixelFx hero-slash-strong-up): the same crescent cut the lift's way,
        // rising from the floor in front of her to its fullest up and forward and curling over her head. Drawn like the
        // level one (its own size, pivot on the hero's pivot, facing right, at StrongSlashFps).
        [SerializeField] private Sprite[] strongUpSlashFrames;
        public Sprite[] StrongUpSlashFrames => strongUpSlashFrames;
        // The ground combo's first and second swings (2026-12-02, Tools/PixelFx hero-slash-ground1/2-arc): drawn like the
        // charged strike's crescent at half its size (pivot on the hero's pivot, facing right, from the end of the windup
        // on, time-based). They replace those swings' traced trails; their sprites no longer draw a trail of their own.
        [SerializeField] private Sprite[] groundArc1Frames;
        [SerializeField] private Sprite[] groundArc2Frames;
        // The finisher's spin (hero-slash-ground3-arc, 12-02): one turn round her at hip height, hidden behind her body.
        [SerializeField] private Sprite[] groundArc3Frames;
        [SerializeField, Min(1f)] private float groundArcFps = 60f;
        // variant: 0 the first swing's art, 1 the second's, 2 the finisher's spin.
        public Sprite[] GroundArcFrames(int variant) => variant == 2 ? groundArc3Frames : variant == 1 ? groundArc2Frames
            : variant == 0 ? groundArc1Frames : null;
        public float GroundArcFps => groundArcFps;
        // The other sword swings' crescents (12-02, hero-slash-air2, lift, emergence, slam -arc): the same drawing at the
        // same size, each on the trail its sprite drew; played like the ground swings' at GroundArcFps. Air swings 1 and 3
        // draw ground 1's (user: 공중 1,3타는 지상 1타꺼 써).
        [SerializeField] private Sprite[] air2ArcFrames;
        [SerializeField] private Sprite[] liftArcFrames;
        [SerializeField] private Sprite[] slamArcFrames;
        // The crescent an attack draws (variant: the swing's art, 0 / 1 / 2 the finisher spin on the ground); null: none.
        public Sprite[] AttackArcFrames(ActionPlatformer.Player.PlayerAttack kind, int variant)
        {
            switch (kind)
            {
                case ActionPlatformer.Player.PlayerAttack.Side: return GroundArcFrames(variant);
                case ActionPlatformer.Player.PlayerAttack.Air: return variant == 1 ? air2ArcFrames : groundArc1Frames;
                // The emergence swings the lift's motion, so it draws the lift's arch (12-02).
                case ActionPlatformer.Player.PlayerAttack.Lift:
                case ActionPlatformer.Player.PlayerAttack.Emergence: return liftArcFrames;
                case ActionPlatformer.Player.PlayerAttack.Slam: return slamArcFrames;
                default: return null;
            }
        }
        // Glitch energy drawn into the hero while the strike charges (Tools/PixelFx charge-gather), on the hero's pixel
        // grid around her pivot; picked by how far the charge has filled, not by time.
        [SerializeField] private Sprite[] chargeGatherFrames;
        public Sprite[] ChargeGatherFrames => chargeGatherFrames;
        [SerializeField] private Sprite[] glitchEffectFrames;
        public Sprite[] GlitchEffectFrames => glitchEffectFrames;
        [SerializeField] private Sprite[] jumpDustFrames;
        public Sprite[] JumpDustFrames => jumpDustFrames;
        [SerializeField] private Sprite[] groundDustFrames;
        public Sprite[] GroundDustFrames => groundDustFrames;
        [SerializeField] private Sprite[] hitImpactFrames;
        public Sprite[] HitImpactFrames => hitImpactFrames;
        [SerializeField] private Sprite[] finisherImpactFrames;
        public Sprite[] FinisherImpactFrames => finisherImpactFrames;
        // One-shots played at the sprites' own size: debris that lingers after a hit, and a burst where a kill's target stood.
        [SerializeField] private Sprite[] hitDebrisFrames;
        public Sprite[] HitDebrisFrames => hitDebrisFrames;
        [SerializeField] private Sprite[] killShatterFrames;
        public Sprite[] KillShatterFrames => killShatterFrames;
        [SerializeField, Min(1f)] private float contactBurstFps = 30f;
        public float ContactBurstFps => contactBurstFps;
        // Looping glitch destination marker while aiming, at the sprites' own size. Empty keeps the plain circle.
        [SerializeField] private Sprite[] glitchMarkerReadyFrames;
        public Sprite[] GlitchMarkerReadyFrames => glitchMarkerReadyFrames;
        [SerializeField] private Sprite[] glitchMarkerBlockedFrames;
        public Sprite[] GlitchMarkerBlockedFrames => glitchMarkerBlockedFrames;
        [SerializeField, Min(1f)] private float glitchMarkerFps = 30f;
        public float GlitchMarkerFps => glitchMarkerFps;
        // Reticle round the monster a glitch locked onto, at the sprites' own size (scaled up only for big bodies). Empty shows nothing.
        [SerializeField] private Sprite[] lockOnFrames;
        public Sprite[] LockOnFrames => lockOnFrames;
        [SerializeField, Min(1f)] private float lockOnFps = 30f;
        public float LockOnFps => lockOnFps;
        // Straight teal/red streak between a glitch's departure and arrival, tiled at the sprites' own size along the
        // path (left-edge pivot, +x = travel). Empty keeps the older row of small sparks between the endpoints.
        [SerializeField] private Sprite[] glitchStreakFrames;
        public Sprite[] GlitchStreakFrames => glitchStreakFrames;
        [SerializeField, Min(1f)] private float glitchStreakFps = 30f;
        public float GlitchStreakFps => glitchStreakFps;
        [Tooltip("Real seconds for the streak to shoot from the departure to the arrival (the arrival burst waits for it).")]
        [SerializeField, Min(0f)] private float glitchStreakDrawTime = .05f;
        public float GlitchStreakDrawTime => glitchStreakDrawTime;
        [Tooltip("Share of the streak's frames after which its tail pulls in from the departure side.")]
        [SerializeField, Range(0f, 1f)] private float glitchStreakRetractStart = .6f;
        public float GlitchStreakRetractStart => glitchStreakRetractStart;
        [SerializeField] private Vector2 dustFootOffset = new Vector2(0, -.83f);
        public Vector2 DustFootOffset => dustFootOffset;
        [SerializeField] private Material actionEffectMaterial;
        public Material ActionEffectMaterial => actionEffectMaterial;
        [SerializeField, Min(0.01f)] private float basicAttackEffectSize = 2f;
        public float BasicAttackEffectSize => basicAttackEffectSize;
        [SerializeField, Min(0.01f)] private float glitchEffectSize = 2.5f;
        public float GlitchEffectSize => glitchEffectSize;
        [SerializeField, Min(1f)] private float glitchEffectFps = 30f;
        public float GlitchEffectFps => glitchEffectFps;
        [SerializeField, Min(0.1f)] private float glitchTrailSpacing = .6f;
        public float GlitchTrailSpacing => glitchTrailSpacing;
        [SerializeField, Min(0.001f)] private float glitchTrailInterval = .025f;
        public float GlitchTrailInterval => glitchTrailInterval;
    }
}
