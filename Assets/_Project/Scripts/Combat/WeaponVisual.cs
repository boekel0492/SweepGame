using Sweep.Items;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.Combat
{
    public sealed class WeaponVisual : MonoBehaviour
    {
        [SerializeField] private Transform gripRight;
        [SerializeField] private Transform gripLeft;
        [SerializeField] private Transform muzzle;
        [SerializeField] private Transform sight;
        [SerializeField] private GameObject muzzleFlash;
        [Header("Bewegende delen (reload)")]
        [SerializeField] private Transform magazine;
        [SerializeField] private Transform bolt;
        [SerializeField] private Transform magWell;

        private float flashUntil;
        private ushort appliedMods;
        private bool modsInitialized;
        private Vector3 muzzleRestPosition;
        private Vector3 sightRestPosition;
        private GameObject suppressorObject;
        private GameObject redDotObject;
        private GameObject scopeObject;
        private Renderer[] camoRenderers;
        private Material[][] originalMaterials;
        private Material[][] camoMaterials;
        private static readonly Texture2D[] CamoTextures = new Texture2D[WeaponMods.CamoCount + 1];
        private static Material attachmentMaterial;
        private static Material dotMaterial;
        private Vector3 magazineRestPosition;
        private Quaternion magazineRestRotation = Quaternion.identity;
        private Vector3 boltRestPosition;
        private Quaternion boltRestRotation = Quaternion.identity;

        public Transform GripRight => gripRight;
        public Transform GripLeft => gripLeft;
        public Transform Muzzle => muzzle;
        public Transform Sight => sight;
        public Transform Magazine => magazine;
        public Transform Bolt => bolt;
        public Transform MagWell => magWell;

        /// <summary>Plek van het magazijn in rust, in de ruimte van dit wapen.</summary>
        public Vector3 MagazineRest => magazine != null ? transform.InverseTransformPoint(magazine.parent.TransformPoint(magazineRestPosition)) : Vector3.zero;

        /// <summary>Plek van de grendel in rust, in de ruimte van dit wapen.</summary>
        public Vector3 BoltRest => bolt != null ? transform.InverseTransformPoint(bolt.parent.TransformPoint(boltRestPosition)) : Vector3.zero;

        private void Awake()
        {
            if (magazine != null)
            {
                magazineRestPosition = magazine.localPosition;
                magazineRestRotation = magazine.localRotation;
            }

            if (bolt != null)
            {
                boltRestPosition = bolt.localPosition;
                boltRestRotation = bolt.localRotation;
            }

            if (muzzleFlash != null)
            {
                muzzleFlash.SetActive(false);
            }

            if (muzzle != null)
            {
                muzzleRestPosition = muzzle.localPosition;
            }

            if (sight != null)
            {
                sightRestPosition = sight.localPosition;
            }
        }

        public bool Suppressed => WeaponMods.HasSuppressor(appliedMods);

        private void Update()
        {
            if (muzzleFlash != null && muzzleFlash.activeSelf && Time.time >= flashUntil)
            {
                muzzleFlash.SetActive(false);
            }
        }

        public void Flash()
        {
            if (muzzleFlash == null || Suppressed)
            {
                return;
            }

            // Elke flits anders: gedraaid, iets groter/kleiner en langer/korter.
            muzzleFlash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float size = Random.Range(0.8f, 1.2f);
            muzzleFlash.transform.localScale = new Vector3(size, size, Random.Range(0.75f, 1.3f));
            muzzleFlash.SetActive(false);
            muzzleFlash.SetActive(true);
            flashUntil = Time.time + 0.035f;
        }

        /// <summary>Zet het magazijn op een plek t.o.v. de rust (wapen-ruimte: X rechts, Y omhoog, Z vooruit).</summary>
        public void PoseMagazine(Vector3 offset, Quaternion rotation)
        {
            if (magazine == null)
            {
                return;
            }

            Vector3 world = transform.TransformPoint(MagazineRest + offset);
            magazine.localPosition = magazine.parent.InverseTransformPoint(world);
            magazine.localRotation = Quaternion.Inverse(magazine.parent.rotation) * transform.rotation * rotation * Quaternion.Inverse(transform.rotation) * magazine.parent.rotation * magazineRestRotation;
        }

        /// <summary>Zet de grendel op een plek t.o.v. de rust (wapen-ruimte).</summary>
        public void PoseBolt(Vector3 offset, Quaternion rotation)
        {
            if (bolt == null)
            {
                return;
            }

            Vector3 world = transform.TransformPoint(BoltRest + offset);
            bolt.localPosition = bolt.parent.InverseTransformPoint(world);
            bolt.localRotation = Quaternion.Inverse(bolt.parent.rotation) * transform.rotation * rotation * Quaternion.Inverse(transform.rotation) * bolt.parent.rotation * boltRestRotation;
        }

        public void ResetMovingParts()
        {
            if (magazine != null)
            {
                magazine.localPosition = magazineRestPosition;
                magazine.localRotation = magazineRestRotation;
            }

            if (bolt != null)
            {
                bolt.localPosition = boltRestPosition;
                bolt.localRotation = boltRestRotation;
            }
        }

        /// <summary>
        /// Zet demper, red dot en camo op dit model (WeaponMods-bits). Doet niets als het al zo is.
        /// De demper verlengt de loop (vuurmond schuift naar voren, geen flits), de red dot tilt het vizier iets op.
        /// </summary>
        public void ApplyMods(ushort mods)
        {
            if (modsInitialized && mods == appliedMods)
            {
                return;
            }

            if (!modsInitialized)
            {
                modsInitialized = true;
                if (muzzle != null)
                {
                    muzzleRestPosition = muzzle.localPosition;
                }

                if (sight != null)
                {
                    sightRestPosition = sight.localPosition;
                }
            }

            appliedMods = mods;
            ApplySuppressor(WeaponMods.HasSuppressor(mods));
            ApplyRedDot(WeaponMods.HasRedDot(mods));
            ApplyCamo(WeaponMods.Camo(mods));
        }

        private void ApplySuppressor(bool on)
        {
            if (muzzle == null)
            {
                return;
            }

            const float length = 0.17f;
            muzzle.localPosition = muzzleRestPosition;
            if (!on)
            {
                SetActive(suppressorObject, false);
                return;
            }

            if (suppressorObject == null)
            {
                suppressorObject = MountInstance(AttachmentKind.Demper, "Demper");
            }

            // Model: achterkant op de vuurmond, loopt langs de loop naar voren.
            Vector3 forward = transform.forward;
            suppressorObject.SetActive(true);
            suppressorObject.transform.position = muzzle.position - forward * 0.01f;
            suppressorObject.transform.rotation = transform.rotation;
            SetWorldScale(suppressorObject.transform, Vector3.one);
            muzzle.position += forward * (length - 0.01f);
        }

        private void ApplyRedDot(bool on)
        {
            if (sight == null)
            {
                return;
            }

            sight.localPosition = sightRestPosition;
            ApplyOptic(ref scopeObject, AttachmentKind.Scope, "Scope", WeaponMods.HasScope(appliedMods), ScopeAxisHeight, ScopeRaise, 0.03f);
            ApplyOptic(ref redDotObject, AttachmentKind.RedDot, "RedDot", on, RedDotAxisHeight, RedDotRaise, 0.04f);
            if (on && redDotObject != null)
            {
                // Rood stipje voor in de buis, precies op de zichtlijn.
                Transform dot = redDotObject.transform.Find("Stip");
                if (dot == null)
                {
                    GameObject stip = Part(PrimitiveType.Sphere, "Stip", DotMaterial());
                    stip.transform.SetParent(redDotObject.transform, false);
                    dot = stip.transform;
                }

                dot.localPosition = new Vector3(0f, RedDotAxisHeight, 0.018f);
                dot.localRotation = Quaternion.identity;
                SetWorldScale(dot, Vector3.one * 0.0022f);
            }

            if (on)
            {
                sight.position += transform.up * RedDotRaise;
            }
            else if (WeaponMods.HasScope(appliedMods))
            {
                sight.position += transform.up * ScopeRaise;
            }
        }

        private const float RedDotAxisHeight = 0.048f;
        private const float RedDotRaise = 0.03f;
        private const float ScopeAxisHeight = 0.042f;
        private const float ScopeRaise = 0.034f;

        /// <summary>Red dot of scope op het wapen: zichtlijn van het model op de (opgetilde) vizierlijn.</summary>
        private void ApplyOptic(ref GameObject optic, AttachmentKind kind, string objectName, bool on, float axisHeight, float raise, float forwardOffset)
        {
            if (!on)
            {
                SetActive(optic, false);
                return;
            }

            if (optic == null)
            {
                optic = MountInstance(kind, objectName);
            }

            optic.SetActive(true);
            Vector3 up = transform.up;
            optic.transform.rotation = transform.rotation;
            optic.transform.position = sight.position + up * (raise - axisHeight) + transform.forward * forwardOffset;
            SetWorldScale(optic.transform, Vector3.one);
        }

        /// <summary>Het model op echte grootte uit de item-database (ItemDefinition.MountModel).</summary>
        private GameObject MountInstance(AttachmentKind kind, string objectName)
        {
            ItemDefinition item = ItemDatabase.FindAttachment(kind, 0);
            GameObject instance;
            if (item != null && item.MountModel != null)
            {
                instance = Instantiate(item.MountModel, transform, false);
            }
            else
            {
                // Geen model gevonden: klein blokje als noodoplossing.
                instance = new GameObject(objectName);
                instance.transform.SetParent(transform, false);
                GameObject block = Part(PrimitiveType.Cube, "Blok", AttachmentMaterial());
                block.transform.SetParent(instance.transform, false);
                block.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                block.transform.localScale = Vector3.one * 0.03f;
            }

            instance.name = objectName;
            Renderer reference = GetComponentInChildren<Renderer>();
            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = gameObject.layer;
            }

            foreach (Renderer partRenderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                partRenderer.shadowCastingMode = reference != null ? reference.shadowCastingMode : ShadowCastingMode.On;
            }

            return instance;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }

        private void Place(Transform piece, Vector3 position, Vector3 worldSize)
        {
            if (piece == null)
            {
                return;
            }

            piece.position = position;
            piece.rotation = transform.rotation;
            SetWorldScale(piece, worldSize);
        }

        private void ApplyCamo(int camo)
        {
            if (camoRenderers == null)
            {
                if (camo == 0)
                {
                    return;
                }

                System.Collections.Generic.List<Renderer> list = new System.Collections.Generic.List<Renderer>();
                foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
                {
                    if ((muzzleFlash != null && candidate.transform.IsChildOf(muzzleFlash.transform))
                        || (suppressorObject != null && candidate.transform.IsChildOf(suppressorObject.transform))
                        || (redDotObject != null && candidate.transform.IsChildOf(redDotObject.transform))
                        || (scopeObject != null && candidate.transform.IsChildOf(scopeObject.transform))
                        || candidate is ParticleSystemRenderer || candidate is LineRenderer || candidate is TrailRenderer)
                    {
                        continue;
                    }

                    list.Add(candidate);
                }

                camoRenderers = list.ToArray();
                originalMaterials = new Material[camoRenderers.Length][];
                camoMaterials = new Material[camoRenderers.Length][];
                for (int i = 0; i < camoRenderers.Length; i++)
                {
                    originalMaterials[i] = camoRenderers[i].sharedMaterials;
                }
            }

            for (int i = 0; i < camoRenderers.Length; i++)
            {
                Renderer target = camoRenderers[i];
                if (target == null)
                {
                    continue;
                }

                if (camo == 0)
                {
                    target.sharedMaterials = originalMaterials[i];
                    continue;
                }

                if (camoMaterials[i] == null)
                {
                    camoMaterials[i] = new Material[originalMaterials[i].Length];
                    for (int m = 0; m < originalMaterials[i].Length; m++)
                    {
                        camoMaterials[i][m] = originalMaterials[i][m] != null ? new Material(originalMaterials[i][m]) { name = originalMaterials[i][m].name + " (camo)" } : null;
                    }
                }

                foreach (Material material in camoMaterials[i])
                {
                    if (material == null)
                    {
                        continue;
                    }

                    // Patroon over de hele textuur (detail-map, x2) plus een lichte kleurtint.
                    if (material.HasProperty("_DetailAlbedoMap"))
                    {
                        material.SetTexture("_DetailAlbedoMap", CamoTexture(camo));
                        material.SetTextureScale("_DetailAlbedoMap", new Vector2(3f, 3f));
                        material.EnableKeyword("_DETAIL_MULX2");
                        if (material.HasProperty("_DetailAlbedoMapScale"))
                        {
                            material.SetFloat("_DetailAlbedoMapScale", 1f);
                        }
                    }

                    if (material.HasProperty("_BaseColor"))
                    {
                        material.SetColor("_BaseColor", CamoTint(camo));
                    }
                }

                target.sharedMaterials = camoMaterials[i];
            }
        }

        private static Color CamoTint(int camo)
        {
            switch (camo)
            {
                case 1: return new Color(0.82f, 0.9f, 0.72f);
                case 2: return new Color(1.05f, 0.92f, 0.72f);
                case 3: return new Color(1.25f, 1.25f, 1.28f);
                case 4: return new Color(0.42f, 0.42f, 0.44f);
                default: return Color.white;
            }
        }

        /// <summary>Camo-patroon (vlekken), rond 0.5 grijs zodat het met _DETAIL_MULX2 de originele textuur kleurt.</summary>
        private static Texture2D CamoTexture(int camo)
        {
            camo = Mathf.Clamp(camo, 0, WeaponMods.CamoCount);
            if (CamoTextures[camo] != null)
            {
                return CamoTextures[camo];
            }

            Color[] palette;
            switch (camo)
            {
                case 1: palette = new[] { new Color(0.35f, 0.42f, 0.25f), new Color(0.48f, 0.45f, 0.3f), new Color(0.22f, 0.24f, 0.18f), new Color(0.55f, 0.55f, 0.4f) }; break;
                case 2: palette = new[] { new Color(0.62f, 0.55f, 0.42f), new Color(0.52f, 0.44f, 0.32f), new Color(0.7f, 0.64f, 0.5f), new Color(0.45f, 0.38f, 0.3f) }; break;
                case 3: palette = new[] { new Color(0.72f, 0.72f, 0.74f), new Color(0.55f, 0.56f, 0.6f), new Color(0.82f, 0.82f, 0.84f), new Color(0.4f, 0.42f, 0.46f) }; break;
                default: palette = new[] { new Color(0.5f, 0.5f, 0.5f), new Color(0.42f, 0.42f, 0.42f), new Color(0.55f, 0.55f, 0.55f), new Color(0.38f, 0.38f, 0.4f) }; break;
            }

            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Camo_" + camo, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            Color[] pixels = new Color[size * size];
            float seed = camo * 17.3f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Twee lagen herhalende ruis -> grote vlekken met kleinere randjes.
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float a = TileNoise(u, v, 4, seed);
                    float b = TileNoise(u, v, 9, seed + 31f);
                    float value = a * 0.75f + b * 0.25f;
                    int index = value < 0.38f ? 2 : value < 0.5f ? 0 : value < 0.62f ? 1 : 3;
                    pixels[y * size + x] = palette[index];
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true);
            CamoTextures[camo] = texture;
            return texture;
        }

        private static float TileNoise(float u, float v, int cells, float seed)
        {
            // Naadloze value-noise: rooster dat rondloopt, zodat de textuur zonder naden herhaalt.
            float x = u * cells;
            float y = v * cells;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float c00 = Hash((x0) % cells, (y0) % cells, seed);
            float c10 = Hash((x0 + 1) % cells, (y0) % cells, seed);
            float c01 = Hash((x0) % cells, (y0 + 1) % cells, seed);
            float c11 = Hash((x0 + 1) % cells, (y0 + 1) % cells, seed);
            return Mathf.Lerp(Mathf.Lerp(c00, c10, fx), Mathf.Lerp(c01, c11, fx), fy);
        }

        private static float Hash(int x, int y, float seed)
        {
            float n = Mathf.Sin(x * 127.1f + y * 311.7f + seed * 74.7f) * 43758.5453f;
            return n - Mathf.Floor(n);
        }

        private GameObject Part(PrimitiveType type, string partName, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = partName;
            Collider partCollider = part.GetComponent<Collider>();
            if (partCollider != null)
            {
                Destroy(partCollider);
            }

            part.transform.SetParent(transform, false);
            part.layer = gameObject.layer;
            Renderer partRenderer = part.GetComponent<Renderer>();
            partRenderer.sharedMaterial = material;
            Renderer reference = GetComponentInChildren<Renderer>();
            partRenderer.shadowCastingMode = reference != null ? reference.shadowCastingMode : ShadowCastingMode.On;
            return part;
        }

        private static void SetWorldScale(Transform target, Vector3 worldScale)
        {
            Vector3 parent = target.parent != null ? target.parent.lossyScale : Vector3.one;
            target.localScale = new Vector3(
                worldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parent.x)),
                worldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parent.y)),
                worldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parent.z)));
        }

        private Material AttachmentMaterial()
        {
            if (attachmentMaterial == null)
            {
                Renderer reference = GetComponentInChildren<Renderer>();
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                attachmentMaterial = shader != null ? new Material(shader) : reference != null ? new Material(reference.sharedMaterial) : null;
                if (attachmentMaterial != null)
                {
                    attachmentMaterial.name = "Onderdeel_Metaal";
                    if (attachmentMaterial.HasProperty("_BaseMap"))
                    {
                        attachmentMaterial.SetTexture("_BaseMap", null);
                    }

                    attachmentMaterial.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.1f));
                    if (attachmentMaterial.HasProperty("_Metallic"))
                    {
                        attachmentMaterial.SetFloat("_Metallic", 0.7f);
                        attachmentMaterial.SetFloat("_Smoothness", 0.35f);
                    }
                }
            }

            return attachmentMaterial;
        }

        private static Material DotMaterial()
        {
            if (dotMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                {
                    shader = Shader.Find("Universal Render Pipeline/Lit");
                }

                dotMaterial = new Material(shader) { name = "RedDot_Stip" };
                dotMaterial.SetColor("_BaseColor", new Color(1f, 0.08f, 0.05f));
            }

            return dotMaterial;
        }

        public void SetLayer(int layer)
        {
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }
        }

        public void SetShadowMode(ShadowCastingMode mode)
        {
            foreach (Renderer weaponRenderer in GetComponentsInChildren<Renderer>(true))
            {
                if (muzzleFlash != null && weaponRenderer.transform.IsChildOf(muzzleFlash.transform))
                {
                    continue;
                }

                weaponRenderer.shadowCastingMode = mode;
            }
        }
    }
}
