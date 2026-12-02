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
        // Jump targets (2026-12-02, GLITCH 점프 조작 기준); gravities and take-off speed are solved from them (JumpArc).
        [Header("Jump")]
        [Tooltip("Height of a full jump (jump held to the top).")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 4f;
        [Tooltip("How far ahead of take-off a held jump at run speed reaches its top. Time to the top = this ÷ run speed.")]
        [SerializeField, Min(0.1f)] private float jumpApexDistance = 6f;
        [Tooltip("How far a held jump at run speed travels before landing at take-off height. Air time = this ÷ run speed.")]
        [SerializeField, Min(0.2f)] private float jumpDistance = 10f;
        [Tooltip("Height of a jump let go on take-off. Letting go keeps the rise speed and slows it so this is the lowest jump.")]
        [SerializeField, Min(0.01f)] private float tapJumpHeight = 1f;
        [Tooltip("Below the top of a held jump, this band (rising and falling) has its gravity scaled.")]
        [SerializeField, Min(0f)] private float apexBand = 0.25f;
        [SerializeField, Range(0.05f, 1f)] private float apexGravityScale = 0.5f;
        [SerializeField, Min(1f)] private float maxFallSpeed = 28f;
        [SerializeField, Range(0f, 0.3f)] private float coyoteTime = 0.1f;
        [SerializeField, Range(0f, 0.3f)] private float inputBufferTime = 0.13f;
        // Wall jump (2026-12-02, user: 벽에 붙었을때 스페이스로 점프): Space on a wall kicks away from it with a normal jump's
        // rise; the kick's sideways speed holds for a moment before air control returns.
        [Header("Wall jump")]
        [Tooltip("Sideways speed of the kick away from the wall (15 = the authored run speed, so a held jump with the stick " +
            "pushed away follows the running jump's arc). 0 jumps straight up.")]
        [SerializeField, Min(0f)] private float wallJumpSpeed = 15f;
        [Tooltip("Seconds the kick's sideways speed holds, ignoring the stick, before normal air control. 0 = none.")]
        [SerializeField, Range(0f, 0.5f)] private float wallJumpLock = 0.15f;

        public float RunSpeed => runSpeed;
        public float GroundAcceleration => groundAcceleration;
        public float GroundBraking => groundBraking;
        public float AirAcceleration => airAcceleration;
        public float AirBraking => airBraking;
        // Solved on every read (a few square roots), so edits in the Inspector or by tests apply at once.
        public JumpArc Jump => JumpArc.Solve(jumpHeight, jumpApexDistance / runSpeed, jumpDistance / runSpeed,
            tapJumpHeight, apexBand, apexGravityScale);
        public float JumpSpeed => Jump.TakeoffSpeed;
        // Rising that is not a held jump (a launch or knockback lift) uses the held rise's gravity.
        public float RiseGravity => Jump.RiseGravity;
        public float FallGravity => Jump.FallGravity;
        public float MaxFallSpeed => maxFallSpeed;
        public float CoyoteTime => coyoteTime;
        public float InputBufferTime => inputBufferTime;
        public float WallJumpSpeed => wallJumpSpeed;
        public float WallJumpLock => wallJumpLock;
    }
}
