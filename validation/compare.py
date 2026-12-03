"""Compare a core CSV with a JSBSim CSV (same columns, units and rows; see CsvLog.cs).

usage: python validation/compare.py out/X_core.csv out/X_jsbsim.csv [--plot out/X.png] [--markdown]

Prints, per variable, the RMS error (core - JSBSim) and that RMS as a percentage of the JSBSim run's change
range (max - min), both for the raw values and for the responses x - x(t=0) (each model flies from its own
trim, so a trim offset, checked separately in validation/README.md, is removed from the latter). A variable whose range is below EXCITED_RANGE in both runs is "not excited" by the scenario
(e.g. the lateral states in a pure elevator input): its percentage would only divide rounding noise by rounding
noise, so it is reported but not judged.
"""
import argparse
import math
import sys

import numpy as np
import pandas as pd

# Compared columns (CSV units: m, m/s, rad, rad/s, g, N, 0..100). Commands and flags are inputs, not results.
VARIABLES = ["n", "e", "d", "u", "v", "w", "p", "q", "r", "phi", "theta", "psi",
             "tas", "mach", "alpha", "beta", "nz", "thrust", "power"]
EXCITED_RANGE = 1e-6
UNITS = {"n": "m", "e": "m", "d": "m", "u": "m/s", "v": "m/s", "w": "m/s", "p": "rad/s", "q": "rad/s",
         "r": "rad/s", "phi": "rad", "theta": "rad", "psi": "rad", "tas": "m/s", "mach": "-", "alpha": "rad",
         "beta": "rad", "nz": "g", "thrust": "N", "power": "%"}


def rms_percent(core: pd.Series, ref: pd.Series) -> float:
    """RMS of (core - ref) as a percentage of ref's change range (max - min); NaN if ref is flat."""
    c = np.asarray(core, dtype=float)
    r = np.asarray(ref, dtype=float)
    if c.shape != r.shape:
        raise ValueError(f"series lengths differ: {c.shape} vs {r.shape}")
    rms = float(np.sqrt(np.mean((c - r) ** 2)))
    span = float(np.max(r) - np.min(r))
    if span == 0.0:
        return 0.0 if rms == 0.0 else math.nan
    return 100.0 * rms / span


def compare_frames(core: pd.DataFrame, ref: pd.DataFrame, variables=None) -> pd.DataFrame:
    """One row per variable: rms, ref range, rms_percent, max abs error, offset0 (core - ref at row 0),
    resp_percent (rms_percent of the responses x - x[0]) and excited (range >= EXCITED_RANGE)."""
    if len(core) != len(ref) or not np.allclose(core["t"].to_numpy(), ref["t"].to_numpy(), rtol=0, atol=1e-9):
        raise ValueError("time columns differ: the two runs must have the same rows (dt 0.01 s, same duration)")
    rows = []
    for name in variables or VARIABLES:
        c, r = core[name].to_numpy(float), ref[name].to_numpy(float)
        span = float(r.max() - r.min())
        excited = max(span, float(c.max() - c.min())) >= EXCITED_RANGE
        rows.append({
            "variable": name,
            "rms": float(np.sqrt(np.mean((c - r) ** 2))),
            "range": span,
            "rms_percent": rms_percent(core[name], ref[name]) if excited else math.nan,
            "max_abs": float(np.max(np.abs(c - r))),
            "offset0": float(c[0] - r[0]),
            # same, after subtracting each run's own row-0 value: the response from each model's own trim
            "resp_percent": rms_percent(core[name] - c[0], ref[name] - r[0]) if excited else math.nan,
            "excited": excited,
        })
    return pd.DataFrame(rows)


def format_table(table: pd.DataFrame, markdown=False) -> str:
    lines = []
    if markdown:
        lines += ["| variable | unit | RMS error | JSBSim range | RMS / range [%] | response RMS / range [%] "
                  "| max abs error | offset at t=0 |",
                  "|---|---|---|---|---|---|---|---|"]
    else:
        lines.append(f"{'variable':<8} {'unit':<6} {'RMS error':>11} {'range':>11} {'RMS/range%':>13} "
                     f"{'resp RMS%':>13} {'max abs':>11} {'offset t=0':>11}")
    for row in table.itertuples():
        pct = f"{row.rms_percent:.3f}" if row.excited else "(not excited)"
        resp = f"{row.resp_percent:.3f}" if row.excited else "-"
        cells = [row.variable, UNITS.get(row.variable, ""), f"{row.rms:.3g}", f"{row.range:.4g}", pct, resp,
                 f"{row.max_abs:.3g}", f"{row.offset0:.2g}"]
        if markdown:
            lines.append("| " + " | ".join(cells) + " |")
        else:
            lines.append(f"{cells[0]:<8} {cells[1]:<6} {cells[2]:>11} {cells[3]:>11} {cells[4]:>13} {cells[5]:>13} "
                         f"{cells[6]:>11} {cells[7]:>11}")
    return "\n".join(lines)


# Panels of the plot: (column, label, scale to display units)
PANELS = [("tas", "TAS [m/s]", 1.0), ("alpha", "alpha [deg]", 180 / math.pi), ("beta", "beta [deg]", 180 / math.pi),
          ("p", "p [deg/s]", 180 / math.pi), ("q", "q [deg/s]", 180 / math.pi), ("r", "r [deg/s]", 180 / math.pi),
          ("phi", "phi [deg]", 180 / math.pi), ("theta", "theta [deg]", 180 / math.pi),
          ("psi", "psi [deg]", 180 / math.pi), ("d", "altitude [m]", -1.0), ("nz", "nz [g]", 1.0),
          ("power", "power [%]", 1.0)]
CORE_COLOR, REF_COLOR = "#257de0", "#f47230"


def plot(core: pd.DataFrame, ref: pd.DataFrame, path: str, title: str = ""):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    fig, axes = plt.subplots(4, 3, figsize=(13, 11), sharex=True)
    for ax, (col, label, scale) in zip(axes.flat, PANELS):
        ax.plot(core["t"], core[col] * scale, color=CORE_COLOR, lw=2.0, label="core (C#)")
        ax.plot(ref["t"], ref[col] * scale, color=REF_COLOR, lw=1.5, ls="--", label="JSBSim f16_sl")
        ax.set_title(label, fontsize=10, loc="left", color="#191919")
        ax.grid(True, color="#e6e6e6", lw=0.6)
        for side in ("top", "right"):
            ax.spines[side].set_visible(False)
        ax.tick_params(colors="#666666", labelsize=8)
        ax.ticklabel_format(axis="y", useOffset=False, style="plain")
    for ax in axes[-1]:
        ax.set_xlabel("t [s]", color="#666666")
    handles, labels = axes.flat[0].get_legend_handles_labels()
    fig.legend(handles, labels, loc="upper right", ncol=2, frameon=False)
    if title:
        fig.suptitle(title, x=0.02, ha="left", fontsize=12)
    fig.tight_layout(rect=(0, 0, 1, 0.96))
    fig.savefig(path, dpi=90)
    plt.close(fig)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("core_csv")
    ap.add_argument("jsbsim_csv")
    ap.add_argument("--plot", help="write a PNG with the main variables of both runs")
    ap.add_argument("--title", default="", help="plot title")
    ap.add_argument("--markdown", action="store_true", help="print the table as Markdown")
    args = ap.parse_args(argv)
    core, ref = pd.read_csv(args.core_csv), pd.read_csv(args.jsbsim_csv)
    table = compare_frames(core, ref)
    print(format_table(table, markdown=args.markdown))
    if args.plot:
        plot(core, ref, args.plot, args.title)
        print(f"wrote {args.plot}", file=sys.stderr)
    return 0


if __name__ == "__main__":
    sys.exit(main())
