"""Use only synthetic stores. Never query the running system for AL processes."""

from contextlib import closing, contextmanager
import json
import os
from pathlib import Path
import shutil
import sqlite3
import subprocess
import tempfile
import time
import unittest
from unittest.mock import patch
from uuid import uuid4
import zipfile

import al_backup
import snapshot
import windows_data

PROJECT = "eb9a79ef-ea79-4625-9117-9e03dcd86008"
PREFERENCES = b'{"Version":1,"Theme":"Carbon"}'
SETTINGS = b'{"Projects":[],"Profile":null,"Days":90,"Suggestions":false}'


@contextmanager
def trial():
    parent = Path(tempfile.gettempdir()).resolve()
    root = Path(tempfile.mkdtemp(dir=parent, prefix="al-backup-trial-")).resolve()
    try:
        yield root
    except BaseException:
        print(f"Failed trial retained at {root}")
        raise
    else:
        if root.parent != parent or not root.name.startswith("al-backup-trial-"):
            raise RuntimeError("Unexpected trial location")
        shutil.rmtree(root)


def candidate(root, version):
    package = root / f"{version}.zip"
    with zipfile.ZipFile(package, "w") as archive:
        archive.writestr("app/AL.Desktop.exe", f"Synthetic Desktop {version}")
        archive.writestr("app/AL.SessionHost.exe", f"Synthetic SessionHost {version}")
    return package


def agent_run(root, days_ago):
    history = root / "Agents" / "runs"
    history.mkdir(exist_ok=True)
    identity = uuid4()
    run = dict(id=str(identity), adapterId="demo", profileId=str(uuid4()), folder="test",
               processId=42, processStartedUtcTicks=1000, started="2026-01-01T00:00:00Z",
               conversations=[], state="Unknown")
    data = json.dumps(dict(version=1, run=run)).encode()
    file = history / f"{identity.hex}.run"
    file.write_bytes(windows_data.dpapi(data, protect=True, purpose=b"AL agent run 1"))
    stamp = time.time_ns() - days_ago * 86_400_000_000_000
    os.utime(file, ns=(stamp, stamp))
    return file.relative_to(root)


def fixture(root):
    source = root / "synthetic"
    for folder in ("Desktop", "Approvals", "Memory", "Agents", "Workspaces", "Voice", "Logs", "Connections"):
        (source / folder).mkdir(parents=True)
    (source / "Logs" / "example").write_bytes(b"excluded")
    (source / "Voice" / "example").write_bytes(b"excluded")
    (source / "Desktop" / "preferences.json").write_bytes(PREFERENCES)
    (source / "Approvals" / "cli-approvals.json").write_text('{"Version":1,"Approvals":[]}')
    (source / "Approvals" / "accepted-project-settings.json").write_text('{"Version":1,"Entries":[]}')
    (source / "Agents" / "profiles.json").write_text('{"version":1,"profiles":[]}')
    (source / "Connections" / "profiles.json").write_text('{"Version":1,"Profiles":[]}')
    (source / "Memory" / "settings.dat").write_bytes(windows_data.dpapi(SETTINGS, protect=True))
    with closing(sqlite3.connect(source / "Workspaces" / "workspaces.db")) as db:
        db.executescript("""
            PRAGMA user_version=3;
            CREATE TABLE workspace_catalog(workspace_id TEXT PRIMARY KEY, name TEXT NOT NULL) STRICT;
            CREATE TABLE workspace_snapshots(id TEXT PRIMARY KEY, workspace_id TEXT NOT NULL,
                created_utc_ticks INTEGER NOT NULL, name TEXT, kind INTEGER NOT NULL,
                schema_version INTEGER NOT NULL, payload BLOB NOT NULL) STRICT;
        """)
        db.execute("INSERT INTO workspace_catalog VALUES(?, 'A')", (PROJECT,))
        db.commit()
    with closing(sqlite3.connect(source / "Memory" / "memory.db")) as db:
        db.executescript("""
            CREATE TABLE configuration(id INTEGER PRIMARY KEY CHECK(id=1), secret BLOB NOT NULL, retention INTEGER NOT NULL);
            CREATE TABLE allowed(project TEXT PRIMARY KEY, seen INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE activity(seq INTEGER PRIMARY KEY AUTOINCREMENT,
                project TEXT NOT NULL REFERENCES allowed(project) ON DELETE CASCADE,
                identity BLOB NOT NULL, occurred INTEGER NOT NULL, decision INTEGER NOT NULL, failed INTEGER NOT NULL,
                thread BLOB, source BLOB, run BLOB, payload BLOB NOT NULL, UNIQUE(project,identity));
        """)
        secret = windows_data.dpapi(os.urandom(64), protect=True, purpose=b"AL activity store")
        db.execute("INSERT INTO configuration VALUES(1, ?, 90)", (secret,))
        db.execute("INSERT INTO allowed(project) VALUES(?)", (PROJECT,))
        db.commit()
    return root / "backup", candidate(root, "A"), source


@unittest.skipUnless(os.name == "nt", "AL data protection uses Windows DPAPI")
class BackupTrials(unittest.TestCase):
    def setUp(self):
        offline = patch("al_backup.require_offline")
        self.offline = offline.start()
        self.addCleanup(offline.stop)

    def test_restore_keeps_agent_run_retention_age_and_order(self):
        with trial() as root:
            backup, package, source = fixture(root)
            runs = [agent_run(source, days) for days in (1, 91, 28)]
            expected = [(source / run).stat().st_mtime_ns for run in runs]
            restored = root / "restored"
            al_backup.execute("create", backup, package, source)
            al_backup.execute("restore", backup, package, restored)
            self.assertEqual(expected, [(restored / run).stat().st_mtime_ns for run in runs])
            os.utime(backup / "stores" / runs[1], None)
            with self.assertRaisesRegex(ValueError, "modified files"):
                al_backup.execute("verify", backup, package)

    def test_incomplete_documents_and_mismatched_agent_run_are_refused(self):
        with trial() as root:
            backup, package, source = fixture(root)
            run = source / agent_run(source, 1)
            for name, damaged in (("Desktop/preferences.json", b'{"Version":2,"Theme":"Carbon"}'),
                                  ("Agents/profiles.json", b'{"version":1}'),
                                  ("Approvals/cli-approvals.json", b'[]'),
                                  ("Memory/settings.dat", windows_data.dpapi(b'{"Projects":[]}', protect=True))):
                with self.subTest(name=name):
                    path = source / name
                    original = path.read_bytes()
                    path.write_bytes(damaged)
                    with self.assertRaises(ValueError):
                        al_backup.execute("create", backup, package, source)
                    path.write_bytes(original)
            run.rename(run.with_name(f"{uuid4().hex}.run"))
            with self.assertRaisesRegex(ValueError, "agent run"):
                al_backup.execute("create", backup, package, source)
            self.assertFalse(backup.exists())

    def test_unreadable_archives_recipes_and_runs_are_refused(self):
        with trial() as root:
            backup, package, source = fixture(root)
            for name in ("Workspaces/Archives/entry.al-history", "Workspaces/Folders/entry.al-history",
                         "Recipes/entry.recipe", "Agents/runs/entry.run"):
                with self.subTest(name=name):
                    path = source / name
                    path.parent.mkdir(exist_ok=True)
                    path.write_bytes(b"damaged")
                    with self.assertRaisesRegex(ValueError, "protected data"):
                        al_backup.execute("create", backup, package, source)
                    path.unlink()
                    self.assertFalse(backup.exists())

    def test_sqlite_integrity_alone_cannot_validate_an_activity_record(self):
        with trial() as root:
            backup, package, source = fixture(root)
            with closing(sqlite3.connect(source / "Memory" / "memory.db")) as db:
                db.execute("""INSERT INTO activity(project, identity, occurred, decision, failed, payload)
                              VALUES(?, ?, 1234, 1, 0, X'AB')""", (PROJECT, os.urandom(32)))
                db.commit()
            with self.assertRaisesRegex(ValueError, "Invalid activity"):
                al_backup.execute("create", backup, package, source)
            self.assertFalse(backup.exists())

    def test_roundtrip_wal_dpapi_and_identity(self):
        with trial() as root:
            backup, package, source = fixture(root)
            memory = source / "Memory" / "memory.db"
            with closing(sqlite3.connect(memory)) as db:
                db.execute("PRAGMA journal_mode=WAL")
                # Synthetic envelope for the WAL roundtrip. The application validates the encrypted content.
                body = os.urandom(64)
                db.execute("""INSERT INTO activity(project, identity, occurred, decision, failed, payload)
                              VALUES(?, ?, 1234, 1, 0, ?)""", (PROJECT, os.urandom(32), body))
                db.commit()
                before = snapshot.inventory(source, source=True)
                self.assertIn("Memory/memory.db-wal", before)
                count, digest = al_backup.execute("create", backup, package, source)
                self.assertEqual(before, snapshot.inventory(source, source=True))
            self.assertEqual((count, digest), al_backup.execute("verify", backup, package))
            other = candidate(root, "B")
            restored = root / "returned"
            with self.assertRaisesRegex(ValueError, "exact original"):
                al_backup.execute("restore", backup, other, restored)
            self.assertFalse(restored.exists())
            self.assertEqual((count, digest), al_backup.execute("restore", backup, package, restored))
            self.assertFalse((restored / "Logs").exists())
            self.assertFalse((restored / "Voice").exists())
            self.assertFalse((restored / "Memory" / "memory.db-wal").exists())
            with closing(sqlite3.connect(restored / "Memory" / "memory.db")) as db:
                self.assertEqual([(PROJECT, 1, body)], db.execute("SELECT project,decision,payload FROM activity").fetchall())
            with closing(sqlite3.connect(restored / "Workspaces" / "workspaces.db")) as db:
                self.assertEqual([(PROJECT, "A")], db.execute("SELECT * FROM workspace_catalog").fetchall())
            settings = (restored / "Memory" / "settings.dat").read_bytes()
            self.assertEqual(SETTINGS, windows_data.dpapi(settings, protect=False))

    def test_no_overwrite_and_no_nested_targets(self):
        with trial() as root:
            backup, package, source = fixture(root)
            initial = snapshot.inventory(source, source=True)
            with self.assertRaises(ValueError):
                al_backup.execute("create", source / "bad", package, source)
            al_backup.execute("create", backup, package, source)
            for action in ("create", "restore"):
                with self.assertRaises(ValueError):
                    al_backup.execute(action, backup, package, source)
            self.assertEqual(initial, snapshot.inventory(source, source=True))

    def test_changed_backup_or_manifest_never_published(self):
        with trial() as root:
            backup, package, source = fixture(root)
            al_backup.execute("create", backup, package, source)
            target = root / "target"
            (backup / "stores" / "Memory" / "memory.db").unlink()
            with self.assertRaises(ValueError):
                al_backup.execute("restore", backup, package, target)
            (backup / "inventory.dat").write_bytes(b"unreadable")
            with self.assertRaises(ValueError):
                al_backup.execute("restore", backup, package, target)
            self.assertFalse(target.exists())

    def test_broken_settings_or_missing_catalog(self):
        with trial() as root:
            backup, package, source = fixture(root)
            settings = source / "Desktop" / "preferences.json"
            settings.write_bytes(b"{")
            with self.assertRaises(ValueError):
                al_backup.execute("create", backup, package, source)
            settings.write_bytes(PREFERENCES)
            with closing(sqlite3.connect(source / "Workspaces" / "workspaces.db")) as db:
                db.execute("DROP TABLE workspace_catalog")
            with self.assertRaises(sqlite3.Error):
                al_backup.execute("create", backup, package, source)
            self.assertFalse(backup.exists())

    def test_unsupported_workspace_or_unreadable_activity_key(self):
        with trial() as root:
            backup, package, source = fixture(root)
            with closing(sqlite3.connect(source / "Workspaces" / "workspaces.db")) as db:
                db.execute("PRAGMA user_version=42")
            with self.assertRaisesRegex(ValueError, "Unsupported workspace"):
                al_backup.execute("create", backup, package, source)
            with closing(sqlite3.connect(source / "Workspaces" / "workspaces.db")) as db:
                db.execute("PRAGMA user_version=3")
            with closing(sqlite3.connect(source / "Memory" / "memory.db")) as db:
                db.execute("UPDATE configuration SET secret=X'41'")
                db.commit()
            with self.assertRaisesRegex(ValueError, "protected data"):
                al_backup.execute("create", backup, package, source)
            self.assertFalse(backup.exists())

    def test_interruption_full_disk_and_late_restart(self):
        with trial() as root:
            backup, package, source = fixture(root)
            al_backup.execute("create", backup, package, source)
            target = root / "restored"
            for failure in (OSError(28, "disk full"), KeyboardInterrupt()):
                with patch("snapshot.shutil.copyfile", side_effect=failure):
                    with self.assertRaises(type(failure)):
                        al_backup.execute("restore", backup, package, target)
                self.assertFalse(target.exists())
            self.offline.side_effect = [None, ValueError("running")]
            with self.assertRaisesRegex(ValueError, "running"):
                al_backup.execute("restore", backup, package, target)
            self.assertFalse(target.exists())
            self.assertFalse(list(root.glob(".al-staging-*")))
            al_backup.execute("verify", backup, package)

    def test_changed_source_is_rejected(self):
        with trial() as root:
            backup, package, source = fixture(root)
            def changed(*args):
                snapshot.copy_checked(*args)
                (source / "Desktop" / "preferences.json").write_bytes(b"{}")
            with patch("al_backup.copy_checked", side_effect=changed):
                with self.assertRaisesRegex(ValueError, "live data changed"):
                    al_backup.execute("create", backup, package, source)
            self.assertFalse(backup.exists())

    def test_incomplete_package_or_orphaned_wal(self):
        with trial() as root:
            backup, package, source = fixture(root)
            partial = root / "incomplete.zip"
            with zipfile.ZipFile(partial, "w") as archive:
                archive.writestr("app/AL.Desktop.exe", b"Missing SessionHost")
            with self.assertRaisesRegex(ValueError, "preview ZIP"):
                al_backup.execute("create", backup, partial, source)
            (source / "Memory" / "memory.db").unlink()
            (source / "Memory" / "memory.db-wal").write_bytes(b"lost DB")
            with self.assertRaisesRegex(ValueError, "Orphaned"):
                al_backup.execute("create", backup, package, source)
            self.assertFalse(backup.exists())

    def test_restoring_never_displaces_a_concurrent_store(self):
        with trial() as root:
            backup, package, source = fixture(root)
            al_backup.execute("create", backup, package, source)
            target = root / "restored"
            def competing_restore(*args):
                result = snapshot.validate_staging(*args)
                target.mkdir()
                (target / "new-save").write_bytes(b"concurrent")
                return result
            with patch("al_backup.validate_staging", side_effect=competing_restore):
                with self.assertRaisesRegex(ValueError, "Destination exists"):
                    al_backup.execute("restore", backup, package, target)
            self.assertEqual(["new-save"], [entry.name for entry in target.iterdir()])
            self.assertEqual(b"concurrent", (target / "new-save").read_bytes())

    def test_tasklist_refuses_running_or_unknown_state(self):
        for output in ("", "unexpected", '"AL.Desktop.exe","1","Console","1","20 K"',
                       '"AL.SessionHost.exe","2","Console","1","30 K"'):
            response = subprocess.CompletedProcess([], 0, stdout=output)
            with patch("windows_data.subprocess.run", return_value=response):
                with self.assertRaises(ValueError):
                    windows_data.require_offline()
