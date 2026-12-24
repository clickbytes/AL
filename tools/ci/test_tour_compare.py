import contextlib
import io
import shutil
import tempfile
import unittest
from pathlib import Path

import tour_compare


class TourCompareTest(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="al-tour-compare-"))
        self.before = self.root / "before"
        self.after = self.root / "after"
        self.before.mkdir()
        self.after.mkdir()

    def tearDown(self):
        shutil.rmtree(self.root)

    def write(self, folder, name, content):
        (folder / name).write_bytes(content)

    def test_equal_folders_have_no_difference(self):
        for folder in (self.before, self.after):
            self.write(folder, "empty-start-window.png", b"picture")
            self.write(folder, "empty-texts.tsv", b"view\ttext\nstart\tHello\n")

        self.assertEqual([], tour_compare.compare(self.before, self.after))

    def test_lists_removed_added_and_changed_files(self):
        self.write(self.before, "empty-tool-old.png", b"1")
        self.write(self.after, "empty-tool-new.png", b"1")
        self.write(self.before, "empty-start-window.png", b"1")
        self.write(self.after, "empty-start-window.png", b"2")
        self.write(self.after, "notes.txt", b"ignored")

        self.assertEqual(["removed empty-tool-old.png", "added empty-tool-new.png",
                          "changed empty-start-window.png"], tour_compare.compare(self.before, self.after))

    def test_lists_changed_table_rows(self):
        self.write(self.before, "live-texts.tsv", "view\ttext\nstart\tDetach\nstart\tKeep\n".encode())
        self.write(self.after, "live-texts.tsv", "view\ttext\nstart\tClose…\nstart\tKeep\n".encode())

        self.assertEqual(["changed live-texts.tsv", "rows of live-texts.tsv:", "  -start\tDetach", "  +start\tClose…"],
                         tour_compare.compare(self.before, self.after))

    def test_lists_the_rows_of_an_added_table(self):
        self.write(self.after, "connected-texts.tsv", b"view\ttext\n")

        self.assertEqual(["added connected-texts.tsv", "rows of connected-texts.tsv:", "  +view\ttext"],
                         tour_compare.compare(self.before, self.after))

    def test_exit_code_is_zero_with_differences_and_wrong_arguments(self):
        self.write(self.before, "a.png", b"1")
        for arguments in ([str(self.before), str(self.after)], [str(self.root / "missing"), str(self.after)], []):
            with contextlib.redirect_stdout(io.TextIOWrapper(io.BytesIO(), encoding="utf-8")):
                self.assertEqual(0, tour_compare.main(arguments))


if __name__ == "__main__":
    unittest.main()
