using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CrazyElevator.Trailer.EditorTools
{
    // Batch-mode entry point: builds the macOS capture player for the trailer
    // (TrailerEdit/build.sh). Player settings are changed only for this build
    // and restored afterwards, so the project's own settings stay as they were.
    public static class TrailerBuild
    {
        public static void BuildMac()
        {
            var target = NamedBuildTarget.Standalone;
            string productName = PlayerSettings.productName;
            string identifier = PlayerSettings.GetApplicationIdentifier(target);
            ScriptingImplementation backend = PlayerSettings.GetScriptingBackend(target);
            bool runInBackground = PlayerSettings.runInBackground;
            bool retina = PlayerSettings.macRetinaSupport;
            FullScreenMode screenMode = PlayerSettings.fullScreenMode;
            int width = PlayerSettings.defaultScreenWidth, height = PlayerSettings.defaultScreenHeight;
            bool resizable = PlayerSettings.resizableWindow;
            bool visibleInBackground = PlayerSettings.visibleInBackground;
            BuildResult result = BuildResult.Unknown;
            try
            {
                // A separate product name keeps the capture player's PlayerPrefs apart from the game's.
                PlayerSettings.productName = "CrazyElevatorTrailer";
                PlayerSettings.SetApplicationIdentifier(target, "com.crazyelevator.trailercapture");
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                PlayerSettings.runInBackground = true;
                PlayerSettings.macRetinaSupport = true;  // a 960x540 window is 1920x1080 pixels on Retina
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.defaultScreenWidth = 960;
                PlayerSettings.defaultScreenHeight = 540;
                PlayerSettings.resizableWindow = true;
                PlayerSettings.visibleInBackground = true;
                string output = Path.GetFullPath("Builds/Trailer/CrazyElevatorTrailer.app");
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { "Assets/Scenes/Main.unity" },
                    locationPathName = output,
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None
                });
                result = report.summary.result;
                Debug.Log("[TrailerBuild] " + result + " in " + report.summary.totalTime + " -> " + output);
            }
            finally
            {
                PlayerSettings.productName = productName;
                PlayerSettings.SetApplicationIdentifier(target, identifier);
                PlayerSettings.SetScriptingBackend(target, backend);
                PlayerSettings.runInBackground = runInBackground;
                PlayerSettings.macRetinaSupport = retina;
                PlayerSettings.fullScreenMode = screenMode;
                PlayerSettings.defaultScreenWidth = width;
                PlayerSettings.defaultScreenHeight = height;
                PlayerSettings.resizableWindow = resizable;
                PlayerSettings.visibleInBackground = visibleInBackground;
                AssetDatabase.SaveAssets();
            }
            if (result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
