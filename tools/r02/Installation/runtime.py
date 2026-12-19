"""Install immutable runtime generations and atomically register verified Desktop clients."""
from contextlib import contextmanager
import os
from pathlib import Path
import re
import shutil
import stat
import tempfile
import uuid

from publish import CORE, digest, require
from .compatibility import DESKTOP, HOST, fingerprint, logical_project_inputs

CLIENT = re.compile(r"AL\.Desktop\.([0-9a-f]{64})\.exe")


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
    if build_info.get("hostBuild"):
        inputs = logical_project_inputs(stage / "source", inputs)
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
