"""Wrap an unchanged player ZIP with a verified D-Rey Mods release. Windows, Python 3.11+."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import re
import subprocess
import tempfile
import zipfile

ROOT = "D-Rey Mods/"
LAUNCHER = "D-Rey-Mods-v1.2.0-win-x64.zip"
RULES = [
    ("Metro2033ReduxVR", r"Metro2033ReduxVR-v(\d+\.\d+\.\d+(?:-beta\.\d+)?)"),
    ("SupermarketSimulatorVR", r"SupermarketSimulatorVR-(\d+\.\d+\.\d+)"),
    ("CulticVR", r"CulticVR-(\d+\.\d+\.\d+)-windows-x64"),
    ("IKnowAGuyVR", r"IKnowAGuyVR-(?:VR|Companion)-(\d+\.\d+\.\d+)"),
    ("PlanetCoaster2VR", r"PC2VR-v(\d+\.\d+\.\d+(?:-beta\.\d+)?)"),
]

def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def require(ok, reason):
    if not ok:
        raise ValueError(reason)

def describe(mod, listing=None):
    rules = RULES if listing is None else [(listing["Repo"],re.escape(listing["Repo"])+r"-v(\d+\.\d+\.\d+)")]
    for repo, pattern in rules:
        match = re.fullmatch(pattern + r"\.zip", mod.name, flags=re.ASCII)
        if match:
            break
    else:
        raise ValueError("Expected the correctly named, original player ZIP.")
    require(0 < mod.stat().st_size < 1073741824, "ZIP must be under 1 GiB")
    with zipfile.ZipFile(mod) as z:
        names = z.namelist()
        require(not any(re.search(r"(^|/)(DReyMods\.exe|D-Rey Mods|\.git|Recovery-[0-9a-f]{32})(/|$)", n, re.I) for n in names),
                "Player ZIP already contains launcher, recovery files or repository metadata")
        prefix = mod.stem + "/" if repo == "IKnowAGuyVR" else ""
        require(prefix+"README.md" in names, "Missing mod README.md")
        guide = z.getinfo(prefix+"README.md")
        vest = False
        if guide.file_size <= 1048576 and "-Companion-" not in mod.name:
            vest = any(line.strip().lower() == "bhaptics: yes"
                       for line in z.read(guide).decode("utf-8-sig", errors="replace").splitlines())
        if repo == "IKnowAGuyVR":
            require(prefix+"MANUAL-INSTALL.md" in names, "Missing manual guide")
    return dict(Vest=vest, Repository=repo, Tag="v"+match[1], Companion="-Companion-" in mod.name,
                Name=mod.name, Sha256=sha(mod).upper(), Size=mod.stat().st_size)

def build(mod, out, kit, catalog=None):
    app = kit / LAUNCHER
    reference = [l.split()[0] for l in (kit/"SHA256SUMS.txt").read_text().splitlines()
                 if l.endswith("  "+LAUNCHER)]
    require(reference == [sha(app)], "Use the untouched launcher release and matching checksums.")
    listing=None
    if catalog:
        data=json.loads(catalog.read_text(encoding="utf-8-sig"))
        require(data["Schema"]==1,"Unsupported catalog")
        matches=[g for g in data["Games"] if any(g["Repo"]+"-"+r["Tag"]+".zip"==mod.name for r in g["Releases"])]
        require(len(matches)==1,"Register the game and version first.")
        listing=matches[0]
    meta = describe(mod,listing)
    out.mkdir(parents=True, exist_ok=True)
    result = out / (mod.stem+"-with-D-Rey-Mods-v1.2.0.zip")
    digest = result.with_suffix(".zip.sha256")
    require(not result.exists() and not digest.exists(), "Output already exists. Use a clean output folder.")
    with tempfile.TemporaryDirectory(dir=out,prefix="dr-") as d:
        work = Path(d)
        pending = work / "bundle.zip"
        with zipfile.ZipFile(app) as base, zipfile.ZipFile(pending,"w",compression=zipfile.ZIP_DEFLATED,compresslevel=6) as dest:
            for name in base.namelist():
                require(name.startswith(ROOT) and not name.startswith((ROOT+"Data/",ROOT+"Included/")) and
                        ".." not in name.split("/") and "\\" not in name and ":" not in name, "Unexpected launcher layout")
                dest.writestr(name,base.read(name))
            if listing:
                dest.writestr(ROOT+"Included/games.json",json.dumps(dict(Schema=1,Games=[listing])))
            dest.write(mod,ROOT+"Included/"+mod.name,compress_type=zipfile.ZIP_STORED)
            dest.writestr(ROOT+"Included/package.json",json.dumps(meta,indent=2))
        with zipfile.ZipFile(pending) as check:
            check.extractall(work)
        folder = work/"D-Rey Mods"
        require(sha(folder/"Included"/mod.name)==meta["Sha256"].lower()==sha(mod),"Inner ZIP changed")
        if catalog:
            verified = subprocess.run([str(folder/"DReyMods.exe"),"--verify-catalog",str(catalog.resolve())],
                                      cwd=folder,creationflags=subprocess.CREATE_NO_WINDOW,timeout=60)
            require(verified.returncode==0,"Launcher rejected the complete catalog. Check IDs, paths and release history.")
        status = subprocess.run([str(folder/"DReyMods.exe"),"--verify-bundle"],cwd=folder,
                                creationflags=subprocess.CREATE_NO_WINDOW,timeout=300).returncode
        require(status==0,f"Launcher rejected this bundle ({status}). Check name, version, digest and payload layout.")
        require(not (folder/"Data").exists(),"Verification created personal data")
        checksum=sha(pending)
        pending.rename(result)
        digest.write_text(checksum+"  "+result.name+"\n",encoding="ascii")
        print(meta["Repository"],meta["Tag"],"verified",result,checksum)

if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player_zip",type=Path)
    parser.add_argument("output_folder",type=Path)
    parser.add_argument("--catalog",type=Path,help="games.json for a new Steam game")
    args=parser.parse_args()
    build(args.player_zip.resolve(strict=True),args.output_folder.resolve(),Path(__file__).resolve().parent,args.catalog)
