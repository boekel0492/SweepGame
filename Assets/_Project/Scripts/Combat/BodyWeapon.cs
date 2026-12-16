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
                    visuals[i].transform.localPosition = weapon.Slot == WeaponSlot.Secondary ? pistolOffset : rifleOffset;
                    visuals[i].transform.localRotation = Quaternion.identity;
                }
            }
        }

        public void Tick(float pitch, float crouchBlend)
        {
            transform.localPosition = new Vector3(0f, Mathf.Lerp(standingHeight, crouchHeight, crouchBlend), 0f);
            transform.localRotation = Quaternion.Euler(Mathf.Clamp(pitch, -60f, 60f), 0f, 0f);
        }
    }
}
