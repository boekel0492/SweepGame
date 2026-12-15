using Sweep.Core;
using Sweep.Settings;
using UnityEngine;

namespace Sweep.Player
{
    public sealed class FirstPersonLook : MonoBehaviour
    {
        private const float DegreesPerCount = 0.022f;
        private const float ReferenceAspect = 16f / 9f;

        [SerializeField] private Transform cameraPivot;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private float maxPitch = 85f;
        [SerializeField] private float sprintFovBoost = 3f;
        [SerializeField] private float fovSmoothing = 8f;
        [SerializeField] private float landingDipPerSpeed = 0.012f;
        [SerializeField] private float maxLandingDip = 0.12f;
        [SerializeField] private float landingSpring = 90f;
        [SerializeField] private float landingDamping = 14f;

        private float yaw;
        private float pitch;
        private float sensitivity = 2f;
        private float multiplierX = 1f;
        private float multiplierY = 1f;
        private bool invert;
        private float baseHorizontalFov = 90f;
        private float sprintBlend;
        private float landingOffset;
        private float landingVelocity;
        private float aimBlend;
        private float aimHorizontalFov = 70f;

        public float Pitch => pitch;
        public float Yaw => yaw;
        public Camera PlayerCamera => playerCamera;

        private void Start()
        {
            yaw = transform.eulerAngles.y;
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                Apply(service.Current);
                service.Applied += Apply;
            }

            playerCamera.fieldOfView = ToVertical(baseHorizontalFov);
        }

        private void OnDestroy()
        {
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                service.Applied -= Apply;
            }
        }

        public void Tick(Vector2 lookDelta, float eyeHeight, bool sprinting, float deltaTime)
        {
            float zoom = Mathf.Lerp(1f, aimHorizontalFov / Mathf.Max(1f, baseHorizontalFov), aimBlend);
            float scale = DegreesPerCount * sensitivity * zoom;
            yaw += lookDelta.x * scale * multiplierX;
            pitch -= lookDelta.y * scale * multiplierY * (invert ? -1f : 1f);
            pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            float springForce = -landingOffset * landingSpring - landingVelocity * landingDamping;
            landingVelocity += springForce * deltaTime;
            landingOffset += landingVelocity * deltaTime;
            cameraPivot.localPosition = new Vector3(0f, eyeHeight + landingOffset, 0f);

            sprintBlend = Mathf.MoveTowards(sprintBlend, sprinting ? 1f : 0f, deltaTime * 4f);
            float hipFov = baseHorizontalFov + sprintFovBoost * sprintBlend;
            float targetFov = ToVertical(Mathf.Lerp(hipFov, aimHorizontalFov, aimBlend));
            float smoothing = aimBlend > 0.01f ? fovSmoothing * 2.5f : fovSmoothing;
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, 1f - Mathf.Exp(-smoothing * deltaTime));
        }

        public void SetAim(float blend, float horizontalFov)
        {
            aimBlend = Mathf.Clamp01(blend);
            aimHorizontalFov = Mathf.Clamp(horizontalFov, 5f, 120f);
        }

        public void AddRecoil(float up, float sideways)
        {
            pitch = Mathf.Clamp(pitch - up, -maxPitch, maxPitch);
            yaw += sideways;
        }

        public void AddLandingImpact(float fallSpeed)
        {
            landingVelocity -= Mathf.Min(fallSpeed * landingDipPerSpeed, maxLandingDip) * landingSpring * 0.12f;
        }

        private void Apply(GameSettings settings)
        {
            sensitivity = Mathf.Max(1, settings.MouseSensitivity) / 25f;
            multiplierX = settings.MouseSensitivityX / 100f;
            multiplierY = settings.MouseSensitivityY / 100f;
            invert = settings.InvertMouse;
            baseHorizontalFov = settings.FieldOfView;
        }

        private static float ToVertical(float horizontalFov)
        {
            return Camera.HorizontalToVerticalFieldOfView(horizontalFov, ReferenceAspect);
        }
    }
}
