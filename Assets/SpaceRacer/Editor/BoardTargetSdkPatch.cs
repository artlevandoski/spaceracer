using System.IO;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;

namespace SpaceRacer.Editor
{
    /// <summary>
    /// Adjusts the generated Gradle project to meet Board's store requirements:
    /// <list type="bullet">
    /// <item><b>targetSdkVersion 33 exactly.</b> Unity 6000.6 ties compileSdk to the target and only bundles
    /// SDK platforms 34/36 (platform 33 needs a separately licensed download), so Player Settings target 34
    /// and this rewrites only the target back to 33. compileSdk stays 34, which Android allows.</item>
    /// <item><b>No permissions.</b> Board games run offline with none, but Unity adds INTERNET to its
    /// library manifest. A <c>tools:node="remove"</c> entry strips it (and any copy from a plugin) when
    /// Gradle merges the manifests.</item>
    /// </list>
    /// </summary>
    public class BoardTargetSdkPatch : IPostGenerateGradleAndroidProject
    {
        public const int kBoardTargetSdk = 33;

        static readonly string[] kRemovedPermissions = { "android.permission.INTERNET" };

        public int callbackOrder => 1000;

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            var root = Path.GetDirectoryName(Path.GetFullPath(unityLibraryPath).TrimEnd('/', '\\'));
            Patch(Path.Combine(root, "launcher", "build.gradle"), @"(\btargetSdk(?:Version)?\s+)\d+", "${1}" + kBoardTargetSdk);
            Patch(Path.Combine(root, "unityLibrary", "build.gradle"), @"(\btargetSdk(?:Version)?\s+)\d+", "${1}" + kBoardTargetSdk);
            Patch(Path.Combine(root, "gradle.properties"), @"(unity\.targetSdkVersion=)\d+", "${1}" + kBoardTargetSdk);
            RemovePermissions(Path.Combine(root, "launcher", "src", "main", "AndroidManifest.xml"));
            RemovePermissions(Path.Combine(root, "unityLibrary", "src", "main", "AndroidManifest.xml"));
        }

        static void Patch(string file, string pattern, string replacement)
        {
            if (!File.Exists(file)) return;
            var text = File.ReadAllText(file);
            var patched = Regex.Replace(text, pattern, replacement);
            if (patched == text) return;
            File.WriteAllText(file, patched);
            Debug.Log($"[Space Racer] Patched {file}");
        }

        static void RemovePermissions(string manifest)
        {
            if (!File.Exists(manifest)) return;
            var text = File.ReadAllText(manifest);
            var original = text;

            if (!text.Contains("xmlns:tools="))
                text = Regex.Replace(text, @"<manifest\b", "<manifest xmlns:tools=\"http://schemas.android.com/tools\"", RegexOptions.None, System.TimeSpan.FromSeconds(1));

            foreach (var permission in kRemovedPermissions)
            {
                // Drop any existing request for it, then add a removal marker so merged library manifests lose it too.
                text = Regex.Replace(text, $@"\s*<uses-permission\b[^>]*android:name=""{Regex.Escape(permission)}""[^>]*/>", "");
                var marker = $"<uses-permission android:name=\"{permission}\" tools:node=\"remove\" />";
                text = Regex.Replace(text, @"(<manifest\b[^>]*>)", "$1\n  " + marker, RegexOptions.None, System.TimeSpan.FromSeconds(1));
            }

            if (text == original) return;
            File.WriteAllText(manifest, text);
            Debug.Log($"[Space Racer] Removed permissions in {manifest}");
        }
    }
}
