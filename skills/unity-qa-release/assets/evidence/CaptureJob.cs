using System;
using System.IO;
using UnityEngine;

namespace GameSkills.Evidence
{
    /// <summary>One screenshot to take: a viewport, an optional game state and where to write the results.</summary>
    [Serializable]
    public sealed class CaptureRequest
    {
        public string mode = "desktop";
        public bool hasState;
        public string state;
        public int width = 1280;
        public int height = 720;
        /// <summary>Report JSON path, relative to the project folder or absolute.</summary>
        public string report;
        /// <summary>Screenshot PNG path, relative to the project folder or absolute.</summary>
        public string screenshot;
    }

    /// <summary>
    /// A short unpaused run recorded as numbered frames plus one contact sheet:
    /// motion evidence for animation, feel and multi-phase effects.
    /// </summary>
    [Serializable]
    public sealed class SequenceRequest
    {
        public string mode = "desktop";
        public bool hasState;
        public string state;
        public int width = 1280;
        public int height = 720;
        /// <summary>How many frames to save.</summary>
        public int frames = 24;
        /// <summary>Save every Nth rendered frame.</summary>
        public int interval = 2;
        /// <summary>Simulated frames per second while recording; every frame advances exactly 1/frameRate.</summary>
        public int frameRate = 60;
        /// <summary>Output folder, relative to the project folder or absolute.</summary>
        public string directory;
    }

    /// <summary>
    /// The work order the project tool writes to <c>artifacts/.capture-job.json</c>.
    /// It is plain JsonUtility data so the same file drives a batch run and a
    /// run started from an open Editor's Test Runner.
    /// </summary>
    [Serializable]
    public sealed class CaptureJob
    {
        public const string DefaultJobPath = "artifacts/.capture-job.json";
        public const string DefaultResultPath = "artifacts/.capture-result.json";
        public const string JobPathVariable = "GAMESKILLS_CAPTURE_JOB";

        public string jobId;
        public string runId;
        public bool hasSeed;
        public int seed;
        /// <summary>Frames to wait after a state is applied and before the simulation is paused.</summary>
        public int settleFrames = 2;
        /// <summary>Frames to wait after the scene loads, before the first capture.</summary>
        public int warmupFrames = 5;
        /// <summary>Scene to load first. Empty loads the first scene in Build Settings; "-" keeps the current scene.</summary>
        public string scene;
        public CaptureRequest[] captures = Array.Empty<CaptureRequest>();
        public SequenceRequest[] sequences = Array.Empty<SequenceRequest>();

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        public static string ResolvePath(string path)
        {
            return Path.IsPathRooted(path) ? path : Path.Combine(ProjectRoot, path);
        }

        /// <summary>A path as reports record it: relative to the project when inside it, with forward slashes.</summary>
        public static string ReportedPath(string path)
        {
            string root = ProjectRoot.Replace('\\', '/').TrimEnd('/') + "/";
            string full = Path.GetFullPath(ResolvePath(path)).Replace('\\', '/');
            return full.StartsWith(root, StringComparison.Ordinal) ? full.Substring(root.Length) : full;
        }

        public static string JobPath
        {
            get
            {
                string overridden = Environment.GetEnvironmentVariable(JobPathVariable);
                return ResolvePath(string.IsNullOrEmpty(overridden) ? DefaultJobPath : overridden);
            }
        }

        /// <summary>Reads the pending job, or returns null when there is none.</summary>
        public static CaptureJob LoadPending()
        {
            string path = JobPath;
            if (!File.Exists(path)) return null;
            var job = JsonUtility.FromJson<CaptureJob>(File.ReadAllText(path));
            if (job == null || string.IsNullOrEmpty(job.jobId))
                throw new InvalidDataException("capture job has no jobId: " + path);
            job.captures ??= Array.Empty<CaptureRequest>();
            job.sequences ??= Array.Empty<SequenceRequest>();
            if (job.captures.Length == 0 && job.sequences.Length == 0)
                throw new InvalidDataException("capture job lists no captures or sequences: " + path);
            return job;
        }

        /// <summary>The job id of the last finished run, or null.</summary>
        public static string LastFinishedJobId()
        {
            string path = ResolvePath(DefaultResultPath);
            if (!File.Exists(path)) return null;
            try
            {
                return JsonUtility.FromJson<CaptureJob>(File.ReadAllText(path))?.jobId;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
