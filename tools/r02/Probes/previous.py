"""Use the explicitly supplied, trusted tools from the previous checkout."""
from pathlib import Path
import subprocess
import sys

from publish import digest, require
from session_runtime import HOST, DESKTOP


def previous_install(tools, stage, root, manifest):
    # Never load executable tools from the build artifact.
    runner = """
import sys
from pathlib import Path
sys.path.insert(0, sys.argv[1])
from current_release import current_sources, verified_release
from session_runtime import install
stage, root = map(Path, sys.argv[2:])
release = verified_release(stage, current_sources(stage / 'source'))
if not release:
    raise SystemExit('old verifier rejected previous stage')
print(install(stage, root, release))
"""
    client = Path(subprocess.check_output([sys.executable, "-I", "-B", "-X", "utf8", "-c", runner,
                  tools.resolve(strict=True), stage, root], encoding="utf-8", timeout=60).strip()).resolve(strict=True)
    require(client.parent.parent == root and digest(client) == manifest[DESKTOP], "old client mismatch")
    require(digest(client.parent / HOST) == manifest[HOST], "old host mismatch")
    return client
