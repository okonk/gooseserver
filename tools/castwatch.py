#!/usr/bin/env python3
"""Compare /castwatch logs between characters: castwatch.py casts-*.log [--db AsperetaGoose.db]"""
import argparse
import datetime as dt
import itertools
import re
import sqlite3
import statistics
from bisect import bisect_left
from collections import Counter, defaultdict
from typing import NamedTuple

LINE = re.compile(
    r"^(?P<time>\S+Z) (?P<name>\S+) id=(?P<id>\d+) map=(?P<map>\d+) ok=(?P<ok>\d+) no=(?P<no>\d+) "
    r"(?:pos=(?P<pos>\d+,\d+) steps=(?P<steps>\d+) swings=(?P<swings>\d+) )?"
    r"at=(?P<at>[\d,]*) (?:hits=(?P<hits>\S*) )?(?:near=(?P<near>\S*) )?casts=(?P<casts>.*?)(?: other=\d+)?$"
)
SECOND_SHIFTS = [s * k for k in range(7, 61, 14) for s in (1, -1)]
# Not whole seconds: a held key repeating at 10/s would line up with itself again.
CAST_SHIFTS_MS = [s * (3000 + 2137 * k) for k in range(8) for s in (1, -1)]
LAGS_MS = range(-40, 41, 4)
SAMPLE = 4000
SYNCED = 0.8
PARKED_GAP = 60


class Second(NamedTuple):
    count: int
    at: tuple
    casts: Counter
    landed: Counter = Counter()
    empty: Counter = Counter()


class Activity(NamedTuple):
    second: int
    map: int
    pos: str
    steps: int
    swings: int
    near: tuple


class Match(NamedTuple):
    casts: int
    share: float
    chance: float
    lag: int
    window: float
    bursts: list


def parse(lines):
    data, names = defaultdict(dict), {}
    for line in lines:
        m = LINE.match(line)
        if not m or not m["at"]:
            continue
        player = int(m["id"])
        second = int(dt.datetime.fromisoformat(m["time"].replace("Z", "+00:00")).timestamp())
        casts, landed, empty = Counter(), Counter(), Counter()
        keys = [None]
        for combo in filter(None, m["casts"].split(",")):
            key, count = combo.rsplit(":", 1)
            casts[key] += int(count)
            keys.append(key.split(">", 1)[0])
        for entry in filter(None, (m["hits"] or "").split(",")):
            index, hits = entry.split(":")
            if index != "0" and hits != "-":
                (landed if int(hits) else empty)[keys[int(index)]] += 1
        count = int(m["ok"]) + int(m["no"])
        at = tuple(int(x) for x in m["at"].split(","))
        previous = data[player].get(second)
        if previous:
            count, at, casts = count + previous.count, tuple(sorted(previous.at + at)), previous.casts + casts
            landed, empty = previous.landed + landed, previous.empty + empty
        data[player][second] = Second(count, at, casts, landed, empty)
        names[player] = m["name"]
    return data, names


def activity(lines):
    seen, names = defaultdict(list), {}
    for line in lines:
        m = LINE.match(line)
        if not m or not m["pos"]:
            continue
        second = int(dt.datetime.fromisoformat(m["time"].replace("Z", "+00:00")).timestamp())
        near = tuple(int(x) for x in m["near"].split(",") if x)
        seen[int(m["id"])].append(Activity(second, int(m["map"]), m["pos"], int(m["steps"]), int(m["swings"]), near))
        names[int(m["id"])] = m["name"]
    return seen, names


def parked(entries, gap=PARKED_GAP):
    longest = start = previous = None
    for e in sorted(entries, key=lambda e: e.second):
        if previous is None or (e.map, e.pos) != (previous.map, previous.pos) or e.second - previous.second > gap:
            start = e
        if longest is None or e.second - start.second > longest[1].second - longest[0].second:
            longest = (start, e)
        previous = e
    return longest


def activity_report(seen, names):
    for player, entries in sorted(seen.items()):
        near = [n for e in entries for n in e.near]
        yield (f"{names[player]}: {sum(e.steps for e in entries)} steps, {sum(e.swings for e in entries)} swings, "
               f"active in {len({e.second for e in entries})}s")
        start, end = parked(entries)
        yield (f"  longest on one tile: {(end.second - start.second) / 60:.0f} min "
               f"at map {start.map} {start.pos} from {stamp(start.second)}")
        if near:
            yield f"  casts with no monster in range: {near.count(0)} of {len(near)} ({near.count(0) / len(near):.0%})"


def switches(a, b):
    order = [who for _, who in sorted([(t, 0) for t in a.at] + [(t, 1) for t in b.at])]
    return sum(x != y for x, y in zip(order, order[1:]))


def is_together(a, b, rate):
    return a.count >= rate and b.count >= rate and switches(a, b) >= rate


def together(a, b, rate, shift=0):
    return sorted(s for s in a if s + shift in b and is_together(a[s], b[s + shift], rate))


def usual(a, b, rate):
    return statistics.mean(len(together(a, b, rate, shift)) for shift in SECOND_SHIFTS)


def runs(seconds, minimum, gap=1):
    found = []
    for s in seconds:
        if found and s <= found[-1][1] + gap:
            found[-1][1] = s
        else:
            found.append([s, s])
    return [(a, b) for a, b in found if b - a + 1 >= minimum]


def times(entries):
    return [s * 1000 + t for s in sorted(entries) for t in entries[s].at]


def has_near(sorted_times, t, window):
    i = bisect_left(sorted_times, t - window)
    return i < len(sorted_times) and sorted_times[i] <= t + window


def share_near(casts, other, window, offset, shared=None):
    hits = tried = 0
    for t in casts:
        if shared is not None and (t + offset) // 1000 not in shared:
            continue
        tried += 1
        hits += has_near(other, t + offset, window)
    return hits / tried if tried else None


def match(a, b):
    both = a.keys() & b.keys()
    if sum(len(a[s].at) for s in both) > sum(len(b[s].at) for s in both):
        a, b = b, a
    casts = [s * 1000 + t for s in sorted(both) for t in a[s].at]
    if not casts:
        return None
    other = times(b)
    gaps = [y - x for x, y in zip(other, other[1:]) if y - x < 1000]
    window = min(15.0, max(2.0, statistics.median(gaps) / 8)) if gaps else 15.0

    sample = casts[::max(1, len(casts) // SAMPLE)]
    lag = max(LAGS_MS, key=lambda l: (share_near(sample, other, window, l), -abs(l)))
    chances = [share_near(sample, other, window, lag + s, b) for s in CAST_SHIFTS_MS]
    chances = [c for c in chances if c is not None]

    bursts = []
    for start, end in runs(sorted(both), 1, gap=3):
        burst = casts[bisect_left(casts, start * 1000):bisect_left(casts, (end + 1) * 1000)]
        if len(burst) >= 10:
            bursts.append((start, end, share_near(burst, other, window, lag)))
    return Match(len(casts), share_near(casts, other, window, lag),
                 statistics.mean(chances) if chances else 0.0, lag, window, bursts)


def describe(entries, start, end, spells):
    total = Counter()
    for s in range(start, end + 1):
        if s in entries:
            total += entries[s].casts
    parts = []
    for key, count in total.most_common(3):
        spell, target = key.split(">", 1)
        parts.append(f"{count}x {spells.get(int(spell), 'spell ' + spell)} on {target}")
    return ", ".join(parts)


def stamp(second):
    return f"{dt.datetime.fromtimestamp(second, dt.timezone.utc):%Y-%m-%d %H:%M:%S}Z"


def report(data, names, spells, rate, run):
    for player, entries in sorted(data.items()):
        fast = sum(e.count >= rate for e in entries.values())
        yield (f"{names[player]}: {sum(e.count for e in entries.values())} casts, "
               f"{len(entries)}s casting, {fast}s spamming")
        landed = sum((e.landed for e in entries.values()), Counter())
        empty = sum((e.empty for e in entries.values()), Counter())
        for spell, count in (landed + empty).most_common():
            yield (f"  {spells.get(int(spell), 'spell ' + spell)}: {empty[spell]} of {count} "
                   f"casts hit nothing ({empty[spell] / count:.0%})")

    for a, b in itertools.combinations(sorted(data), 2):
        both = together(data[a], data[b], rate)
        yield ""
        yield f"{names[a]} / {names[b]}"
        yield (f"  spamming together: {len(both)}s, {len(runs(both, run))} runs of {run}s+ "
               f"({usual(data[a], data[b], rate):.0f}s with one of them shifted in time)")

        m = match(data[a], data[b])
        if m is None:
            yield "  never cast in the same second"
            continue
        synced = [x for x in m.bursts if x[2] >= SYNCED]
        days = {start // 86400 for start, _, _ in synced}
        yield (f"  casts lining up: {m.share:.0%} within {m.window:.0f}ms at a {m.lag:+d}ms offset "
               f"({m.chance:.0%} by chance, {m.casts} casts)")
        yield (f"  bursts lining up: {len(synced)} of {len(m.bursts)}, on {len(days)} days "
               f"(luck alone could give about {m.chance * len(m.bursts):.0f})")
        for start, end, share in sorted(synced, key=lambda x: x[0] - x[1])[:10]:
            yield f"    {stamp(start)} {end - start + 1}s, {share:.0%}"
            for player in (a, b):
                yield f"      {names[player]}: {describe(data[player], start, end, spells)}"


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("logs", nargs="+")
    p.add_argument("--db", help="read spell names from this database")
    p.add_argument("--rate", type=int, default=5, help="casts per second that count as spamming")
    p.add_argument("--run", type=int, default=5, help="consecutive seconds that make a run")
    args = p.parse_args()

    lines = []
    for path in args.logs:
        with open(path, encoding="utf-8", errors="replace") as f:
            lines.extend(f)
    data, names = parse(lines)

    spells = {}
    if args.db:
        db = sqlite3.connect(f"file:{args.db}?mode=ro", uri=True)
        spells = dict(db.execute("SELECT spell_id, spell_name FROM spells"))

    print("\n".join(report(data, names, spells, args.rate, args.run)))
    seen, seen_names = activity(lines)
    if seen:
        print("\nMovement and position")
        print("\n".join(activity_report(seen, seen_names)))


if __name__ == "__main__":
    main()
