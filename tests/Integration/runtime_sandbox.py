"""Stage the pinned offline harness with the IT-0010 contract. Run from AL on Windows."""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


def run(exe, manifest, dest):
    exe = exe.resolve(strict=True)
    sha = json.loads(manifest.read_bytes())["aot"]
    if hashlib.sha256(exe.read_bytes()).hexdigest() != sha:
        raise ValueError("Unexpected EXE")
    dest.mkdir()
    tests = Path(__file__).resolve().parent
    offline = tests.parents[1] / "tools/aot-offline"
    with tempfile.TemporaryDirectory(prefix="al-runtime-guest-") as work:
        stage = Path(work)
        for file in ("Invoke-Sandbox.ps1", "Guest.ps1"):
            shutil.copyfile(offline/file, stage/file)
        script = (offline/"Test-Standalone.ps1").read_text(encoding="utf-8-sig")
        start = script.index("                    $record.cases += Invoke-GridCase")
        end = script.index("                } finally { $lock.Dispose() }", start)
        cases = """
                    $record.cases += Invoke-GridCase $staged '{"columns":80,"rows":24}' 0 ('{"cells":1920,"displayed":1920}' + "`n") ''
                    $record.cases += Invoke-GridCase $staged '{"columns":0,"rows":24}' 2 '' ('{"error":"invalid_grid"}' + "`n")
                    $record.broker = Test-BrokerOwner $staged
"""
        script = script[:start] + cases + script[end:]
        start_line = "$start.FileName = $Path"
        if script.count(start_line) != 1:
            raise ValueError("Unexpected CLI launch")
        script = script.replace(start_line, start_line + "\n    $start.Arguments = 'measure'")
        helper = (tests/"Guest-Broker.ps1").read_text()
        script = script.replace("function Invoke-GridCase(", helper+"\nfunction Invoke-GridCase(")
        (stage/"Test-Standalone.ps1").write_text(script, encoding="utf-8-sig")
        p = subprocess.run(["pwsh", "-NoProfile", "-File", stage/"Invoke-Sandbox.ps1",
                            "-Exe", exe, "-ExpectedSha256", sha, "-Utf8"], stdout=subprocess.PIPE,
                           text=True, timeout=160)
        root = Path(p.stdout.splitlines()[0]).resolve(strict=True)
        if root.parent != stage.parent or not root.name.startswith("AL-sandbox-"):
            raise ValueError("Unexpected report directory")
        for file in ("report.json", "image.json", "complete.txt", "failure.txt"):
            src = root/"reports"/file
            if src.is_file():
                shutil.copyfile(src, dest/file)
        p.check_returncode()
        data = json.loads((dest/"report.json").read_bytes())
        if data["broker"]["exitCode"] or data["broker"]["imageMatched"] is not True:
            raise ValueError("Broker exit")
        print("PASS sandbox runtime", sha, data["image"]["build"])


if __name__ == "__main__":
    run(*map(Path,sys.argv[1:]))
