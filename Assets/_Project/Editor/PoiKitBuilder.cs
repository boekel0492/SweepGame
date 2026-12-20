using System;
using System.Collections.Generic;
using System.IO;
using Sweep.WorldGen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Maakt de POI-kit: voor elke map in World/POI/Kit (FBX'en + Textures + manifest.json, gemaakt met
    /// tools/poikit.py uit de Sketchfab-packs) URP-materialen, prefabs met mesh-colliders (oorsprong = midden
    /// onderkant) en één PoiKit-asset waar WorldPois de stukken op naam uit haalt.
    /// </summary>
    public static class PoiKitBuilder
    {
        public const string KitDir = "Assets/_Project/World/POI/Kit";
        public const string KitAsset = "Assets/_Project/World/POI/PoiKit.asset";

        [Serializable]
        private sealed class Manifest
        {
            public string pack;
            public Piece[] pieces;
            public Mat[] materials;
        }

        [Serializable]
        private sealed class Piece
        {
            public string name;
            public string file;
            public float[] size;
            public bool keepOrigin;   // deurblad: oorsprong = scharnier, box-collider, niet statisch
            public bool keepPivot;    // gebouw/stuk met betekenisvolle oorsprong (vloer, palen of treden lopen onder 0 door): niet hercentreren
        }

        [Serializable]
        private sealed class Mat
        {
            public string name;
            public float[] color;
            public float metallic;
            public float smoothness;
            public string @base;
            public string normal;
            public bool cutout;
            public bool transparent;  // glas
        }

        public static PoiKit Build()
        {
            PoiKit kit = AssetDatabase.LoadAssetAtPath<PoiKit>(KitAsset);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<PoiKit>();
                AssetDatabase.CreateAsset(kit, KitAsset);
            }

            kit.Pieces = new List<PoiPiece>();
            if (!AssetDatabase.IsValidFolder(KitDir))
            {
                Debug.LogWarning("[Sweep] Geen POI-kit gevonden in " + KitDir);
                return kit;
            }

            foreach (string folder in AssetDatabase.GetSubFolders(KitDir))
            {
                string manifestPath = folder + "/manifest.json";
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
                if (manifest == null || manifest.pieces == null)
                {
                    continue;
                }

                Dictionary<string, Material> materials = BuildMaterials(folder, manifest);
                EnsureFolder(folder + "/Prefabs");
                foreach (Piece piece in manifest.pieces)
                {
                    GameObject prefab = BuildPiece(folder, piece, materials, out Vector3 size);
                    if (prefab != null)
                    {
                        kit.Pieces.Add(new PoiPiece { Name = piece.name, Prefab = prefab, Size = size });
                    }
                }
            }

            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log("[Sweep] POI-kit: " + kit.Pieces.Count + " stukken.");
            return kit;
        }

        private static string Key(string name)
        {
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            foreach (char c in name.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c))
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        private static Dictionary<string, Material> BuildMaterials(string folder, Manifest manifest)
        {
            Dictionary<string, Material> result = new Dictionary<string, Material>();
            if (manifest.materials == null)
            {
                return result;
            }

            EnsureFolder(folder + "/Materials");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (Mat info in manifest.materials)
            {
                string path = folder + "/Materials/" + Key(info.name) + ".mat";
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(lit);
                    AssetDatabase.CreateAsset(material, path);
                }

                material.shader = lit;
                Color color = info.color != null && info.color.Length >= 3 ? new Color(info.color[0], info.color[1], info.color[2], 1f) : Color.white;
                material.SetColor("_BaseColor", color);
                material.SetFloat("_Metallic", Mathf.Clamp01(info.metallic));
                material.SetFloat("_Smoothness", Mathf.Clamp(info.smoothness, 0f, 0.6f));
                material.SetTexture("_BaseMap", Texture(folder, info.@base, false, info.cutout));
                Texture2D normal = Texture(folder, info.normal, true, false);
                material.SetTexture("_BumpMap", normal);
                if (normal != null)
                {
                    material.EnableKeyword("_NORMALMAP");
                }
                else
                {
                    material.DisableKeyword("_NORMALMAP");
                }

                if (info.cutout)
                {
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", 0.5f);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                    material.SetFloat("_Cull", 0f); // gaas/bladeren van twee kanten
                }
                else
                {
                    material.SetFloat("_AlphaClip", 0f);
                    material.DisableKeyword("_ALPHATEST_ON");
                    material.renderQueue = -1;
                }

                if (info.transparent)
                {
                    float alpha = info.color != null && info.color.Length >= 4 ? info.color[3] : 0.3f;
                    material.SetColor("_BaseColor", new Color(color.r, color.g, color.b, alpha));
                    material.SetFloat("_Surface", 1f);
                    material.SetFloat("_Blend", 0f);
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_ZWrite", 0f);
                    material.SetFloat("_Cull", 0f);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", "Transparent");
                    material.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    material.SetFloat("_Surface", 0f);
                    material.SetFloat("_ZWrite", 1f);
                    material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", info.cutout ? "TransparentCutout" : "Opaque");
                }

                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
                result[Key(info.name)] = material;
            }

            return result;
        }

        private static Texture2D Texture(string folder, string file, bool normal, bool alpha)
        {
            if (string.IsNullOrEmpty(file))
            {
                return null;
            }

            string path = folder + "/Textures/" + file;
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return null;
            }

            bool changed = false;
            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type)
            {
                importer.textureType = type;
                changed = true;
            }

            if (importer.maxTextureSize != 1024)
            {
                importer.maxTextureSize = 1024;
                changed = true;
            }

            if (!normal && importer.alphaIsTransparency != alpha)
            {
                importer.alphaIsTransparency = alpha;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static GameObject BuildPiece(string folder, Piece piece, Dictionary<string, Material> materials, out Vector3 size)
        {
            size = Vector3.zero;
            string modelPath = folder + "/" + piece.file;
            ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] POI-stuk ontbreekt: " + modelPath);
                return null;
            }

            // Ingebedde materialen van het FBX koppelen aan onze URP-materialen (op naam).
            bool changed = importer.importAnimation || importer.importCameras || importer.importLights || importer.isReadable || importer.addCollider
                || importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            if (changed)
            {
                importer.SaveAndReimport();
            }

            bool remapped = false;
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(modelPath))
            {
                if (asset is Material embedded && materials.TryGetValue(Key(embedded.name), out Material ours))
                {
                    AssetImporter.SourceAssetIdentifier id = new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name);
                    Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> map = importer.GetExternalObjectMap();
                    if (!map.TryGetValue(id, out UnityEngine.Object current) || current != ours)
                    {
                        importer.AddRemap(id, ours);
                        remapped = true;
                    }
                }
            }

            if (remapped)
            {
                importer.SaveAndReimport();
            }

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                return null;
            }

            GameObject root = new GameObject(piece.name);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            // Schaal controleren tegen het manifest (Blender-FBX kan in cm binnenkomen).
            Bounds bounds = WorldBounds(instance);
            float expected = piece.size != null && piece.size.Length == 3 ? Mathf.Max(piece.size[0], Mathf.Max(piece.size[1], piece.size[2])) : 0f;
            float actual = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (expected > 0.01f && actual > 0.0001f && Mathf.Abs(actual / expected - 1f) > 0.1f)
            {
                instance.transform.localScale *= expected / actual;
                bounds = WorldBounds(instance);
                Debug.Log("[Sweep] POI-stuk " + piece.name + " geschaald x" + (expected / actual).ToString("0.###"));
            }

            if (piece.keepOrigin)
            {
                // Deurblad: oorsprong blijft op het scharnier; één box-collider om het blad, en niet statisch (hij draait).
                size = bounds.size;
                BoxCollider box = root.AddComponent<BoxCollider>();
                box.center = root.transform.InverseTransformPoint(bounds.center);
                box.size = new Vector3(Mathf.Max(bounds.size.x, 0.05f), bounds.size.y, Mathf.Max(bounds.size.z, 0.05f));
                foreach (Renderer leafRenderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    leafRenderer.shadowCastingMode = ShadowCastingMode.On;
                }

                string leafPath = folder + "/Prefabs/" + piece.name + ".prefab";
                GameObject leafPrefab = PrefabUtility.SaveAsPrefabAsset(root, leafPath);
                UnityEngine.Object.DestroyImmediate(root);
                return leafPrefab;
            }

            // Oorsprong = midden onderkant (behalve bij stukken die hun eigen oorsprong houden: daar kloppen
            // de coördinaten voor loot en de grondhoogte met het model; palen/treden steken de grond in).
            if (!piece.keepPivot)
            {
                instance.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }

            bounds = WorldBounds(instance);
            size = bounds.size;

            foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null)
                {
                    continue;
                }

                MeshCollider collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
            }

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(child.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }

            string prefabPath = folder + "/Prefabs/" + piece.name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        // Uit de meshes zelf (Renderer.bounds is in een editor-script soms nog leeg).
        private static Bounds WorldBounds(GameObject go)
        {
            bool any = false;
            Bounds bounds = new Bounds(go.transform.position, Vector3.zero);
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                Bounds local = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 world = matrix.MultiplyPoint3x4(corner);
                    if (!any)
                    {
                        bounds = new Bounds(world, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(world);
                    }
                }
            }

            return bounds;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
