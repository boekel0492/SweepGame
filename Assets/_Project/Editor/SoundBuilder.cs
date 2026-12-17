using System.Collections.Generic;
using System.IO;
using Sweep.Core;
using UnityEditor;
using UnityEngine;

namespace Sweep.EditorTools
{
    public static class SoundBuilder
    {
        private const string LibraryPath = "Assets/_Project/Resources/Sweep/SoundLibrary.asset";
        private static readonly string[] Folders = { "Assets/_Project/Audio/Sfx", "Assets/_Project/Audio/Ambience" };

        [MenuItem("Sweep/Build Sounds")]
        public static void BuildMenu()
        {
            Build();
            Debug.Log("[Sweep] Sound library gebouwd.");
        }

        public static SoundLibrary Build()
        {
            Dictionary<string, List<AudioClip>> groups = new Dictionary<string, List<AudioClip>>();
            foreach (string folder in Folders)
            {
                if (!AssetDatabase.IsValidFolder(folder))
                {
                    continue;
                }

                bool ambience = folder.EndsWith("Ambience");
                foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    string name = Path.GetFileNameWithoutExtension(path);
                    int split = name.IndexOf("__");
                    string key = split > 0 ? name.Substring(0, split) : name;
                    Configure(path, ambience);
                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip == null)
                    {
                        continue;
                    }

                    if (!groups.TryGetValue(key, out List<AudioClip> clips))
                    {
                        clips = new List<AudioClip>();
                        groups[key] = clips;
                    }

                    clips.Add(clip);
                }
            }

            string directory = Path.GetDirectoryName(LibraryPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(directory))
            {
                Directory.CreateDirectory(directory);
                AssetDatabase.Refresh();
            }

            SoundLibrary library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            Dictionary<string, SoundEntry> previous = new Dictionary<string, SoundEntry>();
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<SoundLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }
            else
            {
                foreach (SoundEntry entry in library.Entries)
                {
                    if (entry != null && !string.IsNullOrEmpty(entry.Key))
                    {
                        previous[entry.Key] = entry;
                    }
                }
            }

            library.Entries = new List<SoundEntry>();
            foreach (KeyValuePair<string, List<AudioClip>> group in groups)
            {
                group.Value.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                SoundEntry entry = new SoundEntry { Key = group.Key, Clips = group.Value };
                if (previous.TryGetValue(group.Key, out SoundEntry old))
                {
                    entry.Volume = old.Volume;
                    entry.PitchJitter = old.PitchJitter;
                }
                else
                {
                    entry.Volume = DefaultVolume(group.Key);
                    entry.PitchJitter = group.Key.StartsWith("amb.") ? 0f : 0.06f;
                }

                library.Entries.Add(entry);
            }

            library.Entries.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return library;
        }

        private static float DefaultVolume(string key)
        {
            switch (key)
            {
                case SweepSounds.UiClick: return 0.35f;
                case SweepSounds.UiTab: return 0.45f;
                case SweepSounds.ItemMove: return 0.6f;
                case SweepSounds.ItemPickup: return 0.7f;
                case SweepSounds.VitalWarn: return 0.5f;
                case SweepSounds.CraftDone: return 0.55f;
                default: return 0.8f;
            }
        }

        private static void Configure(string path, bool ambience)
        {
            AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null)
            {
                return;
            }

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            AudioClipLoadType load = ambience ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            if (settings.loadType == load && importer.forceToMono == !ambience)
            {
                return;
            }

            settings.loadType = load;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = ambience ? 0.5f : 0.7f;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = !ambience;
            importer.loadInBackground = ambience;
            importer.SaveAndReimport();
        }
    }
}
