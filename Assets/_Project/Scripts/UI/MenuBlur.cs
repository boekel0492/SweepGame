using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Sweep.UI
{
    /// <summary>
    /// Blurs and slightly darkens the game world behind full-screen menus (inventory, pause menu),
    /// using a high-priority global Volume with Gaussian depth of field that fades in and out.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class MenuBlur : MonoBehaviour
    {
        private const float FadeSpeed = 7f;

        private static MenuBlur instance;
        private static int requests;

        private Volume volume;
        private VolumeProfile profile;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            requests = 0;
        }

        /// <summary>Call with true when a menu opens and false when it closes; requests are counted.</summary>
        public static void Request(bool on)
        {
            requests = Mathf.Max(0, requests + (on ? 1 : -1));
            if (on)
            {
                Ensure();
            }
        }

        /// <summary>Clears every request, e.g. when leaving a server.</summary>
        public static void Clear()
        {
            requests = 0;
        }

        private static void Ensure()
        {
            if (instance != null)
            {
                return;
            }

            GameObject go = new GameObject("Menu Blur");
            instance = go.AddComponent<MenuBlur>();
        }

        private void Awake()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Menu Blur";

            DepthOfField dof = profile.Add<DepthOfField>(true);
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(0f);
            dof.gaussianEnd.Override(0.6f);
            dof.gaussianMaxRadius.Override(1.5f);
            dof.highQualitySampling.Override(true);

            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(-0.75f);
            color.saturation.Override(-25f);

            volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.weight = 0f;
            volume.sharedProfile = profile;
        }

        private void Update()
        {
            float target = requests > 0 ? 1f : 0f;
            volume.weight = Mathf.MoveTowards(volume.weight, target, Time.unscaledDeltaTime * FadeSpeed);
            volume.enabled = volume.weight > 0.001f;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
                requests = 0;
            }

            if (profile != null)
            {
                Destroy(profile);
            }
        }
    }
}
