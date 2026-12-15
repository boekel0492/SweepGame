using UnityEngine;

namespace Sweep.Player
{
    [CreateAssetMenu(fileName = "PlayerMovement", menuName = "Sweep/Player Movement Settings")]
    public sealed class PlayerMovementSettings : ScriptableObject
    {
        [Header("Speed (m/s)")]
        public float WalkSpeed = 3.4f;
        public float SprintSpeed = 5.6f;
        public float CrouchSpeed = 1.7f;
        public float BackwardMultiplier = 0.75f;
        public float StrafeMultiplier = 0.9f;

        [Header("Acceleration (m/s²)")]
        public float Acceleration = 14f;
        public float Deceleration = 18f;
        [Range(0f, 1f)] public float AirControl = 0.2f;

        [Header("Jump and gravity")]
        public float JumpHeight = 0.95f;
        public float Gravity = 20f;
        public float GroundStickForce = 2f;
        public float MaxFallSpeed = 50f;

        [Header("Body (m)")]
        public float Radius = 0.3f;
        public float StandingHeight = 1.8f;
        public float CrouchHeight = 1.15f;
        public float StandingEyeHeight = 1.62f;
        public float CrouchEyeHeight = 1.0f;
        public float CrouchTransitionSpeed = 7f;

        [Header("Landing (m/s fall speed)")]
        public float SoftLandingSpeed = 2.5f;
        public float HardLandingSpeed = 10f;
    }
}
