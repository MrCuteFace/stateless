using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Stateless.EditorTools
{
    /// <summary>B1: standalone Windows (Mono) build of Wing_A only.</summary>
    public static class BuildScript
    {
        public const string OutputPath = @"D:\Unity\Builds\Stateless\Stateless.exe";

        [MenuItem("Stateless/Build/Windows 64 (Mono)")]
        public static void BuildWin64Menu() { BuildWin64(); }

        public static string BuildWin64()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Wing_A.unity" },
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            sw.Stop();
            var s = report.summary;
            string msg = "[BuildScript] " + s.result + " size " + (s.totalSize / (1024f * 1024f)).ToString("F1") + " MB, build time "
                + s.totalTime.TotalSeconds.ToString("F1") + " s (wall " + sw.Elapsed.TotalSeconds.ToString("F1") + " s), errors "
                + s.totalErrors + ", warnings " + s.totalWarnings;
            Debug.Log(msg);
            return msg;
        }
    }
}
