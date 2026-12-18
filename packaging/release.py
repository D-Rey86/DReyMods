"""Build the source, self-contained Windows x64 ZIP and bundling kit."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import tempfile
import zipfile

root = Path(__file__).resolve().parents[1]
version = "1.2.0"
runtime = "10.0.16"
prefix = f"D-Rey-Mods-v{version}"

def run(*args):
    subprocess.run(args, cwd=root, check=True)

def archive(folder, filename, prefix):
    with zipfile.ZipFile(filename,"x",zipfile.ZIP_DEFLATED,compresslevel=6) as z:
        for p in sorted(folder.rglob("*")):
            if p.is_file():
                z.write(p,prefix+"/"+p.relative_to(folder).as_posix())
    with zipfile.ZipFile(filename) as z:
        if z.testzip() is not None:
            raise ValueError("Corrupt release archive")

def build(out):
    if out.exists() and any(out.iterdir()):
        raise ValueError("Choose a fresh output directory")
    out.mkdir(exist_ok=True,parents=True)
    sdk=Path(shutil.which("dotnet")).parent
    if subprocess.check_output(["dotnet","--version"],cwd=root,text=True).strip()!="10.0.405":
        raise ValueError("Use the pinned .NET SDK 10.0.405 for v1.2.0")
    cache=Path(os.environ.get("NUGET_PACKAGES",Path.home()/".nuget/packages"))
    with tempfile.TemporaryDirectory(dir=out,prefix="build-") as scratch:
        work=Path(scratch)
        src=work/"source"
        src.mkdir()
        for pattern in ("LICENSE","README.md","catalog/games.json","docs/*.txt","packaging/*.py","packaging/*.md",
                        "src/*.cs","src/*.csproj","src/catalog.json","src/DR.ico","src/Art/*.png",
                        "src/Metro/*.ps1","src/Metro/LICENSE.txt","src/Metro/*.py","src/Metro/releases.json.gz"):
            for p in root.glob(pattern):
                dest=src/p.relative_to(root)
                dest.parent.mkdir(parents=True,exist_ok=True)
                shutil.copyfile(p,dest)
        source=out/(prefix+"-source.zip")
        archive(src,source,prefix+"-source")
        app=work/"app"
        # Compile only files present in the source distribution.
        run("dotnet","publish",str(src/"src/DReyMods.csproj"),"-c","Release","-r","win-x64",
            "--self-contained","true","-o",str(app),"-p:ContinuousIntegrationBuild=true")
        if any(p.name in ("Data","Included","obj","bin") or p.suffix in (".pdb",".path",".zip",".log") for p in app.rglob("*")):
            raise ValueError("Unexpected private or build files")
        if not all((app/n).is_file() for n in ("DReyMods.exe","DReyMods.dll","coreclr.dll","PresentationFramework.dll","Metro/LICENSE.txt")):
            raise ValueError("Incomplete publish")
        if ("Microsoft.NETCore.App.Runtime.win-x64/"+runtime).lower() not in (app/"DReyMods.deps.json").read_text().lower():
            raise ValueError("Unexpected .NET runtime")
        (app/"Source").mkdir()
        shutil.copyfile(source,app/"Source"/source.name)
        for n in ("START-HERE.txt","NOTICES.txt"):
            shutil.copyfile(root/"docs"/n,app/n)
        shutil.copyfile(root/"LICENSE",app/"LICENSE.txt")
        licenses=app/"Licenses"
        licenses.mkdir()
        net=cache/"microsoft.netcore.app.runtime.win-x64"/runtime
        desktop=cache/"microsoft.windowsdesktop.app.runtime.win-x64"/runtime
        for f,n in [(net/"LICENSE.TXT","dotnet-MIT.txt"),(desktop/"LICENSE","WindowsDesktop-MIT.txt"),
                    (net/"THIRD-PARTY-NOTICES.TXT","dotnet-notices.txt"),(sdk/"ThirdPartyNotices.txt","Microsoft-notices.txt")]:
            shutil.copyfile(f,licenses/n)
        files = {p.relative_to(app).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest().upper()
                 for p in sorted(app.rglob("*")) if p.is_file()}
        (app/"LauncherFiles.json").write_text(json.dumps({"Tag":"v"+version,"Files":files},indent=2),encoding="utf-8")
        run(str(app/"DReyMods.exe"),"--verify-launcher","v"+version)
        archive(app,out/(prefix+"-win-x64.zip"),"D-Rey Mods")
        for f in ("bundle.py","HANDOFF.md","register_game.py","NEW-GAMES.md"):
            shutil.copyfile(root/"packaging"/f,out/f)
    lines=[]
    for f in sorted(out.iterdir()):
        with f.open("rb") as stream:
            lines.append(hashlib.file_digest(stream,"sha256").hexdigest()+"  "+f.name)
    (out/"SHA256SUMS.txt").write_text("\n".join(lines)+"\n",encoding="ascii")

if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    build(parser.parse_args().output.resolve())
