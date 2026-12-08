#!/usr/bin/env python3
"""Compare Cobertura coverage with minimum thresholds.

Usage:
    check-coverage.py 'TestResults/*/coverage.cobertura.xml' --min-line 75 --min-branch 65 [--enforce]

Without --enforce, results below a threshold are reported as warnings and the exit code stays 0.
With --enforce, results below a threshold fail the run.
"""
import argparse
import glob
import sys
import xml.etree.ElementTree as ET


def percent(covered: int, valid: int) -> float:
    return 100.0 * covered / valid if valid else 100.0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("pattern", help="path or glob of one Cobertura XML file")
    parser.add_argument("--min-line", type=float, required=True, help="minimum line coverage in percent")
    parser.add_argument("--min-branch", type=float, required=True, help="minimum branch coverage in percent")
    parser.add_argument("--enforce", action="store_true", help="fail when a threshold is missed")
    args = parser.parse_args()

    paths = sorted(glob.glob(args.pattern, recursive=True))
    if len(paths) != 1:
        print(f"::error::Expected exactly one coverage file for '{args.pattern}', found {len(paths)}.")
        return 1

    root = ET.parse(paths[0]).getroot()
    results = [
        ("Line", percent(int(root.get("lines-covered")), int(root.get("lines-valid"))), args.min_line),
        ("Branch", percent(int(root.get("branches-covered")), int(root.get("branches-valid"))), args.min_branch),
    ]

    failed = False
    for name, actual, minimum in results:
        print(f"{name} coverage: {actual:.1f}% (minimum {minimum:.1f}%)")
        if actual < minimum:
            failed = True
            level = "error" if args.enforce else "warning"
            print(f"::{level}::{name} coverage {actual:.1f}% is below the minimum of {minimum:.1f}%.")

    return 1 if failed and args.enforce else 0


if __name__ == "__main__":
    sys.exit(main())
