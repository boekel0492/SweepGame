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
        [Header("Bewegende delen (reload)")]
        [SerializeField] private Transform magazine;
        [SerializeField] private Transform bolt;
        [SerializeField] private Transform magWell;

        private float flashUntil;
        private Vector3 magazineRestPosition;
        private Quaternion magazineRestRotation = Quaternion.identity;
        private Vector3 boltRestPosition;
        private Quaternion boltRestRotation = Quaternion.identity;

        public Transform GripRight => gripRight;
        public Transform GripLeft => gripLeft;
        public Transform Muzzle => muzzle;
        public Transform Sight => sight;
        public Transform Magazine => magazine;
        public Transform Bolt => bolt;
        public Transform MagWell => magWell;

        /// <summary>Plek van het magazijn in rust, in de ruimte van dit wapen.</summary>
        public Vector3 MagazineRest => magazine != null ? transform.InverseTransformPoint(magazine.parent.TransformPoint(magazineRestPosition)) : Vector3.zero;

        /// <summary>Plek van de grendel in rust, in de ruimte van dit wapen.</summary>
        public Vector3 BoltRest => bolt != null ? transform.InverseTransformPoint(bolt.parent.TransformPoint(boltRestPosition)) : Vector3.zero;

        private void Awake()
        {
            if (magazine != null)
            {
                magazineRestPosition = magazine.localPosition;
                magazineRestRotation = magazine.localRotation;
            }

            if (bolt != null)
            {
                boltRestPosition = bolt.localPosition;
                boltRestRotation = bolt.localRotation;
            }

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

            // Elke flits anders: gedraaid, iets groter/kleiner en langer/korter.
            muzzleFlash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float size = Random.Range(0.8f, 1.2f);
            muzzleFlash.transform.localScale = new Vector3(size, size, Random.Range(0.75f, 1.3f));
            muzzleFlash.SetActive(false);
            muzzleFlash.SetActive(true);
            flashUntil = Time.time + 0.035f;
        }

        /// <summary>Zet het magazijn op een plek t.o.v. de rust (wapen-ruimte: X rechts, Y omhoog, Z vooruit).</summary>
        public void PoseMagazine(Vector3 offset, Quaternion rotation)
        {
            if (magazine == null)
            {
                return;
            }

            Vector3 world = transform.TransformPoint(MagazineRest + offset);
            magazine.localPosition = magazine.parent.InverseTransformPoint(world);
            magazine.localRotation = Quaternion.Inverse(magazine.parent.rotation) * transform.rotation * rotation * Quaternion.Inverse(transform.rotation) * magazine.parent.rotation * magazineRestRotation;
        }

        /// <summary>Zet de grendel op een plek t.o.v. de rust (wapen-ruimte).</summary>
        public void PoseBolt(Vector3 offset, Quaternion rotation)
        {
            if (bolt == null)
            {
                return;
            }

            Vector3 world = transform.TransformPoint(BoltRest + offset);
            bolt.localPosition = bolt.parent.InverseTransformPoint(world);
            bolt.localRotation = Quaternion.Inverse(bolt.parent.rotation) * transform.rotation * rotation * Quaternion.Inverse(transform.rotation) * bolt.parent.rotation * boltRestRotation;
        }

        public void ResetMovingParts()
        {
            if (magazine != null)
            {
                magazine.localPosition = magazineRestPosition;
                magazine.localRotation = magazineRestRotation;
            }

            if (bolt != null)
            {
                bolt.localPosition = boltRestPosition;
                bolt.localRotation = boltRestRotation;
            }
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
