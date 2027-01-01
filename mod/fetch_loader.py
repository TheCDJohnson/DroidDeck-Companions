#!/usr/bin/env python3
"""Downloads the mod loader the package installs and unpacks it to loader/, to build the mod against it."""
import hashlib
import io
import json
import pathlib
import urllib.request
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[1]
item = json.loads((ROOT / "packages/silksong-ds/companion.json").read_text(encoding="utf-8"))["install"]["downloads"][0]
request = urllib.request.Request(item["url"], headers={"User-Agent": "Mozilla/5.0"})
blob = urllib.request.urlopen(request, timeout=60).read()
assert hashlib.sha256(blob).hexdigest() == item["sha256"], "the loader download does not match its sha256"
with zipfile.ZipFile(io.BytesIO(blob)) as z:
    for name in z.namelist():
        if name.startswith(item["from"] + "/BepInEx/core/") and name.endswith(".dll"):
            to = ROOT / "loader" / name[len(item["from"]) + 1:]
            to.parent.mkdir(parents=True, exist_ok=True)
            to.write_bytes(z.read(name))
print("loader ready")
