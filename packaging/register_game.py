"""Add a stable D-Rey86 Steam mod to a local games.json. Never publishes."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import tempfile
import zipfile

def require(value, message):
    if not value:
        raise ValueError(message)

def digest(stream):
    return hashlib.file_digest(stream,"sha256").hexdigest().upper()

def register(a):
    match=re.fullmatch(r"([A-Za-z][A-Za-z0-9_-]{1,63})-(v(?:0|[1-9]\d{0,4})(?:\.(?:0|[1-9]\d{0,4})){2})\.zip",a.zip.name,re.ASCII)
    require(match,"Use Repo-v1.0.0.zip with a stable three-part version")
    repo,tag=match.groups()
    raw=a.catalog.read_bytes()
    data=json.loads(raw.decode("utf-8-sig"))
    require(data["Schema"]==1,"Unsupported schema")
    games=data["Games"]
    game=next((g for g in games if g["Repo"]==repo),None)
    if game is None:
        require(all([a.name,a.steam,a.exe,a.key,a.requirements,a.info]),"Supply all game fields for the first version")
        require(all(g["Steam"]!=a.steam and g["Repo"].lower()!=repo.lower() for g in games),"Duplicate Steam ID or repository")
        game=dict(Repo=repo,Name=a.name,Steam=a.steam,Exe=a.exe,Key=a.key,Requirements=a.requirements,Info=a.info,Releases=[])
        games.append(game)
    else:
        for field in ("Name","Steam","Exe","Key","Requirements","Info"):
            value=getattr(a,field.lower())
            require(value is None or value==game[field],"Metadata conflict for "+field)
    require(0<a.zip.stat().st_size<1073741824,"ZIP must be under 1 GiB")
    with zipfile.ZipFile(a.zip) as z:
        names=z.namelist()
        require("README.md" in names and "payload/"+game["Key"] in names,"Missing README.md or key DLL")
        require(len(names)==len(set(n.lower() for n in names)) and len(names)<=16384,"Duplicate or excessive entries")
        require(sum(e.file_size for e in z.infolist())<2500000000,"Archive too large")
        with z.open("payload/"+game["Key"]) as stream:
            key=digest(stream)
    with a.zip.open("rb") as stream:
        release=dict(Tag=tag,Sha=digest(stream),Key=key,Size=a.zip.stat().st_size)
    for other in game["Releases"]:
        if other==release:
            print("Already registered",repo,tag)
            return
        require(other["Tag"]!=tag and other["Key"]!=key,"Version and key DLL must both be unique")
    game["Releases"].append(release)
    result=(json.dumps(data,indent=2)+"\n").encode()
    require(len(result)<=1048576,"Catalog too large")
    with tempfile.NamedTemporaryFile(dir=a.catalog.parent,delete=False) as f:
        f.write(result)
    try:
        require(a.catalog.read_bytes()==raw,"Catalog changed during registration. Re-run after merging.")
        os.replace(f.name,a.catalog)
    finally:
        Path(f.name).unlink(missing_ok=True)
    print("Registered locally",repo,tag,"- run bundle.py with --catalog before publishing")

if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("catalog",type=Path)
    p.add_argument("zip",type=Path)
    for field in ["name","steam","exe","key","requirements","info"]:
        p.add_argument("--"+field,type=int if field=="steam" else str)
    register(p.parse_args())
