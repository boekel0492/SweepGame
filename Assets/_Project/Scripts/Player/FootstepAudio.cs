using Sweep.Core;
using Sweep.Settings;
using Sweep.WorldGen;
using UnityEngine;

namespace Sweep.Player
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class FootstepAudio : MonoBehaviour
    {
        [SerializeField] private FootstepLibrary library;
        [SerializeField] private float walkStride = 1.5f;
        [SerializeField] private float sprintStride = 2.1f;
        [SerializeField] private float crouchStride = 1.1f;
        [SerializeField] private float crouchVolume = 0.35f;
        [SerializeField] private float sprintVolume = 1.3f;
        [SerializeField] private LayerMask groundMask = ~0;

        private AudioSource source;
        private float distance;
        private int lastClip = -1;
        private float effectsVolume = 1f;

        private void Awake()
        {
            source = GetComponent<AudioSource>();
        }

        private void Start()
        {
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                Apply(service.Current);
                service.Applied += Apply;
            }
        }

        private void OnDestroy()
        {
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                service.Applied -= Apply;
            }
        }

        public void Tick(Vector3 horizontalVelocity, bool grounded, bool sprinting, float crouchBlend, float deltaTime)
        {
            float speed = horizontalVelocity.magnitude;
            if (!grounded || speed < 0.4f)
            {
                distance = Mathf.Min(distance, walkStride * 0.6f);
                return;
            }

            float stride = sprinting ? sprintStride : Mathf.Lerp(walkStride, crouchStride, crouchBlend);
            distance += speed * deltaTime;
            if (distance >= stride)
            {
                distance -= stride;
                float volume = sprinting ? sprintVolume : Mathf.Lerp(1f, crouchVolume, crouchBlend);
                Play(volume);
            }
        }

        public void PlayLanding(float fallSpeed)
        {
            Play(Mathf.Clamp(fallSpeed / 6f, 0.6f, 1.6f));
            distance = 0f;
        }

        private void Play(float volume)
        {
            if (library == null)
            {
                return;
            }

            FootstepLibrary.Entry entry = library.Get(DetectSurface());
            if (entry == null)
            {
                return;
            }

            int index = Random.Range(0, entry.Clips.Length);
            if (entry.Clips.Length > 1 && index == lastClip)
            {
                index = (index + 1) % entry.Clips.Length;
            }

            lastClip = index;
            source.pitch = Random.Range(0.94f, 1.06f);
            source.PlayOneShot(entry.Clips[index], Mathf.Clamp01(entry.Volume * volume) * effectsVolume);
        }

        private SurfaceType DetectSurface()
        {
            Vector3 origin = transform.position + Vector3.up * 0.25f;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 0.7f, groundMask, QueryTriggerInteraction.Ignore))
            {
                SurfaceMaterial surface = hit.collider.GetComponentInParent<SurfaceMaterial>();
                if (surface != null)
                {
                    return surface.Surface;
                }

                if (hit.collider is TerrainCollider && SweepWorld.Instance != null && SweepWorld.Instance.Ready)
                {
                    return SweepWorld.Instance.SurfaceAt(hit.point);
                }
            }

            return SurfaceType.Default;
        }

        private void Apply(GameSettings settings)
        {
            effectsVolume = settings.EffectsVolume / 100f;
        }
    }
}
