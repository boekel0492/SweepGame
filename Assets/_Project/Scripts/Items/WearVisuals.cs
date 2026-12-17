using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.Items
{
    public static class WearVisuals
    {
        public static Transform Bone(Animator animator, WearSlot slot)
        {
            if (animator == null || !animator.isHuman)
            {
                return null;
            }

            switch (slot)
            {
                case WearSlot.Rug:
                    return animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
                case WearSlot.Hoofd:
                    return animator.GetBoneTransform(HumanBodyBones.Head);
                default:
                    return null;
            }
        }

        public static GameObject Attach(Animator animator, ItemDefinition definition, ShadowCastingMode shadows)
        {
            if (definition == null || definition.Model == null || definition.Wear == WearSlot.None)
            {
                return null;
            }

            Transform bone = Bone(animator, definition.Wear);
            if (bone == null)
            {
                return null;
            }

            Transform frame = animator.transform;
            GameObject visual = Object.Instantiate(definition.Model);
            visual.name = "Wear_" + definition.Key;
            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(collider);
            }

            foreach (MonoBehaviour behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true))
            {
                Object.Destroy(behaviour);
            }

            Vector3 up = Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(frame.forward, up).normalized;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = Vector3.forward;
            }

            Quaternion body = Quaternion.LookRotation(forward, up);
            visual.transform.position = bone.position + body * definition.WearOffset;
            visual.transform.rotation = body * Quaternion.Euler(definition.WearRotation);
            visual.transform.SetParent(bone, true);

            int layer = bone.gameObject.layer;
            foreach (Transform child in visual.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }

            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = shadows;
            }

            return visual;
        }

        public static void Clear(List<GameObject> visuals)
        {
            foreach (GameObject visual in visuals)
            {
                if (visual != null)
                {
                    Object.Destroy(visual);
                }
            }

            visuals.Clear();
        }
    }
}
