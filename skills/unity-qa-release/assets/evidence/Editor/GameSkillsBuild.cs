using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GameSkills.Evidence.Editor
{
    /// <summary>
    /// Builds a player from the command line and records what happened in
    /// <c>artifacts/build-report.json</c>, so a report that claims a build can
    /// be checked. Run through `unity_project.py build`, which passes:
    ///   -gameSkillsBuildTarget  StandaloneOSX | StandaloneWindows64 | StandaloneLinux64 | Android | iOS | WebGL
    ///   -gameSkillsBuildOutput  output path (file or folder, as the target expects)
    ///   -gameSkillsDevelopment  build a development player
    /// </summary>
    public static class GameSkillsBuild
    {
        public const string ReportPath = "artifacts/build-report.json";

        public static void BuildFromCommandLine()
        {
            int exitCode = 1;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                string targetName = Argument(args, "-gameSkillsBuildTarget");
                string output = Argument(args, "-gameSkillsBuildOutput");
                bool development = args.Contains("-gameSkillsDevelopment");
                if (string.IsNullOrEmpty(output)) throw new ArgumentException("-gameSkillsBuildOutput is required");

                BuildTarget target = string.IsNullOrEmpty(targetName)
                    ? EditorUserBuildSettings.activeBuildTarget
                    : (BuildTarget)Enum.Parse(typeof(BuildTarget), targetName, true);
                exitCode = Build(target, output, development) ? 0 : 1;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                WriteFailure(exception.Message);
            }
            EditorApplication.Exit(exitCode);
        }

        public static bool Build(BuildTarget target, string output, bool development)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("Build Settings lists no enabled scene");

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                targetGroup = BuildPipeline.GetBuildTargetGroup(target),
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            var json = new JsonWriter();
            json.BeginObject()
                .Field("result", summary.result.ToString())
                .Field("succeeded", summary.result == BuildResult.Succeeded)
                .Field("target", target.ToString())
                .Field("development", development)
                .Field("outputPath", CaptureJob.ReportedPath(summary.outputPath))
                .Field("totalSizeBytes", (long)summary.totalSize)
                .Field("totalSeconds", Math.Round(summary.totalTime.TotalSeconds, 1))
                .Field("errors", (long)summary.totalErrors)
                .Field("warnings", (long)summary.totalWarnings)
                .Field("unityVersion", Application.unityVersion)
                .Field("finishedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            json.Name("scenes").BeginArray();
            foreach (string scene in scenes) json.Value(scene);
            json.EndArray();
            json.EndObject();
            Write(json.ToString());
            return summary.result == BuildResult.Succeeded;
        }

        static void WriteFailure(string message)
        {
            var json = new JsonWriter();
            json.BeginObject()
                .Field("result", "Failed")
                .Field("succeeded", false)
                .Field("error", message)
                .Field("finishedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture))
                .EndObject();
            Write(json.ToString());
        }

        static void Write(string json)
        {
            string path = CaptureJob.ResolvePath(ReportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json + "\n");
        }

        static string Argument(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
