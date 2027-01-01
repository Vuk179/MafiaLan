using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mafia.EditorTools
{
    /// <summary>
    /// One-click project configuration and command-line builds.
    /// Batchmode examples:
    ///   Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod Mafia.EditorTools.ProjectSetup.Configure
    ///   Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod Mafia.EditorTools.ProjectSetup.BuildWindows
    ///   Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod Mafia.EditorTools.ProjectSetup.BuildAndroid
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        public const string WindowsBuildPath = "Builds/Windows/MafiaLAN.exe";
        public const string AndroidBuildPath = "Builds/Android/MafiaLAN.apk";

        private const string CompanyName = "Vuk179";
        private const string ProductName = "Mafia LAN";
        private const string ApplicationId = "com.vuk179.mafia";

        [MenuItem("Mafia/Configure Project")]
        public static void Configure()
        {
            ApplyPlayerSettings();
            CreateMainScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Mafia] Project configured. Scene: " + ScenePath);
        }

        [MenuItem("Mafia/Build Windows Test Build")]
        public static void BuildWindows()
        {
            Configure();
            Directory.CreateDirectory(Path.GetDirectoryName(WindowsBuildPath) ?? "Builds/Windows");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = WindowsBuildPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception("Windows build failed: " + report.summary.result + " (" + report.summary.totalErrors + " errors)");
            }
            Debug.Log("[Mafia] Windows build OK: " + WindowsBuildPath + " (" + report.summary.totalSize + " bytes)");
        }

        [MenuItem("Mafia/Build Android APK")]
        public static void BuildAndroid()
        {
            Configure();
            EditorUserBuildSettings.buildAppBundle = false;
            Directory.CreateDirectory(Path.GetDirectoryName(AndroidBuildPath) ?? "Builds/Android");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = AndroidBuildPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception("Android build failed: " + report.summary.result + " (" + report.summary.totalErrors + " errors)");
            }
            Debug.Log("[Mafia] Android build OK: " + AndroidBuildPath + " (" + report.summary.totalSize + " bytes)");
        }

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = "1.4.0";
            PlayerSettings.Android.bundleVersionCode = 6;
            PlayerSettings.runInBackground = true;
            PlayerSettings.usePlayerLog = true;

            // Portrait phone layout, 1080x1920 reference.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.defaultScreenWidth = 1080;
            PlayerSettings.defaultScreenHeight = 1920;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.SplashScreen.show = false;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, ApplicationId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, ApplicationId);

            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.Android.forceSDCardPermission = false;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            // Make sure the manifest in Assets/Plugins/Android/AndroidManifest.xml is actually used,
            // so the Wi-Fi / multicast permissions for LAN discovery end up in the APK.
            EnableCustomMainManifest();
        }

        private static void EnableCustomMainManifest()
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0) return;
            var settings = new SerializedObject(assets[0]);
            SerializedProperty flag = settings.FindProperty("useCustomMainManifest");
            if (flag == null || flag.boolValue) return;
            flag.boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateMainScene()
        {
            string directory = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new Exception("Could not save scene to " + ScenePath);
            }
            AssetDatabase.Refresh();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
