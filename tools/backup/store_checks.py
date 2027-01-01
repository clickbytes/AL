"""Verify the stored envelopes in a staged copy. AL itself validates individual domain records."""
import json
from uuid import UUID

from windows_data import dpapi


_DOCUMENTS = {
    "desktop/preferences.json": ("Version", "Theme", str),
    "connections/profiles.json": ("Version", "Profiles", list),
    "approvals/cli-approvals.json": ("Version", "Approvals", list),
    "approvals/accepted-project-settings.json": ("Version", "Entries", list),
    "agents/profiles.json": ("version", "profiles", list),
}


def _document(data):
    value = json.loads(data)
    if not isinstance(value, dict):
        raise ValueError("Expected an AL document.")
    return value


def check_record(name, path):
    if name in _DOCUMENTS:
        version, field, kind = _DOCUMENTS[name]
        data = _document(path.read_bytes())
        if type(data.get(version)) is not int or data[version] != 1 or not isinstance(data.get(field), kind):
            raise ValueError("Invalid or unsupported AL document.")
    elif name.endswith(".json"):
        json.loads(path.read_bytes())
    elif name == "memory/settings.dat":
        data = _document(dpapi(path.read_bytes(), protect=False))
        days = data.get("Days")
        if not isinstance(data.get("Projects"), list) or type(days) is not int or not 1 <= days <= 365:
            raise ValueError("Invalid memory settings.")
    elif name.startswith("agents/runs/") and name.endswith(".run"):
        data = _document(dpapi(path.read_bytes(), protect=False, purpose=b"AL agent run 1"))
        run = data.get("run")
        if (data.get("version") != 1 or not isinstance(run, dict) or not isinstance(run.get("id"), str)
                or UUID(run["id"]).hex != path.stem.lower()):
            raise ValueError("Invalid or mismatched agent run.")
    elif name.startswith("recipes/") and name.endswith(".recipe"):
        _document(dpapi(path.read_bytes(), protect=False))
    elif name.startswith(("workspaces/archives/", "workspaces/folders/")) and name.endswith(".al-history"):
        dpapi(path.read_bytes(), protect=False, validate_only=True)


def check_tables(db, name):
    if name == "workspaces.db":
        if db.execute("PRAGMA user_version").fetchone() != (3,):
            raise ValueError("Unsupported workspace format.")
        db.execute("SELECT workspace_id, name FROM workspace_catalog LIMIT 0")
        db.execute("""SELECT id, workspace_id, created_utc_ticks, name, kind, schema_version, payload
                      FROM workspace_snapshots LIMIT 0""")
        return

    db.execute("SELECT project, seen FROM allowed LIMIT 0")
    db.execute("""SELECT seq, project, identity, occurred, decision, failed, thread, source, run, payload
                  FROM activity LIMIT 0""")
    row = db.execute("SELECT secret, retention FROM configuration WHERE id=1").fetchone()
    if not row or not isinstance(row[0], bytes):
        raise ValueError("Missing protected activity key.")
    dpapi(row[0], protect=False, purpose=b"AL activity store", check_length=64)
    # ActivityPayload reads a 32-byte identity and a 12-byte nonce followed by a 16-byte tag and content.
    if db.execute("""SELECT 1 FROM activity WHERE typeof(identity) <> 'blob' OR length(identity) <> 32
                     OR typeof(payload) <> 'blob' OR length(payload) <= 28 LIMIT 1""").fetchone():
        raise ValueError("Invalid activity record.")
