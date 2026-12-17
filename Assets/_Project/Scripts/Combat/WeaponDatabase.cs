using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Combat
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [CreateAssetMenu(fileName = "WeaponDatabase", menuName = "Sweep/Weapon Database")]
    public sealed class WeaponDatabase : ScriptableObject
    {
        public const string ResourcePath = "Sweep/WeaponDatabase";

        public List<WeaponDefinition> Weapons = new List<WeaponDefinition>();
        public AudioClip HitMarkerSound;
        public AudioClip PickupSound;
        public AudioClip ImpactSound;
        [Tooltip("Tikje per kogel als je een magazijn vult.")]
        public AudioClip FillSound;
        public Material TracerMaterial;
        public Material ParticleMaterial;
        public Material AmmoBoxMaterial;

        private static WeaponDatabase instance;

        public static WeaponDatabase Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Resources.Load<WeaponDatabase>(ResourcePath);
                }

                return instance;
            }
        }

        public static WeaponDefinition Get(byte id)
        {
            if (id == 0 || Instance == null)
            {
                return null;
            }

            foreach (WeaponDefinition weapon in Instance.Weapons)
            {
                if (weapon != null && weapon.Id == id)
                {
                    return weapon;
                }
            }

            return null;
        }

        public static WeaponDefinition Find(string name)
        {
            if (Instance == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (WeaponDefinition weapon in Instance.Weapons)
            {
                if (weapon != null && (weapon.name.ToLowerInvariant().Contains(name.ToLowerInvariant()) || weapon.DisplayName.ToLowerInvariant().Contains(name.ToLowerInvariant())))
                {
                    return weapon;
                }
            }

            return null;
        }
    }
}
