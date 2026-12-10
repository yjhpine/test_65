using UnityEngine;

namespace ActionPlatformer.Player
{
    [CreateAssetMenu(menuName = "Action Platformer/Audio/Player SFX")]
    public sealed class PlayerSfxDefinition : ScriptableObject
    {
        [SerializeField] private AudioClip[] swings, hits, landings;
        [SerializeField] private AudioClip heavySwing, heavyHit, slamLanding, glitch;
        [SerializeField, Range(0, 1)] private float swingVolume = .32f;
        [SerializeField, Range(0, 1)] private float hitVolume = .42f;
        [SerializeField, Range(0, 1)] private float landingVolume = .24f;
        [SerializeField, Range(0, 1)] private float glitchVolume = .38f;
        [Tooltip("Played when the player loses health.")]
        [SerializeField] private AudioClip hurt;
        [SerializeField, Range(0, 1)] private float hurtVolume = .5f;
        [Header("Movement")]
        [Tooltip("One step, played twice per run loop when a foot meets the ground.")]
        [SerializeField] private AudioClip footstep;
        [SerializeField, Range(0, 1)] private float footstepVolume = .2f;
        [SerializeField] private AudioClip jump;
        [SerializeField, Range(0, 1)] private float jumpVolume = .3f;
        [Header("Contact")]
        [Tooltip("Played when an attack meets a guarding shield and deals nothing.")]
        [SerializeField] private AudioClip shieldBlock;
        [SerializeField, Range(0, 1)] private float shieldBlockVolume = .45f;
        [Tooltip("Shared by every enemy: played when the player's attack damages one.")]
        [SerializeField] private AudioClip enemyHurt;
        [SerializeField, Range(0, 1)] private float enemyHurtVolume = .35f;
        [Tooltip("Shared by every enemy: played when the player's attack kills one.")]
        [SerializeField] private AudioClip enemyDeath;
        [SerializeField, Range(0, 1)] private float enemyDeathVolume = .45f;
        public AudioClip Footstep => footstep;
        public float FootstepVolume => footstepVolume;
        public AudioClip Jump => jump;
        public float JumpVolume => jumpVolume;
        public AudioClip ShieldBlock => shieldBlock;
        public float ShieldBlockVolume => shieldBlockVolume;
        public AudioClip EnemyHurt => enemyHurt;
        public float EnemyHurtVolume => enemyHurtVolume;
        public AudioClip EnemyDeath => enemyDeath;
        public float EnemyDeathVolume => enemyDeathVolume;
        public AudioClip Hurt => hurt;
        public float HurtVolume => hurtVolume;
        public AudioClip[] Swings => swings;
        public AudioClip[] Hits => hits;
        public AudioClip[] Landings => landings;
        public AudioClip HeavySwing => heavySwing;
        public AudioClip HeavyHit => heavyHit;
        public AudioClip SlamLanding => slamLanding;
        public AudioClip Glitch => glitch;
        public float SwingVolume => swingVolume;
        public float HitVolume => hitVolume;
        public float LandingVolume => landingVolume;
        public float GlitchVolume => glitchVolume;
    }
}
