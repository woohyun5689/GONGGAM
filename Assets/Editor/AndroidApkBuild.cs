using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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

        string version = PlayerSettings.bundleVersion;
        if (!Regex.IsMatch(version, @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$"))
        {
            throw new BuildFailedException("Set Player Settings > Version to a three-part version such as 0.0.1.");
        }

        string fileName = $"Gonggam-{version}.apk";
        string outputPath = Environment.GetEnvironmentVariable("GONGGAM_APK_OUTPUT");
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            outputPath = Path.Combine(Application.dataPath, "../Builds/Android", fileName);
        }
        outputPath = Path.GetFullPath(outputPath);
        if (!string.Equals(Path.GetFileName(outputPath), fileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new BuildFailedException($"The APK filename must be {fileName}. Update GONGGAM_APK_OUTPUT to match the configured version.");
        }
        if (File.Exists(outputPath))
        {
            throw new BuildFailedException($"APK already exists: {outputPath}. For a new version, increase Version and Android Bundle Version Code in Player Settings.");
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
        PlayerSettings.productName = $"Gonggam {version}";
        // Generate sensorLandscape for the launch activity, including the splash screen.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.Android.autoRotationBehavior = AndroidAutoRotationBehavior.Sensor;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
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
        long apkBytes = File.Exists(outputPath) ? new FileInfo(outputPath).Length : 0;
        string details = $"Result: {summary.result}\nVersion: {version}\nAndroidVersionCode: {PlayerSettings.Android.bundleVersionCode}\nAppName: {PlayerSettings.productName}\nOutput: {summary.outputPath}\nApkBytes: {apkBytes}\nDuration: {summary.totalTime}\nErrors: {summary.totalErrors}\nWarnings: {summary.totalWarnings}\n";
        File.WriteAllText(Path.ChangeExtension(outputPath, ".build.txt"), details);
        if (summary.result != BuildResult.Succeeded)
        {
            throw new BuildFailedException(details);
        }

        Debug.Log("ANDROID_APK_BUILD_SUCCEEDED\n" + details);
    }
}
