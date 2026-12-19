"""Check published win-x64 programs against explicit observations on stdin."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


def valid(cells):
    return 0, f"cells={cells} overflow=rejected reuse=ok reflection=off\n", ""


INVALID_GRID = (2, "", "invalid_grid\n")
INVALID_JSON = (2, "", "invalid_json\n")
CASES = {
    '{"Columns":80,"Rows":24}': valid(1920),
    '{"Rows":1,"Columns":1}': valid(1),
    '{"Columns":32767,"Rows":32767}': valid(1073676289),
    '{"Columns":0,"Rows":24}': INVALID_GRID,
    '{"Columns":80,"Rows":-1}': INVALID_GRID,
    '{"Columns":32768,"Rows":1}': INVALID_GRID,
    '{"Rows":1}': INVALID_GRID,
    '{"Columns":"80","Rows":24}': INVALID_JSON,
    '{"Columns":80,"Rows":24,"Extra":0}': INVALID_JSON,
    'null': INVALID_JSON,
    '{': INVALID_JSON,
    '': INVALID_JSON,
}


def check(executable, environment):
    print("exe sha256", hashlib.sha256(executable.read_bytes()).hexdigest())
    for data, expected in CASES.items():
        result = subprocess.run([executable], input=data, capture_output=True, text=True,
                                timeout=10, env=environment, cwd=executable.parent)
        actual = result.returncode, result.stdout, result.stderr
        if actual != expected:
            raise RuntimeError(f"{data!r}: expected {expected!r}, got {actual!r}")
        print("PASS", repr(data), actual)


def verify(root):
    relative = Path("publish/AL.AotProbe/release_win-x64/AL.AotProbe.exe")
    print("managed")
    check(root / "managed" / relative, os.environ)
    with tempfile.TemporaryDirectory() as directory:
        target = Path(directory)
        native = target / relative.name
        shutil.copyfile(root / "aot" / relative, native)
        print("native (EXE alone, DOTNET_ROOT and DOTNET_ROOT_X64 point to its directory)")
        check(native, dict(os.environ, DOTNET_ROOT=directory, DOTNET_ROOT_X64=directory))


if __name__ == "__main__":
    verify(Path(sys.argv[1]).resolve())
