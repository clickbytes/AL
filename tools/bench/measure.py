"""Run a plan of steps with an isolated session host and the runner beside it."""
import subprocess
from typing import NamedTuple

HOST = "AL.SessionHost.exe"
RUNNER = "AL.SessionProbe.exe"


class Step(NamedTuple):
    side: str  # "al" or "plain"
    folder: object
    command: str


def order(runs, scenario=None):
    """One uncounted run on each side to warm caches, then the counted pairs. Who starts a pair alternates."""
    if scenario == "git-status":
        runs = max(30, runs)
    steps = [("al", False), ("plain", False)]
    for run in range(runs):
        steps += [(side, True) for side in (("al", "plain") if run % 2 == 0 else ("plain", "al"))]
    return steps


def plan(steps):
    """The text that the runner reads: a line for each step with its side, folder and command."""
    for step in steps:
        if any(character in f"{step.folder}{step.command}" for character in "\t\r\n"):
            raise ValueError(f"A step must fit on one line: {step.command!r}")
    return "".join(f"{step.side}\t{step.folder}\t{step.command}\n" for step in steps)


def results(output, count):
    """Read the lines of the runner into (seconds, succeeded), one for each step."""
    found = []
    for line in output.splitlines():
        number, seconds, outcome = line.split("\t")
        if int(number) != len(found) or outcome not in ("ok", "failed"):
            raise ValueError(f"Unexpected line of the runner: {line}")
        found.append((float(seconds), outcome == "ok"))
    if len(found) != count:
        raise ValueError(f"The runner measured {len(found)} of {count} steps.")
    return found


def run(bundle, steps, environment, log, timeout):
    """Measure the steps with a host that is started for them and ends after them."""
    plan_file = bundle / "plan.txt"
    plan_file.write_text(plan(steps), encoding="utf-8")
    output = invoke(bundle, lambda _: [plan_file], environment, log, timeout)
    return results(output, len(steps))


def invoke(bundle, arguments, environment, log, timeout):
    """Run a probe against a new host. The live probe also checks the host process identity."""
    hidden = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    with open(log, "wb") as errors:
        host = subprocess.Popen([bundle / HOST], cwd=bundle, env=environment, stdin=subprocess.DEVNULL,
                                stdout=errors, stderr=errors, creationflags=hidden)
        try:
            done = subprocess.run([bundle / RUNNER, *arguments(host.pid)], cwd=bundle, env=environment,
                                  stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=errors,
                                  creationflags=hidden, timeout=timeout)
        finally:
            # Without clients and terminals the host ends by itself after a few seconds.
            try:
                host.wait(timeout=30)
            except subprocess.TimeoutExpired:
                host.kill()
                host.wait(timeout=10)
    if done.returncode != 0:
        raise RuntimeError(f"The runner ended with {done.returncode}. See {log}")
    return done.stdout.decode("utf-8")
