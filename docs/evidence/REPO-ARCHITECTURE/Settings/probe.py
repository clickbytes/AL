"""Run from a Windows checkout with the .NET 10 SDK and the DesktopDpi dependencies."""
import argparse
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from desktop_trial import Trial


def main():
    parser = argparse.ArgumentParser()
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--candidate", action="store_true")
    modes.add_argument("--toolkit", action="store_true")
    args = parser.parse_args()
    trial = Trial(HERE / "Probe.cs.txt")
    if args.candidate or args.toolkit:
        import candidate
        candidate.apply(trial.root)
    if args.toolkit:
        import toolkit_trial
        toolkit_trial.apply(trial.root)
    trial.run()
    if args.toolkit:
        toolkit_trial.verify(trial.root, trial.env)


if __name__ == "__main__":
    main()
