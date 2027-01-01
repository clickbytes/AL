"""Copy AL stores to a detached tree and validate it without opening live SQLite files."""

from contextlib import closing
import hashlib
import os
from pathlib import Path
import shutil
import sqlite3
import stat

from store_checks import check_record, check_tables


_STORES = {"agents", "approvals", "connections", "desktop", "memory", "recipes", "workspaces"}
_LOCAL_ONLY = {"dev", "logs", "voice"}
_DATABASES = {"memory/memory.db", "workspaces/workspaces.db"}


def check_path(path):
    info = path.lstat()
    if info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError("Links, junctions and reparse points are not supported.")
    if stat.S_ISDIR(info.st_mode):
        return True
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
        raise ValueError("Expected a regular file with one name.")
    return False


def _files(folder):
    for path in folder.iterdir():
        if check_path(path):
            yield from _files(path)
        else:
            yield path


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def inventory(root, *, source=False):
    files = {}
    for store in root.iterdir():
        name = store.name.lower()
        if source and name in _LOCAL_ONLY:
            continue
        if name not in _STORES or not check_path(store):
            raise ValueError("Unexpected entry in the data root. Check the AL layout.")
        for path in _files(store):
            relative = path.relative_to(root).as_posix()
            entry = {"sha256": digest(path)}
            # AgentRunStore.Prune uses LastWriteTimeUtc to expire and rank runs, including abandoned writes.
            if relative.lower().startswith("agents/runs/"):
                entry["modified_ns"] = path.stat().st_mtime_ns
            files[relative] = entry
    if not files:
        raise ValueError("No AL stores to back up.")
    return files


def copy_checked(source, target, files):
    target.mkdir()
    for relative, entry in files.items():
        original = source / relative
        check_path(original)
        destination = target / relative
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(original, destination)
        if "modified_ns" in entry:
            os.utime(destination, ns=(destination.stat().st_atime_ns, entry["modified_ns"]))
    if inventory(target) != files:
        raise ValueError("The copy changed in transit.")


def _check_database(path):
    if path.stat().st_size == 0:
        raise ValueError("Empty database. Investigate the interrupted save before retrying.")
    # Staging only. Rebuild the transient WAL index and checkpoint committed frames.
    Path(str(path) + "-shm").unlink(missing_ok=True)
    with closing(sqlite3.connect(path.absolute().as_uri() + "?mode=rw", uri=True)) as db:
        db.execute("PRAGMA trusted_schema = OFF")
        db.execute("PRAGMA temp_store = MEMORY")
        if db.execute("PRAGMA wal_checkpoint(TRUNCATE)").fetchone()[0]:
            raise ValueError("Cannot checkpoint the staged database.")
        if db.execute("PRAGMA integrity_check").fetchall() != [("ok",)]:
            raise ValueError("Database integrity check failed.")
        if db.execute("PRAGMA foreign_key_check").fetchone():
            raise ValueError("Database references are incomplete.")
        check_tables(db, path.name.lower())


def validate_staging(root, files):
    names = {name.lower() for name in files}
    for relative in files:
        path = root / relative
        name = relative.lower()
        if name in _DATABASES:
            _check_database(path)
        elif name.endswith((".db-wal", ".db-shm", ".db-journal")):
            database = name.rsplit("-", 1)[0]
            if database not in names or database not in _DATABASES:
                raise ValueError("Orphaned SQLite sidecar.")
        elif name.endswith(".db"):
            raise ValueError("Unexpected database.")
        else:
            check_record(name, path)
    result = inventory(root)
    if any(name.lower().endswith((".db-wal", ".db-shm", ".db-journal")) for name in result):
        raise ValueError("Incomplete SQLite checkpoint.")
    return result
