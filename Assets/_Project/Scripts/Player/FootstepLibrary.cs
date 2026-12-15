using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Player
{
    [CreateAssetMenu(fileName = "FootstepLibrary", menuName = "Sweep/Footstep Library")]
    public sealed class FootstepLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public SurfaceType Surface;
            public AudioClip[] Clips = new AudioClip[0];
            [Range(0f, 1f)] public float Volume = 0.6f;
        }

        public SurfaceType FallbackSurface = SurfaceType.Dirt;
        public List<Entry> Entries = new List<Entry>();

        public Entry Get(SurfaceType surface)
        {
            if (surface == SurfaceType.Default)
            {
                surface = FallbackSurface;
            }

            foreach (Entry entry in Entries)
            {
                if (entry.Surface == surface && entry.Clips != null && entry.Clips.Length > 0)
                {
                    return entry;
                }
            }

            foreach (Entry entry in Entries)
            {
                if (entry.Surface == FallbackSurface && entry.Clips != null && entry.Clips.Length > 0)
                {
                    return entry;
                }
            }

            return null;
        }
    }
}
