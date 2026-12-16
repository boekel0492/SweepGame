using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.Combat
{
    public sealed class WeaponVisual : MonoBehaviour
    {
        [SerializeField] private Transform gripRight;
        [SerializeField] private Transform gripLeft;
        [SerializeField] private Transform muzzle;
        [SerializeField] private Transform sight;
        [SerializeField] private GameObject muzzleFlash;

        private float flashUntil;

        public Transform GripRight => gripRight;
        public Transform GripLeft => gripLeft;
        public Transform Muzzle => muzzle;
        public Transform Sight => sight;

        private void Awake()
        {
            if (muzzleFlash != null)
            {
                muzzleFlash.SetActive(false);
            }
        }

        private void Update()
        {
            if (muzzleFlash != null && muzzleFlash.activeSelf && Time.time >= flashUntil)
            {
                muzzleFlash.SetActive(false);
            }
        }

        public void Flash()
        {
            if (muzzleFlash == null)
            {
                return;
            }

            muzzleFlash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            muzzleFlash.SetActive(true);
            flashUntil = Time.time + 0.05f;
        }

        public void SetLayer(int layer)
        {
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }
        }

        public void SetShadowMode(ShadowCastingMode mode)
        {
            foreach (Renderer weaponRenderer in GetComponentsInChildren<Renderer>(true))
            {
                if (muzzleFlash != null && weaponRenderer.transform.IsChildOf(muzzleFlash.transform))
                {
                    continue;
                }

                weaponRenderer.shadowCastingMode = mode;
            }
        }
    }
}
