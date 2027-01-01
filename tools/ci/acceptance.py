"""Prepare an empty Windows acceptance record from a reviewed CI delivery. Never run its binaries."""
import argparse
import datetime
import json
import os
from pathlib import Path
import platform
import re
import subprocess
import tempfile
import zipfile

import candidate


TRIALS = ("cleanInstall", "liveReturns20", "guiCrash", "oneHour", "hostLoss", "reboot",
          "sideBySide", "interruptedSave", "mixedDpi", "removal")

SIGNATURE = """
$ErrorActionPreference = 'Stop'
$s = Get-AuthenticodeSignature -LiteralPath $env:AL_VERIFY_IMAGE
$id = if ($s.SignerCertificate) {
    $s.SignerCertificate.GetCertHashString([System.Security.Cryptography.HashAlgorithmName]::SHA256).ToLowerInvariant()
}
@{status=$s.Status.ToString(); certificateSha256=$id; timestamped=($null -ne $s.TimeStamperCertificate)} |
    ConvertTo-Json -Compress
"""


def authenticode(path):
    process = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", SIGNATURE],
                             env=dict(os.environ, AL_VERIFY_IMAGE=str(path)), check=True,
                             stdout=subprocess.PIPE, timeout=60)
    return json.loads(process.stdout)


def check_image(path, sha, certificate, inspect):
    result = inspect(path)
    candidate.require(candidate.digest(path) == sha, "Image changed during inspection")
    if certificate is None:
        candidate.require(result["status"] == "NotSigned", "Expected an unsigned preview")
    else:
        candidate.require(result["status"] == "Valid" and result["timestamped"] is True
                          and result["certificateSha256"] == certificate, "Unexpected signing proof")
    return dict(sha256=sha, authenticode=result)


def prepare(folder, output, commit, tree, sha256, certificate, inspect=authenticode):
    for value, length in ((commit, 40), (tree, 40), (sha256, 64)):
        candidate.require(re.fullmatch("[0-9a-f]{%d}" % length, value), "Expected a full lowercase identifier")
    if certificate is not None:
        candidate.require(re.fullmatch("[0-9a-f]{64}", certificate), "Expected the certificate SHA-256")
    record = json.loads((folder / "delivery.json").read_bytes())
    candidate.require((commit, tree, sha256) == (record["commit"], record["tree"], record["sha256"]),
                      "Delivery differs from the reviewed build")
    manifest = candidate.verify(folder, record)
    images = {}
    with tempfile.TemporaryDirectory(prefix="al-intake-") as work, zipfile.ZipFile(folder / record["archive"]) as z:
        for name in candidate.IMAGES:
            path = Path(work) / name
            path.write_bytes(z.read("app/" + name))
            images[name] = check_image(path, manifest["files"][name], certificate, inspect)
    candidate.require(candidate.digest(folder / record["archive"]) == sha256, "Archive changed during inspection")
    evidence = dict(preparedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
                    intakeOS=platform.system(), intakeOSBuild=platform.version(), trialOS=None,
                    commit=commit, tree=tree, archive=record["archive"], archiveSha256=sha256,
                    manifestSha256=candidate.digest(folder / "release-manifest.json"),
                    bomSha256=record["bomSha256"], runtime=manifest["runtimeIdentifier"], images=images,
                    speechPackage=None, decision="PENDING",
                    trials={key: dict(status="NOT RUN", evidence=None) for key in TRIALS})
    with output.open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(evidence, stream, indent=2)
        stream.write("\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("output", type=Path)
    for option in ("commit", "tree", "sha256"):
        parser.add_argument("--" + option, required=True)
    signing = parser.add_mutually_exclusive_group(required=True)
    signing.add_argument("--unsigned-preview", action="store_true")
    signing.add_argument("--certificate-sha256")
    args = parser.parse_args()
    prepare(args.folder, args.output, args.commit, args.tree, args.sha256, args.certificate_sha256)
