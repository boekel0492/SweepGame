using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.WorldGen
{
    [Serializable]
    public sealed class PoiPiece
    {
        public string Name;
        public GameObject Prefab;
        public Vector3 Size;
    }

    /// <summary>
    /// Alle stukken voor POIs (gebouwen, wrakken, kisten...), gemaakt door Editor/PoiKitBuilder uit de packs in
    /// World/POI/Kit. WorldPois verwijst er op naam naar.
    /// </summary>
    public sealed class PoiKit : ScriptableObject
    {
        public List<PoiPiece> Pieces = new List<PoiPiece>();

        [NonSerialized] private Dictionary<string, PoiPiece> lookup;

        public PoiPiece Find(string name)
        {
            if (lookup == null || lookup.Count != Pieces.Count)
            {
                lookup = new Dictionary<string, PoiPiece>();
                foreach (PoiPiece piece in Pieces)
                {
                    if (piece != null && !string.IsNullOrEmpty(piece.Name))
                    {
                        lookup[piece.Name] = piece;
                    }
                }
            }

            return name != null && lookup.TryGetValue(name, out PoiPiece found) ? found : null;
        }
    }
}
