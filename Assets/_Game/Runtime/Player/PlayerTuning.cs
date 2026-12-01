using UnityEngine;

namespace ActionPlatformer.Player
{
    [CreateAssetMenu(menuName = "Action Platformer/Player Tuning")]
    public sealed class PlayerTuning : ScriptableObject
    {
        [Header("Horizontal movement")]
        [SerializeField, Min(0.1f)] private float runSpeed = 10.5f;
        [SerializeField, Min(1f)] private float groundAcceleration = 125f;
        [SerializeField, Min(1f)] private float groundBraking = 110f;
        [SerializeField, Min(1f)] private float airAcceleration = 45f;
        [SerializeField, Min(0f)] private float airBraking = 3f;
        [Header("Jump")]
        [Tooltip("Height of a full jump (jump held to the top).")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 3.2f;
        [Tooltip("However early jump is let go, the jump still tops out at least this high (12-01, user: 최소 4 최대 6). "
            + "An early release is held off until that height is in reach, then the rise eases into it. 0 = cut at once, as before.")]
        [SerializeField, Min(0f)] private float minJumpHeight;
        [SerializeField, Min(1f)] private float riseGravity = 32f;
        [SerializeField, Min(1f)] private float fallGravity = 55f;
        [SerializeField, Min(1f)] private float maxFallSpeed = 28f;
        [SerializeField, Range(0.1f, 1f)] private float jumpCutMultiplier = 0.45f;
        [SerializeField, Range(0f, 0.3f)] private float coyoteTime = 0.1f;
        [SerializeField, Range(0f, 0.3f)] private float inputBufferTime = 0.13f;

        public float RunSpeed => runSpeed;
        public float GroundAcceleration => groundAcceleration;
        public float GroundBraking => groundBraking;
        public float AirAcceleration => airAcceleration;
        public float AirBraking => airBraking;
        public float JumpSpeed => MovementMath.JumpSpeed(jumpHeight, riseGravity);
        public float MinJumpHeight => Mathf.Min(minJumpHeight, jumpHeight);
        public float RiseGravity => riseGravity;
        public float FallGravity => fallGravity;
        public float MaxFallSpeed => maxFallSpeed;
        public float JumpCutMultiplier => jumpCutMultiplier;
        public float CoyoteTime => coyoteTime;
        public float InputBufferTime => inputBufferTime;
    }
}
