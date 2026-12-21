from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).parent))
from Validation.solution import validate_architecture_dependency, verify_solution


class SolutionBoundaryChecks(unittest.TestCase):
    def setUp(self):
        self.root = Path("E:/boundary-fixture")

    def test_features_cannot_reference_session_projects(self):
        source = self.root / "src/Features/AL.Extensions/AL.Extensions.csproj"
        target = self.root / "src/Sessions/AL.Session.Contracts/AL.Session.Contracts.csproj"
        with self.assertRaisesRegex(ValueError, "AL.Extensions -> AL.Session.Contracts"):
            validate_architecture_dependency(self.root, source, target,
                                             "AL.Extensions", "AL.Session.Contracts")

    def test_desktop_cannot_reference_session_transport(self):
        source = self.root / "src/Apps/AL.Desktop/AL.Desktop.csproj"
        target = self.root / "src/Sessions/AL.Session.Transport/AL.Session.Transport.csproj"
        with self.assertRaisesRegex(ValueError, "AL.Desktop -> AL.Session.Transport"):
            validate_architecture_dependency(self.root, source, target,
                                             "AL.Desktop", "AL.Session.Transport")

    def test_workspaces_may_reference_discovery(self):
        source = self.root / "src/Features/AL.Workspaces/AL.Workspaces.csproj"
        target = self.root / "src/Features/AL.Discovery/AL.Discovery.csproj"
        validate_architecture_dependency(self.root, source, target,
                                         "AL.Workspaces", "AL.Discovery")

    def test_current_solution_passes(self):
        verify_solution(Path(__file__).parents[2])


if __name__ == "__main__":
    unittest.main()
