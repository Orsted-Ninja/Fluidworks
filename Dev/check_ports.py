"""Audit FluidWorks port snapshots, with signed outward flux and SI units."""
import argparse
import csv
from math import isclose, isfinite, pi
from pathlib import Path


def audit(path, tolerance):
    ids = set()
    inflow = outflow = leak = 0.0
    with path.open(encoding="utf-8-sig", newline="") as source:
        for row in csv.DictReader(source):
            port = int(row["id"])
            role = row["role"]
            if port in ids or role not in ("Inlet", "Outlet", "Leak"):
                raise ValueError(f"Duplicate or unknown port {port}")
            ids.add(port)
            diameter, velocity, flow, pressure, reynolds, density, mu = (
                float(row[k]) for k in ("diameter_m", "outward_mps", "outward_m3s",
                                         "mean_gauge_Pa", "Re", "density_kgm3", "viscosity_Pas")
            )
            if not all(map(isfinite, (diameter, velocity, flow, pressure, reynolds, density, mu))):
                raise ValueError(f"Non-finite result at port {port}")
            if min(density, mu, diameter, int(row["cells"])) <= 0:
                raise ValueError(f"Invalid geometry or fluid at port {port}")
            if not isclose(flow, pi * diameter**2 * velocity / 4, rel_tol=2e-6, abs_tol=1e-12):
                raise ValueError(f"Inconsistent volumetric flow at port {port}")
            if not isclose(reynolds, density * diameter * abs(velocity) / mu, rel_tol=2e-6):
                raise ValueError(f"Inconsistent Reynolds number at port {port}")
            if role == "Inlet":
                inflow -= flow
            else:
                outflow += flow
                if role == "Leak":
                    leak += flow
            if (role == "Inlet" and flow > 0) or (role != "Inlet" and flow < 0):
                print(f"Backflow at {role} {port}")
    if len(ids) < 2 or inflow <= 0:
        raise ValueError("Insufficient ports or no net inlet flow")
    gap = abs(outflow - inflow) / inflow
    print(f"{path.name}  in {inflow*1000:.4f} L/s  out {outflow*1000:.4f} L/s  "
          f"tagged {leak*1000:.4f} L/s  imbalance {gap:.4%}")
    return gap <= tolerance


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", type=Path, nargs="+")
    parser.add_argument("--tolerance", type=float, default=0.02, help="Maximum fractional imbalance")
    options = parser.parse_args()
    results = [audit(path, options.tolerance) for path in options.files]
    raise SystemExit(0 if all(results) else 1)
