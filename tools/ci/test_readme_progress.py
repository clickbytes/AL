import unittest

from readme_progress import (AREAS, BEGIN, CHECKS_BEGIN, CHECKS_END, END, README,
                             bar, render, replace_table, workflow_counts)


class ProgressTests(unittest.TestCase):
    def table(self, done, total, verified=(6, 9)):
        counts = {n: {"completed": done, "total": total} for n in AREAS}
        return render(dict.fromkeys(AREAS, verified), counts, "2026-12-31")

    def test_roadmap_cannot_change_verified_workflows(self):
        for done, total, label in [(2, 10, "2 / 10"), (0, 0, "No sub-issues"), (10, 10, "10 / 10")]:
            block = self.table(done, total)
            self.assertIn("2026-12-31 UTC", block)
            for number, name in AREAS.items():
                self.assertIn(f"| {name} | `██████▋░░░` 67% (6/9) | "
                              f"[{label}](https://github.com/clickbytes/AL/issues/{number})", block)
        with self.assertRaises(ValueError):
            self.table(11, 10)

    def test_extremes_and_fractional_cells(self):
        for done, total, expected in [
            (0, 5, "`░░░░░░░░░░` 0%"),
            (1, 500, "`▏░░░░░░░░░` <1%"),
            (3, 4, "`███████▌░░` 75%"),
            (499, 500, "`█████████▉` >99%"),
            (5, 5, "`██████████` 100%"),
        ]:
            with self.subTest(done=done, total=total):
                self.assertIn(expected, bar(done, total))
        for done, total in [(0, 0), (-1, 2), (3, 2)]:
            with self.assertRaises(ValueError):
                bar(done, total)

    def checklist(self):
        return "\n".join([CHECKS_BEGIN] + [
            f"### {name}\n\n- [x] [Passed](test.cs).\n- [ ] [Pending](issue)."
            for name in AREAS.values()] + [CHECKS_END])

    def test_checkboxes_affect_only_their_area(self):
        text = self.checklist().replace("- [ ]", "- [X]", 1)
        expected = dict.fromkeys(AREAS, (1, 2))
        expected[next(iter(AREAS))] = (2, 2)
        self.assertEqual(workflow_counts("- [x] Unrelated\n" + text), expected)

    def test_reject_incomplete_or_ambiguous_evidence(self):
        text = self.checklist()
        first = next(iter(AREAS.values()))
        for invalid in [text.replace(CHECKS_END, ""), text.replace(first, "Other"),
                        text.replace("- [x]", "- [?]"), text.replace("Pending", "Passed"),
                        text.replace("[Passed](test.cs)", "No link"),
                        text.replace(CHECKS_END, f"### {first}\n{CHECKS_END}"),
                        text.replace(f"### {first}\n\n- [x] [Passed](test.cs).\n- [ ] [Pending](issue).", "")]:
            with self.assertRaises(ValueError):
                workflow_counts(invalid)
        with self.assertRaises(ValueError):
            replace_table(BEGIN + text + END, "destroy")

    def test_committed_workflow_bars_match_the_checklist_offline(self):
        text = README.read_text(encoding="utf-8")
        table = text.partition(BEGIN)[2].partition(END)[0]
        for number, counts in workflow_counts(text).items():
            self.assertIn(f"| {AREAS[number]} | {bar(*counts)} |", table)

    def test_repeated_update_preserves_surrounding_text_and_line_endings(self):
        for newline in ["\n", "\r\n"]:
            original = newline.join(["Title", BEGIN, "previous", END, "More…", ""])
            updated = replace_table(original, "line one\nline two")
            self.assertEqual(original.replace("previous", "line one" + newline + "line two"), updated)
            self.assertEqual(updated, replace_table(updated, "line one\nline two"))

    def test_reject_ambiguous_or_missing_markers(self):
        for text in ["", END + BEGIN, BEGIN, BEGIN + BEGIN + END, BEGIN + END + END]:
            with self.assertRaises(ValueError):
                replace_table(text, "update")


if __name__ == "__main__":
    unittest.main()
