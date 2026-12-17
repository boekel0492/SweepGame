using UnityEngine;

namespace Sweep.Player
{
    /// <summary>
    /// Head and eye life for the humanoid body: the head follows the aim pitch (or a target such as the
    /// inventory preview camera) through humanoid look-at IK, and the eyes make small, quick saccades
    /// like a real person scanning around. Needs IK Pass on the base layer.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterLookAt : MonoBehaviour
    {
        [SerializeField] private float bodyWeight = 0.15f;
        [SerializeField] private float headWeight = 0.6f;
        [SerializeField] private float eyesWeight = 1f;
        [SerializeField] private float clampWeight = 0.55f;
        [SerializeField] private float maxPitch = 60f;

        private Animator animator;
        private Transform head;
        private Transform neck;
        private Transform leftEye;
        private Transform rightEye;
        private float pitch;
        private float smoothedPitch;
        private Vector2 saccade;
        private Vector2 saccadeTarget;
        private float nextSaccade;
        private bool lookAtTarget;
        private float targetBlend;

        /// <summary>Aim pitch in degrees, positive looks down (same sign as the first-person camera).</summary>
        public float Pitch
        {
            get => pitch;
            set => pitch = value;
        }

        /// <summary>Optional point of interest (e.g. the preview camera). The character looks at it now and then.</summary>
        public Transform Target { get; set; }

        /// <summary>How often the character chooses to look at <see cref="Target"/> (0..1).</summary>
        public float TargetChance { get; set; } = 0.65f;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            if (animator == null || !animator.isHuman)
            {
                enabled = false;
                return;
            }

            head = animator.GetBoneTransform(HumanBodyBones.Head);
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            leftEye = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            rightEye = animator.GetBoneTransform(HumanBodyBones.RightEye);
            nextSaccade = Time.time + Random.Range(0.3f, 1.5f);
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (Time.time >= nextSaccade)
            {
                nextSaccade = Time.time + Random.Range(0.5f, 3f);
                // Mostly tiny fixation shifts, sometimes a real glance to the side.
                bool glance = Random.value < 0.22f;
                saccadeTarget = glance
                    ? new Vector2(Random.Range(-15f, 15f), Random.Range(-6f, 5f))
                    : new Vector2(Random.Range(-4f, 4f), Random.Range(-2.5f, 2.5f));
                if (Target != null)
                {
                    lookAtTarget = Random.value < TargetChance;
                    if (lookAtTarget)
                    {
                        saccadeTarget *= 0.25f;
                    }
                }
            }

            // Saccades are fast (~50 ms); the head eases.
            saccade = Vector2.Lerp(saccade, saccadeTarget, 1f - Mathf.Exp(-30f * deltaTime));
            smoothedPitch = Mathf.Lerp(smoothedPitch, Mathf.Clamp(pitch, -maxPitch, maxPitch), 1f - Mathf.Exp(-12f * deltaTime));
            targetBlend = Mathf.MoveTowards(targetBlend, Target != null && lookAtTarget ? 1f : 0f, deltaTime * 1.5f);
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (head == null || layerIndex != 0)
            {
                return;
            }

            Vector3 origin = head.position;
            Vector3 aim = transform.rotation * Quaternion.Euler(smoothedPitch, 0f, 0f) * Vector3.forward;
            Vector3 point = origin + aim * 10f;
            if (Target != null && targetBlend > 0f)
            {
                point = Vector3.Lerp(point, Target.position, Mathf.SmoothStep(0f, 1f, targetBlend));
            }

            animator.SetLookAtWeight(1f, bodyWeight, headWeight, eyesWeight, clampWeight);
            animator.SetLookAtPosition(point);
        }

        private void LateUpdate()
        {
            if (head == null || leftEye == null || rightEye == null)
            {
                return;
            }

            // Face frame from the eyes themselves, so it holds for any head pose.
            Vector3 right = rightEye.position - leftEye.position;
            Vector3 up = neck != null ? head.position - neck.position : transform.up;
            if (right.sqrMagnitude < 1e-6f || up.sqrMagnitude < 1e-6f)
            {
                return;
            }

            right.Normalize();
            Vector3 forward = Vector3.Cross(right, up).normalized;
            up = Vector3.Cross(forward, right);
            Quaternion offset = Quaternion.AngleAxis(saccade.x, up) * Quaternion.AngleAxis(saccade.y, right);
            leftEye.rotation = offset * leftEye.rotation;
            rightEye.rotation = offset * rightEye.rotation;
        }
    }
}
