using System.Collections.Generic;
using System.IO;
using System.Text;
using Sweep.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Trekt een spelersmodel het uniform van de bewakers aan. uniform.bytes komt uit tools (uniform.py): punten in meters in de
    /// rusthouding, met botnamen en gewichten. Hier wordt dat naar de ruimte van de Body-mesh gerekend, zodat het precies meebeweegt.
    /// </summary>
    public static class GuardOutfit
    {
        private const string Dir = "Assets/_Project/Characters/Guard";
        private const string MeshPath = Dir + "/Uniform.asset";

        /// <summary>Hangt het uniform (uitgeschakeld) onder het model. Geeft null als er iets ontbreekt.</summary>
        public static OutfitSwitch Attach(GameObject model)
        {
            SkinnedMeshRenderer body = null;
            List<Renderer> hidden = new List<Renderer>();
            foreach (SkinnedMeshRenderer part in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (part.name == "Body")
                {
                    body = part;
                }
                else if (part.name == "Boxers" || part.name.StartsWith("Hair") || part.name.StartsWith("Scalp"))
                {
                    hidden.Add(part);
                }
            }

            string file = Dir + "/uniform.bytes";
            if (body == null || !File.Exists(file))
            {
                Debug.LogWarning("[Sweep] Uniform overgeslagen: " + (body == null ? "geen Body in het model" : file + " ontbreekt"));
                return null;
            }

            Mesh mesh = BuildMesh(File.ReadAllBytes(file), body, out string[] parts);
            if (mesh == null)
            {
                return null;
            }

            GameObject host = new GameObject("Uniform");
            host.transform.SetParent(body.transform.parent, false);
            host.transform.localPosition = body.transform.localPosition;
            host.transform.localRotation = body.transform.localRotation;
            host.transform.localScale = body.transform.localScale;
            host.layer = body.gameObject.layer;
            SkinnedMeshRenderer uniform = host.AddComponent<SkinnedMeshRenderer>();
            uniform.sharedMesh = mesh;
            uniform.bones = body.bones;
            uniform.rootBone = body.rootBone;
            uniform.localBounds = body.localBounds;
            uniform.updateWhenOffscreen = true;
            uniform.shadowCastingMode = ShadowCastingMode.On;
            Material[] materials = new Material[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                materials[i] = PartMaterial(parts[i]);
            }

            uniform.sharedMaterials = materials;
            host.SetActive(false);

            Material none = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Characters/SurvivorCC/Materials/Hidden.mat");
            Material[] bare = body.sharedMaterials;
            Material[] skin = body.sharedMaterials;
            for (int i = 0; i < skin.Length; i++)
            {
                string name = skin[i] != null ? skin[i].name : "";
                if (name.Contains("Skin_Body") || name.Contains("Skin_Leg") || name.Contains("Skin_Arm") || name.Contains("Nails"))
                {
                    skin[i] = none;
                }
            }

            OutfitSwitch outfit = model.AddComponent<OutfitSwitch>();
            SerializedObject serialized = new SerializedObject(outfit);
            serialized.FindProperty("uniform").objectReferenceValue = uniform;
            serialized.FindProperty("body").objectReferenceValue = body;
            Fill(serialized.FindProperty("bodyBare"), bare);
            Fill(serialized.FindProperty("bodyUnderUniform"), skin);
            Fill(serialized.FindProperty("hidden"), hidden.ToArray());
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return outfit;
        }

        private static void Fill(SerializedProperty list, Object[] values)
        {
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static string Text(BinaryReader reader)
        {
            return Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
        }

        private static Vector3 Point(BinaryReader reader)
        {
            return new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }

        private static Mesh BuildMesh(byte[] data, SkinnedMeshRenderer body, out string[] parts)
        {
            parts = null;
            Transform[] bones = body.bones;
            Matrix4x4[] bind = body.sharedMesh.bindposes;
            Dictionary<string, int> lookup = new Dictionary<string, int>();
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null)
                {
                    lookup[bones[i].name] = i;
                }
            }

            using BinaryReader reader = new BinaryReader(new MemoryStream(data));
            int[] map = new int[reader.ReadInt32()];
            string missing = "";
            for (int i = 0; i < map.Length; i++)
            {
                string bone = Text(reader);
                if (!lookup.TryGetValue(bone, out map[i]))
                {
                    missing += bone + " ";
                }
            }

            // Vier botten vast aan elkaar: meters (Blender) naar de ruimte van de mesh, met schaal, draaiing en spiegeling.
            Vector3[] from = new Vector3[4];
            Vector3[] to = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                string bone = Text(reader);
                from[i] = Point(reader);
                if (!lookup.TryGetValue(bone, out int index))
                {
                    missing += bone + " ";
                    continue;
                }

                to[i] = bind[index].inverse.MultiplyPoint3x4(Vector3.zero);
            }

            if (missing.Length > 0)
            {
                Debug.LogError("[Sweep] Uniform: botten ontbreken: " + missing);
                return null;
            }

            Matrix4x4 a = Frame(from);
            Matrix4x4 b = Frame(to);
            Matrix4x4 convert = b * a.inverse;
            Matrix4x4 turn = convert.inverse.transpose;
            bool flip = convert.determinant < 0f;

            int count = reader.ReadInt32();
            Vector3[] vertices = new Vector3[count];
            Vector3[] normals = new Vector3[count];
            Vector2[] uv = new Vector2[count];
            BoneWeight[] weights = new BoneWeight[count];
            for (int i = 0; i < count; i++)
            {
                vertices[i] = convert.MultiplyPoint3x4(Point(reader));
            }

            for (int i = 0; i < count; i++)
            {
                normals[i] = turn.MultiplyVector(Point(reader)).normalized;
            }

            for (int i = 0; i < count; i++)
            {
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }

            for (int i = 0; i < count; i++)
            {
                BoneWeight w = default;
                w.weight0 = reader.ReadSingle();
                w.weight1 = reader.ReadSingle();
                w.weight2 = reader.ReadSingle();
                w.weight3 = reader.ReadSingle();
                w.boneIndex0 = map[reader.ReadUInt16()];
                w.boneIndex1 = map[reader.ReadUInt16()];
                w.boneIndex2 = map[reader.ReadUInt16()];
                w.boneIndex3 = map[reader.ReadUInt16()];
                weights[i] = w;
            }

            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool isNew = mesh == null;
            if (isNew)
            {
                mesh = new Mesh();
            }

            mesh.Clear();
            mesh.name = "Uniform";
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.boneWeights = weights;
            mesh.bindposes = bind;
            parts = new string[reader.ReadInt32()];
            mesh.subMeshCount = parts.Length;
            for (int s = 0; s < parts.Length; s++)
            {
                parts[s] = Text(reader);
                int[] triangles = new int[reader.ReadInt32()];
                for (int i = 0; i < triangles.Length; i++)
                {
                    triangles[i] = reader.ReadInt32();
                }

                // Spiegelt de omrekening, dan wijzen de vlakken naar binnen: omdraaien.
                if (flip)
                {
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
                    }
                }

                mesh.SetTriangles(triangles, s);
            }

            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            if (isNew)
            {
                AssetDatabase.CreateAsset(mesh, MeshPath);
            }
            else
            {
                EditorUtility.SetDirty(mesh);
            }

            return mesh;
        }

        private static Matrix4x4 Frame(Vector3[] p)
        {
            Matrix4x4 m = Matrix4x4.identity;
            m.SetColumn(0, p[1] - p[0]);
            m.SetColumn(1, p[2] - p[0]);
            m.SetColumn(2, p[3] - p[0]);
            m.SetColumn(3, new Vector4(p[0].x, p[0].y, p[0].z, 1f));
            return m;
        }

        public static Material PartMaterial(string part)
        {
            string path = Dir + "/Uniform_" + part + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            string normalPath = Dir + "/" + part + "_n.png";
            TextureImporter importer = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }

            Texture2D colour = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + part + "_d.jpg");
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            material.SetTexture("_BaseMap", colour);
            material.SetTexture("_BumpMap", normal);
            CoreUtils.SetKeyword(material, "_NORMALMAP", normal != null);
            material.SetColor("_BaseColor", colour != null ? Color.white : part == "staal" ? new Color(0.35f, 0.34f, 0.32f) : new Color(0.055f, 0.055f, 0.06f));
            material.SetFloat("_Metallic", part == "staal" ? 0.8f : 0f);
            material.SetFloat("_Smoothness", part == "leer" ? 0.42f : part == "staal" ? 0.5f : part == "helm" ? 0.25f : 0.12f);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
