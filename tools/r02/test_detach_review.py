"""Exercise the recovery and detached-session audit on isolated copies."""
import json
from pathlib import Path
import shutil
import tempfile
import unittest

from verify import EVIDENCE
from verify_endurance import active, quiet
from verify_lifetime import trend
from verify_recovery import verify
from verify_sessions import read


class ReviewTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        shutil.copytree(EVIDENCE / 'build/rc06', self.root / 'build/rc06')

    def copy(self, name):
        target = self.root / name
        shutil.copytree(EVIDENCE / name, target)
        shutil.copyfile((EVIDENCE / name).with_suffix('.log'), target.with_suffix('.log'))
        return target

    def test_drawn_state(self):
        target = self.copy('review/window-01')
        # RC06 is immutable and predates the shared build settings. It cannot
        # satisfy a live workspace check, even when its recorded output is valid.
        with self.assertRaisesRegex(ValueError, 'missing shared inputs'):
            verify(self.root, 'rc06')
        verify(self.root, 'rc06', archive=True)
        log = target.with_suffix('.log')
        log.write_text(log.read_text().replace('observer=263659', 'observer=263658'))
        with self.assertRaisesRegex(ValueError, 'window recovery'):
            verify(self.root, 'rc06', archive=True)

    def test_silence(self):
        target = self.copy('lifecycle/rc06-quiet-short')
        quiet(self.root, 6)
        path = target / 'resume.json'
        data = read(path)
        data['before'] += 1
        path.write_text(json.dumps(data))
        with self.assertRaisesRegex(ValueError, 'quiet progress'):
            quiet(self.root, 6)

    def test_sample_loss(self):
        target = self.root / 'samples'
        target.mkdir()
        path = target / 'absence.jsonl'
        samples = [json.dumps(dict(seconds=i, handles=20, private=1048576)) for i in range(0, 2401, 10)]
        path.write_text('\n'.join(samples))
        result = trend(target, 2400)
        self.assertEqual(len(result['quarters']), 2)
        self.assertEqual(result['windows'], [[1, 20]] * 8)
        del samples[28]
        path.write_text('\n'.join(samples))
        with self.assertRaisesRegex(ValueError, 'sampling'):
            trend(target, 2400)

    def test_current_requires_control(self):
        target = self.copy('lifecycle/rc06-update-01')
        # A legacy record can lack CanWrite. The final candidate requires it on return.
        path = target / 'return.json'
        data = read(path)
        self.assertIs(data.pop('CanWrite'), True)
        path.write_text(json.dumps(data))
        destination = target.with_name('rc06-update-endurance')
        target.rename(destination)
        with self.assertRaisesRegex(ValueError, 'return report status'):
            active(self.root, 'rc06', 'update', 3600)


if __name__ == '__main__':
    unittest.main()
