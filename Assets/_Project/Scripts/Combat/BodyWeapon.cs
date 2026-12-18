using UnityEngine;

namespace Sweep.Combat
{
    public sealed class BodyWeapon : MonoBehaviour
    {
        [SerializeField] private WeaponDefinition[] definitions;
        [SerializeField] private WeaponVisual[] visuals;
        [SerializeField] private Vector3 rifleOffset = new Vector3(0.17f, -0.14f, 0.28f);
        [SerializeField] private Vector3 pistolOffset = new Vector3(0.08f, -0.08f, 0.42f);
        [SerializeField] private float standingHeight = 1.42f;
        [SerializeField] private float crouchHeight = 0.98f;

        private WeaponDefinition current;
        private bool initialized;
        private bool reloading;
        private float reloadStart;
        private float kick;
        private Vector3 restPosition;

        public WeaponVisual CurrentVisual { get; private set; }

        public WeaponDefinition CurrentWeapon => current;

        public void SetWeapon(WeaponDefinition weapon)
        {
            if (initialized && weapon == current)
            {
                return;
            }

            initialized = true;
            current = weapon;
            CurrentVisual = null;
            for (int i = 0; i < visuals.Length; i++)
            {
                bool active = weapon != null && definitions[i] == weapon;
                visuals[i].gameObject.SetActive(active);
                if (active)
                {
                    CurrentVisual = visuals[i];
                    restPosition = weapon.Slot == WeaponSlot.Secondary ? pistolOffset : rifleOffset;
                    visuals[i].transform.localPosition = restPosition;
                    visuals[i].transform.localRotation = Quaternion.identity;
                    visuals[i].ResetMovingParts();
                }
            }
        }

        public void Tick(float pitch, float crouchBlend)
        {
            Tick(pitch, crouchBlend, false);
        }

        /// <summary>Terugslag die andere spelers zien (na een schot).</summary>
        public void Kick()
        {
            kick = 1f;
        }

        /// <summary>
        /// Houding van het wapen aan het lichaam (wat andere spelers zien): richting kijkhoek, terugslag
        /// en de reload (wapen kantelt, magazijn eruit en weer erin).
        /// </summary>
        public void Tick(float pitch, float crouchBlend, bool isReloading)
        {
            transform.localPosition = new Vector3(0f, Mathf.Lerp(standingHeight, crouchHeight, crouchBlend), 0f);
            transform.localRotation = Quaternion.Euler(Mathf.Clamp(pitch, -60f, 60f), 0f, 0f);

            if (CurrentVisual == null || current == null)
            {
                reloading = false;
                return;
            }

            if (isReloading && !reloading)
            {
                reloadStart = Time.time;
            }

            if (!isReloading && reloading)
            {
                CurrentVisual.ResetMovingParts();
            }

            reloading = isReloading;
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 8f);

            float tilt = 0f;
            if (reloading)
            {
                float duration = Mathf.Max(0.3f, current.ReloadTime);
                float phase = Mathf.Clamp01((Time.time - reloadStart) / duration);
                tilt = Seg(phase, 0f, 0.15f) * (1f - Seg(phase, 0.85f, 1f));
                if (current.Reload == ReloadStyle.Magazine)
                {
                    float outAmount = Seg(phase, 0.15f, 0.35f);
                    float inAmount = Seg(phase, 0.55f, 0.75f);
                    float depth = outAmount * (1f - inAmount) * 0.3f;
                    CurrentVisual.PoseMagazine(new Vector3(0f, -depth, depth * 0.2f), Quaternion.Euler(20f * depth, 0f, 0f));
                }
            }

            Transform t = CurrentVisual.transform;
            t.localPosition = restPosition + new Vector3(-0.04f * tilt, 0.02f * tilt, -0.06f * tilt) + new Vector3(0f, 0.01f, -0.05f) * kick;
            t.localRotation = Quaternion.Euler(-12f * kick - 15f * tilt, 15f * tilt, 30f * tilt);
        }

        private static float Seg(float t, float a, float b)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
        }
    }
}
