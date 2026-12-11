"""Offline unit tests for the fal.ai (fal_asset.py) and Higgsfield (higgsfield_image.py) helpers."""

from __future__ import annotations

from contextlib import redirect_stderr, redirect_stdout
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock
import urllib.error


ROOT = Path(__file__).resolve().parents[2]
FAL_COPIES = [
    ROOT / f"skills/{skill}/scripts/fal_asset.py"
    for skill in ("unity-image-generator", "unity-3d-generator", "unity-audio-generator")
]


def load_module(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


fal = load_module("fal_asset_helper", FAL_COPIES[0])
higgs = load_module("higgsfield_image_helper", ROOT / "skills/unity-image-generator/scripts/higgsfield_image.py")


class FakeResponse:
    def __init__(self, body: bytes):
        self._body = body

    def read(self) -> bytes:
        return self._body

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        return False


class FakeNetwork:
    """Answers urlopen from a list of (method, url-prefix, body) routes and records every request."""

    def __init__(self, routes):
        self.routes = list(routes)
        self.requests = []

    def __call__(self, request, timeout=None):
        method, url = request.get_method(), request.full_url
        self.requests.append(request)
        for index, (route_method, prefix, body) in enumerate(self.routes):
            if route_method == method and url.startswith(prefix):
                self.routes.pop(index)
                if isinstance(body, Exception):
                    raise body
                return FakeResponse(body if isinstance(body, bytes) else json.dumps(body).encode())
        raise AssertionError(f"unexpected request: {method} {url}")

    def sent(self, method: str, prefix: str):
        return [r for r in self.requests if r.get_method() == method and r.full_url.startswith(prefix)]


def run_cli(module, argv, network=None, env=None):
    out, err = io.StringIO(), io.StringIO()
    patches = [mock.patch.object(module.time, "sleep", lambda *_: None)]
    if network is not None:
        patches.append(mock.patch.object(module.urllib.request, "urlopen", network))
    patches.append(mock.patch.dict(os.environ, env or {}, clear=True))
    with redirect_stdout(out), redirect_stderr(err):
        for patch in patches:
            patch.start()
        try:
            code = module.main(argv)
        finally:
            for patch in reversed(patches):
                patch.stop()
    return code, out.getvalue(), err.getvalue()


class FalTests(unittest.TestCase):
    def test_copies_in_all_three_generator_skills_are_identical(self):
        first = FAL_COPIES[0].read_bytes()
        for copy in FAL_COPIES[1:]:
            with self.subTest(copy=str(copy.relative_to(ROOT))):
                self.assertEqual(first, copy.read_bytes())

    def test_probe_reports_presence_without_printing_the_key(self):
        code, out, _ = run_cli(fal, ["probe"], env={"FAL_KEY": "secret-value"})
        self.assertEqual((0, "FAL_KEY=SET\n"), (code, out))
        code, out, _ = run_cli(fal, ["probe"])
        self.assertEqual((0, "FAL_KEY=MISSING\n"), (code, out))

    def test_missing_key_fails_before_any_request(self):
        network = FakeNetwork([])
        code, _, err = run_cli(fal, ["sfx", "--prompt", "click", "--out", "x.mp3"], network)
        self.assertEqual(1, code)
        self.assertIn("FAL_KEY", err)
        self.assertEqual([], network.requests)

    def test_status_urls_drop_the_endpoint_sub_path(self):
        urls = fal.queue_urls("fal-ai/hunyuan-3d/v3.1/pro/image-to-3d", {"request_id": "abc"})
        self.assertEqual("https://queue.fal.run/fal-ai/hunyuan-3d/requests/abc/status", urls["status_url"])
        self.assertEqual("https://queue.fal.run/fal-ai/hunyuan-3d/requests/abc", urls["response_url"])
        returned = fal.queue_urls("fal-ai/lyria2", {"request_id": "abc", "status_url": "https://queue.fal.run/s"})
        self.assertEqual("https://queue.fal.run/s", returned["status_url"])

    def test_key_is_never_sent_to_untrusted_hosts(self):
        for url in ("https://evil.example/requests/1/status", "http://queue.fal.run/x"):
            with self.subTest(url=url), self.assertRaises(fal.FalError):
                fal.http_json("GET", url, "secret")

    def test_sfx_submits_once_checkpoints_and_downloads(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "Assets/Audio/SFX/pickup.mp3"
            checkpoint = Path(directory) / "artifacts/pickup-job.json"
            base = "https://queue.fal.run/fal-ai/elevenlabs/requests/r1"
            network = FakeNetwork([
                ("POST", "https://queue.fal.run/fal-ai/elevenlabs/sound-effects",
                 {"request_id": "r1", "status_url": f"{base}/status", "response_url": base}),
                ("GET", f"{base}/status", {"status": "IN_QUEUE", "queue_position": 2}),
                ("GET", f"{base}/status", {"status": "COMPLETED"}),
                ("GET", base, {"audio": {"url": "https://v3b.fal.media/files/b/x/pickup.mp3"}}),
                ("GET", "https://v3b.fal.media/", b"ID3-bytes"),
            ])
            code, stdout, _ = run_cli(
                fal,
                ["sfx", "--prompt", "bright pickup", "--duration", "1.2", "--prompt-influence", "0.6",
                 "--out", str(out), "--checkpoint", str(checkpoint)],
                network, env={"FAL_KEY": "secret-value"},
            )
            self.assertEqual(0, code)
            self.assertEqual(b"ID3-bytes", out.read_bytes())
            submit = network.sent("POST", "https://queue.fal.run/")
            self.assertEqual(1, len(submit))
            self.assertEqual("Key secret-value", submit[0].get_header("Authorization"))
            self.assertEqual(
                {"text": "bright pickup", "duration_seconds": 1.2, "prompt_influence": 0.6},
                json.loads(submit[0].data),
            )
            self.assertIsNone(network.sent("GET", "https://v3b.fal.media/")[0].get_header("Authorization"))
            saved = json.loads(checkpoint.read_text())
            self.assertEqual(("fal", "r1", "downloaded"), (saved["provider"], saved["request_id"], saved["state"]))
            self.assertNotIn("secret-value", checkpoint.read_text() + stdout)

    def test_image3d_inlines_local_image_and_saves_model_and_preview(self):
        with tempfile.TemporaryDirectory() as directory:
            source = Path(directory) / "hero.png"
            source.write_bytes(b"\x89PNG-fake")
            out_dir = Path(directory) / "Assets/Art/Models/hero"
            base = "https://queue.fal.run/fal-ai/hunyuan-3d/requests/r2"
            network = FakeNetwork([
                ("POST", "https://queue.fal.run/fal-ai/hunyuan-3d/v3.1/pro/image-to-3d", {"request_id": "r2"}),
                ("GET", f"{base}/status", {"status": "COMPLETED"}),
                ("GET", base, {"model_glb": {"url": "https://v3b.fal.media/m/mesh.glb"},
                               "thumbnail": {"url": "https://v3b.fal.media/m/thumb.png"}}),
                ("GET", "https://v3b.fal.media/m/mesh.glb", b"glTF"),
                ("GET", "https://v3b.fal.media/m/thumb.png", b"png"),
            ])
            code, _, _ = run_cli(
                fal, ["image3d", "--image", str(source), "--out-dir", str(out_dir), "--face-count", "40000", "--pbr"],
                network, env={"FAL_KEY": "k"},
            )
            self.assertEqual(0, code)
            payload = json.loads(network.sent("POST", "https://queue.fal.run/")[0].data)
            self.assertTrue(payload["input_image_url"].startswith("data:image/png;base64,"))
            self.assertEqual((40000, True), (payload["face_count"], payload["enable_pbr"]))
            self.assertEqual(b"glTF", (out_dir / "model.glb").read_bytes())
            self.assertEqual(b"png", (out_dir / "preview.png").read_bytes())

    def test_output_keeps_the_format_the_model_returned(self):
        with tempfile.TemporaryDirectory() as directory:
            base = "https://queue.fal.run/fal-ai/lyria2/requests/r3"
            network = FakeNetwork([
                ("POST", "https://queue.fal.run/fal-ai/lyria2", {"request_id": "r3"}),
                ("GET", f"{base}/status", {"status": "COMPLETED"}),
                ("GET", base, {"audio": {"url": "https://v3b.fal.media/a/loop.wav"}}),
                ("GET", "https://v3b.fal.media/a/loop.wav", b"RIFF"),
            ])
            requested = Path(directory) / "menu.mp3"
            code, _, err = run_cli(fal, ["music", "--prompt", "calm menu loop", "--out", str(requested)],
                                   network, env={"FAL_KEY": "k"})
            self.assertEqual(0, code)
            self.assertFalse(requested.exists())
            self.assertEqual(b"RIFF", requested.with_suffix(".wav").read_bytes())
            self.assertIn(".wav", err)

    def test_failed_request_reports_error_even_though_status_is_completed(self):
        base = "https://queue.fal.run/fal-ai/nano-banana-2/requests/r4"
        network = FakeNetwork([
            ("POST", "https://queue.fal.run/fal-ai/nano-banana-2", {"request_id": "r4"}),
            ("GET", f"{base}/status", {"status": "COMPLETED", "error": "boom", "error_type": "bad_request"}),
        ])
        code, _, err = run_cli(fal, ["image", "--prompt", "x", "--out", "x.png"], network, env={"FAL_KEY": "k"})
        self.assertEqual(1, code)
        self.assertIn("bad_request", err)

    def test_network_failure_on_submit_is_uncertain_and_not_retried(self):
        network = FakeNetwork([("POST", "https://queue.fal.run/", urllib.error.URLError("reset"))])
        code, _, err = run_cli(fal, ["image", "--prompt", "x", "--out", "x.png"], network, env={"FAL_KEY": "k"})
        self.assertEqual(fal.EXIT_UNCERTAIN, code)
        self.assertEqual(1, len(network.requests))
        self.assertIn("charge twice", err)

    def test_existing_checkpoint_must_be_resumed_and_resume_does_not_resubmit(self):
        with tempfile.TemporaryDirectory() as directory:
            checkpoint = Path(directory) / "job.json"
            out = Path(directory) / "icon.png"
            base = "https://queue.fal.run/fal-ai/nano-banana-2/requests/r5"
            network = FakeNetwork([("POST", "https://queue.fal.run/fal-ai/nano-banana-2", {"request_id": "r5"})])
            argv = ["image", "--prompt", "icon", "--out", str(out), "--checkpoint", str(checkpoint), "--no-wait"]
            self.assertEqual(0, run_cli(fal, argv, network, env={"FAL_KEY": "k"})[0])
            self.assertEqual("submitted", json.loads(checkpoint.read_text())["state"])

            blocked = FakeNetwork([])
            code, _, err = run_cli(fal, argv, blocked, env={"FAL_KEY": "k"})
            self.assertEqual((1, []), (code, blocked.requests))
            self.assertIn("resume", err)

            resumed = FakeNetwork([
                ("GET", f"{base}/status", {"status": "COMPLETED"}),
                ("GET", base, {"images": [{"url": "https://v3b.fal.media/i/icon.png"}]}),
                ("GET", "https://v3b.fal.media/i/icon.png", b"png"),
            ])
            self.assertEqual(0, run_cli(fal, ["resume", str(checkpoint)], resumed, env={"FAL_KEY": "k"})[0])
            self.assertEqual([], resumed.sent("POST", "https://"))
            self.assertEqual(b"png", out.read_bytes())

    def test_run_passes_arbitrary_inputs_to_any_endpoint(self):
        with tempfile.TemporaryDirectory() as directory:
            network = FakeNetwork([("POST", "https://queue.fal.run/acme/model/v2", {"request_id": "r6"})])
            code, _, _ = run_cli(
                fal, ["run", "--model", "acme/model/v2", "--input", "steps=4", "--input", "prompt=a crate",
                      "--input", 'tags=["a","b"]', "--out-dir", directory, "--no-wait"],
                network, env={"FAL_KEY": "k"},
            )
            self.assertEqual(0, code)
            self.assertEqual({"steps": 4, "prompt": "a crate", "tags": ["a", "b"]},
                             json.loads(network.requests[0].data))
        self.assertEqual(2, run_cli(fal, ["run", "--out-dir", "."], FakeNetwork([]), env={"FAL_KEY": "k"})[0])


class HiggsfieldTests(unittest.TestCase):
    def test_probe_accepts_combined_key_or_id_and_secret(self):
        for env, expected in (
            ({"HF_KEY": "id:secret"}, "SET"),
            ({"HF_API_KEY": "id", "HF_API_SECRET": "secret"}, "SET"),
            ({"HF_API_KEY": "id"}, "MISSING"),
            ({}, "MISSING"),
        ):
            with self.subTest(env=sorted(env)):
                code, out, _ = run_cli(higgs, ["probe"], env=env)
                self.assertEqual((0, f"HF_KEY={expected}\n"), (code, out))

    def test_generate_uploads_reference_without_leaking_credentials_and_downloads(self):
        with tempfile.TemporaryDirectory() as directory:
            reference = Path(directory) / "ref.png"
            reference.write_bytes(b"\x89PNG-fake")
            out = Path(directory) / "Assets/Art/Concepts/hero.png"
            checkpoint = Path(directory) / "job.json"
            api = "https://api.higgsfield.ai"
            network = FakeNetwork([
                ("POST", f"{api}/files/generate-upload-url", {
                    "upload_url": "https://storage.example/put-here", "public_url": "https://cdn.example/ref.png",
                    "upload_headers": {"Content-Type": "image/png", "x-amz-tagging": "retention=temporary"}}),
                ("PUT", "https://storage.example/put-here", b""),
                ("POST", f"{api}/higgsfield-ai/soul/v2/standard", {
                    "status": "queued", "request_id": "h1", "status_url": f"{api}/requests/h1/status"}),
                ("GET", f"{api}/requests/h1/status", {"status": "in_progress"}),
                ("GET", f"{api}/requests/h1/status", {
                    "status": "completed", "images": [{"url": "https://cdn.example/out/a.png"}]}),
                ("GET", "https://cdn.example/out/a.png", b"png-bytes"),
            ])
            code, stdout, _ = run_cli(
                higgs,
                ["generate", "--prompt", "hero concept", "--aspect-ratio", "3:4", "--image", str(reference),
                 "--out", str(out), "--checkpoint", str(checkpoint)],
                network, env={"HF_KEY": "id:secret"},
            )
            self.assertEqual(0, code)
            self.assertEqual(b"png-bytes", out.read_bytes())
            upload = network.sent("PUT", "https://storage.example/")[0]
            self.assertIsNone(upload.get_header("Authorization"))
            self.assertEqual("retention=temporary", upload.get_header("X-amz-tagging"))
            submit = network.sent("POST", f"{api}/higgsfield-ai/")[0]
            self.assertEqual("Key id:secret", submit.get_header("Authorization"))
            self.assertTrue(submit.get_header("Idempotency-key"))
            self.assertEqual(
                {"prompt": "hero concept", "aspect_ratio": "3:4", "image_url": "https://cdn.example/ref.png"},
                json.loads(submit.data),
            )
            self.assertIsNone(network.sent("GET", "https://cdn.example/out/")[0].get_header("Authorization"))
            self.assertNotIn("secret", checkpoint.read_text() + stdout)

    def test_terminal_failures_stop_without_resubmitting(self):
        api = "https://api.higgsfield.ai"
        for state in ("failed", "nsfw", "canceled"):
            with self.subTest(state=state):
                network = FakeNetwork([
                    ("POST", f"{api}/higgsfield-ai/soul/v2/standard", {"request_id": "h2"}),
                    ("GET", f"{api}/requests/h2/status", {"status": state, "error": "nope"}),
                ])
                code, _, err = run_cli(higgs, ["generate", "--prompt", "x", "--out", "x.png"],
                                       network, env={"HF_KEY": "id:secret"})
                self.assertEqual(1, code)
                self.assertIn(state, err)
                self.assertEqual(1, len(network.sent("POST", api)))

    def test_credentials_only_go_to_the_api_host(self):
        with self.assertRaises(higgs.HiggsfieldError):
            higgs.api_json("GET", "https://example.com/requests/1/status", "id:secret")

    def test_network_failure_on_submit_is_uncertain(self):
        network = FakeNetwork([("POST", "https://api.higgsfield.ai/", urllib.error.URLError("reset"))])
        code, _, err = run_cli(higgs, ["generate", "--prompt", "x", "--out", "x.png"],
                               network, env={"HF_KEY": "id:secret"})
        self.assertEqual(higgs.EXIT_UNCERTAIN, code)
        self.assertIn("charge twice", err)


class CredentialProbeTests(unittest.TestCase):
    def test_probe_script_reports_all_five_providers_without_values(self):
        script = ROOT / "skills/unity-game-director/scripts/probe_asset_credentials.sh"
        with tempfile.TemporaryDirectory() as home:
            env = {"HOME": home, "PATH": os.environ["PATH"], "FAL_KEY": "fal-secret",
                   "HF_API_KEY": "hf-id", "HF_API_SECRET": "hf-secret"}
            process = subprocess.run(["bash", str(script)], env=env, text=True, capture_output=True)
        self.assertEqual(0, process.returncode, process.stderr)
        self.assertEqual(
            ["TRIPO_API_KEY=MISSING", "GEMINI_API_KEY=MISSING", "ELEVENLABS_API_KEY=MISSING",
             "FAL_KEY=SET", "HF_KEY=SET"],
            process.stdout.split(),
        )
        self.assertNotIn("secret", process.stdout)


if __name__ == "__main__":
    unittest.main()
