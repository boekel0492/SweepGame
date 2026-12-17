using System.Collections.Generic;
using System.IO;
using Sweep.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Sweep.EditorTools
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    // Makes Sweep versions of the Riverside birches: warmer, more saturated leaves (Rust look)
    // and earlier LOD switches, so distant trees use the cheap billboard instead of full meshes.
    public static class TreeBuilder
    {
        private const string SourceDir = "Assets/R3DWorks/Free/URP_RiversidePlants/Trees/Prefabs";
        private const string Dir = "Assets/_Project/World/Generated/Trees/Birch";

        private sealed class Spec
        {
            public string Name;
            public float Weight;
            public float MinScale;
            public float MaxScale;
        }

        private static readonly Spec[] Specs =
        {
            new Spec { Name = "birch_big_002", Weight = 4f, MinScale = 0.75f, MaxScale = 1.35f },
            new Spec { Name = "birch_medium_001", Weight = 4f, MinScale = 0.7f, MaxScale = 1.3f },
            new Spec { Name = "birch_small_001", Weight = 2f, MinScale = 0.7f, MaxScale = 1.4f }
        };

        private const string ConiferDir = "Assets/Forst/Conifers [BOTD]/Render Pipeline Support/URP/Prefabs";

        private static readonly Spec[] ConiferSpecs =
        {
            new Spec { Name = "Tall", Weight = 3f, MinScale = 0.8f, MaxScale = 1.2f },
            new Spec { Name = "Medium", Weight = 4f, MinScale = 0.8f, MaxScale = 1.2f },
            new Spec { Name = "Small", Weight = 2.5f, MinScale = 0.75f, MaxScale = 1.25f },
            new Spec { Name = "Bare", Weight = 0.5f, MinScale = 0.8f, MaxScale = 1.15f }
        };

        // Screen heights where each LOD stops: LOD0, LOD1, LOD2, billboard.
        private static readonly float[] LodHeights = { 0.4f, 0.2f, 0.09f, 0.001f };

        public static List<WorldTree> Build()
        {
            EnsureFolder(Dir);
            List<WorldTree> trees = new List<WorldTree>();
            foreach (Spec spec in Specs)
            {
                GameObject prefab = BuildTree(spec.Name);
                if (prefab != null)
                {
                    trees.Add(new WorldTree { Prefab = prefab, Weight = spec.Weight, MinScale = spec.MinScale, MaxScale = spec.MaxScale });
                }
            }

            // Conifers [BOTD] (URP prefabs with LODs + billboard). Used as-is: they already look right.
            foreach (Spec spec in ConiferSpecs)
            {
                GameObject conifer = AssetDatabase.LoadAssetAtPath<GameObject>(ConiferDir + "/PF Conifer " + spec.Name + " BOTD URP.prefab");
                if (conifer == null)
                {
                    Debug.LogWarning("[Sweep] Conifer niet gevonden: " + spec.Name + ". Importeer 'Conifers [BOTD]' (URP).");
                    continue;
                }

                trees.Add(new WorldTree { Prefab = conifer, Weight = spec.Weight, MinScale = spec.MinScale, MaxScale = spec.MaxScale, Conifer = true });
            }

            AssetDatabase.SaveAssets();
            return trees;
        }

        private static GameObject BuildTree(string name)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourceDir + "/" + name + ".prefab");
            if (source == null)
            {
                Debug.LogWarning("[Sweep] Boom niet gevonden: " + name + ". Importeer 'Free URP Riverside Plants & Trees'.");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = "Sweep_" + name;

            Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null)
                    {
                        continue;
                    }

                    if (!copies.TryGetValue(materials[i], out Material copy))
                    {
                        copy = CopyMaterial(materials[i]);
                        copies[materials[i]] = copy;
                    }

                    materials[i] = copy;
                }

                renderer.sharedMaterials = materials;
            }

            LODGroup group = instance.GetComponent<LODGroup>();
            if (group != null)
            {
                SerializedObject serialized = new SerializedObject(group);
                SerializedProperty lods = serialized.FindProperty("m_LODs");
                for (int i = 0; i < lods.arraySize; i++)
                {
                    int index = Mathf.Clamp(i + (LodHeights.Length - lods.arraySize), 0, LodHeights.Length - 1);
                    lods.GetArrayElementAtIndex(i).FindPropertyRelative("screenRelativeHeight").floatValue = LodHeights[index];
                }

                serialized.ApplyModifiedPropertiesWithoutUndo();
                group.RecalculateBounds();
            }

            string path = Dir + "/Sweep_" + name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, path);
            Object.DestroyImmediate(instance);
            return prefab;
        }

        private static Material CopyMaterial(Material original)
        {
            string path = Dir + "/" + original.name + ".mat";
            Material copy = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (copy == null)
            {
                copy = new Material(original);
                AssetDatabase.CreateAsset(copy, path);
            }
            else
            {
                copy.shader = original.shader;
                copy.CopyPropertiesFromMaterial(original);
            }

            foreach (string property in copy.GetTexturePropertyNames())
            {
                Texture texture = copy.GetTexture(property);
                if (texture == null)
                {
                    continue;
                }

                string originalPath = AssetDatabase.GetAssetPath(texture);
                string file = Path.GetFileNameWithoutExtension(originalPath);
                if (!file.EndsWith("_Color"))
                {
                    continue;
                }

                Texture2D recolored = LoadRecolored(Dir + "/" + file + ".png", originalPath);
                if (recolored != null)
                {
                    copy.SetTexture(property, recolored);
                }
            }

            copy.enableInstancing = true;
            EditorUtility.SetDirty(copy);
            return copy;
        }

        private static Texture2D LoadRecolored(string path, string originalPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] Herkleurde texture niet gevonden: " + path);
                return null;
            }

            TextureImporter original = AssetImporter.GetAtPath(originalPath) as TextureImporter;
            if (!importer.alphaIsTransparency || importer.maxTextureSize != 2048)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = original == null || original.mipMapsPreserveCoverage;
                importer.alphaTestReferenceValue = original != null ? original.alphaTestReferenceValue : 0.5f;
                importer.wrapMode = original != null ? original.wrapMode : TextureWrapMode.Repeat;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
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
