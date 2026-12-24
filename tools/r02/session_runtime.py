"""Install a verified release into a stable, checkout-local Windows runtime."""
import argparse
import json
from pathlib import Path

from current_release import current_sources, verified_release
from publish import ROOT, require
from Installation.compatibility import DESKTOP, HOST, fingerprint
from Installation.runtime import install


def report(client):
    """For run.ps1. ASCII JSON reads the same whatever code page the pipe and PowerShell have."""
    print(json.dumps(str(client)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    stage = parser.parse_args().stage.resolve(strict=True)
    require(stage.parent == (ROOT / "artifacts").resolve() and (stage / "run.ready").is_file(),
            "expected a completed release in this checkout")
    release = verified_release(stage, current_sources(ROOT))
    require(release, "invalid or stale release")
    report(install(stage, ROOT / "artifacts" / "session-runtime", release))
