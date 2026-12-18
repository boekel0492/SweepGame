using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Builds tool meshes that have no model in the item pack (the pickaxe). Faceted like the other item models:
    /// a tapered wooden handle with a grip wrap, a forged head that curves down to a point and a chisel end.
    /// </summary>
    public static class ToolMeshBuilder
    {
        public const string PickaxeModel = "proc:Pickaxe";
        public const string HammerModel = "proc:Hammer";
        public const string PlanModel = "proc:Plan";

        private const int WoodSubmesh = 0;
        private const int MetalSubmesh = 1;
        private const int WrapSubmesh = 2;
        private const int PaperSubmesh = 3;

        private sealed class Builder
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int>[] Triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            // Flat shaded: every triangle gets its own vertices and face normal.
            public void Tri(int submesh, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-12f)
                {
                    return;
                }

                normal.Normalize();
                int start = Vertices.Count;
                Vertices.Add(a);
                Vertices.Add(b);
                Vertices.Add(c);
                Normals.Add(normal);
                Normals.Add(normal);
                Normals.Add(normal);
                Uvs.Add(new Vector2(a.x + a.z, a.y));
                Uvs.Add(new Vector2(b.x + b.z, b.y));
                Uvs.Add(new Vector2(c.x + c.z, c.y));
                Triangles[submesh].Add(start);
                Triangles[submesh].Add(start + 1);
                Triangles[submesh].Add(start + 2);
            }

            public void Quad(int submesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Tri(submesh, a, b, c);
                Tri(submesh, a, c, d);
            }

            /// <summary>Connects rings of equal size into a tube (winding picked so faces point outward); caps the ends.</summary>
            public void Loft(int submesh, List<Vector3[]> rings, bool capStart, bool capEnd)
            {
                Vector3 c0 = Center(rings[0]);
                Vector3 c1 = Center(rings[1]);
                Vector3[] first = rings[0];
                Vector3[] second = rings[1];
                Vector3 probe = Vector3.Cross(second[0] - first[0], second[1] - first[0]);
                bool flip = Vector3.Dot(probe, first[0] - c0) < 0f;
                for (int r = 0; r + 1 < rings.Count; r++)
                {
                    Vector3[] a = rings[r];
                    Vector3[] b = rings[r + 1];
                    for (int i = 0; i < a.Length; i++)
                    {
                        int j = (i + 1) % a.Length;
                        if (flip)
                        {
                            Quad(submesh, a[i], a[j], b[j], b[i]);
                        }
                        else
                        {
                            Quad(submesh, a[i], b[i], b[j], a[j]);
                        }
                    }
                }

                if (capStart)
                {
                    Cap(submesh, rings[0], c0 - c1);
                }

                if (capEnd)
                {
                    Vector3[] last = rings[rings.Count - 1];
                    Cap(submesh, last, Center(last) - Center(rings[rings.Count - 2]));
                }
            }

            private static Vector3 Center(Vector3[] ring)
            {
                Vector3 center = Vector3.zero;
                foreach (Vector3 point in ring)
                {
                    center += point;
                }

                return center / ring.Length;
            }

            private void Cap(int submesh, Vector3[] ring, Vector3 outward)
            {
                Vector3 center = Center(ring);
                bool flip = Vector3.Dot(Vector3.Cross(ring[0] - center, ring[1] - center), outward) < 0f;
                for (int i = 0; i < ring.Length; i++)
                {
                    int j = (i + 1) % ring.Length;
                    if (flip)
                    {
                        Tri(submesh, center, ring[j], ring[i]);
                    }
                    else
                    {
                        Tri(submesh, center, ring[i], ring[j]);
                    }
                }
            }
        }

        public static Mesh Pickaxe(string assetPath)
        {
            Builder builder = new Builder();

            // Handle: along +Y, slightly oval, thicker toward the butt, a swelling knob at the end.
            List<Vector3[]> handle = new List<Vector3[]>();
            float[] heights = { 0f, 0.025f, 0.05f, 0.2f, 0.45f, 0.7f, 0.86f, 0.94f };
            float[] radii = { 0.019f, 0.026f, 0.021f, 0.02f, 0.0185f, 0.0175f, 0.017f, 0.016f };
            for (int i = 0; i < heights.Length; i++)
            {
                handle.Add(Ring(new Vector3(0f, heights[i], 0f), Vector3.right, Vector3.forward, radii[i], radii[i] * 0.82f, 8, 22.5f));
            }

            builder.Loft(WoodSubmesh, handle, true, true);

            // Leather wrap on the grip: a slightly fatter sleeve with angled bands.
            for (int band = 0; band < 6; band++)
            {
                float y0 = 0.07f + band * 0.034f;
                float y1 = y0 + 0.03f;
                List<Vector3[]> sleeve = new List<Vector3[]>
                {
                    Ring(new Vector3(0f, y0, 0f), Vector3.right, Vector3.forward, 0.0225f, 0.0188f, 8, 22.5f + band * 7f),
                    Ring(new Vector3(0f, (y0 + y1) * 0.5f, 0f), Vector3.right, Vector3.forward, 0.0236f, 0.0197f, 8, 22.5f + band * 7f),
                    Ring(new Vector3(0f, y1, 0f), Vector3.right, Vector3.forward, 0.0225f, 0.0188f, 8, 22.5f + band * 7f)
                };
                builder.Loft(WrapSubmesh, sleeve, true, true);
            }

            // Head: a forged bar swept along a downward arc; one end a point, the other a flat chisel.
            const float headY = 0.86f;
            const int segments = 14;
            const float span = 0.25f;
            List<Vector3[]> head = new List<Vector3[]>();
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;           // 0 = chisel end, 1 = point
                float x = Mathf.Lerp(-span, span, t);
                float bend = (x * x) / (span * span);    // 0 at the eye, 1 at the tips
                Vector3 center = new Vector3(x, headY - bend * 0.075f, 0f);
                float slope = -2f * x / (span * span) * 0.075f;
                Vector3 along = new Vector3(1f, slope, 0f).normalized;
                Vector3 up = Vector3.Cross(Vector3.forward, along).normalized;
                float edge = Mathf.Abs(t - 0.5f) * 2f;    // 0 at the eye, 1 at the tips
                float height;
                float depth;
                if (t >= 0.5f)
                {
                    // Point: both sizes taper to almost nothing.
                    float taper = 1f - Mathf.Pow(edge, 1.35f);
                    height = Mathf.Lerp(0.004f, 0.048f, taper);
                    depth = Mathf.Lerp(0.004f, 0.034f, taper);
                }
                else
                {
                    // Chisel: gets flat and wide toward the blade.
                    height = Mathf.Lerp(0.048f, 0.006f, Mathf.Pow(edge, 1.6f));
                    depth = Mathf.Lerp(0.034f, 0.046f, edge);
                }

                head.Add(Ring(center, up, Vector3.forward, height * 0.5f, depth * 0.5f, 8, 0f, 0.82f));
            }

            builder.Loft(MetalSubmesh, head, true, true);

            // Eye collar around the handle where the head sits, plus a wedge on top.
            List<Vector3[]> collar = new List<Vector3[]>
            {
                Ring(new Vector3(0f, headY - 0.05f, 0f), Vector3.right, Vector3.forward, 0.027f, 0.024f, 8, 22.5f),
                Ring(new Vector3(0f, headY - 0.03f, 0f), Vector3.right, Vector3.forward, 0.031f, 0.027f, 8, 22.5f),
                Ring(new Vector3(0f, headY + 0.03f, 0f), Vector3.right, Vector3.forward, 0.031f, 0.027f, 8, 22.5f),
                Ring(new Vector3(0f, headY + 0.045f, 0f), Vector3.right, Vector3.forward, 0.024f, 0.021f, 8, 22.5f)
            };
            builder.Loft(MetalSubmesh, collar, true, true);

            return Save(builder, assetPath, "Pickaxe");
        }

        private static Mesh Save(Builder builder, string assetPath, string name)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            bool created = mesh == null;
            if (created)
            {
                mesh = new Mesh();
            }

            mesh.Clear();
            mesh.name = name;
            mesh.SetVertices(builder.Vertices);
            mesh.SetNormals(builder.Normals);
            mesh.SetUVs(0, builder.Uvs);
            int count = 1;
            for (int i = 0; i < builder.Triangles.Length; i++)
            {
                if (builder.Triangles[i].Count > 0)
                {
                    count = i + 1;
                }
            }

            mesh.subMeshCount = count;
            for (int i = 0; i < count; i++)
            {
                mesh.SetTriangles(builder.Triangles[i], i);
            }

            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            if (created)
            {
                AssetDatabase.CreateAsset(mesh, assetPath);
            }

            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>Claw hammer: a wooden handle with a leather grip, a forged head with a round face and a split claw.</summary>
        public static Mesh Hammer(string assetPath)
        {
            Builder builder = new Builder();
            List<Vector3[]> handle = new List<Vector3[]>();
            float[] heights = { 0f, 0.02f, 0.04f, 0.15f, 0.26f, 0.3f };
            float[] radii = { 0.017f, 0.022f, 0.019f, 0.017f, 0.0155f, 0.015f };
            for (int i = 0; i < heights.Length; i++)
            {
                handle.Add(Ring(new Vector3(0f, heights[i], 0f), Vector3.right, Vector3.forward, radii[i] * 1.15f, radii[i] * 0.8f, 8, 22.5f));
            }

            builder.Loft(WoodSubmesh, handle, true, true);
            for (int band = 0; band < 4; band++)
            {
                float y0 = 0.05f + band * 0.028f;
                List<Vector3[]> sleeve = new List<Vector3[]>
                {
                    Ring(new Vector3(0f, y0, 0f), Vector3.right, Vector3.forward, 0.0215f, 0.0158f, 8, 22.5f + band * 9f),
                    Ring(new Vector3(0f, y0 + 0.012f, 0f), Vector3.right, Vector3.forward, 0.0226f, 0.0166f, 8, 22.5f + band * 9f),
                    Ring(new Vector3(0f, y0 + 0.024f, 0f), Vector3.right, Vector3.forward, 0.0215f, 0.0158f, 8, 22.5f + band * 9f)
                };
                builder.Loft(WrapSubmesh, sleeve, true, true);
            }

            // Head across the top of the handle: round striking face at -x, claw curving down at +x.
            const float headY = 0.31f;
            List<Vector3[]> face = new List<Vector3[]>
            {
                Ring(new Vector3(-0.075f, headY, 0f), Vector3.up, Vector3.forward, 0.017f, 0.017f, 10, 0f),
                Ring(new Vector3(-0.068f, headY, 0f), Vector3.up, Vector3.forward, 0.0185f, 0.0185f, 10, 0f),
                Ring(new Vector3(-0.045f, headY, 0f), Vector3.up, Vector3.forward, 0.0165f, 0.0165f, 10, 0f),
                Ring(new Vector3(-0.028f, headY, 0f), Vector3.up, Vector3.forward, 0.02f, 0.017f, 10, 0f, 0.85f),
                Ring(new Vector3(0.022f, headY, 0f), Vector3.up, Vector3.forward, 0.02f, 0.017f, 10, 0f, 0.85f)
            };
            builder.Loft(MetalSubmesh, face, true, true);
            for (int prong = -1; prong <= 1; prong += 2)
            {
                List<Vector3[]> claw = new List<Vector3[]>();
                for (int i = 0; i <= 5; i++)
                {
                    float t = i / 5f;
                    float x = 0.022f + t * 0.07f;
                    float y = headY - t * t * 0.04f;
                    float size = Mathf.Lerp(0.016f, 0.004f, t);
                    Vector3 along = new Vector3(1f, -2f * t * 0.04f / 0.07f, 0f).normalized;
                    Vector3 up = Vector3.Cross(Vector3.forward, along).normalized;
                    claw.Add(Ring(new Vector3(x, y, prong * Mathf.Lerp(0.006f, 0.011f, t)), up, Vector3.forward, size, Mathf.Lerp(0.006f, 0.004f, t), 6, 0f));
                }

                builder.Loft(MetalSubmesh, claw, false, true);
            }

            return Save(builder, assetPath, "Hammer");
        }

        /// <summary>Building plan: a wooden clipboard with a steel clip holding blueprint sheets.</summary>
        public static Mesh Plan(string assetPath)
        {
            Builder builder = new Builder();
            Box(builder, WoodSubmesh, new Vector3(0f, 0f, 0f), new Vector3(0.23f, 0.006f, 0.31f));
            Box(builder, PaperSubmesh, new Vector3(0f, 0.0042f, -0.012f), new Vector3(0.21f, 0.0024f, 0.27f));
            Box(builder, PaperSubmesh, new Vector3(0.002f, 0.0058f, -0.014f), new Vector3(0.205f, 0.0008f, 0.265f));
            Box(builder, MetalSubmesh, new Vector3(0f, 0.008f, 0.135f), new Vector3(0.09f, 0.008f, 0.03f));
            Box(builder, MetalSubmesh, new Vector3(0f, 0.012f, 0.127f), new Vector3(0.06f, 0.004f, 0.03f));
            return Save(builder, assetPath, "Plan");
        }

        private static void Box(Builder builder, int submesh, Vector3 center, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            Vector3[] c = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                c[i] = center + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            }

            OutwardQuad(builder, submesh, center, c[0], c[1], c[3], c[2]);
            OutwardQuad(builder, submesh, center, c[4], c[6], c[7], c[5]);
            OutwardQuad(builder, submesh, center, c[0], c[2], c[6], c[4]);
            OutwardQuad(builder, submesh, center, c[1], c[5], c[7], c[3]);
            OutwardQuad(builder, submesh, center, c[0], c[4], c[5], c[1]);
            OutwardQuad(builder, submesh, center, c[2], c[3], c[7], c[6]);
        }

        private static void OutwardQuad(Builder builder, int submesh, Vector3 center, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, (a + c) * 0.5f - center) < 0f)
            {
                builder.Quad(submesh, a, d, c, b);
            }
            else
            {
                builder.Quad(submesh, a, b, c, d);
            }
        }

        /// <summary>Wood, forged steel, leather and blueprint paper, in submesh order.</summary>
        public static Material[] Materials(string folder)
        {
            return new[]
            {
                Material(folder + "/Tool_Wood.mat", new Color(0.46f, 0.31f, 0.19f), 0f, 0.22f),
                Material(folder + "/Tool_Steel.mat", new Color(0.34f, 0.35f, 0.37f), 0.75f, 0.42f),
                Material(folder + "/Tool_Leather.mat", new Color(0.24f, 0.17f, 0.12f), 0f, 0.3f),
                Material(folder + "/Tool_Blueprint.mat", new Color(0.16f, 0.3f, 0.52f), 0f, 0.2f)
            };
        }

        private static Material Material(string path, Color color, float metallic, float smoothness)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        // An n-gon around center in the plane (a, b); bevel < 1 cuts the corners for a forged look.
        private static Vector3[] Ring(Vector3 center, Vector3 a, Vector3 b, float radiusA, float radiusB, int sides, float startDegrees, float bevel = 1f)
        {
            Vector3[] ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = (startDegrees + i * 360f / sides) * Mathf.Deg2Rad;
                float ca = Mathf.Cos(angle);
                float sa = Mathf.Sin(angle);
                if (bevel < 1f)
                {
                    // Squarish cross-section: push toward a rectangle, keep corners chamfered.
                    float max = Mathf.Max(Mathf.Abs(ca), Mathf.Abs(sa));
                    float square = 1f / Mathf.Max(0.0001f, max);
                    float scale = Mathf.Lerp(1f, square, bevel);
                    ca *= scale;
                    sa *= scale;
                }

                ring[i] = center + a * (ca * radiusA) + b * (sa * radiusB);
            }

            return ring;
        }
    }
}
