"""Offline backup and restore for an exact AL Windows preview package."""

import argparse
import json
import os
from pathlib import Path
import sqlite3
import subprocess
import tempfile
import zipfile

from snapshot import check_path, copy_checked, digest, inventory, validate_staging
from windows_data import dpapi, require_offline


_PURPOSE = b"AL offline snapshot"
_MANIFEST = "inventory.dat"


def _existing(path):
    for part in reversed(path.parents):
        check_path(part)
    return check_path(path)


def _validate_target(source, target):
    if not _existing(source) or not _existing(target.parent):
        raise ValueError("Expected directories for source and destination parent.")
    if os.path.lexists(target):
        raise ValueError("Destination exists. Refusing to replace any data.")
    if target.resolve().is_relative_to(source.resolve()):
        raise ValueError("Use a destination outside the source.")


def _verify(backup, package_hash):
    if not _existing(backup) or {p.name for p in backup.iterdir()} != {_MANIFEST, "stores"}:
        raise ValueError("Incomplete backup layout.")
    manifest = backup / _MANIFEST
    data = backup / "stores"
    if check_path(manifest) or not check_path(data):
        raise ValueError("Invalid backup layout.")
    record = json.loads(dpapi(manifest.read_bytes(), protect=False, purpose=_PURPOSE))
    if not isinstance(record, dict) or record.get("package") != package_hash:
        raise ValueError("Use the exact original AL package.")
    files = inventory(data)
    if record.get("files") != files:
        raise ValueError("Missing, additional or modified files in the backup.")
    return files


def _create(source, stage, package_hash):
    before = inventory(source, source=True)
    stage.mkdir()
    stores = stage / "stores"
    copy_checked(source, stores, before)
    files = validate_staging(stores, before)
    record = json.dumps({"package": package_hash, "files": files}).encode()
    (stage / _MANIFEST).write_bytes(dpapi(record, protect=True, purpose=_PURPOSE))
    _verify(stage, package_hash)
    if before != inventory(source, source=True):
        raise ValueError("The live data changed during backup.")
    return files


def _restore(source, stage, package_hash):
    files = _verify(source, package_hash)
    copy_checked(source / "stores", stage, files)
    if validate_staging(stage, files) != files:
        raise ValueError("The restored data differs from the verified backup.")
    return files


def execute(action, backup, package, data=None):
    if os.name != "nt":
        raise ValueError("Requires Windows and the original user account.")
    if _existing(package):
        raise ValueError("Expected the original package file.")
    with zipfile.ZipFile(package) as archive:
        if not {"app/AL.Desktop.exe", "app/AL.SessionHost.exe"}.issubset(archive.namelist()):
            raise ValueError("Expected an AL preview ZIP.")
    package_hash = digest(package)
    if action == "verify":
        files = _verify(backup, package_hash)
    else:
        require_offline()
        if action == "create":
            source, target, prepare = data, backup, _create
        elif action == "restore":
            source, target, prepare = backup, data, _restore
        else:
            raise ValueError("Expected create, verify or restore.")
        _validate_target(source, target)
        with tempfile.TemporaryDirectory(dir=target.parent, prefix=".al-staging-") as directory:
            stage = Path(directory) / "ready"
            files = prepare(source, stage, package_hash)
            require_offline()
            _validate_target(source, target)
            # Windows rename is same-volume and fails if a concurrent writer won.
            stage.rename(target)
    return len(files), package_hash


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    for action in ("create", "verify", "restore"):
        sub = commands.add_parser(action)
        sub.add_argument("--backup", required=True, type=Path)
        sub.add_argument("--package", required=True, type=Path, help="Original preview ZIP")
        if action != "verify":
            sub.add_argument("--data", required=True, type=Path)
        if action == "restore":
            sub.add_argument("--accept-saved-permissions", required=True, action="store_true",
                             help="Restore the approvals and sharing preferences in this backup")
    args = parser.parse_args()
    try:
        count, package_hash = execute(args.action, args.backup, args.package, getattr(args, "data", None))
    except (OSError, ValueError, sqlite3.Error, subprocess.SubprocessError, zipfile.BadZipFile) as error:
        parser.exit(1, f"Backup operation refused ({type(error).__name__}): {error}\n")
    print(f"{args.action} OK, {count} files, package SHA-256 {package_hash}")


if __name__ == "__main__":
    main()
