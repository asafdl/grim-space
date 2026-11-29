#!/usr/bin/env python3
"""Render a transparent, top-down ship wireframe using the project's Godot renderer.

Requires a graphical display and Godot 4 .NET (godot-mono, godot, or $GODOT).
The model must be imported by Godot and located inside this project.

Usage:
  python3 scripts/render-ship-wireframe.py assets/models/ships/spaceship.glb fighter.png
  python3 scripts/render-ship-wireframe.py ship.glb ship.png --rotate 180 0 0 --size 512
"""

from __future__ import annotations

import argparse
import math
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path


PROJECT = Path(__file__).resolve().parent.parent
RENDERER = "res://scripts/render_ship_wireframe.gd"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("model", type=Path, help="Godot-imported model inside the project")
    parser.add_argument("output", type=Path, help="output PNG")
    parser.add_argument("--size", type=int, default=1024, help="square image size in pixels (default: 1024)")
    parser.add_argument("--rotate", type=float, nargs=3, metavar=("X", "Y", "Z"), default=(0, 0, 0),
                        help="model rotation in degrees before the top-down render")
    parser.add_argument("--force", action="store_true", help="replace an existing output file")
    args = parser.parse_args()

    model = args.model.resolve()
    output = args.output.resolve()
    if not model.is_file():
        parser.error(f"model file does not exist: {model}")
    try:
        resource = "res://" + model.relative_to(PROJECT).as_posix()
    except ValueError:
        parser.error("model must be inside the project")
    if output.suffix.lower() != ".png":
        parser.error("output must have a .png extension")
    if output == model:
        parser.error("output must not overwrite the model")
    if not output.parent.is_dir():
        parser.error(f"output directory does not exist: {output.parent}")
    if output.exists() and not output.is_file():
        parser.error(f"output is not a regular file: {output}")
    if output.exists() and not args.force:
        parser.error(f"output already exists (use --force to replace it): {output}")
    if args.size <= 0:
        parser.error("size must be positive")
    if not all(math.isfinite(angle) for angle in args.rotate):
        parser.error("rotations must be finite numbers")

    godot = os.environ.get("GODOT") or shutil.which("godot-mono") or shutil.which("godot")
    if not godot:
        parser.error("Godot 4 .NET not found; set GODOT to its executable")
    try:
        version = subprocess.run([godot, "--version"], check=True, capture_output=True, text=True)
    except (OSError, subprocess.CalledProcessError) as error:
        parser.error(f"could not run Godot: {error}")
    if not version.stdout.startswith("4.") or ".mono." not in version.stdout:
        parser.error("Godot 4 .NET is required")

    with tempfile.NamedTemporaryFile(prefix=".wireframe-", suffix=".png", dir=output.parent, delete=False) as temp:
        temporary = Path(temp.name)
    try:
        command = [
            godot, "--path", str(PROJECT), "--script", RENDERER, "--",
            resource, str(temporary), str(args.size), *(str(angle) for angle in args.rotate),
        ]
        result = subprocess.run(command)
        if result.returncode:
            print(f"error: Godot renderer failed with exit code {result.returncode}", file=sys.stderr)
            return result.returncode
        if temporary.stat().st_size == 0:
            print("error: Godot renderer did not produce an image", file=sys.stderr)
            return 1
        if args.force:
            os.replace(temporary, output)
        else:
            os.link(temporary, output)
        print(f"Saved wireframe: {output}")
        return 0
    finally:
        temporary.unlink(missing_ok=True)


if __name__ == "__main__":
    sys.exit(main())
