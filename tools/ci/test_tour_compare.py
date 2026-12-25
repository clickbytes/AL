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

    def run_main(self, *arguments):
        output = io.BytesIO()
        stream = io.TextIOWrapper(output, encoding="utf-8")
        with contextlib.redirect_stdout(stream):
            code = tour_compare.main([str(argument) for argument in arguments])
            stream.flush()
        return code, output.getvalue().decode().splitlines()

    def test_differences_end_with_zero_and_name_the_counts(self):
        self.write(self.before, "empty-start-window.png", b"1")
        self.write(self.after, "empty-start-window.png", b"2")
        self.write(self.after, "live-start-window.png", b"2")

        self.assertEqual((0, ["compared: 1 files before, 2 files after", "added live-start-window.png",
                              "changed empty-start-window.png"]), self.run_main(self.before, self.after))

    def test_a_side_without_tour_files_is_not_equal(self):
        self.write(self.after, "photo.png", b"not of the tour")

        code, lines = self.run_main(self.before, self.after)

        self.assertEqual(2, code)
        self.assertEqual("compared: 0 files before, 0 files after", lines[0])
        self.assertNotIn("no difference", lines)
        self.write(self.before, "empty-start-window.png", b"1")
        self.assertEqual(2, self.run_main(self.before, self.after)[0])

    def test_a_missing_folder_and_wrong_arguments_end_with_two(self):
        self.assertEqual(2, self.run_main(self.root / "missing", self.after)[0])
        self.assertEqual(2, self.run_main()[0])


if __name__ == "__main__":
    unittest.main()
