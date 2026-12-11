using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GameSkills.Evidence.Tests
{
    /// <summary>
    /// Runs the pending capture job. The project tool starts it in a batch-mode
    /// Editor (`unity_project.py capture`); with the project already open, run
    /// this test from the Test Runner or through an editor bridge after
    /// `unity_project.py capture --prepare`. Without a pending job it is skipped.
    /// </summary>
    public sealed class EvidenceCaptureRunner
    {
        [UnityTest]
        [Category("Evidence")]
        [Timeout(900000)]
        public IEnumerator CaptureDeclaredEvidence()
        {
            CaptureJob job = CaptureJob.LoadPending();
            if (job == null) Assert.Ignore("No capture job at " + CaptureJob.JobPath);
            if (job.jobId == CaptureJob.LastFinishedJobId()) Assert.Ignore("Capture job " + job.jobId + " already ran");

            // Errors the game logs are recorded in each report instead of aborting the run.
            LogAssert.ignoreFailingMessages = true;

            if (job.scene != "-")
            {
                AsyncOperation load = string.IsNullOrEmpty(job.scene)
                    ? SceneManager.LoadSceneAsync(0, LoadSceneMode.Single)
                    : SceneManager.LoadSceneAsync(job.scene, LoadSceneMode.Single);
                Assert.IsNotNull(load, "Scene could not be loaded; add it to Build Settings");
                while (!load.isDone) yield return null;
            }
            for (int i = 0; i < Mathf.Max(1, job.warmupFrames); i++) yield return null;

            var outcomes = new List<CaptureOutcome>();
            foreach (CaptureRequest request in job.captures)
            {
                yield return EvidenceCapture.Capture(job, request, outcomes.Add);
            }
            foreach (SequenceRequest request in job.sequences)
            {
                yield return EvidenceCapture.CaptureSequence(job, request, outcomes.Add);
            }

            WriteResult(job, outcomes);
            var failed = new List<string>();
            foreach (CaptureOutcome outcome in outcomes)
            {
                if (outcome.Passed) continue;
                failed.Add(outcome.kind + " " + outcome.mode + "/" + (outcome.requestedState ?? "current-view") +
                           ": " + (outcome.error ?? (outcome.ok ? outcome.errorCount + " error(s) logged" : outcome.reason)));
            }
            Assert.IsEmpty(failed, "Captures failed:\n" + string.Join("\n", failed));
        }

        static void WriteResult(CaptureJob job, List<CaptureOutcome> outcomes)
        {
            var json = new JsonWriter();
            json.BeginObject();
            json.Field("jobId", job.jobId);
            json.Field("runId", job.runId);
            json.Field("finishedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            json.Name("captures").BeginArray();
            foreach (CaptureOutcome outcome in outcomes)
            {
                json.BeginObject()
                    .Field("kind", outcome.kind)
                    .Field("mode", outcome.mode)
                    .Field("state", outcome.requestedState)
                    .Field("report", outcome.report)
                    .Field("passed", outcome.Passed)
                    .Field("reason", outcome.error ?? outcome.reason)
                    .EndObject();
            }
            json.EndArray();
            json.EndObject();
            string path = CaptureJob.ResolvePath(CaptureJob.DefaultResultPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json + "\n");
        }
    }
}
