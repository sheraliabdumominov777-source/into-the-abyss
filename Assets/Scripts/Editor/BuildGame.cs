using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Windows build: Build/Windows/IntoTheAbyss.exe (main menu first, then the game scene).
/// Menu: Into The Abyss / Build Windows. Batch: Unity.exe -batchmode -projectPath . -executeMethod BuildGame.Windows -quit
/// </summary>
public static class BuildGame
{
    public const string Output = "Build/Windows/IntoTheAbyss.exe";

    [MenuItem("Into The Abyss/Build Windows")]
    public static void Windows()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Output,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        });
        var s = report.summary;
        Debug.Log($"[BuildGame] {s.result}: {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalSize / (1024 * 1024)} MB, {s.totalTime.TotalSeconds:0}s -> {Output}  scenes: {string.Join(", ", scenes)}");
        if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
    }
}
