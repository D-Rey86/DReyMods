"""Rebuild the historical Metro index from the original catalogued GitHub ZIPs."""
import gzip
import hashlib
import json
from pathlib import Path
import sys
from zipfile import ZipFile

here = Path(__file__).resolve().parent
packages = Path(sys.argv[1])
builds = {}
for entry in json.loads((here.parent / "catalog.json").read_text(encoding="utf-8-sig")):
    if entry["Id"] != 0:
        continue
    path = packages / entry["Name"]
    with path.open("rb") as file:
        digest = hashlib.file_digest(file, "sha256").hexdigest().upper()
    if path.stat().st_size != entry["Size"] or digest != entry["Sha"]:
        raise ValueError(f"Release checksum mismatch: {path.name}")
    with ZipFile(path) as archive:
        manifest = json.loads(archive.read("payload-manifest.json").decode("utf-8-sig"))
        files = {x["path"].replace("/", "\\"): x["sha256"].upper() for x in manifest["files"]}
        actual = {}
        for name in archive.namelist():
            if name.startswith("Payload/") and not name.endswith("/"):
                with archive.open(name) as stream:
                    actual[name[8:].replace("/", "\\")] = hashlib.file_digest(stream, "sha256").hexdigest().upper()
        if len(files) != len(manifest["files"]) or files != actual:
            raise ValueError(f"Payload mismatch: {path.name}")
        builds[entry["Tag"]] = {"Release": manifest["release"], "Files": files}

if not builds:
    raise ValueError("Empty Metro release index")
payload = json.dumps(builds, sort_keys=True, separators=(",", ":")).encode()
(here / "releases.json.gz").write_bytes(gzip.compress(payload, mtime=0))
