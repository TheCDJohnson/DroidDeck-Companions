#!/usr/bin/env python3
"""Fetches the BepInEx build that companion.json pins and unpacks BepInEx/core into loader/, to compile against."""
import hashlib, io, json, pathlib, urllib.request, zipfile

ROOT = pathlib.Path(__file__).resolve().parents[1]
item = json.loads((ROOT / "packages/ball-x-pit-ds/companion.json").read_text())["install"]["downloads"][0]
blob = urllib.request.urlopen(item["url"]).read()
if hashlib.sha256(blob).hexdigest() != item["sha256"]:
    raise SystemExit("the download does not match its sha256")
with zipfile.ZipFile(io.BytesIO(blob)) as z:
    for name in z.namelist():
        if name.replace("\\", "/").startswith("BepInEx/core/") and not name.endswith("/"):
            z.extract(name, ROOT / "loader")
print("loader/BepInEx/core is ready")
