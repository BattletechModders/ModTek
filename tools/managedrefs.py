#!/usr/bin/env python3
"""Create a private, compile-only NuGet package from a managed folder."""
import argparse
import hashlib
from pathlib import Path
import re
import zipfile

parser = argparse.ArgumentParser()
parser.add_argument("profile", choices=("retail", "ucu6", "ucu7"))
parser.add_argument("managed", type=Path)
parser.add_argument("version")
parser.add_argument("output", type=Path)
args = parser.parse_args()
if not re.fullmatch(r"\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?", args.version):
    parser.error("version must be a NuGet version")
package = f"battletech-{args.profile}-managedrefs"
framework = "net10.0" if args.profile == "ucu7" else "net472"
required = ("Assembly-CSharp.dll", "Assembly-CSharp-firstpass.dll", "Dapper.Unity.dll",
            "InControl.dll", "Mono.Data.Sqlite.dll", "Newtonsoft.Json.dll",
            "Unity.TextMeshPro.dll", "UnityEngine.dll", "UnityEngine.UI.dll")
files = [args.managed / name for name in required]
files += sorted(args.managed.glob("UnityEngine.*Module.dll"))
if len(files) == len(required) or any(not file.is_file() for file in files):
    parser.error("managed folder is missing a required assembly or UnityEngine modules")
nuspec = f'''<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd"><metadata>
<id>{package}</id><version>{args.version}</version>
<authors>BATTLETECH-Unofficial-Community-Update</authors>
<description>Private compile-time references for {args.profile}.</description>
<repository type="git" url="https://github.com/BATTLETECH-Unofficial-Community-Update/BTUCU-Internal" />
<dependencies><group targetFramework="{framework}" /></dependencies>
</metadata></package>'''
args.output.parent.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(args.output, "x", zipfile.ZIP_DEFLATED) as archive:
    archive.writestr(package + ".nuspec", nuspec)
    hashes = []
    for file in files:
        data = file.read_bytes()
        archive.writestr(f"ref/{framework}/{file.name}", data)
        hashes.append(f"{hashlib.sha256(data).hexdigest()}\t{file.name}\n")
    archive.writestr("ManagedFiles.sha256.tsv", "sha256\tfile\n" + "".join(hashes))
print(f"Created {package} {args.version} with {len(files)} assemblies at {args.output}")
