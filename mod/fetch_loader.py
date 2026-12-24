#!/usr/bin/env python3
"""Fetches the BepInEx build that companion.json pins and unpacks BepInEx/core into loader/, to compile against."""
import hashlib, io, json, pathlib, urllib.request, zipfile

ROOT = pathlib.Path(__file__).resolve().parents[1]
item = json.loads((ROOT / "packages/vampire-survivors-ds/companion.json").read_text())["install"]["downloads"][0]
blob = urllib.request.urlopen(urllib.request.Request(item["url"], headers={"User-Agent": "Mozilla/5.0"})).read()
if hashlib.sha256(blob).hexdigest() != item["sha256"]:
    raise SystemExit("the download does not match its sha256")
with zipfile.ZipFile(io.BytesIO(blob)) as z:
    for name in z.namelist():
        at = name.replace("\\", "/").removeprefix("BepInExPack/")
        if at.startswith("BepInEx/core/") and not at.endswith("/"):
            out = ROOT / "loader" / at
            out.parent.mkdir(parents=True, exist_ok=True)
            out.write_bytes(z.read(name))
print("loader/BepInEx/core is ready")
