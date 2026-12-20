import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from verify_preview_zip import CORE, digest, verify_provenance


class ZipProvenanceTests(unittest.TestCase):
    def test_candidate_metadata_and_source_are_both_checked(self):
        commit = "1" * 40
        with tempfile.TemporaryDirectory() as directory:
            stage = Path(directory)
            (stage / "inputs.json").write_text("{}")
            runtime = dict(rid="win-x64", configuration="Release", nativeAot=True, core=CORE,
                           publisher="a" * 64, sdk="10.0.403")
            (stage / "runtime-build.json").write_text(json.dumps(runtime))
            manifest = dict(runtimeIdentifier="win-x64", sourceInventorySha256=digest(stage / "inputs.json"),
                            stageReportedPublisherSha256=runtime["publisher"], sdk=runtime["sdk"],
                            coreSha256=CORE, distribution="internal-candidate", sourceCommit=commit)
            with patch("verify_preview_zip.verify_inputs") as check:
                verify_provenance(stage, manifest, commit)
                check.assert_called_once_with(stage, commit)
                for key in manifest:
                    with self.subTest(key=key), self.assertRaises(ValueError):
                        verify_provenance(stage, {**manifest, key: "incorrect"}, commit)
                check.side_effect = ValueError("source mismatch")
                with self.assertRaisesRegex(ValueError, "source mismatch"):
                    verify_provenance(stage, manifest, commit)
