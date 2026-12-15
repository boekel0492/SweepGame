using UnityEngine;

namespace Sweep.Player
{
    public sealed class CharacterBodyAnimator : MonoBehaviour
    {
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int DirectionId = Animator.StringToHash("Direction");
        private static readonly int CrouchId = Animator.StringToHash("Crouch");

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

        private void Awake()
        {
            if (animator == null || !animator.isHuman)
            {
                return;
            }

            model = animator.transform;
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
            float speed = grounded ? new Vector2(localVelocity.x, localVelocity.z).magnitude : 0f;
            float direction = localVelocity.z < -0.1f ? -1f : 1f;

            animator.SetFloat(SpeedId, speed, speedDamping, deltaTime);
            animator.SetFloat(DirectionId, direction);
            animator.SetFloat(CrouchId, crouchBlend);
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
