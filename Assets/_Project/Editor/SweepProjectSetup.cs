using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sweep.SceneManagement;
using Sweep.UI.Credits;
using Sweep.UI.Gameplay;
using Sweep.UI.Loading;
using Sweep.UI.MainMenu;
using Sweep.UI.Startup;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sweep.EditorTools
{
    /// <summary>
    /// One-click setup for the Phase 1 foundation: import settings, PanelSettings, scenes and Build Settings.
    /// Safe to run again: existing scenes are kept unless you choose Rebuild.
    /// </summary>
    public static class SweepProjectSetup
    {
        const string Root = "Assets/_Project";
        const string ScenesDir = Root + "/Scenes";
        const string LayoutsDir = Root + "/UI/Layouts";
        const string PanelSettingsPath = Root + "/Resources/Sweep/SweepPanelSettings.asset";
        const string ThemePath = Root + "/Resources/Sweep/SweepTheme.tss";
        const string CreditsPath = Root + "/ScriptableObjects/CreditsData.asset";

        [MenuItem("Sweep/Setup Phase 1 (create missing)", priority = 0)]
        public static void SetupMissing() => Run(rebuildScenes: false);

        [MenuItem("Sweep/Rebuild Phase 1 Scenes", priority = 1)]
        public static void Rebuild()
        {
            if (!EditorUtility.DisplayDialog("Rebuild Phase 1 scenes",
                    "This overwrites Startup, MainMenu, Loading and GameplayPlaceholder scenes. Continue?", "Rebuild", "Cancel"))
                return;
            Run(rebuildScenes: true);
        }

        static void Run(bool rebuildScenes)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            ConfigureTextures();
            var panel = EnsurePanelSettings();
            var credits = EnsureCredits();

            var scenes = new List<string>
            {
                EnsureScene(SceneNames.Startup, "Startup", "Startup.uxml", panel, typeof(StartupController), null, rebuildScenes),
                EnsureScene(SceneNames.MainMenu, "MainMenu", "MainMenu.uxml", panel, typeof(MainMenuController), credits, rebuildScenes),
                EnsureScene(SceneNames.Loading, "Loading", "Loading.uxml", panel, typeof(LoadingScreenController), null, rebuildScenes),
                EnsureScene(SceneNames.GameplayPlaceholder, "Gameplay", "GameplayPlaceholder.uxml", panel, typeof(GameplayPlaceholderController), null, rebuildScenes),
            };
            UpdateBuildSettings(scenes);
            UpdatePlayerSettings();

            EditorSceneManager.OpenScene(scenes[0]);
            AssetDatabase.SaveAssets();
            Debug.Log("[Sweep] Phase 1 setup done. Press Play: the game starts in the Startup scene.");
        }

        static void ConfigureTextures()
        {
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Art" });
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;
                bool changed = importer.textureType != TextureImporterType.Default || importer.mipmapEnabled || !importer.alphaIsTransparency || importer.npotScale != TextureImporterNPOTScale.None;
                if (!changed) continue;
                importer.textureType = TextureImporterType.Default;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 4096;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
        }

        static PanelSettings EnsurePanelSettings()
        {
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelSettingsPath);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            // Expand: the layout area is never smaller than 1920x1080, so nothing overlaps on 16:10 or 21:9.
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            panel.scale = 1f;
            panel.sortingOrder = 0;
            panel.clearColor = false;
            EditorUtility.SetDirty(panel);
            return panel;
        }

        static CreditsData EnsureCredits()
        {
            var data = AssetDatabase.LoadAssetAtPath<CreditsData>(CreditsPath);
            if (data != null) return data;
            data = ScriptableObject.CreateInstance<CreditsData>();
            data.Roles = CreditsData.Defaults();
            AssetDatabase.CreateAsset(data, CreditsPath);
            return data;
        }

        static string EnsureScene(string sceneName, string folder, string layout, PanelSettings panel, System.Type controller, CreditsData credits, bool rebuild)
        {
            var dir = $"{ScenesDir}/{folder}";
            Directory.CreateDirectory(dir);
            var path = $"{dir}/{sceneName}.unity";
            if (File.Exists(path) && !rebuild) return path;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.045f, 0.05f, 1f);
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            camGo.AddComponent<AudioListener>();

            var uiGo = new GameObject("UI");
            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>($"{LayoutsDir}/{layout}");
            if (doc.visualTreeAsset == null) Debug.LogError($"[Sweep] Layout {layout} not found in {LayoutsDir}.");
            var comp = uiGo.AddComponent(controller);
            if (credits != null)
            {
                var so = new SerializedObject(comp);
                var prop = so.FindProperty("credits");
                if (prop != null) { prop.objectReferenceValue = credits; so.ApplyModifiedPropertiesWithoutUndo(); }
            }

            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        static void UpdateBuildSettings(List<string> ours)
        {
            var others = EditorBuildSettings.scenes.Where(s => !ours.Contains(s.path));
            EditorBuildSettings.scenes = ours.Select(p => new EditorBuildSettingsScene(p, true)).Concat(others).ToArray();
        }

        static void UpdatePlayerSettings()
        {
            if (PlayerSettings.companyName == "DefaultCompany") PlayerSettings.companyName = Sweep.Core.GameInfo.Studio;
            if (PlayerSettings.productName != Sweep.Core.GameInfo.GameName) PlayerSettings.productName = Sweep.Core.GameInfo.GameName;
            if (PlayerSettings.bundleVersion == "0.1" || PlayerSettings.bundleVersion == "1.0") PlayerSettings.bundleVersion = "0.1.0";
        }
    }

    /// <summary>Press Play in any scene and the game still starts in Startup (per developer, stored in EditorPrefs).</summary>
    [InitializeOnLoad]
    public static class SweepPlayModeStart
    {
        const string PrefKey = "Sweep.PlayFromStartup";
        const string MenuPath = "Sweep/Play From Startup Scene";
        const string StartupScene = "Assets/_Project/Scenes/Startup/Startup.unity";

        static SweepPlayModeStart() => EditorApplication.delayCall += Apply;

        [MenuItem(MenuPath, priority = 20)]
        static void Toggle()
        {
            EditorPrefs.SetBool(PrefKey, !EditorPrefs.GetBool(PrefKey, true));
            Apply();
        }

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, EditorPrefs.GetBool(PrefKey, true));
            return true;
        }

        static void Apply()
        {
            bool on = EditorPrefs.GetBool(PrefKey, true);
            EditorSceneManager.playModeStartScene = on ? AssetDatabase.LoadAssetAtPath<SceneAsset>(StartupScene) : null;
        }
    }
}
