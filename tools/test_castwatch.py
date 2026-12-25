import random
import unittest
from collections import defaultdict

import castwatch as cw

BURSTS = [(start, start + 12) for start in range(0, 1800, 45)]


def held(rng, rate, start, end, jitter=0):
    t = start * 1000 + rng.uniform(0, 1000 / rate)
    while t < end * 1000:
        yield t + rng.gauss(0, jitter)
        t += 1000 / rate


def log(name, player, casts):
    seconds = defaultdict(list)
    for t in casts:
        seconds[int(t // 1000)].append(int(t % 1000))
    return [f"2026-12-26T18:{s // 60:02}:{s % 60:02}Z {name} id={player} map=56 ok=1 no={len(at) - 1} "
            f"at={','.join(map(str, sorted(at)))} casts=412>Sunrise:{len(at)}"
            for s, at in sorted(seconds.items()) if 0 <= s < 3600]


def people(rate, seed=1):
    rng = random.Random(seed)
    return [[t for s, e in BURSTS for t in held(rng, rate, s, e, 3)] for _ in range(2)]


def macro(rate, delay=0, seed=1):
    rng = random.Random(seed)
    keys = [t for s, e in BURSTS for t in held(rng, rate, s, e)]
    return [t + rng.gauss(0, 2) for t in keys], [t + delay + rng.gauss(0, 2) for t in keys]


def alternating(rate, ms):
    a, b = people(rate)
    return [t for t in a if t // ms % 2 == 0], [t for t in b if t // ms % 2 == 1]


def load(pair):
    data, _ = cw.parse(log("A", 1, pair[0]) + log("B", 2, pair[1]))
    return data[1], data[2]


class CastWatchTests(unittest.TestCase):
    def synced(self, m):
        return sum(share >= cw.SYNCED for _, _, share in m.bursts) / len(m.bursts)

    def test_a_macro_lines_up_in_every_burst(self):
        for rate, delay in ((10, 0), (10, 24), (30, 0)):
            with self.subTest(rate=rate, delay=delay):
                m = cw.match(*load(macro(rate, delay)))
                self.assertGreater(m.share, 0.85)
                self.assertLess(m.chance, 0.4)
                self.assertGreater(self.synced(m), 0.8)

    def test_two_people_line_up_no_more_than_chance(self):
        for rate in (10, 30):
            for seed in range(5):
                with self.subTest(rate=rate, seed=seed):
                    m = cw.match(*load(people(rate, seed)))
                    self.assertLess(m.share, m.chance + 0.25)
                    self.assertLess(self.synced(m), 0.4)

    def test_switching_windows_is_never_together_and_never_lines_up(self):
        for rate in (10, 30):
            for ms in (300, 600):
                with self.subTest(rate=rate, ms=ms):
                    a, b = load(alternating(rate, ms))
                    self.assertEqual([], cw.runs(cw.together(a, b, 5), 5))
                    m = cw.match(a, b)
                    self.assertLess(m.share, 0.3)
                    self.assertEqual(0, self.synced(m))

    def test_shared_bursts_overlap_more_than_shifted_ones(self):
        a, b = load(people(10))
        self.assertLess(cw.usual(a, b, 5), len(cw.together(a, b, 5)))

    def test_lines_for_the_same_second_are_merged(self):
        data, _ = cw.parse(log("A", 1, [5100, 5200]) + log("A", 1, [5600]))
        self.assertEqual((3, (100, 200, 600)), data[1][min(data[1])][:2])

    def test_a_renamed_character_stays_one_character(self):
        data, names = cw.parse(log("Old", 1, [5100]) + log("New", 1, [6100]))
        self.assertEqual({1: "New"}, names)
        self.assertEqual(2, len(data[1]))

    def test_unrelated_lines_are_ignored(self):
        self.assertEqual({}, dict(cw.parse(["hello", ""])[0]))

    def test_report_names_spells_and_counts_bursts(self):
        a, b = macro(10)
        data, names = cw.parse(log("Wourldd", 109, a) + log("Crescent", 110, b))
        text = "\n".join(cw.report(data, names, {412: "Heal"}, 5, 5))
        self.assertIn("Wourldd / Crescent", text)
        self.assertIn(f"of {len(BURSTS)}, on 1 days", text)
        self.assertIn("x Heal on Sunrise", text)

    def test_report_handles_characters_that_never_overlap(self):
        data, names = cw.parse(log("A", 1, [5100]) + log("B", 2, [9100]))
        self.assertIn("  never cast in the same second", list(cw.report(data, names, {}, 5, 5)))


if __name__ == "__main__":
    unittest.main()
