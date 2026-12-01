#!/usr/bin/env python3
"""Compare two determinism hash exports (CrossPlatformHashExport) line by line.

Every line after the header is "<stream> <tick> <hash>" (or "fixed-point <hash>"). Exits 0 when the files are
identical; otherwise prints the first diverging line as "<stream> Tick <n>" with both hashes and exits 1.
Usage: compare_hashes.py <a.txt> <b.txt> [label-a] [label-b]
"""
import sys


def main(argv):
    if len(argv) < 3:
        print(__doc__)
        return 2
    path_a, path_b = argv[1], argv[2]
    label_a = argv[3] if len(argv) > 3 else path_a
    label_b = argv[4] if len(argv) > 4 else path_b
    with open(path_a, encoding="utf-8") as f:
        a = f.read().splitlines()
    with open(path_b, encoding="utf-8") as f:
        b = f.read().splitlines()

    for number, (line_a, line_b) in enumerate(zip(a, b), start=1):
        if line_a == line_b:
            continue
        parts_a, parts_b = line_a.split(" "), line_b.split(" ")
        if len(parts_a) == 3 and parts_a[:2] == parts_b[:2]:
            where = f"stream '{parts_a[0]}', first diverging Tick {parts_a[1]}"
            detail = f"{label_a}: {parts_a[2]}\n{label_b}: {parts_b[2]}"
        else:
            where = f"line {number}"
            detail = f"{label_a}: {line_a}\n{label_b}: {line_b}"
        print(f"::error::Cross-platform desync at {where}")
        print(detail)
        return 1

    if len(a) != len(b):
        print(f"::error::Exports differ in length: {label_a} has {len(a)} lines, {label_b} has {len(b)}")
        return 1
    ticks = sum(1 for line in a if len(line.split(" ")) == 3)
    print(f"{label_a} and {label_b} produced identical hashes for all {ticks} Ticks.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
