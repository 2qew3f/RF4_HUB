"""Read-only, local comparison of a Windows Steam client with a reviewed file list."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import stat
import sys

DEFAULT = Path(__file__).resolve().parents[1] / "catalog/clients/steam-win64/4.0.25034-24915780.json"
# Relative paths only. Do not let a downloaded list point the tool at arbitrary files.
KEYS = [
    "rf4_x64.exe",
    "GameAssembly.dll",
    "UnityPlayer.dll",
    "baselib.dll",
    "rf4_x64_Data/boot.config",
    "rf4_x64_Data/globalgamemanagers",
    "rf4_x64_Data/globalgamemanagers.assets",
    "rf4_x64_Data/Plugins/x86_64/lib_burst_generated.dll",
    "package.conf"
]
INDICATORS = ("BepInEx", "doorstop_config.ini", "winhttp.dll", "Mods/OFCM",
              "rf4_ext.dll", "rf4_x64_Data/il2cpp_data/Metadata/global-metadata.dat")


def load_list(path):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    if (data["schemaVersion"] != 1 or data["platform"] != "steam-win64"
            or data["scope"] != "key-files" or data["appId"] != "766570"
            or data["review"] not in ("candidate", "reviewed")):
        raise ValueError("unsupported reference")
    entries = data["files"]
    if sorted(item["path"] for item in entries) != sorted(KEYS):
        raise ValueError("unexpected file list")
    for item in entries:
        if (type(item["bytes"]) is not int or item["bytes"] <= 0
                or not re.fullmatch("[0-9a-f]{64}", item["sha256"])):
            raise ValueError("invalid size or SHA-256")
    return data


def checked_path(root, rel):
    path = root
    for part in rel.split("/"):
        path = path / part
        info = path.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
            raise ValueError("link or reparse point")
    return path, info


def compare(root, item):
    try:
        path, info = checked_path(root, item["path"])
        if not stat.S_ISREG(info.st_mode):
            return "UNREADABLE"
        if info.st_size != item["bytes"]:
            return "SIZE"
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        _, after = checked_path(root, item["path"])
        if (info.st_mtime_ns, info.st_size, info.st_ino) != (
                after.st_mtime_ns, after.st_size, after.st_ino):
            return "CHANGED"
        return "MATCH" if digest == item["sha256"] else "HASH"
    except FileNotFoundError:
        return "MISSING"
    except (OSError, ValueError):
        return "UNREADABLE"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--manifest", default=DEFAULT, type=Path)
    args = parser.parse_args()
    try:
        data = load_list(args.manifest)
        root = args.root.resolve(strict=True)
        if not root.is_dir():
            raise ValueError("invalid client folder")
    except (KeyError, ValueError, TypeError, OSError):
        print("Invalid directory or reference list.", file=sys.stderr)
        return 2
    print(f"Steam Win64 | {data['gameVersion']} | build {data['buildId']} | {data['review']}")
    matches = 0
    incomplete = False
    for item in data["files"]:
        result = compare(root, item)
        matches += result == "MATCH"
        incomplete |= result in ("CHANGED", "UNREADABLE")
        print(f"{result:10} {item['path']}")
    extra = (root / "steam_api64.dll").is_file()
    if extra:
        print("REMOVE     steam_api64.dll")
    for rel in INDICATORS:
        try:
            checked_path(root, rel)
        except FileNotFoundError:
            continue
        except (OSError, ValueError):
            incomplete = True
            print(f"UNREADABLE {rel}")
        else:
            extra = True
            print(f"REVIEW     {rel}")
    print(f"{matches}/{len(KEYS)} key files match. Partial check only.")
    if incomplete:
        return 2
    return int(extra or matches != len(KEYS))


if __name__ == "__main__":
    sys.exit(main())
