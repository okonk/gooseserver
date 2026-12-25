#!/usr/bin/env python3
"""Compare /castwatch logs between characters: castwatch.py casts-*.log [--db AsperetaGoose.db]"""
import argparse
import datetime as dt
import itertools
import re
import sqlite3
from collections import Counter, defaultdict

LINE = re.compile(
    r"^(?P<time>\S+Z) (?P<name>\S+) map=(?P<map>\d+) ok=(?P<ok>\d+) no=(?P<no>\d+) "
    r"first=(?P<first>\d+) last=(?P<last>\d+) casts=(?P<casts>\S*)"
)
SHIFTS = [s * k for k in range(7, 61, 3) for s in (1, -1)]


def parse(lines):
    data = defaultdict(dict)
    for line in lines:
        m = LINE.match(line)
        if not m:
            continue
        second = int(dt.datetime.fromisoformat(m["time"].replace("Z", "+00:00")).timestamp())
        casts = Counter()
        for combo in filter(None, m["casts"].split(",")):
            key, count = combo.rsplit(":", 1)
            casts[key] += int(count)
        entry = (int(m["ok"]) + int(m["no"]), int(m["first"]), int(m["last"]), casts)
        previous = data[m["name"]].get(second)
        if previous:
            entry = (previous[0] + entry[0], min(previous[1], entry[1]),
                     max(previous[2], entry[2]), previous[3] + casts)
        data[m["name"]][second] = entry
    return data


def interleaved(a, b, overlap_ms):
    return min(a[2], b[2]) - max(a[1], b[1]) >= overlap_ms


def together(a, b, rate, overlap_ms):
    return sorted(s for s in a.keys() & b.keys()
                  if a[s][0] >= rate and b[s][0] >= rate and interleaved(a[s], b[s], overlap_ms))


def chance(a, b, rate):
    fast_a = {s for s, e in a.items() if e[0] >= rate}
    fast_b = {s for s, e in b.items() if e[0] >= rate}
    return sum(len({s + shift for s in fast_a} & fast_b) for shift in SHIFTS) / len(SHIFTS)


def runs(seconds, minimum):
    found = []
    for s in seconds:
        if found and s == found[-1][1] + 1:
            found[-1][1] = s
        else:
            found.append([s, s])
    return [(a, b) for a, b in found if b - a + 1 >= minimum]


def describe(entries, start, end, spells):
    total = Counter()
    for s in range(start, end + 1):
        total += entries[s][3]
    parts = []
    for key, count in total.most_common(3):
        spell, target = key.split(">", 1)
        parts.append(f"{count}x {spells.get(int(spell), 'spell ' + spell)} on {target}")
    return ", ".join(parts)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("logs", nargs="+")
    p.add_argument("--db", help="read spell names from this database")
    p.add_argument("--rate", type=int, default=5, help="casts per second that count as spamming")
    p.add_argument("--overlap", type=int, default=500, help="ms both must be casting within a second")
    p.add_argument("--run", type=int, default=5, help="consecutive seconds that make a run")
    args = p.parse_args()

    lines = []
    for path in args.logs:
        with open(path, encoding="utf-8", errors="replace") as f:
            lines.extend(f)
    data = parse(lines)

    spells = {}
    if args.db:
        db = sqlite3.connect(f"file:{args.db}?mode=ro", uri=True)
        spells = dict(db.execute("SELECT spell_id, spell_name FROM spells"))

    for name, entries in sorted(data.items()):
        fast = sum(e[0] >= args.rate for e in entries.values())
        print(f"{name}: {sum(e[0] for e in entries.values())} casts, "
              f"{len(entries)}s casting, {fast}s spamming")

    for a, b in itertools.combinations(sorted(data), 2):
        both = together(data[a], data[b], args.rate, args.overlap)
        found = runs(both, args.run)
        days = {dt.datetime.fromtimestamp(s, dt.timezone.utc).date() for s, _ in found}
        print(f"\n{a} / {b}: {len(both)}s spamming together (chance about "
              f"{chance(data[a], data[b], args.rate):.1f}s), "
              f"{len(found)} runs of {args.run}s+ on {len(days)} days")
        for start, end in sorted(found, key=lambda r: r[0] - r[1])[:10]:
            when = dt.datetime.fromtimestamp(start, dt.timezone.utc)
            print(f"  {when:%Y-%m-%d %H:%M:%S}Z {end - start + 1}s")
            for name in (a, b):
                print(f"    {name}: {describe(data[name], start, end, spells)}")


if __name__ == "__main__":
    main()
