#!/usr/bin/env python3
"""Local development server for Plushie Friends WebGL.

Modes:
  python dev.py              publish browser-wasm and serve the game
  python dev.py --no-build   serve the existing AppBundle without publishing
  python dev.py --preview    serve only the HTML/CSS/JS preview page (no WebGL build)

While serving, files under wwwroot/game/webgl/ (custom.html/css/js, game.json,
custom asset folders, etc.) override the copies in AppBundle, so design edits
show up without republishing. The server also injects a small live-reload
client into the game shell and provides /__yesod_dev_version for preview.html.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import mimetypes
import os
import signal
import subprocess
import sys
import tempfile
import time
import urllib.parse
import webbrowser
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

ROOT = Path(__file__).resolve().parent
GAME_DIR = ROOT / "wwwroot" / "game" / "webgl"
PROJECT = ROOT / "plushie-friends.csproj"

MIME_TYPES = {
    ".html": "text/html; charset=utf-8",
    ".js": "text/javascript; charset=utf-8",
    ".mjs": "text/javascript; charset=utf-8",
    ".css": "text/css; charset=utf-8",
    ".json": "application/json; charset=utf-8",
    ".wasm": "application/wasm",
    ".svg": "image/svg+xml",
    ".png": "image/png",
    ".jpg": "image/jpeg",
    ".jpeg": "image/jpeg",
    ".webp": "image/webp",
    ".gif": "image/gif",
    ".ico": "image/x-icon",
    ".woff": "font/woff",
    ".woff2": "font/woff2",
    ".ttf": "font/ttf",
    ".otf": "font/otf",
    ".mp3": "audio/mpeg",
    ".ogg": "audio/ogg",
    ".wav": "audio/wav",
}

LIVE_RELOAD_SCRIPT = """<script data-yesod-dev-reload>
(() => {
  let version = null;
  async function check() {
    try {
      const response = await fetch('/__yesod_dev_version', { cache: 'no-store' });
      if (!response.ok) return;
      const next = await response.text();
      if (version === null) version = next;
      else if (next !== version) location.reload();
    } catch {
      // Ignore transient errors while the dev server is restarting.
    }
  }
  window.setInterval(check, 500);
  check();
})();
</script>"""


def find_app_bundle() -> Path | None:
    candidates = [
        ROOT / "bin" / "Release" / "net10.0" / "browser-wasm" / "AppBundle",
        ROOT.parent / "artifacts" / "bin" / ROOT.name / "release_browser-wasm" / "AppBundle",
    ]
    existing = [c for c in candidates if (c / "index.html").is_file()]
    if not existing:
        return None
    return max(existing, key=lambda c: (c / "index.html").stat().st_mtime_ns)


def publish_browser_wasm() -> bool:
    print("Publishing browser-wasm (Release)...", flush=True)
    try:
        subprocess.run(
            [
                "dotnet",
                "publish",
                str(PROJECT),
                "-f",
                "net10.0",
                "-r",
                "browser-wasm",
                "-c",
                "Release",
                "-v:minimal",
                "--nologo",
            ],
            cwd=ROOT,
            check=True,
        )
    except FileNotFoundError:
        print("ERROR: dotnet SDK not found on PATH.", file=sys.stderr)
        return False
    except subprocess.CalledProcessError as error:
        print(f"ERROR: dotnet publish failed with exit code {error.returncode}.", file=sys.stderr)
        return False
    return True


def watched_file_signature() -> str:
    if not GAME_DIR.is_dir():
        return "empty"
    parts: list[str] = []
    for path in sorted(GAME_DIR.rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(GAME_DIR)
        if relative.parts and relative.parts[0] in ("scripts", "assets"):
            continue
        try:
            stat = path.stat()
        except OSError:
            continue
        parts.append(f"{relative.as_posix()}:{stat.st_mtime_ns}:{stat.st_size}")
    return hashlib.sha1("\n".join(parts).encode("utf-8")).hexdigest()


def pid_file_path(port: int) -> Path:
    return Path(tempfile.gettempdir()) / f"yesod-dev-{port}.pid"


def is_python_process(pid: int) -> bool:
    if pid <= 0 or pid == os.getpid():
        return False
    try:
        if os.name == "nt":
            output = subprocess.check_output(
                ["tasklist", "/FI", f"PID eq {pid}", "/FO", "CSV", "/NH"],
                text=True,
                errors="ignore",
            )
            return "python" in output.lower()
        output = subprocess.check_output(["ps", "-p", str(pid), "-o", "comm="], text=True)
        return "python" in output.lower()
    except Exception:
        return False


def terminate_process(pid: int) -> None:
    if not is_python_process(pid):
        return
    if os.name == "nt":
        subprocess.run(
            ["taskkill", "/PID", str(pid), "/T", "/F"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            check=False,
        )
    else:
        try:
            os.kill(pid, signal.SIGTERM)
        except (ProcessLookupError, PermissionError):
            pass


def read_pid_data(port: int) -> dict | None:
    path = pid_file_path(port)
    if not path.is_file():
        return None
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError, TypeError):
        return None
    if not isinstance(data, dict) or data.get("root") != str(ROOT):
        return None
    return data


def remove_pid_file(port: int, expected_pid: int | None = None) -> None:
    path = pid_file_path(port)
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        if expected_pid is None or data.get("pid") == expected_pid:
            path.unlink()
    except (OSError, ValueError, TypeError):
        pass


def stop_existing_server(port: int) -> None:
    data = read_pid_data(port)
    if data is None:
        remove_pid_file(port)
        return
    try:
        terminate_process(int(data.get("pid", 0)))
    except (TypeError, ValueError):
        pass
    time.sleep(0.15)
    remove_pid_file(port)


def write_pid_file(port: int) -> None:
    pid_file_path(port).write_text(
        json.dumps({"pid": os.getpid(), "root": str(ROOT), "port": port}),
        encoding="utf-8",
    )


class DevServer(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True

    def __init__(
        self,
        address: tuple[str, int],
        handler: type[BaseHTTPRequestHandler],
        app_bundle: Path | None,
        preview_only: bool,
    ) -> None:
        super().__init__(address, handler)
        self.app_bundle = app_bundle
        self.preview_only = preview_only


class DevHandler(BaseHTTPRequestHandler):
    server_version = "YesodDev/1.0"

    def do_GET(self) -> None:
        self._handle(send_body=True)

    def do_HEAD(self) -> None:
        self._handle(send_body=False)

    def log_message(self, format: str, *args: object) -> None:
        if args and "__yesod_dev_version" in str(args[0]):
            return
        sys.stdout.write(f"{self.address_string()} - {format % args}\n")
        sys.stdout.flush()

    def _handle(self, send_body: bool) -> None:
        path = urllib.parse.unquote(urllib.parse.urlsplit(self.path).path)

        if path == "/__yesod_dev_version":
            body = watched_file_signature().encode("utf-8")
            self._send_bytes(body, "text/plain; charset=utf-8", send_body)
            return

        if path in ("/preview", "/preview/"):
            self._redirect("/game/webgl/preview.html", send_body)
            return

        if self.server.preview_only:  # type: ignore[attr-defined]
            if path in ("/", "/index.html"):
                self._redirect("/game/webgl/preview.html", send_body)
                return
            if path.startswith("/game/webgl/"):
                if self._serve_project_file(path[len("/game/webgl/"):], send_body):
                    return
            self._not_found(send_body)
            return

        if path in ("/", "/index.html"):
            app_bundle = self.server.app_bundle  # type: ignore[attr-defined]
            if app_bundle is None:
                self._not_found(send_body)
                return
            self._serve_live_html(app_bundle / "index.html", send_body)
            return

        if path.startswith("/game/webgl/"):
            if self._serve_project_file(path[len("/game/webgl/"):], send_body):
                return

        file_path = self._bundle_file(path.lstrip("/"))
        if file_path is not None:
            self._serve_file(file_path, send_body)
            return
        self._not_found(send_body)

    def _project_webgl_file(self, relative: str) -> Path | None:
        if not relative:
            return None
        try:
            base = GAME_DIR.resolve()
            candidate = (GAME_DIR / relative).resolve()
            candidate.relative_to(base)
        except (OSError, ValueError):
            return None
        return candidate if candidate.is_file() else None

    def _bundle_file(self, relative: str) -> Path | None:
        app_bundle = self.server.app_bundle  # type: ignore[attr-defined]
        if app_bundle is None or not relative:
            return None
        try:
            base = app_bundle.resolve()
            candidate = (app_bundle / relative).resolve()
            candidate.relative_to(base)
        except (OSError, ValueError):
            return None
        return candidate if candidate.is_file() else None

    def _serve_project_file(self, relative: str, send_body: bool) -> bool:
        file_path = self._project_webgl_file(relative)
        if file_path is None:
            return False
        if file_path.suffix.lower() == ".html" and file_path.name.lower() != "custom.html":
            self._serve_live_html(file_path, send_body)
        else:
            self._serve_file(file_path, send_body)
        return True

    def _serve_live_html(self, file_path: Path, send_body: bool) -> None:
        try:
            html = file_path.read_text(encoding="utf-8")
        except OSError:
            self._not_found(send_body)
            return
        if LIVE_RELOAD_SCRIPT not in html:
            if "</body>" in html:
                html = html.replace("</body>", f"{LIVE_RELOAD_SCRIPT}\n</body>", 1)
            else:
                html += LIVE_RELOAD_SCRIPT
        self._send_bytes(html.encode("utf-8"), "text/html; charset=utf-8", send_body)

    def _serve_file(self, file_path: Path, send_body: bool) -> None:
        try:
            data = file_path.read_bytes()
        except OSError:
            self._not_found(send_body)
            return
        content_type = MIME_TYPES.get(file_path.suffix.lower())
        if content_type is None:
            content_type = mimetypes.guess_type(str(file_path))[0] or "application/octet-stream"
        self._send_bytes(data, content_type, send_body)

    def _send_bytes(self, body: bytes, content_type: str, send_body: bool) -> None:
        self.send_response(HTTPStatus.OK)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store, no-cache, must-revalidate")
        self.end_headers()
        if send_body:
            try:
                self.wfile.write(body)
            except (BrokenPipeError, ConnectionResetError):
                pass

    def _redirect(self, location: str, send_body: bool) -> None:
        self.send_response(HTTPStatus.FOUND)
        self.send_header("Location", location)
        self.send_header("Content-Length", "0")
        self.send_header("Cache-Control", "no-store")
        self.end_headers()

    def _not_found(self, send_body: bool) -> None:
        body = b"Not Found"
        self.send_response(HTTPStatus.NOT_FOUND)
        self.send_header("Content-Type", "text/plain; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        if send_body:
            self.wfile.write(body)


def main() -> int:
    parser = argparse.ArgumentParser(description="Dev server for Plushie Friends WebGL.")
    parser.add_argument("--preview", action="store_true", help="serve only the UI preview page (no build)")
    parser.add_argument("--no-build", action="store_true", help="skip dotnet publish")
    parser.add_argument("--host", default="127.0.0.1", help="listen address (default: 127.0.0.1)")
    parser.add_argument("--port", type=int, default=5199, help="listen port (default: 5199)")
    parser.add_argument("--open", action="store_true", help="open the page in the default browser")
    parser.add_argument("--stop", action="store_true", help="stop the dev server on this port")
    parser.add_argument("--app-bundle", type=Path, help="explicit AppBundle path")
    args = parser.parse_args()

    if args.stop:
        stop_existing_server(args.port)
        return 0

    stop_existing_server(args.port)
    print("Starting dev server...", flush=True)

    app_bundle: Path | None
    if args.preview:
        app_bundle = None
        if not (GAME_DIR / "preview.html").is_file():
            print(f"ERROR: Preview page not found: {GAME_DIR / 'preview.html'}", file=sys.stderr)
            return 1
    else:
        if not args.no_build:
            if not publish_browser_wasm():
                return 1
        app_bundle = args.app_bundle.resolve() if args.app_bundle else find_app_bundle()
        if app_bundle is None or not (app_bundle / "index.html").is_file():
            print(
                "ERROR: Published AppBundle was not found. Remove --no-build or run package.py first.",
                file=sys.stderr,
            )
            return 1

    try:
        server = DevServer((args.host, args.port), DevHandler, app_bundle, args.preview)
    except OSError as error:
        print(f"ERROR: Could not listen on {args.host}:{args.port}: {error}", file=sys.stderr)
        return 1

    write_pid_file(args.port)
    local_host = "127.0.0.1" if args.host in ("0.0.0.0", "::") else args.host
    if args.preview:
        url = f"http://{local_host}:{args.port}/game/webgl/preview.html"
        print(f"Serving {url} (UI preview only)", flush=True)
    else:
        url = f"http://{local_host}:{args.port}/"
        print(f"Serving {url} (game)", flush=True)

    if args.open:
        webbrowser.open(url)

    try:
        server.serve_forever(poll_interval=0.25)
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
        remove_pid_file(args.port, os.getpid())
    return 0


if __name__ == "__main__":
    sys.exit(main())
