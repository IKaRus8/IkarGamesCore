using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Core.ScreenManager;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.PackageManager;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Zenject;
using Object = UnityEngine.Object;

namespace IkarGames.Samples.Navigation.Editor
{
    /// <summary>Создаёт отдельную сцену и ресурсы импортированного примера.</summary>
    public static class NavigationDemoSetup
    {
        private const string ParentFolder = "Assets/IkarGamesCoreSamples";
        private const string Folder = ParentFolder + "/Navigation";
        private const string GroupName = "IkarGames Core Navigation Sample";
        private const string ThemePath = Folder + "/NavigationTheme.tss";
        private const string PanelPath = Folder + "/NavigationScreenPanel.asset";
        private const string LauncherPanelPath = Folder + "/NavigationLauncherPanel.asset";
        private const string WindowPath = Folder + "/NavigationWindow.prefab";
        private const string PopupPath = Folder + "/NavigationPopup.prefab";

        /// <summary>Путь созданной сцены.</summary>
        public const string ScenePath = Folder + "/NavigationDemo.unity";

        /// <summary>Создаёт сцену при первом запуске и открывает существующую при повторном.</summary>
        [MenuItem("Tools/IkarGames Core/Navigation/Setup and Open Demo Scene")]
        public static void SetupAndOpenDemoScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Exit Play Mode before setting up the navigation sample.");
            }

            var loaded = SceneManager.GetSceneByPath(ScenePath);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                RequireDemoScene(loaded);
                SceneManager.SetActiveScene(loaded);
                return;
            }

            if (HasUnsavedScenes())
            {
                if (Application.isBatchMode)
                {
                    throw new InvalidOperationException("Save the open scenes before running navigation setup in batch mode.");
                }

                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() || HasUnsavedScenes())
                {
                    return;
                }
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
            {
                var preview = EditorSceneManager.OpenPreviewScene(ScenePath);
                try
                {
                    RequireDemoScene(preview);
                }
                finally
                {
                    EditorSceneManager.ClosePreviewScene(preview);
                }
            }
            else
            {
                RequireFreePath(Folder);
                CreateDemo();
                return;
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static bool HasUnsavedScenes() =>
            Enumerable.Range(0, SceneManager.sceneCount).Any(index => SceneManager.GetSceneAt(index).isDirty);

        private static void CreateDemo()
        {
            if (!AssetDatabase.IsValidFolder(ParentFolder))
            {
                RequireFreePath(ParentFolder);
            }

            RequireSavedAssets();
            if (!AddressableAssetSettingsDefaultObject.SettingsExists)
            {
                RequireFreePath(AddressableAssetSettingsDefaultObject.kDefaultConfigFolder);
            }

            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            if (!settings)
            {
                throw new InvalidOperationException("Addressables settings are unavailable.");
            }

            CheckAddressableCollisions(settings);
            EnsureFolder("Assets", "IkarGamesCoreSamples", ParentFolder);
            EnsureFolder(ParentFolder, "Navigation", Folder);

            Scene scene = default;
            var previous = SceneManager.GetActiveScene();
            var previousScenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            var replaceUntitled = previousScenes.Length == 1 && previous.IsValid() &&
                                  string.IsNullOrEmpty(previous.path) && !previous.isDirty;
            AddressableAssetGroup group = null;
            var complete = false;
            try
            {
                var mode = replaceUntitled ? NewSceneMode.Single : NewSceneMode.Additive;
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
                SceneManager.SetActiveScene(scene);

                File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(ThemePath, ImportAssetOptions.ForceSynchronousImport);
                var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
                if (!theme)
                {
                    throw new InvalidOperationException($"Could not import UI Toolkit theme at {ThemePath}.");
                }

                var panels = CreatePanel(PanelPath, theme, 0);
                var launcherPanel = CreatePanel(LauncherPanelPath, theme, -1);
                CreatePrefab(WindowPath, panels);
                CreatePrefab(PopupPath, panels);

                var context = new GameObject("SceneContext").AddComponent<SceneContext>();
                context.Installers = new[] { context.gameObject.AddComponent<NavigationDemoInstaller>() };
                var screens = new GameObject("Screens").AddComponent<ScreensContainer>();
                var serialized = new SerializedObject(screens);
                var panelProperty = serialized.FindProperty("_panelSettings");
                if (panelProperty == null || panelProperty.propertyType != SerializedPropertyType.ObjectReference)
                {
                    throw new InvalidOperationException("The ScreensContainer PanelSettings field is unavailable.");
                }

                panelProperty.objectReferenceValue = panels;
                if (!serialized.ApplyModifiedProperties() || panelProperty.objectReferenceValue != panels)
                {
                    throw new InvalidOperationException("Could not assign ScreensContainer PanelSettings.");
                }

                var camera = new GameObject("Demo Camera").AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.05f, 0.08f, 0.12f);
                var launcher = new GameObject("Navigation Demo");
                launcher.AddComponent<UIDocument>().panelSettings = launcherPanel;
                launcher.AddComponent<NavigationDemo>();

                group = settings.CreateGroup(GroupName, false, false, true, null,
                    typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
                RegisterPrefab(settings, group, WindowPath, NavigationDemo.WindowAddress);
                RegisterPrefab(settings, group, PopupPath, NavigationDemo.PopupAddress);
                AssetDatabase.SaveAssetIfDirty(group);
                AssetDatabase.SaveAssetIfDirty(settings);

                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                {
                    throw new InvalidOperationException($"Could not save {ScenePath}.");
                }

                complete = true;
            }
            finally
            {
                if (!complete)
                {
                    if (scene.IsValid() && scene.isLoaded)
                    {
                        if (replaceUntitled)
                        {
                            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                        }
                        else
                        {
                            SceneManager.SetActiveScene(previous);
                            EditorSceneManager.CloseScene(scene, removeScene: true);
                        }
                    }

                    if (group)
                    {
                        settings.RemoveGroup(group);
                        AssetDatabase.SaveAssetIfDirty(settings);
                    }

                    foreach (var path in new[] { ScenePath, WindowPath, PopupPath, PanelPath, LauncherPanelPath, ThemePath })
                    {
                        if (File.Exists(path))
                        {
                            AssetDatabase.DeleteAsset(path);
                        }
                    }

                    if (!Directory.EnumerateFileSystemEntries(Folder).Any())
                    {
                        AssetDatabase.DeleteAsset(Folder);
                    }
                }
            }

            if (!replaceUntitled)
            {
                foreach (var oldScene in previousScenes)
                {
                    if (oldScene.IsValid() && !oldScene.isDirty)
                    {
                        EditorSceneManager.CloseScene(oldScene, removeScene: true);
                    }
                }
            }
        }

        private static void RequireSavedAssets()
        {
            // При добавлении схем и начальной настройке Addressables вызывает SaveAssets.
            var path = Resources.FindObjectsOfTypeAll<Object>()
                .Where(asset => EditorUtility.IsPersistent(asset) && EditorUtility.IsDirty(asset))
                .Select(asset => AssetDatabase.GetAssetPath(asset))
                .FirstOrDefault(IsEditableProjectPath);
            if (path != null)
            {
                throw new InvalidOperationException($"Save the modified asset before setting up the navigation sample: {path}");
            }
        }

        private static bool IsEditableProjectPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            return path.StartsWith("Assets/", StringComparison.Ordinal) ||
                   (path.StartsWith("Packages/", StringComparison.Ordinal) &&
                    UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path)?.source is PackageSource.Embedded or PackageSource.Local);
        }

        private static void CheckAddressableCollisions(AddressableAssetSettings settings)
        {
            var entries = new List<AddressableAssetEntry>();
            settings.GetAllAssets(entries, includeSubObjects: false);
            if (entries.Any(entry => IsSampleAddress(entry.address)) ||
                settings.GetLabels().Any(IsSampleAddress) ||
                settings.FindGroup(GroupName))
            {
                throw new InvalidOperationException("The navigation sample Addressables group, address or label is already in use.");
            }

            static bool IsSampleAddress(string key) =>
                key is NavigationDemo.WindowAddress or NavigationDemo.PopupAddress;

            RequireFreePath($"{settings.GroupFolder}/{GroupName}.asset");
            RequireFreePath($"{settings.GroupSchemaFolder}/{GroupName}_{nameof(BundledAssetGroupSchema)}.asset");
            RequireFreePath($"{settings.GroupSchemaFolder}/{GroupName}_{nameof(ContentUpdateGroupSchema)}.asset");
        }

        private static void RequireDemoScene(Scene scene)
        {
            if (!scene.GetRootGameObjects().Any(root => root.GetComponentInChildren<NavigationDemo>(true)))
            {
                throw new InvalidOperationException($"An unrelated scene is already present at {ScenePath}.");
            }
        }

        private static void RequireFreePath(string path)
        {
            if (File.Exists(path) || Directory.Exists(path) || AssetDatabase.LoadMainAssetAtPath(path))
            {
                throw new InvalidOperationException($"The navigation sample path is already in use: {path}");
            }
        }

        private static void EnsureFolder(string parent, string name, string path)
        {
            if (!AssetDatabase.IsValidFolder(path) &&
                AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent, name)) != path)
            {
                throw new InvalidOperationException($"Could not create {path}.");
            }
        }

        private static PanelSettings CreatePanel(string path, ThemeStyleSheet theme, float order)
        {
            var panels = ScriptableObject.CreateInstance<PanelSettings>();
            panels.themeStyleSheet = theme;
            panels.sortingOrder = order;
            AssetDatabase.CreateAsset(panels, path);
            return panels;
        }

        private static void CreatePrefab(string path, PanelSettings panels)
        {
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                root.AddComponent<UIDocument>().panelSettings = panels;
                root.AddComponent<NavigationDemoScreen>();
                if (!PrefabUtility.SaveAsPrefabAsset(root, path))
                {
                    throw new InvalidOperationException($"Could not save {path}.");
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void RegisterPrefab(AddressableAssetSettings settings, AddressableAssetGroup group,
            string path, string address)
        {
            var guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
            {
                throw new InvalidOperationException($"Addressables prefab was not imported: {path}");
            }

            settings.CreateOrMoveEntry(guid, group).address = address;
        }
    }
}
