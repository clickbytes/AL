"""Compare the same work in a terminal of AL and in a plain console. README.md says how it is measured."""
import argparse
import ctypes
from datetime import datetime
import hashlib
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "r02"))

from publish import CORE  # noqa: E402
from Release.cleanup import remove_tree  # noqa: E402

import bundle  # noqa: E402
import live  # noqa: E402
import measure  # noqa: E402
import report  # noqa: E402
from scenarios import SCENARIOS, Context  # noqa: E402


def options(arguments):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("job", type=Path, help=r"folder on the build drive, such as F:\Build\AL\bench")
    parser.add_argument("--runs", type=int, help="counted runs on each side (default 5, git status minimum 30)")
    parser.add_argument("--threshold", type=float, help="exit with 1 when a ratio of medians is above this, e.g. 1.05")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--scenario", action="append", choices=[each.name for each in SCENARIOS],
                      help="compare only this; can be repeated")
    mode.add_argument("--live", action="append", choices=live.CASES,
                      help="profile concurrent terminals instead of comparing commands; can be repeated")
    parser.add_argument("--host", type=Path, help="folder of a published session host, instead of a Release build")
    parser.add_argument("--repository", type=Path, help="a large repository for git status, instead of a generated one")
    parser.add_argument("--modules", type=Path, help="ModuleApps checkout")
    parser.add_argument("--core", type=Path, help="the pinned Devolutions.Terminal.Core.dll")
    parsed = parser.parse_args(arguments)
    if parsed.runs is not None and parsed.runs < 1:
        parser.error("--runs needs at least 1")
    if parsed.live and (parsed.threshold is not None or parsed.repository or parsed.runs is not None):
        parser.error("--runs, --threshold and --repository apply only to command comparisons")
    parsed.runs = parsed.runs or 5
    return parsed


def priority():
    """The priority class of this process. The host, the shells and the builds inherit an idle or lowered one."""
    kernel = ctypes.windll.kernel32
    kernel.GetCurrentProcess.restype = ctypes.c_void_p
    kernel.GetPriorityClass.argtypes = [ctypes.c_void_p]
    return {0x40: "idle", 0x4000: "below normal"}.get(kernel.GetPriorityClass(kernel.GetCurrentProcess()), "normal")


def environment(folder):
    """The host, the shells and the builds of this comparison: a temporary folder and an instance of their own."""
    temporary = folder / "tmp"
    temporary.mkdir()
    return dict(os.environ, TEMP=str(temporary), TMP=str(temporary), AL_SESSION_INSTANCE=str(uuid.uuid4()),
                DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", MSBUILDDISABLENODEREUSE="1")


def compare(chosen, context, programs, variables, runs, threshold):
    """Measure one scenario after another. Each gets a host of its own, which ends before the next one."""
    for each in chosen:
        if shutil.which(each.program) is None:
            print(f"{each.title}: skipped, {each.program} was not found on PATH.", flush=True)
            yield report.skipped(each.name, each.title, f"{each.program} was not found on PATH")
            continue
        print(f"{each.title}: preparing", flush=True)
        order = measure.order(runs, each.name)
        steps = [measure.Step(side, folder, command)
                 for (side, _), (folder, command) in zip(order, each.prepare(context, len(order)))]
        print(f"{each.title}: measuring {len(steps)} runs", flush=True)
        log = context.folder / f"{each.name}.log"
        try:
            measured = measure.run(programs, steps, variables, log, timeout=3 * 60 * 60)
        except (RuntimeError, ValueError, subprocess.SubprocessError) as error:
            print(f"{each.title}: {error}", file=sys.stderr)
            # The error names folders of this computer, which the report leaves out.
            yield report.failed(each.name, each.title, f"the runner stopped, see {log.name} in the working folder")
            continue
        samples = [(side, counted, seconds, succeeded)
                   for (side, counted), (seconds, succeeded) in zip(order, measured)]
        yield report.scenario(each.name, each.title, samples, threshold)


def source():
    def git(*args):
        return subprocess.run(["git", "-c", f"safe.directory={ROOT.as_posix()}", "-C", str(ROOT), *args],
                              check=True, capture_output=True, text=True).stdout.strip()

    commit = git("rev-parse", "--short", "HEAD")
    return commit + ("+local" if git("status", "--porcelain", "--", "tools/bench", "src/Sessions") else "")


def document(arguments, started, commit, scenarios):
    # No machine, user or path names: the report goes into public issues.
    return {"started": started.isoformat(timespec="seconds"), "commit": commit, "system": platform.platform(),
            "processors": os.cpu_count(), "priority": priority(), "runs": arguments.runs,
            "threshold": arguments.threshold,
            "host": "a supplied build" if arguments.host else "Release build of this checkout (JIT)",
            "scenarios": scenarios}


def main(arguments=None):
    arguments = options(arguments)
    if os.name != "nt":
        sys.exit("The comparison needs Windows.")
    started = datetime.now().astimezone()
    job = arguments.job.resolve()
    folder = job / f"bench-{started:%Y%m%d-%H%M%S}"
    folder.mkdir(parents=True)
    if priority() != "normal":
        print(f"warning: everything here runs at {priority()} priority. The numbers depend on what else runs.",
              file=sys.stderr)
    code = 2
    try:
        commit = source()
        variables = environment(folder)
        checkouts = [ROOT, bundle.main_checkout(ROOT)]
        build_options = bundle.build_options(bundle.find_modules(checkouts, arguments.modules),
                                             bundle.find_core(checkouts, CORE, arguments.core))
        print("Building the runner" + ("" if arguments.host else " and the session host"), flush=True)
        host = (arguments.host.resolve() if arguments.host
                else bundle.build_host(ROOT, folder, build_options, variables))
        runner = bundle.build_runner(ROOT, folder, build_options, variables)
        programs = bundle.assemble(folder / "bundle", host, runner)
        context = Context(ROOT, folder, build_options,
                          arguments.repository.resolve() if arguments.repository else None)
        chosen = [each for each in SCENARIOS if not arguments.scenario or each.name in arguments.scenario]
        if arguments.live:
            samples = live.measure_cases(arguments.live, context, programs, variables)
        else:
            samples = compare(chosen, context, programs, variables, arguments.runs, arguments.threshold)
        result = document(arguments, started, commit, list(samples))
        result["hostSha256"] = hashlib.sha256((programs / measure.HOST).read_bytes()).hexdigest()
        if arguments.live:
            result["mode"] = "live"
            del result["runs"]
        paths = report.write(job, folder.name, result)
        print()
        print(report.markdown(result))
        print(f"Report: {paths[0]}\n        {paths[1]}")
        code = report.exit_code(result)
    except (OSError, RuntimeError, ValueError, subprocess.SubprocessError) as error:
        print(f"The comparison stopped: {error}", file=sys.stderr)
    finally:
        if code == 2:
            print(f"The working folder stays for a look: {folder}", file=sys.stderr)
        elif not remove_tree(folder):
            print(f"warning: could not remove {folder}", file=sys.stderr)
    return code


if __name__ == "__main__":
    sys.exit(main())
