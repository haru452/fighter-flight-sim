"""Step-response metrics and plots for the autopilot scenarios (scenarios/autopilot/*.json).

usage:
  python validation/step_response.py metrics out/X.csv --signal altitude --command cmd_altitude
  python validation/step_response.py plot out_dir docs/validation/img/ap_steps.png

The CSV is the core's autopilot CSV (CsvLog.cs: the normal columns plus cmd_heading, cmd_altitude, cmd_tas,
cmd_nz, cmd_bank, ap_limits). Signals are CSV columns, plus "altitude" = -d. The step is where the command column
first changes; the step size is that change.

Metrics (times from the step):
  overshoot_abs   largest excursion past the new target, in the signal's units (0 if it never passes it)
  overshoot_pct   overshoot_abs / |step| x 100
  rise_time_s     10 % -> 90 % of the way from the signal's value at the step to the target
  settling_time_s time after which the signal stays within +-5 % of |step| around the target (inf if it is
                  still outside at the end of the run)
  max_nz, min_nz, max_alpha_deg, limits_mask (OR of ap_limits) over the whole run
"""
import argparse
import json
import math
import sys
from pathlib import Path

import numpy as np
import pandas as pd

SETTLING_BAND = 0.05

# The stage 2 scenarios: name -> (signal, command column, unit label, scale from CSV units to the label).
STEPS = {
    "altitude_step": ("altitude", "cmd_altitude", "m", 1.0),
    "heading_step": ("psi", "cmd_heading", "deg", 180.0 / math.pi),
    "speed_step": ("tas", "cmd_tas", "kt", 1.0 / 0.514444),
    "nz_step": ("nz", "cmd_nz", "G", 1.0),
    "bank_step": ("phi", "cmd_bank", "deg", 180.0 / math.pi),
}


def signal_of(df: pd.DataFrame, name: str) -> np.ndarray:
    if name == "altitude":
        return -df["d"].to_numpy(dtype=float)
    return df[name].to_numpy(dtype=float)


def step_metrics(t, y, cmd) -> dict:
    """Metrics of signal y following the first step in cmd (arrays over time t)."""
    t = np.asarray(t, dtype=float)
    y = np.asarray(y, dtype=float)
    cmd = np.asarray(cmd, dtype=float)
    changes = np.nonzero(np.abs(np.diff(cmd)) > 1e-12)[0]
    if len(changes) == 0:
        raise ValueError("the command never changes: no step to measure")
    k = changes[0] + 1
    target, step = cmd[k], cmd[k] - cmd[k - 1]
    sign = 1.0 if step > 0 else -1.0
    ts, ys = t[k:] - t[k], y[k:]

    overshoot = max(0.0, float((sign * (ys - target)).max()))
    span = target - ys[0]
    progress = (ys - ys[0]) / span if abs(span) > 0 else np.ones_like(ys)
    rise = math.nan
    if (progress >= 0.1).any() and (progress >= 0.9).any():
        rise = float(ts[np.argmax(progress >= 0.9)] - ts[np.argmax(progress >= 0.1)])
    outside = np.nonzero(np.abs(ys - target) > SETTLING_BAND * abs(step))[0]
    if len(outside) == 0:
        settle = 0.0
    elif outside[-1] == len(ys) - 1:
        settle = math.inf
    else:
        settle = float(ts[outside[-1] + 1])
    return {"step": float(step), "target": float(target), "overshoot_abs": overshoot,
            "overshoot_pct": 100.0 * overshoot / abs(step), "rise_time_s": rise, "settling_time_s": settle}


def csv_metrics(path, signal: str, command: str) -> dict:
    df = pd.read_csv(path)
    m = step_metrics(df["t"], signal_of(df, signal), df[command])
    m.update({"max_nz": float(df["nz"].max()), "min_nz": float(df["nz"].min()),
              "max_alpha_deg": math.degrees(float(df["alpha"].max())),
              "limits_mask": int(np.bitwise_or.reduce(df["ap_limits"].to_numpy(dtype=int)))})
    return m


def plot(out_dir, png):
    """One panel per step kind: xcg 0.30 solid, 0.35 dashed, the command dotted."""
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    fig, axes = plt.subplots(len(STEPS), 1, figsize=(9, 2.4 * len(STEPS)))
    for ax, (name, (sig, cmd, unit, scale)) in zip(axes, STEPS.items()):
        for xcg, style in (("030", "-"), ("035", "--")):
            path = Path(out_dir) / f"{name}_xcg{xcg}.csv"
            if not path.exists():
                continue
            df = pd.read_csv(path)
            ax.plot(df["t"], signal_of(df, sig) * scale, style, label=f"xcg 0.{xcg[1:]}")
            if xcg == "030":
                ax.plot(df["t"], df[cmd] * scale, ":", color="gray", label="command")
        ax.set_title(name)
        ax.set_ylabel(unit)
        ax.grid(True, alpha=0.3)
        ax.legend(loc="lower right", fontsize=8)
    axes[-1].set_xlabel("t [s]")
    fig.tight_layout()
    fig.savefig(png, dpi=110)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    m = sub.add_parser("metrics")
    m.add_argument("csv")
    m.add_argument("--signal", required=True)
    m.add_argument("--command", required=True)
    p = sub.add_parser("plot")
    p.add_argument("out_dir")
    p.add_argument("png")
    a = ap.parse_args(argv)
    if a.cmd == "metrics":
        print(json.dumps(csv_metrics(a.csv, a.signal, a.command)))
    else:
        plot(a.out_dir, a.png)
    return 0


if __name__ == "__main__":
    sys.exit(main())
