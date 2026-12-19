"""Exercise the measurement checks only on copies of the saved rehearsal."""
import json
from pathlib import Path
import shutil
import tempfile
import unittest

from verify import EVIDENCE, compute
from verify_sessions import read


class MeasurementChecks(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name) / 'trial'
        shutil.copytree(EVIDENCE / 'calibration/windows-01', self.root)
        self.plan = read(EVIDENCE / 'perf/protocol.json')
        self.manifests = {name: read(EVIDENCE / 'build/rc06' / (name + '.json'))
                          for name in ['lab', 'comparison']}

    def replay(self):
        return compute(self.root, self.root, self.plan, self.manifests, trial=True, archive=True)

    def test_baseline(self):
        self.assertEqual(self.replay(), read(self.root / 'summary.json'))

    def test_mismatch(self):
        checks = [
            ('P10.jsonl', 1, 'beginUtc', 1, 'overlapping'),
            ('T10.jsonl', 1, 'mode', 'comparison', 'unexpected sequence'),
            ('P10.jsonl', 1, 'beginTick', 0, 'overlapping'),
            ('rc06-01-lab/paint.json', None, 'CpuRate', 0, 'frame summary'),
            ('rc06-idle/run.json', None, 'images', {}, 'idle images'),
            ('rc06-warm/primer.json', None, 'Instance', 'wrong', 'startup identity'),
            ('rc06-cold-process/samples.jsonl', 0, 'readyMs', 0, 'startup delta'),
            ('rc06-starts/guest-01.json', None, 'ownerBirth', 1, 'instance'),
        ]
        for name, line, field, value, message in checks:
            with self.subTest(name=name, field=field):
                path = self.root / name
                original = path.read_bytes()
                if line is None:
                    data = json.loads(original)
                    data[field] = value
                    path.write_text(json.dumps(data))
                else:
                    rows = [json.loads(row) for row in original.splitlines()]
                    rows[line][field] = value
                    path.write_text('\n'.join(map(json.dumps, rows)))
                try:
                    with self.assertRaisesRegex((ValueError, RuntimeError), message):
                        self.replay()
                finally:
                    path.write_bytes(original)

    def test_missing_marker(self):
        path = self.root / 'rc06-01-lab/frames.csv'
        lines = path.read_text().splitlines()
        path.write_text('\n'.join(line for line in lines if not line.endswith(',64')))
        with self.assertRaisesRegex(RuntimeError, 'marker_sequence'):
            self.replay()


if __name__ == '__main__':
    unittest.main()
