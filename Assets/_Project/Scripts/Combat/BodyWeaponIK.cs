using UnityEngine;

namespace Sweep.Combat
{
    [RequireComponent(typeof(Animator))]
    public sealed class BodyWeaponIK : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private BodyWeapon weapon;

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponent<Animator>();
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            WeaponVisual visual = weapon != null ? weapon.CurrentVisual : null;
            float weight = visual != null && visual.gameObject.activeInHierarchy ? 1f : 0f;

            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, weight);
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, weight);
            animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, weight);
            animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, weight);
            if (weight <= 0f)
            {
                return;
            }

            Transform root = weapon.transform;
            WeaponDefinition definition = weapon.CurrentWeapon;
            Vector3 rightOffset = definition != null ? definition.RightWristOffset : Vector3.zero;
            Vector3 leftOffset = definition != null ? definition.LeftWristOffset : Vector3.zero;
            animator.SetIKPosition(AvatarIKGoal.RightHand, visual.transform.TransformPoint(visual.GripRight.localPosition + rightOffset));
            animator.SetIKPosition(AvatarIKGoal.LeftHand, visual.transform.TransformPoint(visual.GripLeft.localPosition + leftOffset));
            animator.SetIKHintPosition(AvatarIKHint.RightElbow, root.position + root.right * 0.45f - root.up * 0.35f);
            animator.SetIKHintPosition(AvatarIKHint.LeftElbow, root.position - root.right * 0.35f - root.up * 0.4f + root.forward * 0.1f);
        }

        private void LateUpdate()
        {
            WeaponVisual visual = weapon != null ? weapon.CurrentVisual : null;
            if (visual == null || !visual.gameObject.activeInHierarchy)
            {
                return;
            }

            WeaponDefinition definition = weapon.CurrentWeapon;
            HandCurl.Apply(animator, false, definition != null ? definition.RightCurl : 0.8f);
            HandCurl.Apply(animator, true, definition != null ? definition.LeftCurl : 0.7f);
        }
    }
}
