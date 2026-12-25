"""Validate DalamudPackager output and create a matching custom repo feed."""
import argparse
import json
import re
import shutil
import time
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parent.parent
PLUGIN = "QuestCompass"
API_LEVEL = 15

def prepare(project, package, output, repository):
    version = ET.parse(project).findtext("./PropertyGroup/Version")
    if not version or not re.fullmatch(r"\d+\.\d+\.\d+\.\d+", version):
        raise ValueError("QuestCompass.csproj must contain a four-part Version.")
    with ZipFile(package) as archive:
        bad_file = archive.testzip()
        if bad_file is not None:
            raise ValueError(f"Corrupt ZIP member: {bad_file}")
        names = archive.namelist()
        for filename in (f"{PLUGIN}.dll", f"{PLUGIN}.json"):
            if names.count(filename) != 1:
                raise ValueError(f"Expected exactly one {filename} at the root of the plugin ZIP.")
        with archive.open(f"{PLUGIN}.dll") as dll:
            if dll.read(2) != b"MZ":
                raise ValueError("The packaged DLL is not a Windows PE file.")
        manifest = json.loads(archive.read(f"{PLUGIN}.json").decode("utf-8-sig"))
    for key, expected in {
        "InternalName": PLUGIN,
        "AssemblyVersion": version,
        "DalamudApiLevel": API_LEVEL,
    }.items():
        if manifest.get(key) != expected:
            raise ValueError(f"Packaged {key} is {manifest.get(key)!r}; expected {expected!r}.")
    for key in ("Author", "Name", "Description", "Punchline"):
        if not isinstance(manifest.get(key), str) or not manifest[key].strip():
            raise ValueError(f"Packaged manifest lacks {key}.")

    tag = f"v{version}"
    repo_url = f"https://github.com/{repository}"
    url = f"{repo_url}/releases/download/{tag}/latest.zip"
    entry = dict(manifest)
    entry.update({
        "RepoUrl": repo_url,
        "ApplicableVersion": manifest.get("ApplicableVersion") or "any",
        "IsHide": False,
        "IsTestingExclusive": False,
        "DownloadLinkInstall": url,
        "DownloadLinkUpdate": url,
        "LastUpdate": str(int(time.time())),
    })
    output.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(package, output / "latest.zip")
    (output / "pluginmaster.json").write_text(json.dumps([entry], indent=2) + "\n", encoding="utf-8")
    return tag

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--repository", help="GitHub owner/repository", default="mjtaylor31666/QuestCompass")
    parser.add_argument("--output", type=Path, default=ROOT / ".release")
    args = parser.parse_args()
    packages = list((ROOT / PLUGIN / "bin").rglob("latest.zip"))
    if len(packages) != 1:
        raise SystemExit(f"Expected exactly one SDK-generated latest.zip; found {len(packages)}: {packages}")
    tag = prepare(ROOT / PLUGIN / f"{PLUGIN}.csproj", packages[0], args.output, args.repository)
    print(f"Validated package for {tag} at {args.output}")

if __name__ == "__main__":
    main()
