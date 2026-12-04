"""Reference comparison (shape only) with JSBSim's bundled `f16` aircraft (Task 11, Step 6).

usage:
  python validation/reference_f16.py run scenarios/X.json out/X_f16ref.csv
  python validation/reference_f16.py plot OUT_DIR docs/validation/img/reference_f16.png

`run` trims the bundled f16 (jsbsim.get_default_root_dir()/aircraft/f16) at the scenario's speed and altitude
(full trim, engine running, gear up, flaps 0, FBW pitch override on) and applies the scenario's deltas as pilot
commands: elevator through fcs/elevator-cmd-norm (direct to the surface with the FBW override; 1 = 0.436 rad),
aileron through fcs/aileron-cmd-norm with the sign flipped (book: +aileron rolls left; JSBSim: +cmd rolls
right; a roll-RATE command: the bundled roll channel stays closed-loop),
rudder through fcs/rudder-cmd-norm (yaw damper stays on), throttle through fcs/throttle-cmd-norm (F100-PW-229
engine model, a different throttle map). The cg, mass and aero are the bundled model's own, so only the shapes
of the responses are comparable. `plot` overlays the responses x - x(0) of OUT_DIR/{name}_core.csv and
OUT_DIR/{name}_f16ref.csv for the short period, the phugoid and the roll.
"""
import argparse
import math
import sys
from pathlib import Path

import jsbsim

sys.path.insert(0, str(Path(__file__).resolve().parent))
import run_jsbsim  # noqa: E402  (scenario parsing and command schedule shared with the f16_sl run)

FT = 0.3048
ELEVATOR_MAX_DEG = math.degrees(0.436)   # fcs/elevator-pos-rad = 0.436 x norm
AILERON_MAX_DEG = math.degrees(0.375)
RUDDER_MAX_DEG = math.degrees(0.524)
COLUMNS = ["t", "d", "p", "q", "r", "phi", "theta", "psi", "tas", "alpha", "beta", "elevator", "aileron", "rudder"]


def trim(sc, dt=0.01):
    fdm = jsbsim.FGFDMExec(None)   # bundled aircraft folder
    fdm.set_debug_level(0)
    if not fdm.load_model("f16"):
        raise RuntimeError("could not load the bundled f16")
    fdm.set_dt(dt)
    fdm["ic/lat-geod-deg"] = 0.0
    fdm["ic/long-gc-deg"] = 0.0
    fdm["ic/h-sl-ft"] = sc["trim"]["altitudeM"] / FT
    fdm["ic/vt-fps"] = sc["trim"]["tasMps"] / FT
    fdm["ic/gamma-deg"] = 0.0
    fdm["ic/psi-true-deg"] = 0.0
    fdm["gear/gear-cmd-norm"] = 0.0
    fdm["fcs/flap-cmd-norm"] = 0.0
    fdm["fcs/fbw-override"] = 1.0
    fdm["propulsion/set-running"] = -1   # all engines running at the trim throttle, not spooling up
    fdm.run_ic()
    fdm["simulation/do_simple_trim"] = 1   # full trim; raises jsbsim.TrimFailureError if it fails
    return fdm


def run(sc, dt=0.01):
    fdm = trim(sc, dt)
    steps = int(round(sc["durationS"] / dt))
    base = {"throttle": fdm["fcs/throttle-cmd-norm"], "elevator_rad": 0.0}
    cmds = run_jsbsim.command_schedule(sc, base, steps, dt)
    lines = [",".join(COLUMNS)]
    for k in range(steps + 1):
        if k > 0:
            # naive timing: u_{k-1} set right before the frame, so surfaces act one step later than in run_jsbsim.py
            # (see docs/validation/jsbsim.md); fine here, this comparison is about response shapes only
            u = cmds[k - 1]
            fdm["fcs/elevator-cmd-norm"] = math.degrees(u["d_elevator"]) / ELEVATOR_MAX_DEG
            fdm["fcs/aileron-cmd-norm"] = -math.degrees(u["aileron"]) / AILERON_MAX_DEG   # book sign is opposite
            fdm["fcs/rudder-cmd-norm"] = math.degrees(u["rudder"]) / RUDDER_MAX_DEG      # same sign as the book
            fdm["fcs/throttle-cmd-norm"] = u["throttle"]
            if not fdm.run():
                raise RuntimeError(f"JSBSim stopped at step {k}")
        vals = [-fdm["position/h-sl-ft"] * FT,
                fdm["velocities/p-rad_sec"], fdm["velocities/q-rad_sec"], fdm["velocities/r-rad_sec"],
                fdm["attitude/phi-rad"], fdm["attitude/theta-rad"], run_jsbsim.wrap_pi(fdm["attitude/psi-rad"]),
                fdm["velocities/vt-fps"] * FT, fdm["aero/alpha-rad"], fdm["aero/beta-rad"],
                fdm["fcs/elevator-pos-rad"], fdm["fcs/aileron-pos-rad"], fdm["fcs/rudder-pos-rad"]]
        lines.append(f"{k // 100}.{k % 100:02d}," + ",".join(repr(float(v)) for v in vals))
    return "\n".join(lines) + "\n"


# (title, scenario name, column, label, scale, t_max)
PANELS = [
    ("short period", "elevator_doublet", "q", "dq [deg/s]", 180 / math.pi, 8),
    ("short period", "elevator_doublet", "alpha", "dalpha [deg]", 180 / math.pi, 8),
    ("phugoid", "elevator_step_120s", "tas", "dTAS [m/s]", 1.0, 120),
    ("phugoid", "elevator_step_120s", "d", "daltitude [m]", -1.0, 120),
    ("roll", "aileron_pulse", "p", "dp [deg/s]", 180 / math.pi, 8),
    ("roll", "aileron_pulse", "phi", "dphi [deg]", 180 / math.pi, 8),
]


def plot(out_dir, png):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    import pandas as pd

    fig, axes = plt.subplots(3, 2, figsize=(12, 9.5))
    for ax, (title, name, col, label, scale, tmax) in zip(axes.flat, PANELS):
        for suffix, color, ls, lab in (("core", "#257de0", "-", "core (C#, book F-16)"),
                                       ("f16ref", "#f47230", "--", "JSBSim bundled f16")):
            df = pd.read_csv(Path(out_dir) / f"{name}_{suffix}.csv")
            df = df[df.t <= tmax]
            ax.plot(df.t, (df[col] - df[col].iloc[0]) * scale, color=color, ls=ls, lw=2.0, label=lab)
        ax.set_title(f"{title} ({name}): {label}", fontsize=10, loc="left")
        ax.grid(True, color="#e6e6e6", lw=0.6)
        for side in ("top", "right"):
            ax.spines[side].set_visible(False)
        ax.tick_params(colors="#666666", labelsize=8)
        ax.set_xlabel("t [s]", color="#666666")
    handles, labels = axes.flat[0].get_legend_handles_labels()
    fig.legend(handles, labels, loc="upper right", ncol=2, frameon=False)
    fig.suptitle("Response shapes: core vs JSBSim bundled f16 (deltas from each trim)", x=0.02, ha="left")
    fig.tight_layout(rect=(0, 0, 1, 0.95))
    fig.savefig(png, dpi=90)
    plt.close(fig)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run")
    r.add_argument("scenario")
    r.add_argument("out_csv")
    p = sub.add_parser("plot")
    p.add_argument("out_dir")
    p.add_argument("png")
    args = ap.parse_args(argv)
    if args.cmd == "run":
        sc = run_jsbsim.load_scenario(args.scenario)
        out = Path(args.out_csv)
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_bytes(run(sc).encode("utf-8"))
        print(f"wrote {out}")
    else:
        plot(args.out_dir, args.png)
        print(f"wrote {args.png}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
