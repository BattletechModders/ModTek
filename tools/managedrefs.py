#!/usr/bin/env python3
"""Create a private, compile-only NuGet package from a managed folder."""
import argparse
import hashlib
from pathlib import Path
import re
import zipfile

parser = argparse.ArgumentParser()
parser.add_argument("profile", choices=("retail", "ucu6", "ucu7", "bundle"))
parser.add_argument("managed", type=Path)
parser.add_argument("version")
parser.add_argument("output", type=Path)
parser.add_argument("--retail-managed", type=Path)
parser.add_argument("--ucu6-managed", type=Path)
args = parser.parse_args()
if not re.fullmatch(r"\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?", args.version):
    parser.error("version must be a NuGet version")
package = f"battletech-{'ucu7' if args.profile == 'bundle' else args.profile}-managedrefs"
framework = "net10.0" if args.profile in ("ucu7", "bundle") else "net472"
required = ("Assembly-CSharp.dll", "Assembly-CSharp-firstpass.dll", "Dapper.Unity.dll",
            "InControl.dll", "Mono.Data.Sqlite.dll", "Newtonsoft.Json.dll",
            "Unity.TextMeshPro.dll", "UnityEngine.dll", "UnityEngine.UI.dll")
mono_bcl = ("mscorlib.dll", "System.dll", "System.Core.dll", "System.Data.dll", "System.Xml.dll")
def gather(managed, include_mono_bcl=False):
    if managed is None:
        parser.error("bundle requires --retail-managed and --ucu6-managed")
    names = required + (mono_bcl if include_mono_bcl else ())
    files = [managed / name for name in names]
    files += sorted(managed.glob("UnityEngine.*Module.dll"))
    if len(files) == len(names) or any(not file.is_file() for file in files):
        parser.error(f"{managed} is missing a required assembly or UnityEngine modules")
    return files

groups = [(f"ref/{framework}", gather(args.managed, include_mono_bcl=args.profile in ("retail", "ucu6")))]
if args.profile == "bundle":
    groups += [("references/retail", gather(args.retail_managed, include_mono_bcl=True)),
               ("references/ucu6", gather(args.ucu6_managed, include_mono_bcl=True))]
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
    for folder, files in groups:
        for file in files:
            data = file.read_bytes()
            path = f"{folder}/{file.name}"
            archive.writestr(path, data)
            hashes.append(f"{hashlib.sha256(data).hexdigest()}\t{path}\n")
    archive.writestr("ManagedFiles.sha256.tsv", "sha256\tfile\n" + "".join(hashes))
print(f"Created {package} {args.version} with {sum(len(files) for _, files in groups)} assemblies at {args.output}")
