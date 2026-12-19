"""Run a managed startup-selection experiment against a disposable SQLite catalog."""
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from desktop_trial import Trial, CONSOLE

trial = Trial(HERE / "Startup.cs.txt", CONSOLE, system_temp="--system-temp" in sys.argv)
if "--explicit-time" in sys.argv:
    import marker
    marker.apply(trial.root)
    trial.env["AL_STUDY_CLOCK"] = "explicit"
else:
    trial.env["AL_STUDY_CLOCK"] = "legacy"
trial.run()
