using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Draws the terrain's trees and bushes with GPU instancing instead of Unity's terrain tree renderer, which issues a
    /// separate draw call for every tree (tens of thousands in an open view). Trees are bucketed into 64 m cells;
    /// each frame the cells in range are frustum-tested, every tree gets an LOD from its LODGroup, and all instances
    /// of one mesh/material/LOD are drawn together. Cells just outside the view but within shadow range are drawn
    /// shadows-only so shadows don't pop at the screen edges. The terrain keeps its tree instances for the colliders.
    /// </summary>
    public sealed class TreeRenderer : MonoBehaviour
    {
        private const float CellSize = 64f;
        private const int Batch = 1023;

        private sealed class Part
        {
            public Mesh Mesh;
            public int Submesh;
            public Material Material;
            public Matrix4x4 Local;
            public bool Identity;
            public ShadowCastingMode Shadows;
            public bool ReceiveShadows;
        }

        private sealed class Level
        {
            public float ScreenHeight;
            public Part[] Parts;
            public bool CastsShadows;
            public Matrix4x4[] Visible = new Matrix4x4[256];
            public int VisibleCount;
            public Matrix4x4[] ShadowOnly = new Matrix4x4[64];
            public int ShadowCount;
            public float Distance; // per frame: distance (at scale 1) where this level stops
        }

        private sealed class Prototype
        {
            public string Name;
            public Level[] Levels;
            public float Size;
            public long Triangles; // per frame, for the perf report
            public int Instances;
        }

        private struct Cell
        {
            public Bounds Bounds;
            public int Start;
            public int Count;
        }

        private readonly List<Prototype> prototypes = new List<Prototype>();
        private readonly List<Object> owned = new List<Object>();
        private Vector3[] positions;
        private Matrix4x4[] matrices;
        private int[] prototypeOf;
        private float[] scales;
        private bool[] hidden;           // felled trees (WorldHarvest)
        private Matrix4x4[] baseMatrices; // untouched matrices, for the hit shake
        private int[] order;
        private Cell[] cells;
        private int cellsPerSide;
        private Vector3 origin;
        private readonly Plane[] planes = new Plane[6];
        private Matrix4x4[] scratch = new Matrix4x4[Batch];
        private Bounds worldBounds;

        /// <summary>
        /// Trees farther than this are not drawn. This is a fixed world rule, not a graphics option: forests must hide
        /// players equally for everyone. Graphics settings only change the LOD bias (how soon trees get cheaper).
        /// </summary>
        public float MaxDistance { get; set; } = 1500f;

        /// <summary>Cast tree shadows with the next LOD level (much fewer triangles in the shadow passes).</summary>
        public bool CoarseShadows { get; set; } = true;

        public int DrawnInstances { get; private set; }
        public int DrawCalls { get; private set; }
        public int TreeCount => positions != null ? positions.Length : 0;

        /// <summary>One line per tree type: instances drawn last frame, triangles, and how many LODs it has.</summary>
        public IEnumerable<string> Report()
        {
            List<Prototype> sorted = new List<Prototype>(prototypes);
            sorted.Sort((a, b) => b.Triangles.CompareTo(a.Triangles));
            foreach (Prototype prototype in sorted)
            {
                if (prototype.Instances == 0)
                {
                    continue;
                }

                string levels = "";
                foreach (Level level in prototype.Levels)
                {
                    levels += (levels.Length > 0 ? "/" : "") + level.VisibleCount;
                }

                yield return prototype.Name + ": " + prototype.Instances + " trees (LODs " + levels + "), " + (prototype.Triangles / 1000) + "k tris, " + (prototype.Triangles / Mathf.Max(1, prototype.Instances)) + " tris/tree";
            }
        }

        public void Init(Terrain terrain, TreeInstance[] trees)
        {
            TerrainData terrainData = terrain.terrainData;
            TreePrototype[] sources = terrainData.treePrototypes;
            foreach (TreePrototype source in sources)
            {
                prototypes.Add(BuildPrototype(source.prefab));
            }

            Vector3 size = terrainData.size;
            origin = terrain.transform.position;
            int count = trees.Length;
            positions = new Vector3[count];
            matrices = new Matrix4x4[count];
            prototypeOf = new int[count];
            scales = new float[count];
            for (int i = 0; i < count; i++)
            {
                TreeInstance tree = trees[i];
                Vector3 position = origin + Vector3.Scale(tree.position, size);
                positions[i] = position;
                prototypeOf[i] = tree.prototypeIndex;
                scales[i] = Mathf.Max(tree.widthScale, tree.heightScale);
                Quaternion rotation = Quaternion.AngleAxis(tree.rotation * Mathf.Rad2Deg, Vector3.up);
                matrices[i] = Matrix4x4.TRS(position, rotation, new Vector3(tree.widthScale, tree.heightScale, tree.widthScale));
            }

            hidden = new bool[count];
            baseMatrices = (Matrix4x4[])matrices.Clone();

            BuildCells(size);
            worldBounds = new Bounds(origin + size * 0.5f, size + Vector3.up * 200f);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        public Vector3 PositionOf(int index) => positions[index];
        public float ScaleOf(int index) => scales[index];
        public int PrototypeOf(int index) => prototypeOf[index];
        public Matrix4x4 MatrixOf(int index) => baseMatrices[index];
        public bool IsHidden(int index) => hidden != null && index >= 0 && index < hidden.Length && hidden[index];

        public void SetHidden(int index, bool value)
        {
            if (hidden != null && index >= 0 && index < hidden.Length)
            {
                hidden[index] = value;
                matrices[index] = baseMatrices[index];
            }
        }

        /// <summary>Leans a tree around its base (hit shake); identity puts it back.</summary>
        public void SetTilt(int index, Quaternion tilt)
        {
            if (baseMatrices == null || index < 0 || index >= baseMatrices.Length)
            {
                return;
            }

            Vector3 root = positions[index];
            matrices[index] = Matrix4x4.Translate(root) * Matrix4x4.Rotate(tilt) * Matrix4x4.Translate(-root) * baseMatrices[index];
        }

        /// <summary>
        /// Ray against tree trunks (vertical cylinders of radiusPerScale * tree scale, trunkHeight * scale high).
        /// Independent of colliders, so every tree prototype can be chopped. Returns the tree index or -1.
        /// </summary>
        public int RaycastTrunk(Vector3 from, Vector3 direction, float maxDistance, float radiusPerScale, float trunkHeight, int maxPrototype, out float hitDistance)
        {
            hitDistance = maxDistance;
            if (positions == null)
            {
                return -1;
            }

            Vector3 to = from + direction * maxDistance;
            float pad = radiusPerScale * 3f;
            int minX = Mathf.Clamp((int)((Mathf.Min(from.x, to.x) - pad - origin.x) / CellSize), 0, cellsPerSide - 1);
            int maxX = Mathf.Clamp((int)((Mathf.Max(from.x, to.x) + pad - origin.x) / CellSize), 0, cellsPerSide - 1);
            int minZ = Mathf.Clamp((int)((Mathf.Min(from.z, to.z) - pad - origin.z) / CellSize), 0, cellsPerSide - 1);
            int maxZ = Mathf.Clamp((int)((Mathf.Max(from.z, to.z) + pad - origin.z) / CellSize), 0, cellsPerSide - 1);
            Vector2 d = new Vector2(direction.x, direction.z);
            float a = Vector2.Dot(d, d);
            int best = -1;
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    Cell cell = cells[cz * cellsPerSide + cx];
                    int end = cell.Start + cell.Count;
                    for (int k = cell.Start; k < end; k++)
                    {
                        int tree = order[k];
                        if (hidden[tree] || prototypeOf[tree] >= maxPrototype || a < 1e-6f)
                        {
                            continue;
                        }

                        Vector3 root = positions[tree];
                        float radius = radiusPerScale * scales[tree];
                        Vector2 m = new Vector2(from.x - root.x, from.z - root.z);
                        float b = Vector2.Dot(m, d);
                        float c = Vector2.Dot(m, m) - radius * radius;
                        float discriminant = b * b - a * c;
                        if (discriminant < 0f)
                        {
                            continue;
                        }

                        float t = (-b - Mathf.Sqrt(discriminant)) / a;
                        if (t < 0f)
                        {
                            t = 0f; // starting inside the trunk
                        }

                        if (t >= hitDistance)
                        {
                            continue;
                        }

                        float y = from.y + direction.y * t;
                        if (y < root.y - 0.5f || y > root.y + trunkHeight * scales[tree])
                        {
                            continue;
                        }

                        hitDistance = t;
                        best = tree;
                    }
                }
            }

            return best;
        }

        /// <summary>Nearest visible tree whose trunk is within radius (horizontal) of point; prototypes >= maxPrototype are skipped. -1 if none.</summary>
        public int FindNearest(Vector3 point, float radius, int maxPrototype)
        {
            if (positions == null)
            {
                return -1;
            }

            int minX = Mathf.Clamp((int)((point.x - radius - origin.x) / CellSize), 0, cellsPerSide - 1);
            int maxX = Mathf.Clamp((int)((point.x + radius - origin.x) / CellSize), 0, cellsPerSide - 1);
            int minZ = Mathf.Clamp((int)((point.z - radius - origin.z) / CellSize), 0, cellsPerSide - 1);
            int maxZ = Mathf.Clamp((int)((point.z + radius - origin.z) / CellSize), 0, cellsPerSide - 1);
            int best = -1;
            float bestSqr = radius * radius;
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    Cell cell = cells[cz * cellsPerSide + cx];
                    int end = cell.Start + cell.Count;
                    for (int k = cell.Start; k < end; k++)
                    {
                        int tree = order[k];
                        if (hidden[tree] || prototypeOf[tree] >= maxPrototype)
                        {
                            continue;
                        }

                        float dx = positions[tree].x - point.x;
                        float dz = positions[tree].z - point.z;
                        float sqr = dx * dx + dz * dz;
                        if (sqr < bestSqr)
                        {
                            bestSqr = sqr;
                            best = tree;
                        }
                    }
                }
            }

            return best;
        }

        private void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            foreach (Object item in owned)
            {
                if (item != null)
                {
                    Destroy(item);
                }
            }
        }

        private void BuildCells(Vector3 size)
        {
            cellsPerSide = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(size.x, size.z) / CellSize));
            int cellCount = cellsPerSide * cellsPerSide;
            int[] cellOf = new int[positions.Length];
            int[] counts = new int[cellCount];
            for (int i = 0; i < positions.Length; i++)
            {
                int cx = Mathf.Clamp((int)((positions[i].x - origin.x) / CellSize), 0, cellsPerSide - 1);
                int cz = Mathf.Clamp((int)((positions[i].z - origin.z) / CellSize), 0, cellsPerSide - 1);
                cellOf[i] = cz * cellsPerSide + cx;
                counts[cellOf[i]]++;
            }

            cells = new Cell[cellCount];
            int start = 0;
            for (int c = 0; c < cellCount; c++)
            {
                cells[c].Start = start;
                start += counts[c];
            }

            order = new int[positions.Length];
            int[] fill = new int[cellCount];
            bool[] hasBounds = new bool[cellCount];
            for (int i = 0; i < positions.Length; i++)
            {
                int c = cellOf[i];
                order[cells[c].Start + fill[c]++] = i;
                Prototype prototype = prototypes[prototypeOf[i]];
                float height = Mathf.Max(2f, prototype.Size) * scales[i];
                Bounds tree = new Bounds(positions[i] + Vector3.up * height * 0.5f, new Vector3(height * 0.6f, height, height * 0.6f));
                if (hasBounds[c])
                {
                    cells[c].Bounds.Encapsulate(tree);
                }
                else
                {
                    cells[c].Bounds = tree;
                    hasBounds[c] = true;
                }
            }

            for (int c = 0; c < cellCount; c++)
            {
                cells[c].Count = fill[c];
            }
        }

        private Prototype BuildPrototype(GameObject prefab)
        {
            Prototype prototype = new Prototype { Name = prefab != null ? prefab.name : "missing", Levels = new Level[0], Size = 10f };
            if (prefab == null)
            {
                return prototype;
            }

            Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
            LODGroup group = prefab.GetComponent<LODGroup>();
            if (group != null && group.lodCount > 0)
            {
                LOD[] lods = group.GetLODs();
                prototype.Size = group.size;
                prototype.Levels = new Level[lods.Length];
                for (int i = 0; i < lods.Length; i++)
                {
                    prototype.Levels[i] = BuildLevel(lods[i].renderers, lods[i].screenRelativeTransitionHeight, toRoot);
                }
            }
            else
            {
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>();
                Bounds bounds = new Bounds();
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (i == 0) bounds = renderers[i].bounds;
                    else bounds.Encapsulate(renderers[i].bounds);
                }

                prototype.Size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                prototype.Levels = new[] { BuildLevel(renderers, 0.01f, toRoot) };
            }

            return prototype;
        }

        private Level BuildLevel(Renderer[] renderers, float screenHeight, Matrix4x4 toRoot)
        {
            List<Part> parts = new List<Part>();
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                Matrix4x4 local = toRoot * renderer.transform.localToWorldMatrix;
                if (renderer is MeshRenderer)
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null)
                    {
                        continue;
                    }

                    Material[] materials = renderer.sharedMaterials;
                    for (int s = 0; s < filter.sharedMesh.subMeshCount && s < materials.Length; s++)
                    {
                        if (materials[s] == null)
                        {
                            continue;
                        }

                        parts.Add(new Part
                        {
                            Mesh = filter.sharedMesh,
                            Submesh = s,
                            Material = Instanced(materials[s]),
                            Local = local,
                            Identity = local.isIdentity,
                            Shadows = renderer.shadowCastingMode,
                            ReceiveShadows = renderer.receiveShadows
                        });
                    }
                }
                else if (renderer is BillboardRenderer billboard && billboard.billboard != null)
                {
                    Part impostor = BuildImpostor(billboard.billboard, local);
                    if (impostor != null)
                    {
                        parts.Add(impostor);
                    }
                }
            }

            Level level = new Level { ScreenHeight = screenHeight, Parts = parts.ToArray() };
            foreach (Part part in level.Parts)
            {
                level.CastsShadows |= part.Shadows != ShadowCastingMode.Off;
            }

            return level;
        }

        private Material Instanced(Material source)
        {
            if (source.enableInstancing)
            {
                return source;
            }

            Material copy = new Material(source) { enableInstancing = true, name = source.name + " (Instanced)" };
            owned.Add(copy);
            return copy;
        }

        // Billboard renderers can't be instanced, so far conifers become three crossed cards cut from the billboard
        // atlas, lit like foliage (normals point up/out so the cards don't go dark from behind).
        private Part BuildImpostor(BillboardAsset asset, Matrix4x4 local)
        {
            Material source = asset.material;
            Texture albedo = null;
            if (source != null)
            {
                foreach (string name in new[] { "_BaseMap", "_MainTex", "_BaseColorMap" })
                {
                    if (source.HasProperty(name) && source.GetTexture(name) != null)
                    {
                        albedo = source.GetTexture(name);
                        break;
                    }
                }
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (albedo == null || shader == null || asset.imageCount == 0)
            {
                return null;
            }

            Vector4 rect = asset.GetImageTexCoords()[0];
            float width = asset.width;
            float height = asset.height;
            float bottom = asset.bottom;
            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> indices = new List<int>();
            for (int card = 0; card < 3; card++)
            {
                Quaternion turn = Quaternion.Euler(0f, card * 60f, 0f);
                Vector3 side = turn * Vector3.right * (width * 0.5f);
                Vector3 facing = turn * Vector3.forward;
                Vector3 normal = (Vector3.up * 0.75f + facing * 0.25f).normalized;
                int first = vertices.Count;
                vertices.Add(-side + Vector3.up * bottom);
                vertices.Add(side + Vector3.up * bottom);
                vertices.Add(side + Vector3.up * (bottom + height));
                vertices.Add(-side + Vector3.up * (bottom + height));
                for (int v = 0; v < 4; v++) normals.Add(normal);
                uvs.Add(new Vector2(rect.x, rect.y));
                uvs.Add(new Vector2(rect.x + rect.z, rect.y));
                uvs.Add(new Vector2(rect.x + rect.z, rect.y + rect.w));
                uvs.Add(new Vector2(rect.x, rect.y + rect.w));
                indices.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
            }

            Mesh mesh = new Mesh { name = asset.name + " Impostor" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            owned.Add(mesh);

            Material material = new Material(shader) { name = asset.name + " Impostor", enableInstancing = true };
            material.SetTexture("_BaseMap", albedo);
            material.SetColor("_BaseColor", new Color(0.82f, 0.86f, 0.82f));
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Cull", 0f);
            material.SetFloat("_Smoothness", 0.05f);
            material.renderQueue = (int)RenderQueue.AlphaTest;
            owned.Add(material);

            return new Part
            {
                Mesh = mesh,
                Submesh = 0,
                Material = material,
                Local = local,
                Identity = local.isIdentity,
                Shadows = ShadowCastingMode.Off,
                ReceiveShadows = true
            };
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (positions == null || camera != Camera.main || !isActiveAndEnabled)
            {
                return;
            }

            Collect(camera);
            Draw(camera);
        }

        private void Collect(Camera camera)
        {
            Vector3 eye = camera.transform.position;
            float lodScale = QualitySettings.lodBias / (2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad));
            foreach (Prototype prototype in prototypes)
            {
                foreach (Level level in prototype.Levels)
                {
                    level.VisibleCount = 0;
                    level.ShadowCount = 0;
                    level.Distance = level.ScreenHeight > 0f ? prototype.Size * lodScale / level.ScreenHeight : float.MaxValue;
                }

                // The cheapest level is never culled by size: a far tree turns into a billboard, it doesn't vanish.
                if (prototype.Levels.Length > 0)
                {
                    prototype.Levels[prototype.Levels.Length - 1].Distance = float.MaxValue;
                }

                prototype.Triangles = 0;
                prototype.Instances = 0;
            }

            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float shadowRange = urp != null && urp.supportsMainLightShadows ? urp.shadowDistance : 0f;
            float maxDistance = MaxDistance;
            float maxSqr = maxDistance * maxDistance;
            GeometryUtility.CalculateFrustumPlanes(camera, planes);

            int minX = Mathf.Clamp((int)((eye.x - maxDistance - origin.x) / CellSize), 0, cellsPerSide - 1);
            int maxX = Mathf.Clamp((int)((eye.x + maxDistance - origin.x) / CellSize), 0, cellsPerSide - 1);
            int minZ = Mathf.Clamp((int)((eye.z - maxDistance - origin.z) / CellSize), 0, cellsPerSide - 1);
            int maxZ = Mathf.Clamp((int)((eye.z + maxDistance - origin.z) / CellSize), 0, cellsPerSide - 1);
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    Cell cell = cells[cz * cellsPerSide + cx];
                    if (cell.Count == 0)
                    {
                        continue;
                    }

                    float cellDistance = Mathf.Sqrt(cell.Bounds.SqrDistance(eye));
                    if (cellDistance > maxDistance)
                    {
                        continue;
                    }

                    bool inView = GeometryUtility.TestPlanesAABB(planes, cell.Bounds);
                    if (!inView && cellDistance > shadowRange)
                    {
                        continue;
                    }

                    int end = cell.Start + cell.Count;
                    for (int k = cell.Start; k < end; k++)
                    {
                        int tree = order[k];
                        if (hidden[tree])
                        {
                            continue;
                        }

                        float sqr = (positions[tree] - eye).sqrMagnitude;
                        if (sqr > maxSqr)
                        {
                            continue;
                        }

                        Prototype prototype = prototypes[prototypeOf[tree]];
                        float distance = Mathf.Sqrt(sqr) / scales[tree];
                        Level[] levels = prototype.Levels;
                        for (int l = 0; l < levels.Length; l++)
                        {
                            Level level = levels[l];
                            if (distance > level.Distance)
                            {
                                continue;
                            }

                            if (inView)
                            {
                                Append(ref level.Visible, ref level.VisibleCount, matrices[tree]);
                            }
                            else if (level.CastsShadows)
                            {
                                Append(ref level.ShadowOnly, ref level.ShadowCount, matrices[tree]);
                            }

                            break;
                        }
                    }
                }
            }
        }

        private static void Append(ref Matrix4x4[] buffer, ref int count, Matrix4x4 matrix)
        {
            if (count == buffer.Length)
            {
                System.Array.Resize(ref buffer, buffer.Length * 2);
            }

            buffer[count++] = matrix;
        }

        private void Draw(Camera camera)
        {
            int instances = 0;
            int calls = 0;
            foreach (Prototype prototype in prototypes)
            {
                Level[] levels = prototype.Levels;
                for (int l = 0; l < levels.Length; l++)
                {
                    Level level = levels[l];
                    prototype.Instances += level.VisibleCount;

                    // Shadows come from the next, lighter level when it casts shadows: the shadow map can't
                    // show the difference, and the shadow passes are where most of the triangles went.
                    Level shadowLevel = CoarseShadows && l + 1 < levels.Length && levels[l + 1].CastsShadows ? levels[l + 1] : level;
                    foreach (Part part in level.Parts)
                    {
                        if (level.VisibleCount > 0)
                        {
                            ShadowCastingMode mode = shadowLevel == level ? part.Shadows : ShadowCastingMode.Off;
                            calls += Submit(camera, part, level.Visible, level.VisibleCount, mode);
                            instances += level.VisibleCount;
                            prototype.Triangles += (long)level.VisibleCount * (part.Mesh.GetIndexCount(part.Submesh) / 3);
                        }
                    }

                    foreach (Part part in shadowLevel.Parts)
                    {
                        if (part.Shadows == ShadowCastingMode.Off)
                        {
                            continue;
                        }

                        if (shadowLevel != level && level.VisibleCount > 0)
                        {
                            calls += Submit(camera, part, level.Visible, level.VisibleCount, ShadowCastingMode.ShadowsOnly);
                        }

                        if (level.ShadowCount > 0)
                        {
                            calls += Submit(camera, part, level.ShadowOnly, level.ShadowCount, ShadowCastingMode.ShadowsOnly);
                        }
                    }
                }
            }

            DrawnInstances = instances;
            DrawCalls = calls;
        }

        private int Submit(Camera camera, Part part, Matrix4x4[] source, int count, ShadowCastingMode shadows)
        {
            RenderParams parameters = new RenderParams(part.Material)
            {
                camera = camera,
                worldBounds = worldBounds,
                shadowCastingMode = shadows,
                receiveShadows = part.ReceiveShadows,
                layer = gameObject.layer
            };

            int calls = 0;
            for (int start = 0; start < count; start += Batch)
            {
                int n = Mathf.Min(Batch, count - start);
                if (part.Identity)
                {
                    Graphics.RenderMeshInstanced(parameters, part.Mesh, part.Submesh, source, n, start);
                }
                else
                {
                    for (int i = 0; i < n; i++)
                    {
                        scratch[i] = source[start + i] * part.Local;
                    }

                    Graphics.RenderMeshInstanced(parameters, part.Mesh, part.Submesh, scratch, n);
                }

                calls++;
            }

            return calls;
        }
    }
}
