using System.Collections.Generic;
using Sweep.Items;
using Sweep.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.UI.PlayTest
{
    public sealed class CharacterPreview
    {
        private const int Layer = 31;
        private static readonly Vector3 Origin = new Vector3(0f, -3000f, 0f);

        private GameObject root;
        private Transform pivot;
        private Camera camera;
        private RenderTexture texture;
        private GameObject source;
        private float yaw = -20f;
        private Animator cloneAnimator;
        private readonly List<GameObject> wearVisuals = new List<GameObject>();
        private string wearKey = "";

        public RenderTexture Texture => texture;

        public bool Ensure(Transform bodyRoot, int width, int height)
        {
            if (bodyRoot == null)
            {
                return false;
            }

            Animator animator = bodyRoot.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                return false;
            }

            if (root != null && source == animator.gameObject && texture != null)
            {
                return true;
            }

            Dispose();
            RemoveStalePreviews();
            source = animator.gameObject;
            root = new GameObject("CharacterPreview");
            root.SetActive(false);
            // Niet DontSave: anders blijft de kloon na stoppen/herstarten bestaan en zie je twee lichamen over elkaar.
            root.hideFlags = HideFlags.HideInHierarchy;
            root.transform.position = Origin;
            pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root.transform, false);

            GameObject clone = Object.Instantiate(source, pivot, false);
            clone.transform.localPosition = source.transform.localPosition;
            clone.transform.localRotation = source.transform.localRotation;
            clone.transform.localScale = source.transform.localScale;
            foreach (MonoBehaviour behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour is OutfitSwitch)
                {
                    continue;
                }

                Object.DestroyImmediate(behaviour);
            }

            foreach (MeshRenderer meshRenderer in clone.GetComponentsInChildren<MeshRenderer>(true))
            {
                meshRenderer.gameObject.SetActive(false);
            }

            foreach (Renderer renderer in clone.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    skinned.updateWhenOffscreen = true;
                }
            }

            foreach (Transform child in clone.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = Layer;
            }

            cloneAnimator = clone.GetComponent<Animator>();
            wearKey = "";
            if (cloneAnimator != null)
            {
                cloneAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                cloneAnimator.applyRootMotion = false;
            }

            root.SetActive(true);
            Bounds bounds = new Bounds(pivot.position + Vector3.up * 0.9f, Vector3.one * 0.1f);
            bool first = true;
            foreach (Renderer renderer in clone.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (first)
                {
                    bounds = renderer.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            float height01 = Mathf.Clamp(bounds.size.y, 1.2f, 2.2f);
            float centerY = Mathf.Clamp(bounds.center.y - Origin.y, 0.6f, 1.2f);

            texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "CharacterPreview" };
            GameObject cameraObject = new GameObject("PreviewCamera");
            cameraObject.transform.SetParent(root.transform, false);
            camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.cullingMask = 1 << Layer;
            camera.fieldOfView = 24f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.allowHDR = false;
            camera.targetTexture = texture;
            camera.enabled = false;
            float distance = height01 * 0.6f / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.08f;
            cameraObject.transform.localPosition = new Vector3(0f, centerY, distance);
            cameraObject.transform.localRotation = Quaternion.LookRotation(Vector3.back, Vector3.up);

            AddLight("Key", Quaternion.Euler(25f, 200f, 0f), 1.3f, new Color(1f, 0.96f, 0.9f));
            AddLight("Fill", Quaternion.Euler(10f, 120f, 0f), 0.45f, new Color(0.75f, 0.82f, 1f));
            AddLight("Rim", Quaternion.Euler(15f, 20f, 0f), 0.8f, new Color(1f, 0.62f, 0.35f));
            if (cloneAnimator != null && cloneAnimator.isHuman)
            {
                // Idle life: breathing comes from the idle clip, the eyes wander and now and then meet the viewer.
                CharacterLookAt lookAt = clone.AddComponent<CharacterLookAt>();
                lookAt.Target = cameraObject.transform;
                lookAt.TargetChance = 0.6f;
            }

            Apply();
            return true;
        }

        /// <summary>Oude preview-klonen (van een vorige sessie of een vorige HUD) opruimen: die renderen op dezelfde plek mee.</summary>
        private static void RemoveStalePreviews()
        {
            foreach (GameObject candidate in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (candidate != null && candidate.name == "CharacterPreview" && candidate.transform.parent == null)
                {
                    Object.Destroy(candidate);
                }
            }
        }

        private void AddLight(string name, Quaternion rotation, float intensity, Color color)
        {
            GameObject lightObject = new GameObject(name);
            lightObject.transform.SetParent(root.transform, false);
            lightObject.transform.rotation = rotation;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = color;
            light.cullingMask = 1 << Layer;
            light.shadows = LightShadows.None;
        }

        public void SetWear(PlayerInventory inventory)
        {
            if (cloneAnimator == null || inventory == null)
            {
                return;
            }

            string key = "";
            for (int i = 0; i < PlayerInventory.WearSize; i++)
            {
                key += inventory.GetSlot(PlayerInventory.WearStart + i).Id + ",";
            }

            if (key == wearKey)
            {
                return;
            }

            wearKey = key;
            WearVisuals.Clear(wearVisuals);
            OutfitSwitch outfit = cloneAnimator.GetComponent<OutfitSwitch>();
            if (outfit != null)
            {
                bool uniform = false;
                for (int i = 0; i < PlayerInventory.WearSize; i++)
                {
                    ItemDefinition item = inventory.GetSlot(PlayerInventory.WearStart + i).Definition;
                    uniform |= item != null && item.FullOutfit;
                }

                outfit.Set(uniform);
            }

            for (int i = 0; i < PlayerInventory.WearSize; i++)
            {
                GameObject visual = WearVisuals.Attach(cloneAnimator, inventory.GetSlot(PlayerInventory.WearStart + i).Definition, ShadowCastingMode.Off);
                if (visual != null)
                {
                    wearVisuals.Add(visual);
                }
            }
        }

        public void SetActive(bool active)
        {
            if (camera != null)
            {
                camera.enabled = active;
            }
        }

        public void Rotate(float delta)
        {
            yaw += delta;
            Apply();
        }

        private void Apply()
        {
            if (pivot != null)
            {
                pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        public void Dispose()
        {
            if (root != null)
            {
                Object.Destroy(root);
            }

            if (texture != null)
            {
                texture.Release();
                Object.Destroy(texture);
            }

            wearVisuals.Clear();
            cloneAnimator = null;
            root = null;
            pivot = null;
            camera = null;
            texture = null;
            source = null;
        }
    }
}
