using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Core
{
    [Serializable]
    public sealed class SoundEntry
    {
        public string Key;
        public List<AudioClip> Clips = new List<AudioClip>();
        [Range(0f, 1.5f)] public float Volume = 1f;
        [Range(0f, 0.3f)] public float PitchJitter = 0.06f;
    }

    [CreateAssetMenu(menuName = "Sweep/Sound Library")]
    public sealed class SoundLibrary : ScriptableObject
    {
        public List<SoundEntry> Entries = new List<SoundEntry>();
    }
}
