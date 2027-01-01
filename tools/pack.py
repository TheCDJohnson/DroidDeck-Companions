#!/usr/bin/env python3
"""Zips a package folder into <id>-<version>.ddcompanion, leaving out preview/ and dotfiles.

    python tools/pack.py packages/isaac-duo [--out dist]
"""
import argparse
import json
import pathlib
import zipfile


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package")
    parser.add_argument("--out", default="dist")
    args = parser.parse_args()
    root = pathlib.Path(args.package)
    manifest = json.loads((root / "companion.json").read_text(encoding="utf-8"))
    out = pathlib.Path(args.out) / f"{manifest['id']}-{manifest['version']}.ddcompanion"
    out.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as archive:
        for file in sorted(root.rglob("*")):
            rel = file.relative_to(root)
            if file.is_file() and rel.parts[0] != "preview" and not any(p.startswith(".") for p in rel.parts):
                archive.write(file, rel.as_posix())
    print(out)


if __name__ == "__main__":
    main()
