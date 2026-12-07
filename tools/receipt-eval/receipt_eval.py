#!/usr/bin/env python3
"""Reads receipt photos with the same request the app sends to Ollama, to try prompt/model/setting changes by hand.

Uses the instruction and schema files the server embeds (server/MyGroceries.Api/Features/Receipts/Services) and
mirrors the client's photo downsizing (src/features/receipts/downsizePhoto.ts). Needs only Pillow.
"""
import argparse
import base64
import io
import json
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

from PIL import Image, ImageOps

REPO = Path(__file__).resolve().parents[2]
READER_DIR = REPO / "server" / "MyGroceries.Api" / "Features" / "Receipts" / "Services"
EXTENSIONS = {".jpg", ".jpeg", ".png", ".webp"}
MAX_EDGE = 2000  # MAX_PHOTO_EDGE in downsizePhoto.ts
JPEG_QUALITY = 85  # 0.85 in downsizePhoto.ts


def downsize(path: Path) -> bytes:
    """As the client does: upright by EXIF, longest edge at most MAX_EDGE (never enlarged), always re-encoded as JPEG."""
    with Image.open(path) as opened:
        image = ImageOps.exif_transpose(opened).convert("RGB")
    scale = min(1, MAX_EDGE / max(image.size))
    if scale < 1:
        image = image.resize((round(image.width * scale), round(image.height * scale)), Image.LANCZOS)
    out = io.BytesIO()
    image.save(out, "JPEG", quality=JPEG_QUALITY)
    return out.getvalue()


def read(url: str, model: str, instructions: str, schema: dict, num_ctx: int, num_predict: int, jpeg: bytes, timeout: float) -> dict:
    body = {
        "model": model,
        "messages": [
            {"role": "system", "content": instructions},
            {"role": "user", "content": "Read this receipt.", "images": [base64.b64encode(jpeg).decode("ascii")]},
        ],
        "stream": False,
        "format": schema,
        "options": {"temperature": 0, "num_ctx": num_ctx, "num_predict": num_predict},
    }
    request = urllib.request.Request(
        url.rstrip("/") + "/api/chat", json.dumps(body).encode("utf-8"), {"Content-Type": "application/json"})
    with urllib.request.urlopen(request, timeout=timeout) as response:
        return json.load(response)


def main() -> int:
    ap = argparse.ArgumentParser(description="Read receipt photos with a local Ollama vision model, as the app does.")
    ap.add_argument("photos", type=Path, help="folder of .jpg/.jpeg/.png/.webp receipt photos")
    ap.add_argument("out", type=Path, help="folder for the <photo>.json results (outside the repo)")
    ap.add_argument("--ollama", default="http://127.0.0.1:11435", help="Ollama base URL (default %(default)s)")
    ap.add_argument("--model", default="qwen2.5vl:7b", help="model (default %(default)s, the app's Ollama:Model)")
    ap.add_argument("--num-ctx", type=int, default=16384, help="context length (default %(default)s, Ollama:ContextLength)")
    ap.add_argument("--num-predict", type=int, default=4096, help="answer length (default %(default)s, Ollama:AnswerLength)")
    ap.add_argument("--timeout", type=float, default=600, help="seconds to wait for one read (default %(default)s)")
    args = ap.parse_args()

    photos_dir, out_dir = args.photos.resolve(), args.out.resolve()
    if not photos_dir.is_dir():
        ap.error(f"{photos_dir} is not a folder")
    if out_dir == REPO or REPO in out_dir.parents:
        ap.error("the output folder must be outside the repo: results contain receipt contents and must never be committed")

    instructions = (READER_DIR / "ReceiptReadingInstructions.txt").read_text(encoding="utf-8").rstrip()
    schema = json.loads((READER_DIR / "ReceiptReadingSchema.json").read_text(encoding="utf-8"))
    photos = sorted(p for p in photos_dir.iterdir() if p.suffix.lower() in EXTENSIONS)
    if not photos:
        ap.error(f"no photos found in {photos_dir}")
    out_dir.mkdir(parents=True, exist_ok=True)

    for photo in photos:
        result: dict = {"photo": photo.name}
        started = time.monotonic()
        try:
            answer = read(args.ollama, args.model, instructions, schema, args.num_ctx, args.num_predict, downsize(photo), args.timeout)
            result["seconds"] = round(time.monotonic() - started, 1)
            content = (answer.get("message") or {}).get("content") or ""
            result.update(content=content, done_reason=answer.get("done_reason"),
                          prompt_eval_count=answer.get("prompt_eval_count"), eval_count=answer.get("eval_count"))
            try:
                result["parsed"] = json.loads(content)
            except json.JSONDecodeError:
                pass
        except (urllib.error.URLError, OSError, ValueError) as ex:
            result["seconds"] = round(time.monotonic() - started, 1)
            result["error"] = f"{type(ex).__name__}: {ex}"
        (out_dir / f"{photo.name}.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")

        parsed = result.get("parsed")
        if "error" in result:
            status = "error " + result["error"]
        elif isinstance(parsed, dict):
            status = f"lines={len(parsed.get('lines') or [])} total={parsed.get('total')} itemCount={parsed.get('itemCount')}"
        else:
            status = "answer did not parse as JSON"
        print(f"{photo.name}: {result['seconds']}s done={result.get('done_reason')} prompt_tokens={result.get('prompt_eval_count')} "
              f"answer_tokens={result.get('eval_count')} {status}", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
