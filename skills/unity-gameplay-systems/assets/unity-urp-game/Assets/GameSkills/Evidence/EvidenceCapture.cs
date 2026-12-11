using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace GameSkills.Evidence
{
    /// <summary>What one capture produced. The same facts are in the report file.</summary>
    public sealed class CaptureOutcome
    {
        public string kind = "capture";
        public string mode;
        public string requestedState;
        public string appliedState;
        public bool ok;
        public string reason;
        public string error;
        /// <summary>The report file, as given in the request.</summary>
        public string report;
        public string reportPath;
        public string screenshotPath;
        public int errorCount;
        public bool hasMetrics;
        public PixelMetrics metrics;
        public RenderCounts counts;
        public List<string> overBudget = new List<string>();
        public int variance;
        public int colorBuckets;
        public int framesSaved;

        public bool Passed => ok && errorCount == 0;
    }

    /// <summary>
    /// Points the game's camera at a texture of the requested viewport size for a
    /// few frames, saves what it drew as a PNG and writes a report with pixel
    /// metrics, render counters and any errors logged meanwhile. The camera renders
    /// as part of the normal frame, exactly once, so the counters describe one
    /// frame of the game. It does not depend on a Game view, so it works in a
    /// batch-mode Editor.
    /// </summary>
    public static class EvidenceCapture
    {
        const int MaxErrors = 20;
        const int MaxErrorLength = 500;
        const int SheetCellWidth = 320;
        static readonly Regex k_Software = new Regex("swiftshader|llvmpipe|software|basic render", RegexOptions.IgnoreCase);

        /// <summary>Starting-point budgets per tier; a row over its limit is reported, not fatal.</summary>
        public static readonly Dictionary<string, (string metric, long limit)[]> RenderBudgets =
            new Dictionary<string, (string, long)[]>
            {
                ["desktop"] = new[] { ("drawCalls", 300L), ("setPassCalls", 100L), ("triangles", 750000L) },
                ["mobile"] = new[] { ("drawCalls", 150L), ("setPassCalls", 50L), ("triangles", 300000L) },
            };

        public static bool SoftwareRendered =>
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || k_Software.IsMatch(SystemInfo.graphicsDeviceName ?? string.Empty);

        /// <summary>One paused, stabilized screenshot with its report.</summary>
        public static IEnumerator Capture(CaptureJob job, CaptureRequest request, Action<CaptureOutcome> done)
        {
            var outcome = new CaptureOutcome
            {
                mode = request.mode,
                requestedState = request.hasState ? request.state : null,
                report = request.report,
                reportPath = CaptureJob.ResolvePath(request.report),
                screenshotPath = CaptureJob.ResolvePath(request.screenshot),
            };
            IGameTestHooks hooks = GameTestHooks.Current;
            GameDiagnostics diagnostics = null;
            var log = new ErrorLog();
            var session = new Session();
            var counters = new RenderCounters();
            try
            {
                outcome.error = Precheck();
                if (outcome.error == null && hooks != null)
                {
                    hooks.HideDebugUi(true);
                    hooks.SetReducedMotion(true);
                    if (job.hasSeed) hooks.Seed(job.seed);
                }
                if (outcome.error == null && request.hasState)
                    yield return ApplyState(hooks, request.state, outcome);
                if (outcome.error == null) outcome.error = session.Begin(request.width, request.height);

                if (outcome.error == null)
                {
                    for (int i = 0; i < Mathf.Max(1, job.settleFrames); i++) yield return null;
                    hooks?.SetPausedForScreenshot(true);
                    // The first frame finishes what was in flight; the second is drawn fully paused.
                    // Its picture is in the target and its counters are the last completed frame's.
                    yield return null;
                    yield return null;
                    outcome.counts = counters.Read();
                    diagnostics = hooks?.GetDiagnostics();

                    Color32[] pixels = session.ReadPixels();
                    SavePng(session.Readback, outcome.screenshotPath);
                    outcome.ok = PixelMetrics.IsNonBlank(pixels, request.width, request.height, out outcome.variance, out outcome.colorBuckets);
                    outcome.reason = outcome.ok ? "nonblank" : "low-variance";
                    outcome.metrics = PixelMetrics.Compute(pixels, request.width, request.height);
                    outcome.hasMetrics = true;
                }
                else
                {
                    outcome.reason = "capture-failed";
                }
            }
            finally
            {
                log.Dispose();
                counters.Dispose();
                session.Dispose();
                if (hooks != null)
                {
                    hooks.SetPausedForScreenshot(false);
                    hooks.SetReducedMotion(false);
                    hooks.HideDebugUi(false);
                }
            }

            outcome.errorCount = log.Total;
            WriteCaptureReport(job, request, outcome, diagnostics, log);
            done?.Invoke(outcome);
        }

        /// <summary>
        /// An unpaused run saved as numbered frames and one contact sheet. Time
        /// advances by a fixed step per frame, so the same seed gives the same frames.
        /// </summary>
        public static IEnumerator CaptureSequence(CaptureJob job, SequenceRequest request, Action<CaptureOutcome> done)
        {
            string directory = CaptureJob.ResolvePath(request.directory);
            var outcome = new CaptureOutcome
            {
                kind = "sequence",
                mode = request.mode,
                requestedState = request.hasState ? request.state : null,
                report = request.directory.TrimEnd('/', '\\') + "/sequence.json",
                reportPath = Path.Combine(directory, "sequence.json"),
                screenshotPath = Path.Combine(directory, "contact-sheet.png"),
            };
            int frames = Mathf.Clamp(request.frames, 1, 240);
            int interval = Mathf.Max(1, request.interval);
            IGameTestHooks hooks = GameTestHooks.Current;
            var log = new ErrorLog();
            var session = new Session();
            var samples = new List<(string file, float time, GameDiagnostics diagnostics)>();
            int previousCaptureRate = Time.captureFramerate;
            Texture2D sheet = null;
            RenderTexture cell = null;
            Texture2D cellReadback = null;
            try
            {
                outcome.error = Precheck();
                if (outcome.error == null && hooks != null)
                {
                    hooks.HideDebugUi(true);
                    if (job.hasSeed) hooks.Seed(job.seed);
                }
                if (outcome.error == null && request.hasState)
                    yield return ApplyState(hooks, request.state, outcome);
                if (outcome.error == null) outcome.error = session.Begin(request.width, request.height);

                if (outcome.error == null)
                {
                    Directory.CreateDirectory(directory);
                    int columns = Mathf.Min(6, Mathf.CeilToInt(Mathf.Sqrt(frames)));
                    int rows = Mathf.CeilToInt(frames / (float)columns);
                    int cellWidth = Mathf.Min(SheetCellWidth, request.width);
                    int cellHeight = Mathf.Max(1, Mathf.RoundToInt(cellWidth * (request.height / (float)request.width)));
                    sheet = new Texture2D(columns * cellWidth, rows * cellHeight, TextureFormat.RGB24, false, false);
                    sheet.SetPixels32(new Color32[sheet.width * sheet.height]);
                    cell = new RenderTexture(cellWidth, cellHeight, 0, session.Target.graphicsFormat);
                    cellReadback = new Texture2D(cellWidth, cellHeight, TextureFormat.RGB24, false, false);

                    Time.captureFramerate = Mathf.Max(1, request.frameRate);
                    float startTime = Time.time;
                    for (int i = 0; i < frames; i++)
                    {
                        for (int skip = 1; skip < interval; skip++) yield return null;
                        // Sampled after this frame's update and before its render: the state the picture shows.
                        GameDiagnostics diagnostics = hooks?.GetDiagnostics();
                        float time = Time.time - startTime;
                        yield return null;
                        session.ReadPixels();
                        string file = "frame-" + i.ToString("000", CultureInfo.InvariantCulture) + ".png";
                        SavePng(session.Readback, Path.Combine(directory, file));
                        samples.Add((file, time, diagnostics));

                        Graphics.Blit(session.Target, cell);
                        RenderTexture previous = RenderTexture.active;
                        RenderTexture.active = cell;
                        cellReadback.ReadPixels(new Rect(0, 0, cellWidth, cellHeight), 0, 0, false);
                        RenderTexture.active = previous;
                        // Row 0 is the top of the sheet; texture rows count from the bottom.
                        sheet.SetPixels32((i % columns) * cellWidth, (rows - 1 - i / columns) * cellHeight,
                            cellWidth, cellHeight, cellReadback.GetPixels32());
                    }
                    sheet.Apply(false);
                    SavePng(sheet, outcome.screenshotPath);
                    outcome.framesSaved = samples.Count;
                    outcome.ok = true;
                    outcome.reason = "recorded";
                }
                else
                {
                    outcome.reason = "capture-failed";
                }
            }
            finally
            {
                Time.captureFramerate = previousCaptureRate;
                log.Dispose();
                session.Dispose();
                if (sheet != null) UnityEngine.Object.Destroy(sheet);
                if (cellReadback != null) UnityEngine.Object.Destroy(cellReadback);
                if (cell != null)
                {
                    cell.Release();
                    UnityEngine.Object.Destroy(cell);
                }
                hooks?.HideDebugUi(false);
            }

            outcome.errorCount = log.Total;
            WriteSequenceReport(job, request, outcome, samples, log);
            done?.Invoke(outcome);
        }

        static string Precheck()
        {
            return SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                ? "no graphics device: run without -nographics"
                : null;
        }

        // Runs the game's SetState routine and records a failure instead of letting it escape.
        static IEnumerator ApplyState(IGameTestHooks hooks, string state, CaptureOutcome outcome)
        {
            if (hooks == null)
            {
                outcome.error = "the game registered no IGameTestHooks, so state '" + state + "' cannot be applied";
                yield break;
            }
            IEnumerator routine = null;
            try
            {
                routine = hooks.SetState(state);
            }
            catch (Exception exception)
            {
                outcome.error = "SetState('" + state + "') failed: " + exception.Message;
            }
            while (routine != null)
            {
                object step;
                try
                {
                    if (!routine.MoveNext()) break;
                    step = routine.Current;
                }
                catch (Exception exception)
                {
                    outcome.error = "SetState('" + state + "') failed: " + exception.Message;
                    break;
                }
                yield return step;
            }
            if (outcome.error == null) outcome.appliedState = state;
        }

        static void SavePng(Texture2D texture, string path)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllBytes(path, texture.EncodeToPNG());
        }

        /// <summary>Errors and exceptions logged while a capture runs.</summary>
        sealed class ErrorLog : IDisposable
        {
            public readonly List<string> Errors = new List<string>();
            public readonly List<string> Exceptions = new List<string>();
            public int ErrorCount;
            public int ExceptionCount;
            public int Total => ErrorCount + ExceptionCount;

            public ErrorLog()
            {
                Application.logMessageReceived += OnLog;
            }

            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Exception)
                {
                    ExceptionCount++;
                    Remember(Exceptions, condition);
                }
                else if (type == LogType.Error || type == LogType.Assert)
                {
                    ErrorCount++;
                    Remember(Errors, condition);
                }
            }

            static void Remember(List<string> messages, string message)
            {
                if (message == null) return;
                if (message.Length > MaxErrorLength) message = message.Substring(0, MaxErrorLength);
                if (messages.Count < MaxErrors && !messages.Contains(message)) messages.Add(message);
            }

            public void Dispose()
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        /// <summary>
        /// Points the player's camera at a texture of the capture size, so every
        /// frame is drawn into it, and puts everything back on Dispose.
        /// </summary>
        sealed class Session : IDisposable
        {
            public RenderTexture Target { get; private set; }
            public Texture2D Readback { get; private set; }

            Camera m_Camera;
            RenderTexture m_PreviousTarget;
            readonly List<Canvas> m_MovedCanvases = new List<Canvas>();

            /// <returns>An error message, or null when the session is ready.</returns>
            public string Begin(int width, int height)
            {
                m_Camera = FindCamera();
                if (m_Camera == null) return "no enabled camera to capture";

                GraphicsFormat format = QualitySettings.activeColorSpace == ColorSpace.Linear
                    ? GraphicsFormat.R8G8B8A8_SRGB
                    : GraphicsFormat.R8G8B8A8_UNorm;
                var descriptor = new RenderTextureDescriptor(width, height, format, GraphicsFormat.D32_SFloat_S8_UInt)
                {
                    msaaSamples = 1,
                };
                Target = new RenderTexture(descriptor) { name = "EvidenceCapture" };
                Target.Create();
                Readback = new Texture2D(width, height, TextureFormat.RGB24, false, false);

                // Point the camera at the capture texture before layout runs, so its
                // aspect and every canvas scaler see the requested viewport.
                m_PreviousTarget = m_Camera.targetTexture;
                m_Camera.targetTexture = Target;
                MoveOverlayCanvasesToCamera();
                Canvas.ForceUpdateCanvases();
                return null;
            }

            public Color32[] ReadPixels()
            {
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = Target;
                Readback.ReadPixels(new Rect(0, 0, Target.width, Target.height), 0, 0, false);
                Readback.Apply(false);
                RenderTexture.active = previous;
                return Readback.GetPixels32();
            }

            /// <summary>The camera a player would see: the main camera, else the enabled screen camera drawn last.</summary>
            static Camera FindCamera()
            {
                Camera main = Camera.main;
                if (main != null && main.isActiveAndEnabled && main.targetTexture == null) return main;
                Camera best = null;
                foreach (Camera candidate in Camera.allCameras)
                {
                    if (candidate.targetTexture != null) continue;
                    if (best == null || candidate.depth > best.depth) best = candidate;
                }
                return best;
            }

            // A Screen Space - Overlay canvas is composited onto the screen, not drawn by
            // a camera, so it would be missing from the texture. For the capture it is drawn
            // by the game's camera instead, just beyond the near plane.
            void MoveOverlayCanvasesToCamera()
            {
                // FindObjectsOfTypeAll also returns prefabs and inactive objects; keep live scene canvases.
                foreach (Canvas canvas in Resources.FindObjectsOfTypeAll<Canvas>())
                {
                    if (!canvas.gameObject.scene.IsValid()) continue;
                    if (!canvas.isRootCanvas || !canvas.isActiveAndEnabled) continue;
                    if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = m_Camera;
                    canvas.planeDistance = Mathf.Max(m_Camera.nearClipPlane * 2f, m_Camera.nearClipPlane + 0.05f);
                    m_MovedCanvases.Add(canvas);
                }
            }

            public void Dispose()
            {
                foreach (Canvas canvas in m_MovedCanvases)
                {
                    if (canvas == null) continue;
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = null;
                }
                m_MovedCanvases.Clear();
                if (m_Camera != null) m_Camera.targetTexture = m_PreviousTarget;
                if (Readback != null) UnityEngine.Object.Destroy(Readback);
                if (Target != null)
                {
                    Target.Release();
                    UnityEngine.Object.Destroy(Target);
                }
            }
        }

        // --- Reports --------------------------------------------------------------

        static void WriteHeader(JsonWriter json, CaptureJob job, CaptureOutcome outcome, int width, int height)
        {
            json.Field("runId", job.runId);
            json.Field("mode", outcome.mode);
            json.Field("state", outcome.appliedState);
            json.Field("requestedState", outcome.requestedState);
            json.Field("appliedState", outcome.appliedState);
            json.Field("capturedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            json.Name("viewport").BeginObject().Field("width", (long)width).Field("height", (long)height).EndObject();
            json.Name("unity").BeginObject()
                .Field("version", Application.unityVersion)
                .Field("platform", Application.platform.ToString())
                .Field("renderPipeline", GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.GetType().Name : "Built-in")
                .Field("colorSpace", QualitySettings.activeColorSpace.ToString())
                .Field("batchMode", Application.isBatchMode)
                .EndObject();
            json.Name("gpu").BeginObject()
                .Field("renderer", SystemInfo.graphicsDeviceName)
                .Field("vendor", SystemInfo.graphicsDeviceVendor)
                .Field("deviceType", SystemInfo.graphicsDeviceType.ToString())
                .Field("softwareRendered", SoftwareRendered)
                .EndObject();
        }

        static void WriteFooter(JsonWriter json, ErrorLog log)
        {
            WriteList(json, "consoleErrors", log.Errors);
            WriteList(json, "pageErrors", log.Exceptions);
            json.Field("consoleErrorCount", (long)log.ErrorCount);
            json.Field("pageErrorCount", (long)log.ExceptionCount);
        }

        static void Save(JsonWriter json, string path)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path, json + "\n");
        }

        static void WriteCaptureReport(CaptureJob job, CaptureRequest request, CaptureOutcome outcome, GameDiagnostics diagnostics, ErrorLog log)
        {
            var json = new JsonWriter();
            json.BeginObject();
            WriteHeader(json, job, outcome, request.width, request.height);

            json.Name("result").BeginObject();
            json.Field("ok", outcome.ok);
            json.Field("reason", outcome.reason);
            if (outcome.error != null) json.Field("error", outcome.error);
            if (outcome.hasMetrics)
            {
                PixelMetrics m = outcome.metrics;
                json.Field("variance", (long)outcome.variance);
                json.Field("colorBuckets", (long)outcome.colorBuckets);
                json.Name("metrics").BeginObject()
                    .Field("colorBuckets", (long)m.colorBuckets)
                    .Field("colorEntropyBits", m.colorEntropyBits)
                    .Field("edgeDensity", m.edgeDensity);
                json.Name("luminance").BeginObject()
                    .Field("mean", m.luminanceMean)
                    .Field("p5", m.luminanceP5)
                    .Field("p95", m.luminanceP95)
                    .Field("contrast", m.luminanceContrast)
                    .EndObject();
                json.Field("dominantColorShare", m.dominantColorShare)
                    .Field("nonBackgroundShare", m.nonBackgroundShare)
                    .EndObject();
                WriteBudget(json, outcome);
            }
            json.Name("diagnostics");
            WriteDiagnostics(json, diagnostics);
            json.EndObject();

            json.Field("screenshotPath", outcome.hasMetrics ? CaptureJob.ReportedPath(outcome.screenshotPath) : null);
            WriteFooter(json, log);
            json.EndObject();
            Save(json, outcome.reportPath);
        }

        static void WriteSequenceReport(CaptureJob job, SequenceRequest request, CaptureOutcome outcome,
            List<(string file, float time, GameDiagnostics diagnostics)> samples, ErrorLog log)
        {
            var json = new JsonWriter();
            json.BeginObject();
            json.Field("kind", "sequence");
            WriteHeader(json, job, outcome, request.width, request.height);
            json.Field("ok", outcome.ok);
            if (outcome.error != null) json.Field("error", outcome.error);
            json.Field("frameRate", (long)request.frameRate);
            json.Field("interval", (long)request.interval);
            json.Field("contactSheet", outcome.ok ? CaptureJob.ReportedPath(outcome.screenshotPath) : null);
            json.Name("frames").BeginArray();
            foreach ((string file, float time, GameDiagnostics diagnostics) in samples)
            {
                json.BeginObject().Field("file", file).Field("time", Math.Round(time, 4));
                json.Name("diagnostics");
                WriteDiagnostics(json, diagnostics);
                json.EndObject();
            }
            json.EndArray();
            WriteFooter(json, log);
            json.EndObject();
            Save(json, outcome.reportPath);
        }

        static void WriteBudget(JsonWriter json, CaptureOutcome outcome)
        {
            RenderCounts counts = outcome.counts;
            json.Name("renderCounters").BeginObject();
            WriteCount(json, "drawCalls", counts.drawCalls);
            WriteCount(json, "batches", counts.batches);
            WriteCount(json, "setPassCalls", counts.setPassCalls);
            WriteCount(json, "triangles", counts.triangles);
            WriteCount(json, "vertices", counts.vertices);
            json.EndObject();
            if (!RenderBudgets.TryGetValue(outcome.mode, out var budget)) return;
            bool within = true;
            json.Name("renderBudget").BeginObject();
            json.Field("tier", outcome.mode);
            json.Field("note", "starting-point budget; adjust per game and document overrides");
            json.Name("rows").BeginArray();
            foreach ((string metric, long limit) in budget)
            {
                long actual = metric == "drawCalls" ? counts.drawCalls
                    : metric == "setPassCalls" ? counts.setPassCalls
                    : counts.triangles;
                json.BeginObject().Field("metric", metric);
                if (actual < 0)
                {
                    json.Name("actual").Null();
                    json.Field("limit", limit);
                    json.Name("ok").Null();
                }
                else
                {
                    bool ok = actual <= limit;
                    if (!ok)
                    {
                        within = false;
                        outcome.overBudget.Add(metric);
                    }
                    json.Field("actual", actual).Field("limit", limit).Field("ok", ok);
                }
                json.EndObject();
            }
            json.EndArray();
            json.Field("withinBudget", within);
            json.EndObject();
        }

        static void WriteCount(JsonWriter json, string name, long value)
        {
            if (value < 0) json.Name(name).Null();
            else json.Field(name, value);
        }

        static void WriteDiagnostics(JsonWriter json, GameDiagnostics diagnostics)
        {
            if (diagnostics == null)
            {
                json.Null();
                return;
            }
            json.BeginObject()
                .Field("frame", (long)diagnostics.frame)
                .Field("elapsed", Math.Round(diagnostics.elapsed, 3))
                .Field("state", diagnostics.state)
                .Field("score", (long)diagnostics.score)
                .Field("targetScore", (long)diagnostics.targetScore)
                .Field("complete", diagnostics.complete);
            json.Name("player").BeginObject();
            json.Name("position").BeginObject()
                .Field("x", Math.Round(diagnostics.playerPosition.x, 3))
                .Field("y", Math.Round(diagnostics.playerPosition.y, 3))
                .Field("z", Math.Round(diagnostics.playerPosition.z, 3))
                .EndObject();
            json.Field("speed", Math.Round(diagnostics.playerSpeed, 3)).EndObject();
            json.Name("values").BeginObject();
            foreach (DiagnosticValue value in diagnostics.values) json.Field(value.name, value.value);
            json.EndObject();
            json.EndObject();
        }

        static void WriteList(JsonWriter json, string name, List<string> items)
        {
            json.Name(name).BeginArray();
            foreach (string item in items) json.Value(item);
            json.EndArray();
        }
    }
}
