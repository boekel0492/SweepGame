using UnityEngine;

namespace Sweep.Player
{
    public sealed class CharacterBodyAnimator : MonoBehaviour
    {
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int DirectionId = Animator.StringToHash("Direction");
        private static readonly int CrouchId = Animator.StringToHash("Crouch");
        private static readonly int VelXId = Animator.StringToHash("VelX");
        private static readonly int VelZId = Animator.StringToHash("VelZ");
        private static readonly int GroundedId = Animator.StringToHash("Grounded");
        private const float AirDelay = 0.18f; // ignore tiny hops over bumps

        [SerializeField] private Animator animator;
        [SerializeField] private float speedDamping = 0.12f;
        [SerializeField] private float groundingSpeed = 4f;

        private Transform model;
        private Transform leftFoot;
        private Transform rightFoot;
        private float baseHeight;
        private float footHeight;
        private float offset;
        private bool grounded = true;
        private bool snapped;
        private float airTime;
        private CharacterLookAt lookAt;

        private void Awake()
        {
            if (animator == null || !animator.isHuman)
            {
                return;
            }

            model = animator.transform;
            lookAt = animator.GetComponent<CharacterLookAt>();
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            baseHeight = model.localPosition.y;
            if (leftFoot != null && rightFoot != null)
            {
                footHeight = Mathf.Min(leftFoot.position.y, rightFoot.position.y) - transform.position.y;
            }
        }

        public void Tick(Vector3 localVelocity, bool grounded, float crouchBlend, float lookPitch, float walkSpeed, float deltaTime)
        {
            if (animator == null)
            {
                return;
            }

            this.grounded = grounded;
            airTime = grounded ? 0f : airTime + deltaTime;
            float speed = grounded ? new Vector2(localVelocity.x, localVelocity.z).magnitude : 0f;
            // Standing uses directional clips (backward/strafe); only the crouch walk is played in reverse.
            float direction = crouchBlend > 0.5f && localVelocity.z < -0.1f ? -1f : 1f;

            animator.SetFloat(SpeedId, speed, speedDamping, deltaTime);
            animator.SetFloat(VelXId, grounded ? localVelocity.x : 0f, speedDamping, deltaTime);
            animator.SetFloat(VelZId, grounded ? localVelocity.z : 0f, speedDamping, deltaTime);
            animator.SetBool(GroundedId, airTime < AirDelay);
            animator.SetFloat(DirectionId, direction);
            animator.SetFloat(CrouchId, crouchBlend);
            if (lookAt != null)
            {
                lookAt.Pitch = lookPitch;
            }
        }

        private void LateUpdate()
        {
            if (model == null || leftFoot == null || rightFoot == null || !grounded)
            {
                return;
            }

            float lowest = Mathf.Min(leftFoot.position.y, rightFoot.position.y) - transform.position.y - offset;
            float target = Mathf.Clamp(footHeight - lowest, -1.2f, 1.2f);
            offset = snapped ? Mathf.MoveTowards(offset, target, groundingSpeed * Time.deltaTime) : target;
            snapped = true;

            Vector3 position = model.localPosition;
            position.y = baseHeight + offset;
            model.localPosition = position;
        }
    }
}
