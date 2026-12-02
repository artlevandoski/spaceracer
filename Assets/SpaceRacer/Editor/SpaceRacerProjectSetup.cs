using System.IO;
using System.Linq;
using Board.Core;
using Board.Input;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SpaceRacer.Editor
{
    /// <summary>
    /// One-shot project configuration for Space Racer on Board:
    /// Board SDK settings (app id, piece model), Android player settings Board requires,
    /// and the game scene. Run from the menu: Space Racer > Set Up Project.
    /// </summary>
    public static class SpaceRacerProjectSetup
    {
        const string kScenePath = "Assets/SpaceRacer/Scenes/SpaceRacer.unity";
        const string kBoardSettingsFolder = "Assets/SpaceRacer/Settings";
        const string kInputSettingsPath = kBoardSettingsFolder + "/BoardInputSettings.asset";
        const string kModelFilename = "arcade.tflite";

        // From the web build's harness-config.json.
        const string kBoardAppId = "a5fd016e-ab68-492d-8a43-1b923ed824c7";
        const string kPackageId = "com.d24.spaceracer";
        const string kVersionName = "0.0.13";
        const int kVersionCode = 13;

        [MenuItem("Space Racer/Set Up Project")]
        public static void SetUp()
        {
            ConfigureBoard();
            ConfigurePlayer();
            ConfigureShaders();
            CreateScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Space Racer] Project set up. Open " + kScenePath + " and press Play.");
        }

        /// <summary>Entry point for -batchmode -executeMethod.</summary>
        public static void BatchSetUp()
        {
            SetUp();
            EditorApplication.Exit(0);
        }

        [MenuItem("Space Racer/Build Windows Preview")]
        public static void BuildWindowsPreview()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { kScenePath },
                locationPathName = "Builds/Windows/Space Racer.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            Debug.Log($"[Space Racer] Windows build: {report.summary.result} ({report.summary.totalErrors} errors)");
        }

        /// <summary>Entry point for -batchmode -executeMethod.</summary>
        public static void BatchBuildWindowsPreview()
        {
            BuildWindowsPreview();
            EditorApplication.Exit(0);
        }

        [MenuItem("Space Racer/Build Board APK")]
        public static void BuildBoardApk()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { kScenePath },
                locationPathName = "Builds/Board/SpaceRacer.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None,
            });
            Debug.Log($"[Space Racer] Board APK build: {report.summary.result} ({report.summary.totalErrors} errors)");
        }

        /// <summary>Entry point for -batchmode -executeMethod: re-applies settings, builds the APK, exits non-zero on failure.</summary>
        public static void BatchBuildBoardApk()
        {
            SetUp();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { kScenePath },
                locationPathName = "Builds/Board/SpaceRacer.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None,
            });
            Debug.Log($"[Space Racer] Board APK build: {report.summary.result} ({report.summary.totalErrors} errors, {report.summary.totalSize} bytes)");
            EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        const string kUnsignedApkPath = "Builds/Board/SpaceRacer-unsigned.apk";
        const string kGradleExportPath = "Builds/BoardGradle";

        /// <summary>
        /// Board's store wants an unsigned release APK (it signs it with a key it keeps per game).
        /// Unity always signs APKs it builds, so this exports the Gradle project, removes the release
        /// signing config, runs Gradle with Unity's bundled JDK/Gradle and copies out the unsigned APK.
        /// </summary>
        [MenuItem("Space Racer/Build Board APK (Unsigned, for store upload)")]
        public static bool BuildBoardUnsignedApk()
        {
            if (Directory.Exists(kGradleExportPath)) Directory.Delete(kGradleExportPath, true);
            bool wasExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            UnityEditor.Build.Reporting.BuildReport report;
            try
            {
                EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { kScenePath },
                    locationPathName = kGradleExportPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None,
                });
            }
            finally
            {
                EditorUserBuildSettings.exportAsGoogleAndroidProject = wasExport;
            }
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.LogError($"[Space Racer] Gradle project export failed: {report.summary.result}");
                return false;
            }

            // Release builds are signed with the debug key by Unity's template; drop that line.
            var gradleFile = Path.Combine(kGradleExportPath, "launcher", "build.gradle");
            var text = File.ReadAllText(gradleFile);
            var releaseStart = text.IndexOf("release {", System.StringComparison.Ordinal);
            var releaseEnd = releaseStart < 0 ? -1 : text.IndexOf('}', releaseStart);
            if (releaseStart < 0 || releaseEnd < 0)
            {
                Debug.LogError("[Space Racer] Could not find the release build type in " + gradleFile);
                return false;
            }
            var block = text.Substring(releaseStart, releaseEnd - releaseStart);
            var unsignedBlock = System.Text.RegularExpressions.Regex.Replace(block, @"\n\s*signingConfig\s+[^\n]*", "");
            File.WriteAllText(gradleFile, text.Substring(0, releaseStart) + unsignedBlock + text.Substring(releaseEnd));

            // Run Gradle the same way Unity does.
            var jdk = UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath;
            var gradleHome = UnityEditor.Android.AndroidExternalToolsSettings.gradlePath;
            var launcherJar = Directory.GetFiles(Path.Combine(gradleHome, "lib"), "gradle-launcher-*.jar").FirstOrDefault();
            if (launcherJar == null)
            {
                Debug.LogError("[Space Racer] Could not find Gradle in " + gradleHome);
                return false;
            }
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Path.Combine(jdk, "bin", Application.platform == RuntimePlatform.WindowsEditor ? "java.exe" : "java"),
                Arguments = $"-classpath \"{launcherJar}\" org.gradle.launcher.GradleMain \"-Dorg.gradle.jvmargs=-Xmx4096m\" --no-daemon assembleRelease",
                WorkingDirectory = Path.GetFullPath(kGradleExportPath),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.EnvironmentVariables["JAVA_HOME"] = jdk;
            using (var proc = System.Diagnostics.Process.Start(psi))
            {
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                if (proc.ExitCode != 0)
                {
                    Debug.LogError($"[Space Racer] Gradle failed ({proc.ExitCode}):\n{stdout.Result}\n{stderr}");
                    return false;
                }
            }

            var output = Directory.GetFiles(Path.Combine(kGradleExportPath, "launcher", "build", "outputs", "apk", "release"), "*.apk")
                .FirstOrDefault();
            if (output == null)
            {
                Debug.LogError("[Space Racer] Gradle finished but no release APK was found.");
                return false;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(kUnsignedApkPath)!);
            File.Copy(output, kUnsignedApkPath, true);
            Debug.Log($"[Space Racer] Unsigned Board APK: {kUnsignedApkPath} ({new FileInfo(kUnsignedApkPath).Length} bytes, from {Path.GetFileName(output)})");
            return true;
        }

        /// <summary>Entry point for -batchmode -executeMethod.</summary>
        public static void BatchBuildBoardUnsignedApk()
        {
            SetUp();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            EditorApplication.Exit(BuildBoardUnsignedApk() ? 0 : 1);
        }

        [MenuItem("Space Racer/Open Game Scene")]
        public static void OpenScene()
        {
            if (File.Exists(kScenePath)) EditorSceneManager.OpenScene(kScenePath);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void ConfigureBoard()
        {
            var general = BoardGeneralSettings.instance;
            if (general != null)
            {
                general.applicationId = kBoardAppId;
                EditorUtility.SetDirty(general);
            }

            EnsureFolder(kBoardSettingsFolder);
            var input = AssetDatabase.LoadAssetAtPath<BoardInputSettings>(kInputSettingsPath);
            if (input == null)
            {
                input = ScriptableObject.CreateInstance<BoardInputSettings>();
                AssetDatabase.CreateAsset(input, kInputSettingsPath);
            }
            input.pieceSetModelFilename = kModelFilename;
            EditorUtility.SetDirty(input);
            BoardInput.settings = input;
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "d24";
            PlayerSettings.productName = "Space Racer";
            PlayerSettings.bundleVersion = kVersionName;
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, kPackageId);
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, kPackageId);
            PlayerSettings.Android.bundleVersionCode = kVersionCode;

            // What Board's setup wizard applies.
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel33;
            // Board requires target 33, but Unity 6000.6 compiles against the target and only bundles SDK
            // platforms 34/36 (33 needs a separate licensed download). So Unity builds with 34 and
            // BoardTargetSdkPatch rewrites just targetSdk to 33 in the generated Gradle project.
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            SetActiveInputHandler(1); // Input System package (new) only

            // Desktop preview window.
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
        }

        static void SetActiveInputHandler(int value)
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            if (asset == null) return;
            var so = new SerializedObject(asset);
            var prop = so.FindProperty("activeInputHandler");
            if (prop == null || prop.intValue == value) return;
            prop.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Runtime TMP font assets need the SDF shaders in the build.</summary>
        static void ConfigureShaders()
        {
            var graphics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            if (graphics == null) return;
            var so = new SerializedObject(graphics);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null) return;

            foreach (var name in new[] { "TextMeshPro/Distance Field", "TextMeshPro/Mobile/Distance Field" })
            {
                var shader = Shader.Find(name);
                if (shader == null) continue;
                bool present = false;
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) present = true;
                if (present) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void CreateScene()
        {
            EnsureFolder(Path.GetDirectoryName(kScenePath)!.Replace('\\', '/'));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x10, 0x10, 0x18, 0xFF);
            cam.cullingMask = 0;
            camGo.AddComponent<AudioListener>();

            new GameObject("Space Racer").AddComponent<SpaceRacerApp>();

            EditorSceneManager.SaveScene(scene, kScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(kScenePath, true) };
        }
    }

    /// <summary>Imports the game's artwork uncompressed in size (no power-of-two rescale) for UI use.</summary>
    public class SpaceRacerTextureImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/SpaceRacer/Resources/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/SpaceRacer/Resources/")) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            s.loadType = assetPath.Contains("Race_Loop") ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.8f;
            ai.defaultSampleSettings = s;
        }
    }
}
