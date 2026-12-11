#!/usr/bin/env python3
"""Generate Unity game assets through fal.ai model endpoints (images, 3D meshes, audio).

One dependency-free client for the fal queue API. Identical copies ship in
unity-image-generator, unity-3d-generator, and unity-audio-generator so each
installed skill stays self-contained.

Usage:
    fal_asset.py probe
    fal_asset.py image   --prompt "..." --out Assets/Art/Concepts/hero.png
    fal_asset.py rembg   --image hero.png --out Assets/Art/UI/hero-cutout.png
    fal_asset.py text3d  --prompt "..." --out-dir Assets/Art/Models/crate
    fal_asset.py image3d --image hero.png --out-dir Assets/Art/Models/hero
    fal_asset.py sfx     --prompt "..." --duration 1.2 --out Assets/Audio/SFX/pickup.mp3
    fal_asset.py music   --prompt "..." --out Assets/Audio/Music/menu.wav
    fal_asset.py tts     --text "Perfect shot." --out Assets/Audio/Voice/perfect.mp3
    fal_asset.py run     --model OWNER/APP[/PATH] --input key=value --out-dir DIR
    fal_asset.py status  CHECKPOINT
    fal_asset.py resume  CHECKPOINT

Reads --api-key or FAL_KEY. Paid submissions are never retried; status, result,
and download reads retry with bounded backoff.
"""

from __future__ import annotations

import argparse
import base64
import json
import mimetypes
import os
from pathlib import Path
import sys
import time
from typing import Any
import urllib.error
import urllib.parse
import urllib.request


QUEUE_BASE = "https://queue.fal.run"
TRUSTED_API_HOSTS = ("queue.fal.run", "fal.run")
USER_AGENT = "unity-game-skills-fal/1"

# Endpoint ids and schemas change. These defaults were read from each model's
# fal.ai API page; override with --model and --input when a model moves on.
DEFAULT_MODELS = {
    "image": "fal-ai/nano-banana-2",
    "rembg": "fal-ai/birefnet",
    "text3d": "fal-ai/hunyuan-3d/v3.1/pro/text-to-3d",
    "image3d": "fal-ai/hunyuan-3d/v3.1/pro/image-to-3d",
    "sfx": "fal-ai/elevenlabs/sound-effects",
    "music": "fal-ai/lyria2",
    "tts": "xai/tts/v1",
}
KINDS_WITH_SINGLE_FILE = {"image", "rembg", "sfx", "music", "tts"}
MAX_INLINE_IMAGE_BYTES = 8 * 1024 * 1024
SAFE_READ_ATTEMPTS = 4
EXIT_UNCERTAIN = 3


class FalError(RuntimeError):
    pass


class UncertainSubmission(FalError):
    pass


def get_api_key(provided: str | None) -> str | None:
    return provided or os.environ.get("FAL_KEY")


def require_key(provided: str | None) -> str:
    key = get_api_key(provided)
    if not key:
        raise FalError("No API key provided. Set FAL_KEY or pass --api-key.")
    return key


def require_trusted_url(url: str) -> str:
    parsed = urllib.parse.urlparse(url)
    if parsed.scheme != "https" or parsed.hostname not in TRUSTED_API_HOSTS:
        raise FalError(f"Refusing to send the fal key to an unexpected URL: {url}")
    return url


def describe_http_error(exc: urllib.error.HTTPError) -> str:
    try:
        body = exc.read().decode("utf-8", "replace")
    except Exception:
        body = ""
    detail: Any = body
    try:
        parsed = json.loads(body)
        if isinstance(parsed, dict):
            detail = parsed.get("detail") or parsed.get("error") or parsed
    except ValueError:
        pass
    if exc.code in (401, 403):
        kind = "authentication or permission rejected"
    elif exc.code == 402:
        kind = "payment required (credits or plan)"
    elif exc.code == 422:
        kind = "invalid input for this model"
    elif exc.code == 429:
        kind = "rate limit or queue limit reached"
    elif exc.code >= 500:
        kind = "fal service error"
    else:
        kind = "request rejected"
    return f"HTTP {exc.code} ({kind}): {str(detail)[:600]}"


def http_json(method: str, url: str, key: str, payload: dict[str, Any] | None = None, timeout: float = 60) -> Any:
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    request = urllib.request.Request(require_trusted_url(url), data=data, method=method)
    request.add_header("Authorization", f"Key {key}")
    request.add_header("Accept", "application/json")
    request.add_header("User-Agent", USER_AGENT)
    if data is not None:
        request.add_header("Content-Type", "application/json")
    with urllib.request.urlopen(request, timeout=timeout) as response:
        raw = response.read()
    return json.loads(raw.decode("utf-8")) if raw else {}


def safe_read_json(url: str, key: str) -> Any:
    """GET with bounded backoff. Only for reads that cost nothing to repeat."""
    last: Exception | None = None
    for attempt in range(SAFE_READ_ATTEMPTS):
        try:
            return http_json("GET", url, key)
        except urllib.error.HTTPError as exc:
            if exc.code < 500 and exc.code != 429:
                raise FalError(describe_http_error(exc)) from exc
            last = FalError(describe_http_error(exc))
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            last = exc
        time.sleep(min(2 ** attempt, 8))
    raise FalError(f"fal read failed after {SAFE_READ_ATTEMPTS} attempts: {last}")


def submit(model: str, payload: dict[str, Any], key: str) -> dict[str, Any]:
    url = f"{QUEUE_BASE}/{model.strip('/')}"
    try:
        accepted = http_json("POST", url, key, payload, timeout=120)
    except urllib.error.HTTPError as exc:
        raise FalError(describe_http_error(exc)) from exc
    except (urllib.error.URLError, TimeoutError, OSError) as exc:
        raise UncertainSubmission(
            f"The submission may or may not have been accepted ({exc}). Check the fal dashboard's "
            "request history before submitting again; a blind retry can charge twice."
        ) from exc
    if not isinstance(accepted, dict) or not accepted.get("request_id"):
        raise UncertainSubmission(f"fal accepted the request without a request_id: {str(accepted)[:300]}")
    return accepted


def queue_urls(model: str, accepted: dict[str, Any]) -> dict[str, str]:
    """Prefer the URLs fal returned. Rebuilt URLs use owner/app only: a URL that
    keeps the endpoint sub-path answers 405."""
    parts = model.strip("/").split("/")
    base = f"{QUEUE_BASE}/{'/'.join(parts[:2])}/requests/{accepted['request_id']}"
    return {
        "status_url": accepted.get("status_url") or f"{base}/status",
        "response_url": accepted.get("response_url") or base,
        "cancel_url": accepted.get("cancel_url") or f"{base}/cancel",
    }


def wait_for_completion(status_url: str, key: str, timeout: float, poll_interval: float) -> dict[str, Any]:
    deadline = time.monotonic() + timeout
    last_status = None
    while True:
        status = safe_read_json(status_url, key)
        state = status.get("status")
        if state != last_status:
            position = status.get("queue_position")
            suffix = f" (queue position {position})" if position is not None else ""
            print(f"status: {state}{suffix}", file=sys.stderr)
            last_status = state
        if state == "COMPLETED":
            # A failed or cancelled request also reports COMPLETED; the error fields tell them apart.
            if status.get("error"):
                raise FalError(f"fal request failed ({status.get('error_type') or 'error'}): {status['error']}")
            return status
        if time.monotonic() >= deadline:
            raise FalError(
                f"Timed out after {int(timeout)}s with status {state}. The request is still pending; "
                "use `resume CHECKPOINT` rather than submitting again."
            )
        time.sleep(poll_interval)


def collect_file_urls(node: Any, found: list[str] | None = None) -> list[str]:
    """Every distinct https URL stored under a `url` key, in document order."""
    found = [] if found is None else found
    if isinstance(node, dict):
        url = node.get("url")
        if isinstance(url, str) and url.startswith("https://") and url not in found:
            found.append(url)
        for value in node.values():
            collect_file_urls(value, found)
    elif isinstance(node, list):
        for value in node:
            collect_file_urls(value, found)
    return found


def primary_urls(kind: str, result: dict[str, Any]) -> list[str]:
    def url_at(*path: Any) -> str | None:
        node: Any = result
        for step in path:
            if isinstance(node, dict) and isinstance(step, str):
                node = node.get(step)
            elif isinstance(node, list) and isinstance(step, int) and len(node) > step:
                node = node[step]
            else:
                return None
        return node if isinstance(node, str) else None

    if kind == "image":
        images = result.get("images") or []
        return [item["url"] for item in images if isinstance(item, dict) and item.get("url")]
    if kind == "rembg":
        return [url] if (url := url_at("image", "url")) else []
    if kind in ("text3d", "image3d"):
        urls = [url_at("model_glb", "url") or url_at("model_urls", "glb", "url") or url_at("model_mesh", "url")]
        urls.append(url_at("thumbnail", "url"))
        return [url for url in urls if url]
    if kind in ("sfx", "music", "tts"):
        return [url] if (url := url_at("audio", "url") or url_at("audio_file", "url")) else []
    return []


def url_suffix(url: str) -> str:
    return Path(urllib.parse.urlparse(url).path).suffix.lower()


def download(url: str, destination: Path) -> Path:
    """Result files are public CDN links; the key is never sent to them."""
    if not url.startswith("https://"):
        raise FalError(f"Refusing to download a non-HTTPS result URL: {url}")
    destination.parent.mkdir(parents=True, exist_ok=True)
    last: Exception | None = None
    for attempt in range(SAFE_READ_ATTEMPTS):
        try:
            request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(request, timeout=300) as response:
                data = response.read()
            if not data:
                raise FalError(f"Downloaded file was empty: {url}")
            destination.write_bytes(data)
            return destination
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            last = exc
            time.sleep(min(2 ** attempt, 8))
    raise FalError(f"Download failed after {SAFE_READ_ATTEMPTS} attempts: {last}")


def target_for(url: str, requested: Path) -> Path:
    """Keep the format fal actually returned instead of mislabelling the file."""
    actual = url_suffix(url)
    if actual and requested.suffix.lower() != actual:
        corrected = requested.with_suffix(actual)
        print(f"note: fal returned {actual}; saving as {corrected.name} instead of {requested.name}", file=sys.stderr)
        return corrected
    return requested


def save_outputs(kind: str, result: dict[str, Any], out: str | None, out_dir: str | None) -> list[str]:
    urls = primary_urls(kind, result) or collect_file_urls(result)
    if not urls:
        raise FalError(f"The result contained no downloadable file: {json.dumps(result)[:400]}")
    saved: list[Path] = []
    if kind in KINDS_WITH_SINGLE_FILE and out:
        base = Path(out)
        for index, url in enumerate(urls):
            requested = base if index == 0 else base.with_name(f"{base.stem}-{index + 1}{base.suffix}")
            saved.append(download(url, target_for(url, requested)))
    else:
        directory = Path(out_dir or ".")
        for index, url in enumerate(urls):
            suffix = url_suffix(url)
            if kind in ("text3d", "image3d"):
                name = f"model{suffix or '.glb'}" if index == 0 else f"preview{suffix or '.png'}"
            else:
                name = Path(urllib.parse.urlparse(url).path).name or f"output-{index + 1}{suffix}"
            saved.append(download(url, directory / name))
    return [str(path.resolve()) for path in saved]


def image_reference(value: str) -> str:
    """Pass URLs through; inline local files as data URIs, which fal models accept."""
    if value.startswith(("https://", "http://", "data:")):
        return value
    path = Path(value)
    if not path.is_file():
        raise FalError(f"Input image not found: {value}")
    size = path.stat().st_size
    if size > MAX_INLINE_IMAGE_BYTES:
        raise FalError(
            f"{value} is {size // 1024} KB; inline inputs are capped at {MAX_INLINE_IMAGE_BYTES // 1024} KB here. "
            "Downscale it or host it and pass the URL."
        )
    mime = mimetypes.guess_type(path.name)[0] or "image/png"
    return f"data:{mime};base64,{base64.b64encode(path.read_bytes()).decode('ascii')}"


def parse_input_pairs(pairs: list[str] | None, json_file: str | None) -> dict[str, Any]:
    payload: dict[str, Any] = {}
    if json_file:
        loaded = json.loads(Path(json_file).read_text())
        if not isinstance(loaded, dict):
            raise FalError("--input-json must contain a JSON object.")
        payload.update(loaded)
    for pair in pairs or []:
        if "=" not in pair:
            raise FalError(f"--input expects key=value, got {pair!r}")
        name, raw = pair.split("=", 1)
        try:
            payload[name] = json.loads(raw)
        except ValueError:
            payload[name] = raw
    return payload


def build_payload(args: argparse.Namespace) -> dict[str, Any]:
    kind = args.kind
    payload: dict[str, Any] = {}
    if kind == "image":
        payload["prompt"] = args.prompt
        if args.aspect_ratio:
            payload["aspect_ratio"] = args.aspect_ratio
        if args.resolution:
            payload["resolution"] = args.resolution
        if args.num_images and args.num_images > 1:
            payload["num_images"] = args.num_images
        suffix = Path(args.out).suffix.lower().lstrip(".")
        if suffix in ("png", "jpeg", "webp"):
            payload["output_format"] = suffix
        elif suffix == "jpg":
            payload["output_format"] = "jpeg"
    elif kind == "rembg":
        payload["image_url"] = image_reference(args.image)
    elif kind == "text3d":
        payload["prompt"] = args.prompt
    elif kind == "image3d":
        payload["input_image_url"] = image_reference(args.image)
        for name in ("back", "left", "right"):
            value = getattr(args, f"{name}_image")
            if value:
                payload[f"{name}_image_url"] = image_reference(value)
    elif kind == "sfx":
        payload["text"] = args.prompt
        if args.duration is not None:
            payload["duration_seconds"] = args.duration
        if args.prompt_influence is not None:
            payload["prompt_influence"] = args.prompt_influence
    elif kind == "music":
        payload["prompt"] = args.prompt
        if args.negative_prompt:
            payload["negative_prompt"] = args.negative_prompt
    elif kind == "tts":
        payload["text"] = args.text
        if args.voice:
            payload["voice"] = args.voice
        if args.language:
            payload["language"] = args.language
    if kind in ("text3d", "image3d"):
        if args.face_count is not None:
            payload["face_count"] = args.face_count
        if args.pbr:
            payload["enable_pbr"] = True
    if getattr(args, "seed", None) is not None:
        payload["seed"] = args.seed
    payload.update(parse_input_pairs(args.input, args.input_json))
    return payload


def load_checkpoint(path: Path) -> dict[str, Any]:
    try:
        data = json.loads(path.read_text())
    except FileNotFoundError as exc:
        raise FalError(f"Checkpoint not found: {path}") from exc
    if not isinstance(data, dict) or data.get("provider") != "fal" or not data.get("request_id"):
        raise FalError(f"{path} is not a fal checkpoint with a request_id.")
    return data


def write_checkpoint(path: Path | None, data: dict[str, Any]) -> None:
    if path is None:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + ".tmp")
    temporary.write_text(json.dumps(data, indent=2) + "\n")
    temporary.replace(path)


def finish(record: dict[str, Any], key: str, checkpoint: Path | None, timeout: float, poll_interval: float) -> int:
    wait_for_completion(record["status_url"], key, timeout, poll_interval)
    result = safe_read_json(record["response_url"], key)
    if isinstance(result, dict) and result.get("detail") and not collect_file_urls(result):
        raise FalError(f"fal request failed: {str(result['detail'])[:600]}")
    files = save_outputs(record["kind"], result, record.get("out"), record.get("out_dir"))
    record.update({"state": "downloaded", "files": files})
    write_checkpoint(checkpoint, record)
    for path in files:
        print(f"saved: {path}")
    return 0


def cmd_generate(args: argparse.Namespace) -> int:
    key = require_key(args.api_key)
    checkpoint = Path(args.checkpoint) if args.checkpoint else None
    if checkpoint and checkpoint.exists():
        raise FalError(f"{checkpoint} already exists. Run `resume {checkpoint}` or choose a new checkpoint path.")
    model = args.model or DEFAULT_MODELS[args.kind]
    payload = build_payload(args)
    accepted = submit(model, payload, key)
    record: dict[str, Any] = {
        "provider": "fal",
        "kind": args.kind,
        "model": model,
        "request_id": accepted["request_id"],
        "state": "submitted",
        "out": str(Path(args.out).resolve()) if getattr(args, "out", None) else None,
        "out_dir": str(Path(args.out_dir).resolve()) if getattr(args, "out_dir", None) else None,
        **queue_urls(model, accepted),
    }
    # Record the accepted request before waiting so an interruption never forces a second paid submission.
    write_checkpoint(checkpoint, record)
    print(f"request_id: {record['request_id']} model: {model}")
    if args.no_wait:
        if checkpoint is None:
            print(f"status_url: {record['status_url']}")
        print("submitted; run `resume CHECKPOINT` to wait and download.")
        return 0
    return finish(record, key, checkpoint, args.timeout, args.poll_interval)


def cmd_resume(args: argparse.Namespace) -> int:
    key = require_key(args.api_key)
    checkpoint = Path(args.checkpoint)
    record = load_checkpoint(checkpoint)
    if record.get("state") == "downloaded" and all(Path(path).is_file() for path in record.get("files") or []):
        for path in record["files"]:
            print(f"already saved: {path}")
        return 0
    return finish(record, key, checkpoint, args.timeout, args.poll_interval)


def cmd_status(args: argparse.Namespace) -> int:
    key = require_key(args.api_key)
    record = load_checkpoint(Path(args.checkpoint))
    status = safe_read_json(record["status_url"], key)
    print(json.dumps({"request_id": record["request_id"], "model": record["model"], **{
        name: status.get(name) for name in ("status", "queue_position", "error", "error_type")
    }}, indent=2))
    return 0


def cmd_probe(args: argparse.Namespace) -> int:
    print(f"FAL_KEY={'SET' if get_api_key(args.api_key) else 'MISSING'}")
    return 0


def add_common(parser: argparse.ArgumentParser, *, generating: bool) -> None:
    parser.add_argument("--api-key", "-k", help="fal key (overrides FAL_KEY).")
    parser.add_argument("--timeout", type=float, default=900, help="Seconds to wait for completion (default 900).")
    parser.add_argument("--poll-interval", type=float, default=3, help="Seconds between status reads (default 3).")
    if generating:
        parser.add_argument("--model", "-m", help="fal endpoint id; overrides this command's default.")
        parser.add_argument("--input", action="append", metavar="KEY=VALUE",
                            help="Extra model input; values parse as JSON when possible. Repeatable.")
        parser.add_argument("--input-json", metavar="FILE", help="JSON object of model inputs, merged before --input.")
        parser.add_argument("--seed", type=int, help="Seed, for models that accept one.")
        parser.add_argument("--checkpoint", metavar="PATH", help="Record the accepted request here for resume.")
        parser.add_argument("--no-wait", action="store_true", help="Submit and return; finish later with resume.")


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="Generate Unity game images, 3D meshes, and audio through fal.ai endpoints.",
        epilog="Defaults: " + ", ".join(f"{kind}={model}" for kind, model in DEFAULT_MODELS.items()),
    )
    commands = parser.add_subparsers(dest="command", required=True)

    probe = commands.add_parser("probe", help="Print FAL_KEY=SET|MISSING.")
    probe.add_argument("--api-key", "-k")
    probe.set_defaults(handler=cmd_probe)

    def generating(name: str, help_text: str) -> argparse.ArgumentParser:
        sub = commands.add_parser(name, help=help_text)
        add_common(sub, generating=True)
        sub.set_defaults(handler=cmd_generate, kind=name)
        return sub

    image = generating("image", "Text to image.")
    image.add_argument("--prompt", "-p", required=True)
    image.add_argument("--out", "-o", required=True, help="Output file (.png, .jpg, or .webp).")
    image.add_argument("--aspect-ratio", "-a", help='For example "1:1", "16:9", "9:16".')
    image.add_argument("--resolution", "-r", help='For example "1K", "2K", "4K".')
    image.add_argument("--num-images", type=int, default=1)

    rembg = generating("rembg", "Remove an image background; writes a transparent PNG.")
    rembg.add_argument("--image", "-i", required=True, help="Local path or URL.")
    rembg.add_argument("--out", "-o", required=True)

    text3d = generating("text3d", "Text to 3D mesh (GLB).")
    text3d.add_argument("--prompt", "-p", required=True)
    image3d = generating("image3d", "Image to 3D mesh (GLB).")
    image3d.add_argument("--image", "-i", required=True, help="Front view: local path or URL.")
    for view in ("back", "left", "right"):
        image3d.add_argument(f"--{view}-image", help=f"Optional {view} view for better geometry.")
    for sub in (text3d, image3d):
        sub.add_argument("--out-dir", "-o", required=True, help="Folder for model.glb and its preview.")
        sub.add_argument("--face-count", type=int, help="Target triangle count for the generated mesh.")
        sub.add_argument("--pbr", action="store_true", help="Request PBR texture maps.")

    sfx = generating("sfx", "Text to sound effect.")
    sfx.add_argument("--prompt", "-p", required=True)
    sfx.add_argument("--out", "-o", required=True)
    sfx.add_argument("--duration", type=float, help="Seconds (0.5-22). Omit to let the model decide.")
    sfx.add_argument("--prompt-influence", type=float, help="0-1; higher follows the prompt more literally.")

    music = generating("music", "Text to music.")
    music.add_argument("--prompt", "-p", required=True)
    music.add_argument("--out", "-o", required=True)
    music.add_argument("--negative-prompt")

    tts = generating("tts", "Text to speech.")
    tts.add_argument("--text", "-t", required=True)
    tts.add_argument("--out", "-o", required=True)
    tts.add_argument("--voice")
    tts.add_argument("--language")

    run = generating("run", "Call any fal endpoint with explicit inputs; downloads every result file.")
    run.add_argument("--out-dir", "-o", required=True)

    for name, handler, help_text in (
        ("status", cmd_status, "Print the status of a checkpointed request."),
        ("resume", cmd_resume, "Wait for a checkpointed request and download its files."),
    ):
        sub = commands.add_parser(name, help=help_text)
        sub.add_argument("checkpoint")
        add_common(sub, generating=False)
        sub.set_defaults(handler=handler)
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(sys.argv[1:] if argv is None else argv)
    if args.command == "run" and not args.model:
        print("Error: run requires --model.", file=sys.stderr)
        return 2
    try:
        return args.handler(args)
    except UncertainSubmission as exc:
        print(f"Uncertain: {exc}", file=sys.stderr)
        return EXIT_UNCERTAIN
    except FalError as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
