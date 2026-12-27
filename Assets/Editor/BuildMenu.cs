using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Build > Development Build and Build > Release Build build the scenes checked in Build Settings for
/// the current platform in one click, into Builds/{Product Name} {Version}/ from Player Settings, for
/// example Builds/GridRoguelike 1.0/GridRoguelike.exe. Development builds go into a folder ending in
/// "Dev" and have the console, the version text and DO NOT DISTRIBUTE; release builds have none of them.
/// Building the same version again replaces that build. Burst's DoNotShip folder is deleted after each
/// build, so the build folder is ready to zip and send.
/// Build > Development Build And Run (Ctrl+Alt+B) makes the same development build, then starts it.
/// </summary>
public static class BuildMenu
{
    private const string BuildsFolder = "Builds";

    // %&b is Ctrl+Alt+B (Cmd+Option+B on macOS). It can be rebound in Edit > Shortcuts.
    private const string BuildAndRunItem = "Build/Development Build And Run %&b";

    [MenuItem("Build/Development Build", priority = 1)]
    private static void BuildDevelopment()
    {
        Build(development: true);
    }

    [MenuItem(BuildAndRunItem, priority = 2)]
    private static void BuildAndRunDevelopment()
    {
        Build(development: true, run: true);
    }

    [MenuItem("Build/Release Build", priority = 3)]
    private static void BuildRelease()
    {
        Build(development: false);
    }

    [MenuItem("Build/Development Build", true)]
    [MenuItem(BuildAndRunItem, true)]
    [MenuItem("Build/Release Build", true)]
    private static bool CanBuild()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;
    }

    private static void Build(bool development, bool run = false)
    {
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        if (scenes.Length == 0)
        {
            EditorUtility.DisplayDialog("Build", "No scenes are checked in Build Settings.", "OK");
            return;
        }

        // A build uses the scenes as saved, so offer to save open changes first. Cancel stops the build.
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
        string product = CleanFileName(PlayerSettings.productName);
        string version = CleanFileName(PlayerSettings.bundleVersion);
        string folderName = string.IsNullOrEmpty(version) ? product : $"{product} {version}";
        if (development)
            folderName += " Dev";

        string projectFolder = Path.GetDirectoryName(Application.dataPath);
        string location = Path.Combine(projectFolder, BuildsFolder, folderName, product + Extension(target));

        BuildOptions options = development ? BuildOptions.Development : BuildOptions.None;
        if (run)
            options |= BuildOptions.AutoRunPlayer;

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = location,
            target = target,
            targetGroup = BuildPipeline.GetBuildTargetGroup(target),
            options = options
        });

        BuildSummary summary = report.summary;
        switch (summary.result)
        {
            case BuildResult.Succeeded:
                RemoveBurstDebugInformation(Path.GetDirectoryName(location));
                Debug.Log($"Built {folderName} in {summary.totalTime:mm\\:ss}: {location}");
                // When the game is starting, a file window would only cover it.
                if (!run)
                    EditorUtility.RevealInFinder(location);
                break;
            case BuildResult.Cancelled:
                Debug.Log($"Build of {folderName} cancelled.");
                break;
            default:
                Debug.LogError($"Build of {folderName} failed with {summary.totalErrors} errors. The errors above say why.");
                break;
        }
    }

    // Burst writes debug information for the code it compiled next to the player, in a folder named
    // {Product}_BurstDebugInformation_DoNotShip. The game never loads it; it's only for reading crashes
    // inside Burst code. The compiled code itself is in the player's data folder and stays.
    private static void RemoveBurstDebugInformation(string buildFolder)
    {
        if (!Directory.Exists(buildFolder))
            return;

        foreach (string folder in Directory.GetDirectories(buildFolder, "*_BurstDebugInformation_DoNotShip"))
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException exception)
            {
                Debug.LogWarning($"Couldn't delete {folder}: {exception.Message}");
            }
            catch (System.UnauthorizedAccessException exception)
            {
                Debug.LogWarning($"Couldn't delete {folder}: {exception.Message}");
            }
        }
    }

    // The file the platform's player is built as. Platforms without one build into a folder.
    private static string Extension(BuildTarget target)
    {
        return target switch
        {
            BuildTarget.StandaloneWindows or BuildTarget.StandaloneWindows64 => ".exe",
            BuildTarget.StandaloneOSX => ".app",
            BuildTarget.StandaloneLinux64 => ".x86_64",
            BuildTarget.Android => ".apk",
            _ => ""
        };
    }

    private static string CleanFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return new string((name ?? "").Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
    }
}
