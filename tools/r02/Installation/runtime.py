"""Install immutable runtime generations and atomically register verified Desktop clients."""
import os
from pathlib import Path
import re
import shutil
import tempfile
import uuid

from Maintenance.processes import RunningImages
from publish import CORE, digest, require
from Release.cleanup import remove_tree
from .host_fingerprint import DESKTOP, HOST, fingerprint, logical_project_inputs
from .lock import installation_lock, plain
from .removal import set_aside

CLIENT = re.compile(r"AL\.Desktop\.([0-9a-f]{64})\.exe")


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
    else:
        # The cleanup counts a generation as used from the time of this file.
        os.utime(roster)
    return directory / name


def replace_if_damaged(directory, required):
    """Set aside a folder that lacks files, as an interrupted removal leaves it. It is never patched in place."""
    if not plain(directory).exists() or all(plain(directory / name).is_file() for name in required):
        return
    gone = set_aside(directory, RunningImages())
    require(gone, "the damaged session runtime is in use. Close its AL windows and hosts, then run again")
    remove_tree(gone)


def identify(stage, release):
    """The host's fingerprint, the folder name it selects and the files shared with the Desktop."""
    inputs, manifest, build_info = release
    require(build_info["core"] == CORE and build_info["configuration"] == "Release", "wrong runtime build")
    if build_info.get("hostBuild"):
        inputs = logical_project_inputs(stage / "source", inputs)
    key, shared = fingerprint(inputs, manifest, build_info)
    return key, key[:24], shared


def install(stage, root, release):
    source = stage / "app"
    manifest = release[1]
    key, name, shared = identify(stage, release)
    directory = root / name
    with installation_lock(plain(root)):
        replace_if_damaged(directory, ("session.runtime", "session.images", HOST, *shared))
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
