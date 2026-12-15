using UnityEngine;

namespace Sweep.Player
{
    public sealed class ViewmodelAnimator : MonoBehaviour
    {
        [Header("Look sway")]
        [SerializeField] private float swayPerCount = 0.035f;
        [SerializeField] private float maxSwayAngle = 4f;
        [SerializeField] private float swaySmoothing = 9f;

        [Header("Movement")]
        [SerializeField] private float walkBobAmount = 0.010f;
        [SerializeField] private float sprintBobAmount = 0.022f;
        [SerializeField] private float strideLength = 1.5f;
        [SerializeField] private float moveTilt = 2.5f;

        [Header("Poses")]
        [SerializeField] private Vector3 sprintPosition = new Vector3(0.04f, -0.05f, -0.03f);
        [SerializeField] private Vector3 sprintRotation = new Vector3(14f, -28f, 10f);
        [SerializeField] private Vector3 crouchPosition = new Vector3(-0.01f, 0.01f, 0f);
        [SerializeField] private float poseSpeed = 7f;

        [Header("Jump and landing")]
        [SerializeField] private float jumpLift = 0.025f;
        [SerializeField] private float landingKickPerSpeed = 0.006f;
        [SerializeField] private float spring = 120f;
        [SerializeField] private float damping = 16f;

        private Vector3 restPosition;
        private Quaternion restRotation;
        private Vector2 sway;
        private float bobPhase;
        private float bobWeight;
        private float sprintBlend;
        private float tilt;
        private float kickOffset;
        private float kickVelocity;

        public float AimBlend { get; set; }

        private void Awake()
        {
            restPosition = transform.localPosition;
            restRotation = transform.localRotation;
        }

        public void Tick(Vector2 lookDelta, Vector3 localVelocity, bool grounded, bool sprinting, float crouchBlend, float deltaTime)
        {
            float smoothing = 1f - Mathf.Exp(-swaySmoothing * deltaTime);
            Vector2 targetSway = new Vector2(
                Mathf.Clamp(-lookDelta.x * swayPerCount, -maxSwayAngle, maxSwayAngle),
                Mathf.Clamp(lookDelta.y * swayPerCount, -maxSwayAngle, maxSwayAngle));
            sway = Vector2.Lerp(sway, targetSway, smoothing);

            float speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            bobWeight = Mathf.MoveTowards(bobWeight, grounded && speed > 0.2f ? 1f : 0f, deltaTime * 5f);
            bobPhase += speed / strideLength * Mathf.PI * deltaTime;

            sprintBlend = Mathf.MoveTowards(sprintBlend, sprinting ? 1f : 0f, deltaTime * poseSpeed);
            float amount = Mathf.Lerp(walkBobAmount, sprintBobAmount, sprintBlend) * Mathf.Lerp(1f, 0.5f, crouchBlend);
            Vector3 bob = new Vector3(Mathf.Sin(bobPhase) * amount, -Mathf.Abs(Mathf.Cos(bobPhase)) * amount, 0f) * bobWeight;

            tilt = Mathf.Lerp(tilt, -localVelocity.x * moveTilt / 3.4f, smoothing);

            float force = -kickOffset * spring - kickVelocity * damping;
            kickVelocity += force * deltaTime;
            kickOffset += kickVelocity * deltaTime;

            float steady = 1f - AimBlend * 0.85f;
            Vector3 position = restPosition
                + bob * steady
                + sprintPosition * sprintBlend
                + crouchPosition * crouchBlend * steady
                + Vector3.up * kickOffset * steady;

            Quaternion rotation = restRotation
                * Quaternion.Euler(sprintRotation * sprintBlend)
                * Quaternion.Euler(sway.y * steady, sway.x * steady, (tilt + sway.x * 0.5f) * steady);

            transform.localPosition = position;
            transform.localRotation = rotation;
        }

        public void OnJumped()
        {
            kickVelocity += jumpLift * spring * 0.15f;
        }

        public void OnLanded(float fallSpeed)
        {
            kickVelocity -= Mathf.Min(fallSpeed * landingKickPerSpeed, 0.06f) * spring * 0.15f;
        }
    }
}
