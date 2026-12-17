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
    // Makes Sweep versions of the "Realistic Rocks" pack: every rock is normalised to 1 m wide with its
    // pivot slightly above the bottom (so it sinks into the ground), plus a LODGroup that culls tiny rocks.
    public static class RockBuilder
    {
        private const string SourceDir = "Assets/Pizza&Games/Realistic Rocks/Prefabs";
        private const string Dir = "Assets/_Project/World/Generated/Rocks";
        private const float Sink = 0.22f;
        private const float CullHeight = 0.008f;

        public static List<WorldRock> Build()
        {
            List<WorldRock> rocks = new List<WorldRock>();
            if (!AssetDatabase.IsValidFolder(SourceDir))
            {
                Debug.LogWarning("[Sweep] Rotsen niet gevonden. Importeer 'Realistic Rock Pack' via Package Manager > My Assets.");
                return rocks;
            }

            EnsureFolder(Dir);
            for (int i = 1; i <= 6; i++)
            {
                string name = "SM_LittleRock_0" + i;
                AddRock(rocks, name, false);
                AddRock(rocks, name + "_GreenMoss", true);
            }

            AssetDatabase.SaveAssets();
            return rocks;
        }

        private static void AddRock(List<WorldRock> rocks, string name, bool mossy)
        {
            GameObject prefab = BuildRock(name);
            if (prefab != null)
            {
                rocks.Add(new WorldRock { Prefab = prefab, Mossy = mossy, Weight = 1f });
            }
        }

        private static GameObject BuildRock(string name)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourceDir + "/" + name + ".prefab");
            if (source == null)
            {
                Debug.LogWarning("[Sweep] Rots niet gevonden: " + name);
                return null;
            }

            GameObject root = new GameObject("Sweep_" + name);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;

            foreach (MeshCollider collider in instance.GetComponentsInChildren<MeshCollider>())
            {
                collider.convex = false;
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Object.DestroyImmediate(instance);
                Object.DestroyImmediate(root);
                return null;
            }

            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            float width = Mathf.Max(0.001f, Mathf.Max(bounds.size.x, bounds.size.z));
            float factor = 1f / width;
            Vector3 pivot = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * Sink, bounds.center.z);
            instance.transform.SetParent(root.transform, false);
            instance.transform.localScale = instance.transform.localScale * factor;
            instance.transform.localPosition = -pivot * factor;

            LODGroup group = root.AddComponent<LODGroup>();
            SerializedObject serialized = new SerializedObject(group);
            SerializedProperty lods = serialized.FindProperty("m_LODs");
            lods.arraySize = 1;
            SerializedProperty lod = lods.GetArrayElementAtIndex(0);
            lod.FindPropertyRelative("screenRelativeHeight").floatValue = CullHeight;
            SerializedProperty list = lod.FindPropertyRelative("renderers");
            list.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++)
            {
                list.GetArrayElementAtIndex(i).FindPropertyRelative("renderer").objectReferenceValue = renderers[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            group.RecalculateBounds();

            string path = Dir + "/Sweep_" + name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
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
