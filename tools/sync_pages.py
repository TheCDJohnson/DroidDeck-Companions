#!/usr/bin/env python3
"""Copies shared/page into both packages, or with --check fails if a copy differs."""
import pathlib, sys
root = pathlib.Path(__file__).resolve().parents[1]
bad = 0
for pkg in ("hollow-knight-ds", "silksong-ds"):
    for src in sorted((root / "shared/page").iterdir()):
        to = root / "packages" / pkg / "page" / src.name
        if "--check" in sys.argv: bad += not to.exists() or to.read_bytes() != src.read_bytes()
        else: to.write_bytes(src.read_bytes())
sys.exit("The packages' pages differ from shared/page: run tools/sync_pages.py" if bad else 0)
