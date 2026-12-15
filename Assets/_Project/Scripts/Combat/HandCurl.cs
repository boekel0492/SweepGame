using UnityEngine;

namespace Sweep.Combat
{
    public static class HandCurl
    {
        private static readonly HumanBodyBones[] RightFingers =
        {
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal
        };

        private static readonly HumanBodyBones[] LeftFingers =
        {
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal
        };

        private static readonly float[] SegmentAngles = { 55f, 75f, 45f };

        public static void Apply(Animator animator, bool left, float curl)
        {
            if (animator == null || curl <= 0f)
            {
                return;
            }

            Transform index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            if (index == null || little == null || hand == null || middle == null)
            {
                return;
            }

            Vector3 fingers = (middle.position - hand.position).normalized;
            Vector3 side = (index.position - little.position).normalized;
            Vector3 palm = Vector3.Cross(fingers, side).normalized;
            if (left)
            {
                palm = -palm;
            }

            HumanBodyBones[] bones = left ? LeftFingers : RightFingers;
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(bones[i]);
                if (bone == null || bone.childCount == 0)
                {
                    continue;
                }

                Vector3 direction = (bone.GetChild(0).position - bone.position).normalized;
                Vector3 axis = Vector3.Cross(direction, palm);
                if (axis.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                bone.rotation = Quaternion.AngleAxis(SegmentAngles[i % 3] * curl, axis.normalized) * bone.rotation;
            }

            Transform thumb = animator.GetBoneTransform(left ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate);
            if (thumb != null && thumb.childCount > 0)
            {
                Vector3 direction = (thumb.GetChild(0).position - thumb.position).normalized;
                Vector3 axis = Vector3.Cross(direction, palm);
                if (axis.sqrMagnitude > 0.0001f)
                {
                    thumb.rotation = Quaternion.AngleAxis(30f * curl, axis.normalized) * thumb.rotation;
                }
            }
        }
    }
}
