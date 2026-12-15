using UnityEngine;

namespace Sweep.Player
{
    [RequireComponent(typeof(Animator))]
    public sealed class ViewmodelArms : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform rightTarget;
        [SerializeField] private Transform leftTarget;
        [SerializeField] private Transform rightHint;
        [SerializeField] private Transform leftHint;
        [SerializeField] private Vector3 rightFingers = new Vector3(-0.2f, -0.5f, 1f);
        [SerializeField] private Vector3 rightThumbSide = new Vector3(0f, 1f, 0.3f);
        [SerializeField] private Vector3 leftFingers = new Vector3(0.7f, 0.3f, 0.7f);
        [SerializeField] private Vector3 leftThumbSide = new Vector3(0.3f, 0f, 1f);
        [SerializeField] private Vector3 headOffset = new Vector3(0f, -0.1f, 0.06f);

        private Transform head;

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponent<Animator>();
            }

            head = animator.GetBoneTransform(HumanBodyBones.Head);
        }

        private void LateUpdate()
        {
            if (head == null || transform.parent == null)
            {
                return;
            }

            transform.position += transform.parent.TransformPoint(headOffset) - head.position;
            Orient(HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal, rightFingers, rightThumbSide);
            Orient(HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal, leftFingers, leftThumbSide);
        }

        private void Orient(HumanBodyBones handBone, HumanBodyBones middleBone, HumanBodyBones indexBone, HumanBodyBones littleBone, Vector3 fingers, Vector3 thumbSide)
        {
            Transform hand = animator.GetBoneTransform(handBone);
            Transform middle = animator.GetBoneTransform(middleBone);
            Transform index = animator.GetBoneTransform(indexBone);
            Transform little = animator.GetBoneTransform(littleBone);
            if (hand == null || middle == null || index == null || little == null)
            {
                return;
            }

            Quaternion current = Quaternion.LookRotation(middle.position - hand.position, index.position - little.position);
            Quaternion wanted = Quaternion.LookRotation(transform.parent.TransformDirection(fingers), transform.parent.TransformDirection(thumbSide));
            hand.rotation = wanted * Quaternion.Inverse(current) * hand.rotation;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            Apply(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, rightTarget, rightHint);
            Apply(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, leftTarget, leftHint);
        }

        private void Apply(AvatarIKGoal goal, AvatarIKHint hint, Transform target, Transform hintTarget)
        {
            if (target == null)
            {
                return;
            }

            animator.SetIKPositionWeight(goal, 1f);
            animator.SetIKPosition(goal, target.position);

            if (hintTarget != null)
            {
                animator.SetIKHintPositionWeight(hint, 1f);
                animator.SetIKHintPosition(hint, hintTarget.position);
            }
        }
    }
}
