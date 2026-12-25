using System.Collections.Generic;
using Sweep.Settings;
using UnityEngine;

namespace Sweep.Core
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class SweepSounds
    {
        public const string UiOpen = "ui.open";
        public const string UiClose = "ui.close";
        public const string UiClick = "ui.click";
        public const string UiTab = "ui.tab";
        public const string UiError = "ui.error";
        public const string ItemPickup = "item.pickup";
        public const string ItemMove = "item.move";
        public const string ItemDrop = "item.drop";
        public const string ItemEquip = "item.equip";
        public const string UseEat = "use.eat";
        public const string UseDrink = "use.drink";
        public const string UseBandage = "use.bandage";
        public const string CraftStart = "craft.start";
        public const string CraftDone = "craft.done";
        public const string VitalWarn = "vital.warn";
        public const string GatherWood = "gather.wood";
        public const string GatherStone = "gather.stone";
        public const string GatherHand = "gather.hand";
        public const string GatherSwing = "gather.swing";
        public const string GatherBreak = "gather.break";
        public const string BuildPlace = "build.place";
        public const string BuildUpgrade = "build.upgrade";
        public const string BuildRepair = "build.repair";
        public const string BuildRemove = "build.remove";
        public const string BuildDeny = "build.deny";
        public const string DoorOpen = "door.open";
        public const string DoorClose = "door.close";
        private const int WorldSourceCount = 10;

        private static readonly Dictionary<string, SoundEntry> entries = new Dictionary<string, SoundEntry>();
        private static readonly Dictionary<string, AudioClip> fallback = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        private static bool loaded;
        private static AudioSource source;
        private static AudioSource[] worldSources;
        private static int nextWorldSource;
        private static float effects = 0.85f;
        private static GameRoot subscribedRoot;

        private static AudioSource ambience;
        private static string ambienceKey;
        private static float ambienceTarget;
        private static float environment = 0.7f;

        public static void SetAmbience(string key, float volume)
        {
            Ensure();
            if (ambience == null)
            {
                ambience = source.gameObject.AddComponent<AudioSource>();
                ambience.loop = true;
                ambience.playOnAwake = false;
                ambience.spatialBlend = 0f;
                ambience.volume = 0f;
            }

            if (string.IsNullOrEmpty(key))
            {
                ambienceTarget = 0f;
                return;
            }

            if (!entries.TryGetValue(key, out SoundEntry entry) || entry.Clips.Count == 0)
            {
                ambienceTarget = 0f;
                return;
            }

            ambienceTarget = volume * entry.Volume;
            if (key != ambienceKey || !ambience.isPlaying)
            {
                ambienceKey = key;
                ambience.clip = entry.Clips[Random.Range(0, entry.Clips.Count)];
                ambience.time = Random.Range(0f, Mathf.Max(0f, ambience.clip.length - 1f));
                ambience.Play();
            }
        }

        public static void StopAmbience()
        {
            ambienceTarget = 0f;
            ambienceKey = null;
            if (ambience != null)
            {
                ambience.Stop();
                ambience.volume = 0f;
            }
        }

        public static void UpdateAmbience(float deltaTime)
        {
            if (ambience == null)
            {
                return;
            }

            ambience.volume = Mathf.MoveTowards(ambience.volume, ambienceTarget * environment, deltaTime * 0.5f);
            if (ambience.volume <= 0f && ambienceTarget <= 0f && ambience.isPlaying)
            {
                ambience.Stop();
                ambienceKey = null;
            }
        }

        /// <summary>Volume van effecten uit de instellingen (0-1), voor geluidsbronnen die zelf in de wereld staan.</summary>
        public static float EffectsLevel
        {
            get
            {
                Ensure();
                return effects;
            }
        }

        public static void Play(string key, float volume = 1f)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            if (lastPlayed.TryGetValue(key, out float last) && Time.unscaledTime - last < 0.04f)
            {
                return;
            }

            lastPlayed[key] = Time.unscaledTime;
            Ensure();
            AudioClip clip = null;
            float clipVolume = 1f;
            float jitter = 0.06f;
            if (entries.TryGetValue(key, out SoundEntry entry) && entry.Clips.Count > 0)
            {
                clip = entry.Clips[Random.Range(0, entry.Clips.Count)];
                clipVolume = entry.Volume;
                jitter = entry.PitchJitter;
            }

            if (clip == null)
            {
                clip = Fallback(key);
            }

            if (clip == null || source == null)
            {
                return;
            }

            source.pitch = 1f + Random.Range(-jitter, jitter);
            source.PlayOneShot(clip, Mathf.Clamp01(volume * clipVolume) * effects);
        }

        /// <summary>A one-shot at a place in the world (3D, fades with distance).</summary>
        public static void PlayAt(string key, Vector3 position, float volume = 1f, float maxDistance = 60f)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            Ensure();
            AudioClip clip = null;
            float clipVolume = 1f;
            float jitter = 0.08f;
            if (entries.TryGetValue(key, out SoundEntry entry) && entry.Clips.Count > 0)
            {
                clip = entry.Clips[Random.Range(0, entry.Clips.Count)];
                clipVolume = entry.Volume;
                jitter = entry.PitchJitter;
            }

            if (clip == null)
            {
                clip = Fallback(key);
            }

            if (clip == null)
            {
                return;
            }

            if (worldSources == null)
            {
                worldSources = new AudioSource[WorldSourceCount];
                for (int i = 0; i < WorldSourceCount; i++)
                {
                    GameObject host = new GameObject("SweepSound3D");
                    host.hideFlags = HideFlags.HideAndDontSave;
                    Object.DontDestroyOnLoad(host);
                    AudioSource world = host.AddComponent<AudioSource>();
                    world.playOnAwake = false;
                    world.spatialBlend = 1f;
                    world.rolloffMode = AudioRolloffMode.Logarithmic;
                    world.minDistance = 2f;
                    world.dopplerLevel = 0f;
                    worldSources[i] = world;
                }
            }

            AudioSource target = worldSources[nextWorldSource];
            nextWorldSource = (nextWorldSource + 1) % WorldSourceCount;
            if (target == null)
            {
                return;
            }

            target.transform.position = position;
            target.maxDistance = maxDistance;
            target.pitch = 1f + Random.Range(-jitter, jitter);
            target.PlayOneShot(clip, Mathf.Clamp01(volume * clipVolume) * effects);
        }

        private static void Ensure()
        {
            GameRoot root = GameRoot.Instance;
            if (root != null && root.Settings != null && root != subscribedRoot)
            {
                subscribedRoot = root;
                effects = root.Settings.Current.EffectsVolume / 100f;
                environment = root.Settings.Current.EnvironmentVolume / 100f;
                root.Settings.Applied += settings =>
                {
                    effects = settings.EffectsVolume / 100f;
                    environment = settings.EnvironmentVolume / 100f;
                };
            }

            if (source == null)
            {
                GameObject host = new GameObject("SweepSounds");
                host.hideFlags = HideFlags.HideAndDontSave;
                Object.DontDestroyOnLoad(host);
                source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
            }

            if (loaded)
            {
                return;
            }

            loaded = true;
            SoundLibrary library = Resources.Load<SoundLibrary>("Sweep/SoundLibrary");
            if (library == null)
            {
                return;
            }

            foreach (SoundEntry entry in library.Entries)
            {
                if (entry != null && !string.IsNullOrEmpty(entry.Key))
                {
                    entries[entry.Key] = entry;
                }
            }
        }

        private static AudioClip Fallback(string key)
        {
            if (fallback.TryGetValue(key, out AudioClip clip))
            {
                return clip;
            }

            switch (key)
            {
                case UiOpen: clip = Synth(key, 0.09f, 900f, 0.0f, 0.25f, 0.5f); break;
                case UiClose: clip = Synth(key, 0.08f, 650f, 0.0f, 0.25f, 0.45f); break;
                case UiTab: clip = Synth(key, 0.05f, 1400f, 0.0f, 0.1f, 0.35f); break;
                case UiClick: clip = Synth(key, 0.035f, 2000f, 0.0f, 0.05f, 0.3f); break;
                case UiError: clip = Synth(key, 0.16f, 180f, 0.2f, 0.1f, 0.4f); break;
                case ItemPickup: clip = Synth(key, 0.12f, 500f, 0.6f, 0.5f, 0.55f); break;
                case ItemMove: clip = Synth(key, 0.07f, 350f, 0.7f, 0.4f, 0.45f); break;
                case ItemDrop: clip = Synth(key, 0.14f, 140f, 0.5f, 0.3f, 0.6f); break;
                case ItemEquip: clip = Synth(key, 0.2f, 300f, 0.8f, 0.6f, 0.5f); break;
                case UseEat: clip = Synth(key, 0.35f, 200f, 0.9f, 0.85f, 0.45f); break;
                case UseDrink: clip = Synth(key, 0.4f, 260f, 0.4f, 0.9f, 0.4f); break;
                case UseBandage: clip = Synth(key, 0.5f, 900f, 0.95f, 0.7f, 0.35f); break;
                case CraftStart: clip = Synth(key, 0.1f, 700f, 0.3f, 0.3f, 0.4f); break;
                case CraftDone: clip = Synth(key, 0.25f, 1100f, 0.0f, 0.2f, 0.45f); break;
                case VitalWarn: clip = Synth(key, 0.3f, 330f, 0.0f, 0.15f, 0.35f); break;
                case GatherWood: clip = Synth(key, 0.2f, 150f, 0.55f, 0.9f, 0.7f); break;
                case GatherStone: clip = Synth(key, 0.16f, 1250f, 0.8f, 0.95f, 0.55f); break;
                case GatherHand: clip = Synth(key, 0.1f, 110f, 0.5f, 0.9f, 0.5f); break;
                case GatherSwing: clip = Synth(key, 0.22f, 240f, 1f, 0.6f, 0.2f); break;
                case GatherBreak: clip = Synth(key, 0.35f, 700f, 0.9f, 0.7f, 0.6f); break;
                case BuildPlace: clip = Synth(key, 0.3f, 120f, 0.65f, 0.85f, 0.7f); break;
                case BuildUpgrade: clip = Synth(key, 0.55f, 420f, 0.75f, 0.6f, 0.6f); break;
                case BuildRepair: clip = Synth(key, 0.14f, 900f, 0.6f, 0.95f, 0.55f); break;
                case BuildRemove: clip = Synth(key, 0.4f, 90f, 0.85f, 0.7f, 0.65f); break;
                case BuildDeny: clip = Synth(key, 0.14f, 160f, 0.15f, 0.2f, 0.35f); break;
                case DoorOpen: clip = Synth(key, 0.35f, 210f, 0.5f, 0.5f, 0.45f); break;
                case DoorClose: clip = Synth(key, 0.22f, 130f, 0.6f, 0.9f, 0.6f); break;
            }

            fallback[key] = clip;
            return clip;
        }

        private static AudioClip Synth(string name, float length, float tone, float noise, float decayShape, float gain)
        {
            const int rate = 44100;
            int count = Mathf.Max(1, Mathf.RoundToInt(length * rate));
            float[] data = new float[count];
            System.Random random = new System.Random(name.GetHashCode());
            float filtered = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)rate;
                float progress = i / (float)count;
                float envelope = Mathf.Min(1f, t * 400f) * Mathf.Pow(1f - progress, 1.5f + decayShape * 3f);
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                filtered += (white - filtered) * Mathf.Clamp01(tone / 6000f);
                float sine = Mathf.Sin(2f * Mathf.PI * tone * t * (1f - progress * 0.25f));
                data[i] = (sine * (1f - noise) + filtered * noise * 3f) * envelope * gain;
            }

            AudioClip clip = AudioClip.Create("Sweep_" + name, count, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
