using System;
using System.IO;
using DevTools;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Writes the build date into Assets/Resources/BuildInfo.json while a player builds, so the build can
/// show when it was made (see DevTools.BuildInfo). The file is removed after the build and git ignores
/// it, so building leaves no changes behind.
/// </summary>
public sealed class BuildStamper : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    private const string StampPath = "Assets/Resources/" + BuildInfo.ResourceName + ".json";

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        BuildInfo.Stamp stamp = new BuildInfo.Stamp { built = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
        Directory.CreateDirectory(Path.GetDirectoryName(StampPath));
        File.WriteAllText(StampPath, JsonUtility.ToJson(stamp, true));
        AssetDatabase.ImportAsset(StampPath, ImportAssetOptions.ForceSynchronousImport);
        Debug.Log($"Build stamp: v{PlayerSettings.bundleVersion}, built {stamp.built}");
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        AssetDatabase.DeleteAsset(StampPath);
    }
}
