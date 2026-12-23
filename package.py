"""
Usage:
  python package.py              build WebGL bundle and create zip
  python package.py --upload     build, zip, and push to itch.io via butler
  python package.py --no-build --upload
                                 reuse existing AppBundle and upload

Web content lives under wwwroot/game/webgl/ (scripts, assets, game.json).
The web runtime shell, core stdlib and game content are embedded in the
published browser-wasm AppBundle.
"""

from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path


def run(cmd: list[str], cwd: Path | None = None, check: bool = True) -> subprocess.CompletedProcess:
    """Run a command and return the result. Prints the command for visibility."""
    print(f"> {' '.join(cmd)}")
    return subprocess.run(cmd, cwd=cwd, check=check)


def read_game_manifest(manifest: Path) -> tuple[str | None, str | None, str | None]:
    """Read id, title, and itch target from game.json."""
    if not manifest.is_file():
        return None, None, None
    try:
        with manifest.open(encoding="utf-8") as f:
            data = json.load(f)
        return data.get("id"), data.get("title"), data.get("itch")
    except (json.JSONDecodeError, OSError) as e:
        print(f"WARNING: Could not parse {manifest}: {e}")
        return None, None, None


def create_zip(source_dir: Path, zip_path: Path) -> None:
    """Create a zip of the *contents* of source_dir (AppBundle at zip root)."""
    zip_path.parent.mkdir(parents=True, exist_ok=True)
    if zip_path.exists():
        zip_path.unlink()

    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
        for item in source_dir.rglob("*"):
            if item.is_file():
                arcname = item.relative_to(source_dir)
                zf.write(item, arcname)


def find_app_bundle(script_dir: Path) -> Path | None:
    """Locate the published browser-wasm AppBundle."""
    candidates = [
        script_dir / "bin" / "Release" / "net10.0" / "browser-wasm" / "AppBundle",
        script_dir.parent / "artifacts" / "bin" / script_dir.name / "release_browser-wasm" / "AppBundle",
    ]
    for candidate in candidates:
        if (candidate / "index.html").is_file():
            return candidate
    return None


def main() -> int:
    parser = argparse.ArgumentParser(
        description="Package a YesodScript WebGL game for itch.io (browser-wasm)."
    )
    parser.add_argument(
        "--upload",
        action="store_true",
        help="Push the zip to itch.io with butler using the itch target in game.json.",
    )
    parser.add_argument(
        "--no-build",
        action="store_true",
        help="Skip dotnet publish and reuse the existing AppBundle.",
    )
    args = parser.parse_args()

    script_dir = Path(__file__).resolve().parent
    project = script_dir / "plushie-friends.csproj"
    game_dir = script_dir / "wwwroot" / "game" / "webgl"
    manifest = game_dir / "game.json"
    dist_dir = script_dir / "dist"

    game_id, game_title, itch_target = read_game_manifest(manifest)
    if not game_id:
        game_id = project.stem
    if not game_title:
        game_title = game_id

    if itch_target and ":" not in itch_target:
        itch_target = f"{itch_target}:html5"

    zip_name = f"{game_id}-web.zip"
    zip_path = dist_dir / zip_name
    config = "Release"

    print("=" * 40)
    print(" YesodScript WebGL - itch.io package")
    print("=" * 40)
    print(f" Game:   {game_id}")
    print(f" Title:  {game_title}")
    print(f" Itch:   {itch_target or '(none)'}")
    print(f" Zip:    {zip_path}")
    print()

    if not project.is_file():
        print(f"ERROR: Project file not found: {project}")
        return 1

    if not args.no_build:
        if not shutil.which("dotnet"):
            print("ERROR: dotnet SDK not found on PATH.")
            return 1

        print("[1/4] Publishing browser-wasm (WebGL) build...")
        try:
            run(
                [
                    "dotnet",
                    "publish",
                    str(project),
                    "-f",
                    "net10.0",
                    "-r",
                    "browser-wasm",
                    "-c",
                    config,
                ],
                cwd=script_dir,
            )
        except subprocess.CalledProcessError:
            print()
            print("ERROR: Publish failed.")
            return 1
        print()
    else:
        print("[1/4] Skipping build (--no-build).")
        print()

    print("[2/4] Validating AppBundle...")
    app_bundle = find_app_bundle(script_dir)
    if app_bundle is None:
        print("ERROR: Published AppBundle was not found.")
        print("Expected one of:")
        print(f"  {script_dir / 'bin' / 'Release' / 'net10.0' / 'browser-wasm' / 'AppBundle'}")
        print(f"  {script_dir.parent / 'artifacts' / 'bin' / script_dir.name / 'release_browser-wasm' / 'AppBundle'}")
        return 1

    if not (app_bundle / "index.html").is_file():
        print("ERROR: index.html missing from AppBundle.")
        return 1
    if not (app_bundle / "_framework").is_dir():
        print("ERROR: _framework folder missing from AppBundle.")
        return 1
    if not (app_bundle / "game" / "webgl" / "game.json").is_file():
        print("ERROR: game/webgl/game.json missing from AppBundle.")
        return 1
    print(f"AppBundle: {app_bundle}")
    print()

    print("[3/4] Creating zip for itch.io...")
    try:
        create_zip(app_bundle, zip_path)
    except Exception as e:
        print(f"ERROR: Failed to create zip: {e}")
        return 1
    print()

    print("[4/4] Done.")
    print()
    print(f"AppBundle: {app_bundle}")
    print(f"Zip:       {zip_path}")
    print()
    print("itch.io upload tips:")
    print("  - Upload is an HTML5 / 'Playable in Browser' build")
    if itch_target:
        print(f'  - Manual butler command: butler push "{zip_path}" {itch_target}')
        page_target = itch_target.split(":", 1)[0]
        if "/" in page_target:
            user, game = page_target.split("/", 1)
            print(f"  - Page: https://{user}.itch.io/{game}")
        print("  - After the first push, set the channel kind to HTML5 in the itch.io Edit game page.")
    print()

    if args.upload:
        if itch_target:
            if shutil.which("butler"):
                try:
                    run(["butler", "push", str(zip_path), itch_target])
                except subprocess.CalledProcessError:
                    print("WARNING: butler push failed.")
                    return 1
            else:
                print("SKIP upload: butler not found on PATH.")
                print("Install butler: https://itch.io/docs/butler/")
        else:
            print("SKIP upload: no itch target in game.json")

    return 0


if __name__ == "__main__":
    sys.exit(main())
