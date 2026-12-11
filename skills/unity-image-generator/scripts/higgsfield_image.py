#!/usr/bin/env python3
"""Generate Unity game images through the Higgsfield developer API.

The developer API (https://api.higgsfield.ai) serves image and video models.
Higgsfield's 3D and audio generation are not part of it; reach those through
the Higgsfield connector when the host application provides one.

Usage:
    higgsfield_image.py probe
    higgsfield_image.py generate --prompt "..." --out Assets/Art/Concepts/hero.png
    higgsfield_image.py generate --model ENDPOINT_ID --image ref.png --input key=value --out out.png
    higgsfield_image.py status CHECKPOINT
    higgsfield_image.py resume CHECKPOINT

Credentials: HF_KEY="key_id:key_secret", or HF_API_KEY plus HF_API_SECRET.
Paid submissions are never retried; status and download reads retry with bounded backoff.
"""

from __future__ import annotations

import argparse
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
import uuid


API_BASE = "https://api.higgsfield.ai"
API_HOST = "api.higgsfield.ai"
USER_AGENT = "unity-game-skills-higgsfield/1"
DEFAULT_MODEL = "higgsfield-ai/soul/v2/standard"
TERMINAL_FAILURES = {"failed", "nsfw", "canceled"}
UPLOAD_CONTENT_TYPES = {"image/jpeg", "image/jpg", "image/png", "image/webp", "image/gif"}
SAFE_READ_ATTEMPTS = 4
EXIT_UNCERTAIN = 3


class HiggsfieldError(RuntimeError):
    pass


class UncertainSubmission(HiggsfieldError):
    pass


def get_credentials(provided: str | None = None) -> str | None:
    """Return "key_id:key_secret", or None when no complete credential is configured."""
    if provided:
        return provided
    combined = os.environ.get("HF_KEY")
    if combined:
        return combined
    key_id = os.environ.get("HF_API_KEY") or os.environ.get("HF_API_KEY_ID")
    secret = os.environ.get("HF_API_SECRET") or os.environ.get("HF_API_KEY_SECRET")
    return f"{key_id}:{secret}" if key_id and secret else None


def require_credentials(provided: str | None) -> str:
    credentials = get_credentials(provided)
    if not credentials:
        raise HiggsfieldError(
            'No credentials provided. Set HF_KEY="key_id:key_secret" (or HF_API_KEY and HF_API_SECRET), '
            "or pass --api-key."
        )
    if ":" not in credentials:
        raise HiggsfieldError('Higgsfield credentials must look like "key_id:key_secret".')
    return credentials


def require_api_url(url: str) -> str:
    parsed = urllib.parse.urlparse(url)
    if parsed.scheme != "https" or parsed.hostname != API_HOST:
        raise HiggsfieldError(f"Refusing to send Higgsfield credentials to an unexpected URL: {url}")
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
    elif exc.code in (400, 422):
        kind = "invalid input for this model"
    elif exc.code == 429:
        kind = "rate limit reached"
    elif exc.code >= 500:
        kind = "Higgsfield service error"
    else:
        kind = "request rejected"
    return f"HTTP {exc.code} ({kind}): {str(detail)[:600]}"


def api_json(
    method: str,
    url: str,
    credentials: str,
    payload: dict[str, Any] | None = None,
    extra_headers: dict[str, str] | None = None,
    timeout: float = 60,
) -> Any:
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    request = urllib.request.Request(require_api_url(url), data=data, method=method)
    request.add_header("Authorization", f"Key {credentials}")
    request.add_header("Accept", "application/json")
    request.add_header("User-Agent", USER_AGENT)
    if data is not None:
        request.add_header("Content-Type", "application/json")
    for name, value in (extra_headers or {}).items():
        request.add_header(name, value)
    with urllib.request.urlopen(request, timeout=timeout) as response:
        raw = response.read()
    return json.loads(raw.decode("utf-8")) if raw else {}


def safe_read_json(url: str, credentials: str) -> Any:
    last: Exception | None = None
    for attempt in range(SAFE_READ_ATTEMPTS):
        try:
            return api_json("GET", url, credentials)
        except urllib.error.HTTPError as exc:
            if exc.code < 500 and exc.code != 429:
                raise HiggsfieldError(describe_http_error(exc)) from exc
            last = HiggsfieldError(describe_http_error(exc))
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            last = exc
        time.sleep(min(2 ** attempt, 8))
    raise HiggsfieldError(f"Higgsfield read failed after {SAFE_READ_ATTEMPTS} attempts: {last}")


def upload_image(path: Path, credentials: str) -> str:
    """Upload a local reference image and return its public URL."""
    if not path.is_file():
        raise HiggsfieldError(f"Input image not found: {path}")
    content_type = mimetypes.guess_type(path.name)[0] or "image/png"
    if content_type not in UPLOAD_CONTENT_TYPES:
        raise HiggsfieldError(f"Unsupported upload type {content_type}; use JPEG, PNG, WebP, or GIF.")
    try:
        slot = api_json("POST", f"{API_BASE}/files/generate-upload-url", credentials, {"content_type": content_type})
    except urllib.error.HTTPError as exc:
        raise HiggsfieldError(describe_http_error(exc)) from exc
    upload_url, public_url = slot.get("upload_url"), slot.get("public_url")
    if not upload_url or not public_url or not str(upload_url).startswith("https://"):
        raise HiggsfieldError("Higgsfield did not return an upload URL.")
    # The upload target is storage, not the API: send only its own headers, never the credentials.
    request = urllib.request.Request(upload_url, data=path.read_bytes(), method="PUT")
    headers = slot.get("upload_headers") or {"Content-Type": slot.get("content_type") or content_type}
    for name, value in headers.items():
        request.add_header(name, value)
    try:
        with urllib.request.urlopen(request, timeout=300) as response:
            response.read()
    except urllib.error.HTTPError as exc:
        raise HiggsfieldError(f"Upload of {path.name} failed with HTTP {exc.code}.") from exc
    return public_url


def submit(model: str, payload: dict[str, Any], credentials: str) -> dict[str, Any]:
    url = f"{API_BASE}/{model.strip('/')}"
    try:
        accepted = api_json(
            "POST", url, credentials, payload,
            extra_headers={"Idempotency-Key": uuid.uuid4().hex}, timeout=120,
        )
    except urllib.error.HTTPError as exc:
        raise HiggsfieldError(describe_http_error(exc)) from exc
    except (urllib.error.URLError, TimeoutError, OSError) as exc:
        raise UncertainSubmission(
            f"The submission may or may not have been accepted ({exc}). Check the Higgsfield console's "
            "request history before submitting again; a blind retry can charge twice."
        ) from exc
    if not isinstance(accepted, dict) or not accepted.get("request_id"):
        raise UncertainSubmission(f"Higgsfield accepted the request without a request_id: {str(accepted)[:300]}")
    return accepted


def wait_for_completion(status_url: str, credentials: str, timeout: float, poll_interval: float) -> dict[str, Any]:
    deadline = time.monotonic() + timeout
    last_status = None
    while True:
        status = safe_read_json(status_url, credentials)
        state = status.get("status")
        if state != last_status:
            print(f"status: {state}", file=sys.stderr)
            last_status = state
        if state == "completed":
            return status
        if state in TERMINAL_FAILURES:
            reason = status.get("error") or state
            raise HiggsfieldError(f"Higgsfield request ended as {state}: {reason}. Failed and NSFW requests are not charged.")
        if time.monotonic() >= deadline:
            raise HiggsfieldError(
                f"Timed out after {int(timeout)}s with status {state}. The request is still pending; "
                "use `resume CHECKPOINT` rather than submitting again."
            )
        time.sleep(poll_interval)


def result_urls(status: dict[str, Any]) -> list[str]:
    urls: list[str] = []
    for item in status.get("images") or []:
        if isinstance(item, dict) and item.get("url"):
            urls.append(item["url"])
    for name in ("video", "audio"):
        item = status.get(name)
        if isinstance(item, dict) and item.get("url"):
            urls.append(item["url"])
    return urls


def download(url: str, destination: Path) -> Path:
    if not url.startswith("https://"):
        raise HiggsfieldError(f"Refusing to download a non-HTTPS result URL: {url}")
    destination.parent.mkdir(parents=True, exist_ok=True)
    last: Exception | None = None
    for attempt in range(SAFE_READ_ATTEMPTS):
        try:
            request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(request, timeout=300) as response:
                data = response.read()
            if not data:
                raise HiggsfieldError(f"Downloaded file was empty: {url}")
            destination.write_bytes(data)
            return destination
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            last = exc
            time.sleep(min(2 ** attempt, 8))
    raise HiggsfieldError(f"Download failed after {SAFE_READ_ATTEMPTS} attempts: {last}")


def save_outputs(status: dict[str, Any], out: str) -> list[str]:
    urls = result_urls(status)
    if not urls:
        raise HiggsfieldError(f"The completed request listed no output files: {json.dumps(status)[:400]}")
    base = Path(out)
    saved: list[str] = []
    for index, url in enumerate(urls):
        requested = base if index == 0 else base.with_name(f"{base.stem}-{index + 1}{base.suffix}")
        actual = Path(urllib.parse.urlparse(url).path).suffix.lower()
        if actual and requested.suffix.lower() != actual:
            print(f"note: Higgsfield returned {actual}; saving with that extension", file=sys.stderr)
            requested = requested.with_suffix(actual)
        saved.append(str(download(url, requested).resolve()))
    return saved


def parse_input_pairs(pairs: list[str] | None, json_file: str | None) -> dict[str, Any]:
    payload: dict[str, Any] = {}
    if json_file:
        loaded = json.loads(Path(json_file).read_text())
        if not isinstance(loaded, dict):
            raise HiggsfieldError("--input-json must contain a JSON object.")
        payload.update(loaded)
    for pair in pairs or []:
        if "=" not in pair:
            raise HiggsfieldError(f"--input expects key=value, got {pair!r}")
        name, raw = pair.split("=", 1)
        try:
            payload[name] = json.loads(raw)
        except ValueError:
            payload[name] = raw
    return payload


def load_checkpoint(path: Path) -> dict[str, Any]:
    try:
        data = json.loads(path.read_text())
    except FileNotFoundError as exc:
        raise HiggsfieldError(f"Checkpoint not found: {path}") from exc
    if not isinstance(data, dict) or data.get("provider") != "higgsfield" or not data.get("request_id"):
        raise HiggsfieldError(f"{path} is not a Higgsfield checkpoint with a request_id.")
    return data


def write_checkpoint(path: Path | None, data: dict[str, Any]) -> None:
    if path is None:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + ".tmp")
    temporary.write_text(json.dumps(data, indent=2) + "\n")
    temporary.replace(path)


def finish(record: dict[str, Any], credentials: str, checkpoint: Path | None, timeout: float, poll_interval: float) -> int:
    status = wait_for_completion(record["status_url"], credentials, timeout, poll_interval)
    files = save_outputs(status, record["out"])
    record.update({"state": "downloaded", "files": files})
    write_checkpoint(checkpoint, record)
    for path in files:
        print(f"saved: {path}")
    return 0


def cmd_generate(args: argparse.Namespace) -> int:
    credentials = require_credentials(args.api_key)
    checkpoint = Path(args.checkpoint) if args.checkpoint else None
    if checkpoint and checkpoint.exists():
        raise HiggsfieldError(f"{checkpoint} already exists. Run `resume {checkpoint}` or choose a new checkpoint path.")
    payload: dict[str, Any] = {"prompt": args.prompt}
    if args.aspect_ratio:
        payload["aspect_ratio"] = args.aspect_ratio
    if args.resolution:
        payload["resolution"] = args.resolution
    if args.seed is not None:
        payload["seed"] = args.seed
    if args.image:
        value = args.image
        payload[args.image_param] = value if value.startswith("https://") else upload_image(Path(value), credentials)
    payload.update(parse_input_pairs(args.input, args.input_json))
    accepted = submit(args.model, payload, credentials)
    request_id = accepted["request_id"]
    record: dict[str, Any] = {
        "provider": "higgsfield",
        "model": args.model,
        "request_id": request_id,
        "state": "submitted",
        "status_url": accepted.get("status_url") or f"{API_BASE}/requests/{request_id}/status",
        "cancel_url": accepted.get("cancel_url") or f"{API_BASE}/requests/{request_id}/cancel",
        "out": str(Path(args.out).resolve()),
    }
    write_checkpoint(checkpoint, record)
    print(f"request_id: {request_id} model: {args.model}")
    if args.no_wait:
        print("submitted; run `resume CHECKPOINT` to wait and download.")
        return 0
    return finish(record, credentials, checkpoint, args.timeout, args.poll_interval)


def cmd_resume(args: argparse.Namespace) -> int:
    credentials = require_credentials(args.api_key)
    checkpoint = Path(args.checkpoint)
    record = load_checkpoint(checkpoint)
    if record.get("state") == "downloaded" and all(Path(path).is_file() for path in record.get("files") or []):
        for path in record["files"]:
            print(f"already saved: {path}")
        return 0
    return finish(record, credentials, checkpoint, args.timeout, args.poll_interval)


def cmd_status(args: argparse.Namespace) -> int:
    credentials = require_credentials(args.api_key)
    record = load_checkpoint(Path(args.checkpoint))
    status = safe_read_json(record["status_url"], credentials)
    print(json.dumps({"request_id": record["request_id"], "model": record["model"],
                      "status": status.get("status"), "error": status.get("error")}, indent=2))
    return 0


def cmd_probe(args: argparse.Namespace) -> int:
    print(f"HF_KEY={'SET' if get_credentials(args.api_key) else 'MISSING'}")
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="Generate Unity game images through the Higgsfield developer API.")
    commands = parser.add_subparsers(dest="command", required=True)

    probe = commands.add_parser("probe", help="Print HF_KEY=SET|MISSING.")
    probe.add_argument("--api-key", "-k")
    probe.set_defaults(handler=cmd_probe)

    generate = commands.add_parser("generate", help="Submit an image request and download the result.")
    generate.add_argument("--prompt", "-p", required=True)
    generate.add_argument("--out", "-o", required=True, help="Output file path.")
    generate.add_argument("--model", "-m", default=DEFAULT_MODEL, help=f"Endpoint id (default {DEFAULT_MODEL}).")
    generate.add_argument("--aspect-ratio", "-a", help='For example "1:1", "16:9", "3:4".')
    generate.add_argument("--resolution", "-r", help='For example "720p" or "1080p".')
    generate.add_argument("--seed", type=int)
    generate.add_argument("--image", "-i", help="Reference image: local path (uploaded) or https URL.")
    generate.add_argument("--image-param", default="image_url", help="Model input that receives --image (default image_url).")
    generate.add_argument("--input", action="append", metavar="KEY=VALUE",
                          help="Extra model input; values parse as JSON when possible. Repeatable.")
    generate.add_argument("--input-json", metavar="FILE", help="JSON object of model inputs, merged before --input.")
    generate.add_argument("--checkpoint", metavar="PATH", help="Record the accepted request here for resume.")
    generate.add_argument("--no-wait", action="store_true", help="Submit and return; finish later with resume.")
    generate.set_defaults(handler=cmd_generate)

    for name, handler, help_text in (
        ("status", cmd_status, "Print the status of a checkpointed request."),
        ("resume", cmd_resume, "Wait for a checkpointed request and download its files."),
    ):
        sub = commands.add_parser(name, help=help_text)
        sub.add_argument("checkpoint")
        sub.set_defaults(handler=handler)

    for sub in commands.choices.values():
        if sub.prog.endswith("probe"):
            continue
        sub.add_argument("--api-key", "-k", help='Credentials as "key_id:key_secret" (overrides the environment).')
        sub.add_argument("--timeout", type=float, default=600, help="Seconds to wait for completion (default 600).")
        sub.add_argument("--poll-interval", type=float, default=3, help="Seconds between status reads (default 3).")
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(sys.argv[1:] if argv is None else argv)
    try:
        return args.handler(args)
    except UncertainSubmission as exc:
        print(f"Uncertain: {exc}", file=sys.stderr)
        return EXIT_UNCERTAIN
    except HiggsfieldError as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
