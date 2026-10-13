using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class AndroidApkBuild
{
    [MenuItem("Gonggam/Build Android Test APK")]
    public static void Build()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            throw new BuildFailedException("Switch the active platform to Android first, or launch Unity with -buildTarget Android.");
        }

        string outputPath = Environment.GetEnvironmentVariable("GONGGAM_APK_OUTPUT");
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Android/Gonggam-test.apk"));
        }

        var scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .ToArray();
        if (scenes.Length == 0)
        {
            throw new BuildFailedException("No enabled scenes are configured for the APK.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.gonggam.rhythm");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
        PlayerSettings.Android.useCustomKeystore = false;
        PlayerSettings.Android.buildApkPerCpuArchitecture = false;
        PlayerSettings.Android.splitApplicationBinary = false;
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.Android,
            options = BuildOptions.Development | BuildOptions.CompressWithLz4
        });

        var summary = report.summary;
        string details = $"Result: {summary.result}\nOutput: {summary.outputPath}\nBytes: {summary.totalSize}\nDuration: {summary.totalTime}\nErrors: {summary.totalErrors}\nWarnings: {summary.totalWarnings}\n";
        File.WriteAllText(Path.ChangeExtension(outputPath, ".build.txt"), details);
        if (summary.result != BuildResult.Succeeded)
        {
            throw new BuildFailedException(details);
        }

        Debug.Log("ANDROID_APK_BUILD_SUCCEEDED\n" + details);
    }
}
