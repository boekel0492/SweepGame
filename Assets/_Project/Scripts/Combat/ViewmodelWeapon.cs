using Sweep.Player;
using UnityEngine;

namespace Sweep.Combat
{
    public sealed class ViewmodelWeapon : MonoBehaviour
    {
        [SerializeField] private WeaponDefinition[] definitions;
        [SerializeField] private WeaponVisual[] visuals;
        [SerializeField] private ViewmodelArms arms;
        [SerializeField] private float kickRecovery = 14f;

        private WeaponDefinition current;
        private WeaponVisual currentVisual;
        private float kickBack;
        private float kickPitch;
        private float reloadStart;
        private float reloadDuration;
        private bool initialized;

        public WeaponVisual CurrentVisual => currentVisual;

        public void SetWeapon(WeaponDefinition weapon)
        {
            if (initialized && weapon == current)
            {
                return;
            }

            initialized = true;
            current = weapon;
            currentVisual = null;
            for (int i = 0; i < visuals.Length; i++)
            {
                bool active = weapon != null && definitions[i] == weapon;
                visuals[i].gameObject.SetActive(active);
                if (active)
                {
                    currentVisual = visuals[i];
                }
            }

            if (arms != null)
            {
                arms.gameObject.SetActive(currentVisual != null);
                if (currentVisual != null)
                {
                    arms.SetTargets(currentVisual.GripRight, currentVisual.GripLeft, weapon);
                }
            }

            kickBack = 0f;
            kickPitch = 0f;
            reloadDuration = 0f;
        }

        public void Kick(WeaponDefinition weapon)
        {
            kickBack += weapon.RecoilKick;
            kickPitch += weapon.RecoilPitch * 2.5f;
            if (currentVisual != null)
            {
                currentVisual.Flash();
            }
        }

        public void StartReload(float duration)
        {
            reloadStart = Time.time;
            reloadDuration = duration;
        }

        public void Tick(float aimBlend, bool reloading, float deltaTime)
        {
            if (current == null || currentVisual == null)
            {
                return;
            }

            float recovery = 1f - Mathf.Exp(-kickRecovery * deltaTime);
            kickBack = Mathf.Lerp(kickBack, 0f, recovery);
            kickPitch = Mathf.Lerp(kickPitch, 0f, recovery);

            Vector3 aimPosition = new Vector3(0f, 0f, current.AimDistance);
            if (currentVisual.Sight != null)
            {
                aimPosition -= currentVisual.Sight.localPosition;
            }

            aimPosition += current.AimOffset;

            float aim = Mathf.SmoothStep(0f, 1f, aimBlend);
            Vector3 position = Vector3.Lerp(current.HipPosition, aimPosition, aim);
            Vector3 reloadOffset = Vector3.zero;
            float reloadPitch = 0f;
            float reloadRoll = 0f;

            if (reloading && reloadDuration > 0f)
            {
                float phase = Mathf.Clamp01((Time.time - reloadStart) / reloadDuration);
                float dip = Mathf.Sin(phase * Mathf.PI);
                reloadOffset = new Vector3(-0.03f, -0.035f, -0.03f) * dip;
                position += reloadOffset;
                reloadPitch = -8f * dip;
                reloadRoll = -28f * dip;
            }

            transform.localPosition = position + new Vector3(0f, 0f, -kickBack);
            transform.localRotation = Quaternion.Euler(-kickPitch + reloadPitch, 0f, reloadRoll);
            if (current.HoldPose != null && arms != null)
            {
                Quaternion offsetRotation = Quaternion.Euler(Vector3.Lerp(current.PoseHipRotation, Vector3.zero, aim)) * Quaternion.Euler(-kickPitch + reloadPitch, 0f, reloadRoll);
                arms.SetPoseOffsets(current.AimOffset * aim + reloadOffset + new Vector3(0f, 0f, -kickBack), offsetRotation);
            }

            bool hide = current.Scoped && aimBlend > 0.9f;
            if (currentVisual.gameObject.activeSelf == hide)
            {
                currentVisual.gameObject.SetActive(!hide);
                if (arms != null)
                {
                    arms.gameObject.SetActive(!hide);
                }
            }
        }
    }
}
