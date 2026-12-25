import unittest

import castwatch as cw


def line(sec, name, count, first, last, casts="412>Sunrise"):
    return (f"2026-12-26T18:{sec // 60:02}:{sec % 60:02}Z {name} map=56 ok=1 no={count - 1} "
            f"first={first} last={last} casts={casts}:{count}")


class CastWatchTests(unittest.TestCase):
    def test_a_broadcaster_shows_as_one_long_run(self):
        data = cw.parse([line(s, n, 10, 40, 950) for s in range(100, 120) for n in ("A", "B")])
        both = cw.together(data["A"], data["B"], 5, 500)
        self.assertEqual([(20)], [e - s + 1 for s, e in cw.runs(both, 5)])

    def test_alternating_windows_do_not_count(self):
        data = cw.parse([line(s, "AB"[s // 3 % 2], 10, 40, 950) for s in range(120)])
        self.assertEqual([], cw.together(data["A"], data["B"], 5, 500))
        self.assertGreater(cw.chance(data["A"], data["B"], 5), 10)

    def test_switching_within_a_second_does_not_count(self):
        data = cw.parse([line(5, "A", 5, 0, 450), line(5, "B", 5, 500, 990)])
        self.assertEqual([], cw.together(data["A"], data["B"], 5, 500))

    def test_lines_for_the_same_second_are_merged(self):
        data = cw.parse([line(5, "A", 3, 0, 300), line(5, "A", 4, 400, 900)])
        (entry,) = data["A"].values()
        self.assertEqual((7, 0, 900), entry[:3])
        self.assertEqual(7, entry[3]["412>Sunrise"])

    def test_unrelated_lines_are_ignored(self):
        self.assertEqual({}, dict(cw.parse(["hello", ""])))


if __name__ == "__main__":
    unittest.main()
