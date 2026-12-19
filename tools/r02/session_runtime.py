"""Install a verified release into a stable, checkout-local Windows runtime."""
import argparse
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import stat
import tempfile
import uuid

from current_release import current_sources, verified_release
from publish import CORE, ROOT, digest, require

HOST = "AL.SessionHost.exe"
DESKTOP = "AL.Desktop.exe"
FORMAT = "al-session-runtime-v1"
CLIENT = re.compile(r"AL\.Desktop\.([0-9a-f]{64})\.exe")


def fingerprint(inputs, manifest, build):
    # AOT outputs can vary by stage. Keep the original host if its source closure,
    # client protocol and shared native dependencies are unchanged.
    front = ("src/AL.Desktop/", "src/AL.Workspaces/", "src/AL.Commands/")
    backend = {k: v for k, v in inputs.items() if k.startswith("src/") and not k.startswith(front)}
    require(any(k.startswith("src/AL.SessionHost/") for k in backend), "missing host inputs")
    shared = {k: v for k, v in manifest.items()
              if k not in (HOST, DESKTOP, "session.images") and not k.startswith("licenses/")}
    require({"x64/OpenConsole.exe", "conpty.dll"} <= shared.keys(), "missing runtime files")
    material = json.dumps([FORMAT, CORE, backend, shared, build], sort_keys=True).encode()
    return hashlib.sha256(material).hexdigest(), shared


def plain(path):
    if path.exists():
        info = path.lstat()
        require(not getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
                and not path.is_symlink(), f"unexpected redirected runtime file: {path.name}")
    return path


@contextmanager
def installation_lock(root):
    import msvcrt
    root.mkdir(exist_ok=True, parents=True)
    with plain(root / ".install.lock").open("a+b") as lock:
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_LOCK, 1)
        try:
            yield
        finally:
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)


def install_file(source, destination, expected):
    if not plain(destination).exists():
        tmp = destination.with_name(uuid.uuid4().hex + ".tmp")
        try:
            with source.open("rb") as src, tmp.open("xb") as dst:
                shutil.copyfileobj(src, dst)
            require(digest(tmp) == expected, "source changed during installation")
            tmp.rename(destination)
        finally:
            tmp.unlink(missing_ok=True)
    require(digest(destination) == expected, f"runtime file differs: {destination.name}")


def register(directory, source, expected):
    name = f"AL.Desktop.{expected}.exe"
    require(CLIENT.fullmatch(name), "invalid desktop digest")
    roster = plain(directory / "session.clients")
    entries = {}
    if roster.exists():
        for line in roster.read_text(encoding="ascii").splitlines():
            pin, image = line.split()
            match = CLIENT.fullmatch(image)
            require(match and match[1] == pin and image not in entries, "invalid client registry")
            entries[image] = pin
    install_file(source, directory / name, expected)
    if name not in entries:
        entries[name] = expected
        tmp = directory / (uuid.uuid4().hex + ".tmp")
        try:
            with tmp.open("x", encoding="ascii") as output:
                for image, pin in entries.items():
                    print(pin, image, file=output)
            os.replace(tmp, roster)
        finally:
            tmp.unlink(missing_ok=True)
    return directory / name


def install(stage, root, release):
    source = stage / "app"
    inputs, manifest, build_info = release
    require(build_info["core"] == CORE and build_info["configuration"] == "Release", "wrong runtime build")
    key, shared = fingerprint(inputs, manifest, build_info)
    directory = root / key[:24]
    with installation_lock(plain(root)):
        if not plain(directory).exists():
            # Publish the entire host tree in one rename. Never overwrite a running host.
            with tempfile.TemporaryDirectory(dir=root) as work:
                build = Path(work) / "app"
                build.mkdir()
                for name, pin in {**shared, HOST: manifest[HOST]}.items():
                    rel = Path(name)
                    require(not rel.anchor and ".." not in rel.parts, "invalid bundle path")
                    (build / rel).parent.mkdir(exist_ok=True, parents=True)
                    install_file(source / rel, build / rel, pin)
                shutil.copytree(source / "licenses", build / "licenses")
                marker = build / "session.runtime"
                marker.write_text(key, encoding="ascii")
                (build / "session.images").write_text(
                    f"{manifest[HOST]} {HOST}\n{digest(marker)} session.runtime\n", encoding="ascii")
                register(build, source / DESKTOP, manifest[DESKTOP])
                build.rename(directory)
        marker = plain(directory / "session.runtime")
        require(marker.read_text(encoding="ascii") == key, "wrong runtime generation")
        expected_pins = [f"{digest(plain(directory / HOST))} {HOST}", f"{digest(marker)} session.runtime"]
        require(plain(directory / "session.images").read_text(encoding="ascii").splitlines() == expected_pins,
                "invalid runtime image pins")
        for name, pin in shared.items():
            require(digest(plain(directory / name)) == pin, "runtime dependency differs")
        return register(directory, source / DESKTOP, manifest[DESKTOP])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    stage = parser.parse_args().stage.resolve(strict=True)
    require(stage.parent == (ROOT / "artifacts").resolve() and (stage / "run.ready").is_file(),
            "expected a completed release in this checkout")
    release = verified_release(stage, current_sources(ROOT))
    require(release, "invalid or stale release")
    print(install(stage, ROOT / "artifacts" / "session-runtime", release))
