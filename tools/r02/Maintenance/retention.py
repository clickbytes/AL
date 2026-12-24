"""Decide which build output may be removed, then remove it. Planning never touches the disk."""
from dataclasses import dataclass, field
from datetime import datetime, timedelta
import os
from pathlib import Path
import re

from Installation.removal import REMOVED, remove_rest, uninstall
from Release.cleanup import is_redirected, remove_tree

LAUNCHER_STAGE = re.compile(r"run-(release|debug)-[0-9a-f]{32}")
TEMP_FOLDER = re.compile(r"al-.+", re.IGNORECASE)
# The ModuleApps checkout is a build input that lives under artifacts/.
PROTECTED = frozenset({"dsmoduleapps"})
# Iteration evidence builds are cited by the README and by verification commands.
EVIDENCE = re.compile(r"it-\d+.*")
# run.ps1 looks for the pinned Devolutions package here, so it is an input too.
PROTECTED_TEMP = frozenset({"al-vtalt0003"})
RUNTIME = "session-runtime"
INTERMEDIATES = "artifacts"


@dataclass(frozen=True)
class Policy:
    keep_releases: int = 2
    keep_debug: int = 1
    keep_runtimes: int = 2
    min_idle: timedelta = timedelta(hours=1)
    stage_max_age: timedelta = timedelta(hours=72)
    runtime_max_age: timedelta = timedelta(days=7)
    temp_max_age: timedelta = timedelta(hours=48)
    other_max_age: timedelta | None = None


@dataclass(frozen=True)
class Action:
    op: str  # remove, trim (drop the intermediates only), keep or report
    path: Path
    reason: str
    size: int = 0
    # Takes the path and says whether it is gone. An installed host is removed in its own way.
    remover: object = field(default=None, compare=False)


def tree_size(path):
    total, stack = 0, [path]
    while stack:
        with os.scandir(stack.pop()) as entries:
            for entry in entries:
                try:
                    if entry.is_dir(follow_symlinks=False):
                        if not entry.is_symlink():
                            stack.append(entry.path)
                    else:
                        total += entry.stat(follow_symlinks=False).st_size
                except OSError:
                    pass
    return total


def newest_change(path):
    """Latest modification time under path. A build writes files continuously, so this detects one in progress."""
    newest, stack = path.stat().st_mtime, [path]
    while stack:
        try:
            with os.scandir(stack.pop()) as entries:
                for entry in entries:
                    try:
                        newest = max(newest, entry.stat(follow_symlinks=False).st_mtime)
                        if entry.is_dir(follow_symlinks=False) and not entry.is_symlink():
                            stack.append(entry.path)
                    except OSError:
                        pass
        except OSError:
            pass
    return newest


def idle_for(path, now, *, deep=True, marker=None):
    stamp = newest_change(path) if deep else path.stat().st_mtime
    if marker is not None and marker.exists():
        stamp = max(stamp, marker.stat().st_mtime)
    return now - datetime.fromtimestamp(stamp)


def is_stage(path):
    """publish.py always leaves the isolated source copy next to its logs and manifests."""
    return (path / "source").is_dir() or (path / "inputs.json").is_file()


def newest_first(paths, stamp):
    return sorted(paths, key=lambda path: stamp(path).stat().st_mtime, reverse=True)


def launcher_actions(releases, debugs, policy, now, running):
    """run.ps1 builds. Keep the newest complete ones and clear failed or superseded attempts."""
    actions = []

    # run.ps1 writes this mark after a successful publication. The program exists before the build is complete.
    def mark(path, debug):
        return path / ("debug.ready" if debug else "run.ready")

    def done(path, debug):
        return mark(path, debug).is_file() and (path / "app" / "AL.Desktop.exe").is_file()

    for group, debug, keep in ((releases, False, policy.keep_releases), (debugs, True, policy.keep_debug)):
        finished = [path for path in group if done(path, debug)]
        newest = newest_first(finished, lambda path: mark(path, debug))[:keep]
        for path in group:
            if path in newest:
                actions.append(Action("keep", path, f"one of the newest {keep} completed builds"))
                continue
            complete = path in finished
            idle = idle_for(path, now, deep=not complete, marker=mark(path, debug) if complete else None)
            if idle < policy.min_idle:
                actions.append(Action("keep", path, "changed recently"))
            elif running.using(path):
                actions.append(Action("keep", path, "a running process uses it"))
            else:
                actions.append(Action("remove", path, "superseded build" if complete else "incomplete build",
                                      tree_size(path)))
    return actions


def stage_actions(stages, policy, now, running):
    """Published stages from tests and experiments. Their compiler intermediates are never needed again."""
    actions = []
    for path in stages:
        idle = idle_for(path, now)
        intermediates = path / INTERMEDIATES
        if idle < policy.min_idle:
            actions.append(Action("keep", path, "changed recently"))
        elif running.using(path):
            actions.append(Action("keep", path, "a running process uses it"))
        elif idle >= policy.stage_max_age:
            actions.append(Action("remove", path, f"idle for {idle.days * 24 + idle.seconds // 3600} h", tree_size(path)))
        elif intermediates.is_dir():
            actions.append(Action("trim", intermediates, "compiler intermediates", tree_size(intermediates)))
        else:
            actions.append(Action("keep", path, "already trimmed"))
    return actions


def other_actions(others, policy, now, running):
    """Anything else is somebody's experiment. List it, and remove only when asked to by age."""
    actions = []
    for path in others:
        size = tree_size(path)
        if policy.other_max_age is None:
            actions.append(Action("report", path, "unknown directory", size))
            continue
        idle = idle_for(path, now)
        if idle >= policy.other_max_age and not running.using(path):
            actions.append(Action("remove", path, f"idle for {idle.days} d", size))
        else:
            actions.append(Action("report", path, "unknown directory, recent or in use", size))
    return actions


def runtime_actions(runtime, policy, now, running):
    """Installed host generations. A generation a host runs from is never touched."""
    folders = [path for path in runtime.iterdir() if path.is_dir() and not is_redirected(path)]
    generations = [path for path in folders
                   if not path.name.startswith(REMOVED) and (path / "session.runtime").is_file()]
    newest = newest_first(generations, lambda path: path / "session.runtime")[:policy.keep_runtimes]
    actions = [Action("remove", path, "rest of an interrupted removal", tree_size(path),
                      lambda rest: remove_rest(rest, running))
               for path in folders if path.name.startswith(REMOVED) and not running.using(path)]

    def idle_time(path):
        return idle_for(path, now, deep=False, marker=path / "session.clients")

    def remove(path):
        # A client may have registered since the plan was made.
        return uninstall(path, running, lambda host: idle_time(host) >= policy.runtime_max_age)

    for path in generations:
        idle = idle_time(path)
        if path in newest:
            actions.append(Action("keep", path, f"one of the newest {policy.keep_runtimes} runtimes"))
        elif idle < policy.runtime_max_age:
            actions.append(Action("keep", path, "installed recently"))
        elif running.using(path):
            actions.append(Action("keep", path, "a running host uses it"))
        else:
            actions.append(Action("remove", path, "runtime without a host", tree_size(path), remove))
    return actions


def temp_actions(temp, policy, now, running):
    actions = []
    for path in sorted(temp.iterdir()):
        if not path.is_dir() or is_redirected(path) or not TEMP_FOLDER.fullmatch(path.name):
            continue
        if path.name.lower() in PROTECTED_TEMP:
            actions.append(Action("keep", path, "pinned build input"))
            continue
        idle = idle_for(path, now)
        if idle >= policy.temp_max_age and not running.using(path):
            actions.append(Action("remove", path, f"temporary directory idle for {idle.days * 24 + idle.seconds // 3600} h",
                                  tree_size(path)))
    return actions


def plan(root, policy, now, running, *, scope="all", temp=None, keep=()):
    root = Path(root)
    pinned = {os.path.normcase(os.path.abspath(path)) for path in keep}
    releases, debugs, stages, others, actions, runtime = [], [], [], [], [], None
    for child in sorted(root.iterdir()):
        name = child.name.lower()
        if is_redirected(child):
            actions.append(Action("keep", child, "link, never followed"))
        elif not child.is_dir():
            continue
        elif os.path.normcase(os.path.abspath(child)) in pinned:
            actions.append(Action("keep", child, "selected for the current run"))
        elif EVIDENCE.fullmatch(name):
            actions.append(Action("keep", child, "iteration evidence"))
        elif name == RUNTIME:
            runtime = child
        elif name in PROTECTED:
            actions.append(Action("keep", child, "required by the build"))
        elif match := LAUNCHER_STAGE.fullmatch(name):
            (releases if match[1] == "release" else debugs).append(child)
        elif is_stage(child):
            stages.append(child)
        else:
            others.append(child)
    actions += launcher_actions(releases, debugs, policy, now, running)
    if scope == "all":
        actions += stage_actions(stages, policy, now, running)
        actions += other_actions(others, policy, now, running)
        if runtime is not None:
            actions += runtime_actions(runtime, policy, now, running)
        if temp is not None:
            actions += temp_actions(Path(temp), policy, now, running)
    return actions


def apply(actions, allowed_parents):
    """Perform remove and trim actions. Returns (bytes freed, paths that could not be removed)."""
    parents = {Path(os.path.normcase(os.path.abspath(parent))) for parent in allowed_parents}
    freed, failed = 0, []
    for action in actions:
        if action.op not in ("remove", "trim"):
            continue
        parent = Path(os.path.normcase(os.path.abspath(action.path.parent)))
        trimmed = action.op == "trim"
        owner = Path(os.path.normcase(os.path.abspath(action.path.parent.parent))) if trimmed else parent
        if owner not in parents or action.path.name == "":
            raise ValueError(f"refusing to remove a path outside the managed folders: {action.path}")
        if (action.remover or remove_tree)(action.path):
            freed += action.size
        else:
            failed.append(action.path)
    return freed, failed
