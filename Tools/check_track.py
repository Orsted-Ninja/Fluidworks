"""Check internal consistency of a Track Test CSV. No third-party packages."""
import argparse
import csv
import math
from collections import defaultdict


def check(path, live):
    runs = defaultdict(list)
    with open(path, newline="", encoding="utf-8-sig") as stream:
        for line, row in enumerate(csv.DictReader(stream), 2):
            values = {k: float(v) for k, v in row.items()
                      if k not in ("guided", "tyre", "cfd_on")}
            if not all(map(math.isfinite, values.values())):
                raise ValueError(f"line {line} contains a non-finite reading")
            if min(values[k] for k in ("FL_N", "FR_N", "RL_N", "RR_N")) < 0:
                raise ValueError(f"line {line} has a negative contact load")
            base = values["CdA_m2"]
            mix = values["wake_mix"]
            proxy = values["wake_area_m2"]
            if not 0 <= mix <= 1 or not 0 <= proxy <= 2 * base + 1e-5:
                raise ValueError(f"line {line} has an invalid wake input")
            if row["cfd_on"].lower() != "true" and proxy:
                raise ValueError(f"line {line} has wake input with CFD off")
            limited = min(1.5 * base, max(.5 * base, proxy))
            expected = base + (limited - base) * mix if proxy else base
            area = values["effective_CdA_m2"]
            if not math.isclose(area, expected, rel_tol=1e-5, abs_tol=1e-6):
                raise ValueError(f"line {line} used {area}, expected {expected}")
            # Both forces use the same dynamic pressure, including sideslip.
            down = values["downforce_area_m2"]
            if abs(values["drag_N"] * down - values["downforce_N"] * area) > .01:
                raise ValueError(f"line {line} has inconsistent aero forces")
            group = runs[row["run"]]
            if group and not .095 <= values["time_s"] - group[-1]["time_s"] <= .105:
                raise ValueError(f"line {line} has a missing or repeated sample")
            group.append(values)
    if not runs:
        raise ValueError("empty export")
    for run, rows in runs.items():
        active = [r for r in rows if r["wake_area_m2"] and r["wake_mix"]]
        margin = min(r["edge_margin_m"] for r in rows)
        print(f"Run {run}, {len(rows)} samples, minimum edge margin {margin} m")
        if active:
            start = active[0]["time_s"]
            print(f"Feedback active in {len(active)} samples, first at {start} s")
        if live and not active:
            raise ValueError(f"run {run} never used feedback")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("csv")
    parser.add_argument("--live", action="store_true", help="require feedback in every run")
    args = parser.parse_args()
    check(args.csv, args.live)
