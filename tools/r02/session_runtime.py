"""Install a verified release into a stable, checkout-local Windows runtime."""
import argparse
import json
import os
from pathlib import Path
import sys

from current_release import current_sources, verified_release
from publish import ROOT, require
from Installation.host_fingerprint import DESKTOP, HOST, fingerprint
from Installation.owner import default_owner
from Installation.replacement import Refused, approve_end, count, end_approved, remove_previous
from Installation.runtime import identify, install
from Maintenance.processes import end_process, running_processes

REFUSED = 3


def report(client):
    """For run.ps1. ASCII JSON reads the same whatever code page the pipe and PowerShell have."""
    print(json.dumps(str(client)))


def ask(terminals):
    """run.ps1 reads stdout, so the question goes to stderr. Without a console the answer is no."""
    if not sys.stdin or not sys.stdin.isatty():
        return False
    print(f"{count(terminals)} in the previous version. End them and update? [y/N] ",
          end="", file=sys.stderr, flush=True)
    return sys.stdin.readline().strip().lower() == "y"


def update(stage, root, release, *, replace=True, confirm=ask, processes=running_processes,
           owner=default_owner, end=end_process):
    """Install the release. With `replace`, it is afterwards the only installed host that nothing else uses."""
    if not replace:
        return install(stage, root, release)
    current = identify(stage, release)[1]
    look = dict(processes=processes, default_owner=owner)
    hosts = approve_end(root, current, confirm=confirm, **look)
    # A failed installation must cost no terminal, so the previous host ends after it.
    client = install(stage, root, release)
    end_approved(hosts, root, current, end=end, **look)
    for folder in remove_previous(root, current):
        print(f"[AL] A previous version is still in use and stays: {folder.name}", file=sys.stderr)
    return client


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    choice = parser.add_mutually_exclusive_group()
    choice.add_argument("--keep-hosts", action="store_true", help="Never end a host and never remove a folder")
    choice.add_argument("--end-terminals", action="store_true", help="Answer yes to ending previous terminals")
    args = parser.parse_args()
    stage = args.stage.resolve(strict=True)
    require(stage.parent == (ROOT / "artifacts").resolve() and (stage / "run.ready").is_file(),
            "expected a completed release in this checkout")
    release = verified_release(stage, current_sources(ROOT))
    require(release, "invalid or stale release")
    # A test instance has its own hosts and leaves everyone else's alone.
    replace = not (args.keep_hosts or os.environ.get("AL_SESSION_INSTANCE"))
    options = dict(confirm=lambda terminals: True) if args.end_terminals else {}
    try:
        report(update(stage, ROOT / "artifacts" / "session-runtime", release, replace=replace, **options))
    except Refused as refusal:
        print(f"[AL] {refusal}", file=sys.stderr)
        raise SystemExit(REFUSED)
