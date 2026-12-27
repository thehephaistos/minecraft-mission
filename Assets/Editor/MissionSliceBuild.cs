using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Player builds of the resumable MissionSlice, written to Builds/ in the project root (ignored
/// by git). The scene list is the one in the build settings: ResumeMenu first, then MissionSlice.
///
/// Command line (add -batchmode -quit -projectPath . -logFile build.log):
///   -executeMethod MissionSliceBuild.BuildWindows   Builds/Windows/MissionSlice.exe  (needs Windows Build Support)
///   -executeMethod MissionSliceBuild.BuildMac       Builds/macOS/MissionSlice.app
/// In batch mode a failed build exits with code 1.
/// </summary>
public static class MissionSliceBuild
{
    public const string WindowsPath = "Builds/Windows/MissionSlice.exe";
    public const string MacPath = "Builds/macOS/MissionSlice.app";

    [MenuItem("MissionSlice/Build Windows x64")]
    public static void BuildWindows()
    {
        Build(BuildTarget.StandaloneWindows64, WindowsPath);
    }

    [MenuItem("MissionSlice/Build macOS")]
    public static void BuildMac()
    {
        Build(BuildTarget.StandaloneOSX, MacPath);
    }

    private static void Build(BuildTarget target, string path)
    {
        try
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            {
                throw new InvalidOperationException("Build support for " + target
                    + " is not installed in this editor. Install the module from the Unity Hub.");
            }

            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length < 2 || !scenes[0].EndsWith("/ResumeMenu.unity") || !scenes.Any(s => s.EndsWith("/MissionSlice.unity")))
            {
                throw new InvalidOperationException("Build settings must list ResumeMenu first and MissionSlice; "
                    + "run MissionSliceSceneBuilder.BuildScenes. Found: " + string.Join(", ", scenes));
            }

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(target + " build " + report.summary.result + " with "
                    + report.summary.totalErrors + " errors.");
            }

            Debug.Log("[MissionSliceBuild] " + target + " build succeeded: " + path + " ("
                + report.summary.totalSize + " bytes).");
        }
        catch (Exception e)
        {
            Debug.LogError("[MissionSliceBuild] " + e.Message);
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }

            throw;
        }
    }
}
