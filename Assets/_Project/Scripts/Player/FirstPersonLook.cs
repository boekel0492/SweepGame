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
        [SerializeField] private float maxFreeLookYaw = 110f;
        [SerializeField] private float maxFreeLookPitch = 80f;
        [SerializeField] private float freeLookReturnSpeed = 10f;
        [SerializeField] private float stepLength = 1.6f;
        [SerializeField] private float bobVertical = 0.035f;
        [SerializeField] private float bobLateral = 0.02f;
        [SerializeField] private float bobRoll = 0.35f;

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
        private float freeYaw;
        private float freePitch;
        private float headBob = 0.5f;
        private float bobPhase;
        private float bobWeight;

        // Terugslag (zoals Rust/DayZ): de kick gaat soepel omhoog in ~0.1 s, daarna zakt het
        // zicht een deel (RecoilRecovery) vanzelf terug. Zelf naar beneden trekken telt mee.
        private const float RecoilRiseRate = 32f;
        private const float RecoilRecoverRate = 7f;
        private const float RecoilRecoverDelay = 0.09f;
        private float recoilPendingPitch;
        private float recoilPendingYaw;
        private float recoilRecoverPitch;
        private float recoilRecoverYaw;
        private float lastRecoilTime = -10f;

        public float Pitch => pitch;
        public float Yaw => yaw;
        public Camera PlayerCamera => playerCamera;
        /// <summary>Admin debug camera: distance behind the head (0 = first person).</summary>
        public float ThirdPersonDistance { get; set; }
        public bool IsFreeLooking => Mathf.Abs(freeYaw) > 0.5f || Mathf.Abs(freePitch) > 0.5f;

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

        public void Tick(Vector2 lookDelta, bool freeLook, float eyeHeight, bool sprinting, float speed, bool grounded, float deltaTime)
        {
            float zoom = Mathf.Lerp(1f, aimHorizontalFov / Mathf.Max(1f, baseHorizontalFov), aimBlend);
            float scale = DegreesPerCount * sensitivity * zoom;
            float deltaYaw = lookDelta.x * scale * multiplierX;
            float deltaPitch = -lookDelta.y * scale * multiplierY * (invert ? -1f : 1f);

            if (freeLook && aimBlend < 0.01f)
            {
                // Free-look turns only the head: body yaw (movement + replicated rotation) stays put.
                freeYaw = Mathf.Clamp(freeYaw + deltaYaw, -maxFreeLookYaw, maxFreeLookYaw);
                freePitch = Mathf.Clamp(freePitch + deltaPitch, -maxPitch - pitch, maxPitch - pitch);
                freePitch = Mathf.Clamp(freePitch, -maxFreeLookPitch, maxFreeLookPitch);
            }
            else
            {
                yaw += deltaYaw;
                pitch = Mathf.Clamp(pitch + deltaPitch, -maxPitch, maxPitch);
                if (deltaPitch > 0f)
                {
                    // Zelf omlaag trekken: zoveel hoeft de automatische terugval niet meer te doen.
                    recoilRecoverPitch = Mathf.Max(0f, recoilRecoverPitch - deltaPitch);
                }
                float settle = 1f - Mathf.Exp(-freeLookReturnSpeed * deltaTime);
                freeYaw = Mathf.Abs(freeYaw) < 0.05f ? 0f : Mathf.Lerp(freeYaw, 0f, settle);
                freePitch = Mathf.Abs(freePitch) < 0.05f ? 0f : Mathf.Lerp(freePitch, 0f, settle);
            }

            ApplyRecoil(deltaTime);

            // Head bob: two vertical dips per stride, one lateral sway per stride.
            bool moving = grounded && speed > 0.3f;
            bobWeight = Mathf.MoveTowards(bobWeight, moving ? 1f : 0f, deltaTime * (moving ? 4f : 6f));
            if (moving)
            {
                bobPhase += speed * deltaTime * Mathf.PI / Mathf.Max(0.1f, stepLength);
                if (bobPhase > Mathf.PI * 2f)
                {
                    bobPhase -= Mathf.PI * 2f;
                }
            }

            float amount = headBob * bobWeight * Mathf.Clamp01(speed / 3.4f) * (sprinting ? 1.3f : 1f) * (1f - aimBlend * 0.85f);
            float bobY = Mathf.Sin(bobPhase * 2f) * bobVertical * amount;
            float bobX = Mathf.Sin(bobPhase) * bobLateral * amount;
            float roll = -Mathf.Sin(bobPhase) * bobRoll * amount;

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            cameraPivot.localRotation = Quaternion.Euler(Mathf.Clamp(pitch + freePitch, -maxPitch, maxPitch), freeYaw, roll);

            float springForce = -landingOffset * landingSpring - landingVelocity * landingDamping;
            landingVelocity += springForce * deltaTime;
            landingOffset += landingVelocity * deltaTime;
            cameraPivot.localPosition = new Vector3(bobX, eyeHeight + landingOffset + bobY, 0f);
            if (ThirdPersonDistance > 0f)
            {
                cameraPivot.localPosition += cameraPivot.localRotation * new Vector3(0.45f, 0.1f, -ThirdPersonDistance);
            }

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

        /// <summary>Points the view straight at a pitch/yaw (admin console `look`, testing).</summary>
        public void SetLook(float newPitch, float newYaw)
        {
            pitch = Mathf.Clamp(newPitch, -maxPitch, maxPitch);
            yaw = newYaw;
            recoilPendingPitch = 0f;
            recoilPendingYaw = 0f;
            recoilRecoverPitch = 0f;
            recoilRecoverYaw = 0f;
        }

        /// <summary>Terugslag toevoegen. recovery = deel dat daarna vanzelf terugzakt (0..1).</summary>
        public void AddRecoil(float up, float sideways, float recovery = 0.6f)
        {
            recoilPendingPitch += up;
            recoilPendingYaw += sideways;
            recoilRecoverPitch += up * Mathf.Clamp01(recovery);
            recoilRecoverYaw += sideways * Mathf.Clamp01(recovery);
            lastRecoilTime = Time.time;
        }

        private void ApplyRecoil(float deltaTime)
        {
            // Omhoog: exponentieel, ~95% binnen 0.1 s. Geen harde sprong in één frame.
            float rise = 1f - Mathf.Exp(-RecoilRiseRate * deltaTime);
            float risePitch = recoilPendingPitch * rise;
            float riseYaw = recoilPendingYaw * rise;
            recoilPendingPitch -= risePitch;
            recoilPendingYaw -= riseYaw;
            if (Mathf.Abs(recoilPendingPitch) < 0.001f)
            {
                recoilPendingPitch = 0f;
            }

            if (Mathf.Abs(recoilPendingYaw) < 0.001f)
            {
                recoilPendingYaw = 0f;
            }

            pitch = Mathf.Clamp(pitch - risePitch, -maxPitch, maxPitch);
            yaw += riseYaw;

            // Terugzakken pas als het schieten even stopt (bij automatisch vuur klimt het dus door).
            if (Time.time - lastRecoilTime < RecoilRecoverDelay)
            {
                return;
            }

            float recover = 1f - Mathf.Exp(-RecoilRecoverRate * deltaTime);
            float backPitch = recoilRecoverPitch * recover;
            float backYaw = recoilRecoverYaw * recover;
            recoilRecoverPitch -= backPitch;
            recoilRecoverYaw -= backYaw;
            pitch = Mathf.Clamp(pitch + backPitch, -maxPitch, maxPitch);
            yaw -= backYaw;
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
            headBob = Mathf.Clamp(settings.HeadBob, 0, 100) / 100f;
            if (playerCamera != null)
            {
                // Never closer than the fixed tree range, so forests (and what they hide) look the same for everyone.
                playerCamera.farClipPlane = Mathf.Max(Mathf.Clamp(settings.ViewDistance, 500, 2500), 1500f) + 100f;
            }
        }

        private static float ToVertical(float horizontalFov)
        {
            return Camera.HorizontalToVerticalFieldOfView(horizontalFov, ReferenceAspect);
        }
    }
}
