"""Run a comparison scenario (scenarios/*.json) on the JSBSim f16_sl model and write a CSV in the core's format.

usage: python validation/run_jsbsim.py scenarios/X.json out/X_jsbsim.csv [--integrator default|ab4|...]

Same columns, units and row convention as the core's CsvLog (Assets/FlightCore/Scenario/CsvLog.cs):
row k = state at t_k = k * 0.01 s plus the command for step k (trim controls + the scenario deltas in force at
t_k, before clamping); nz and thrust are evaluated at that state with that command.

Initial state: JSBSim's own longitudinal trim at the scenario condition (jsbsim_f16.trim_steady_level), not the
core's trim state. The two trims agree to 0.0008 deg in alpha (validation/README.md), and starting each model
from its own equilibrium keeps a trim offset from showing up as a drift in the time series.

Control timing. JSBSim's FGFDMExec::Run() integrates first (Propagate, with the accelerations computed at the
end of the previous frame) and only then evaluates FCS, propulsion, aero and the accelerations at the new
state. So the surface positions set before the frame that produces x_k are the ones in the accelerations at
x_k, i.e. the ones that move the state over step k. The core applies u_k over step k (x_k -> x_{k+1}), hence:
  - surfaces: set u_k before the frame that produces x_k (one frame ahead of a naive "set u_k, run");
  - throttle: the power lag (systems/power_lag.xml) is advanced inside the frame from power_k with the
    throttle set before it, so set u_k before the frame that produces x_{k+1}, as the core does.
Without this the surfaces would act one step (0.01 s) late; validation/tests/test_run_jsbsim.py checks it.
"""
import argparse
import json
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import jsbsim_f16 as f16  # noqa: E402

LBF_TO_N = 4.4482216152605
G0_FTS2 = 9.80665 / f16.FT           # core's constant g, ft/s^2 (32.174049)
MODEL_XCG = 0.30                      # CG fixed in aircraft/f16_sl/f16_sl.xml
HEADER = ("t,n,e,d,u,v,w,p,q,r,phi,theta,psi,tas,mach,alpha,beta,nz,thrust,throttle,elevator,aileron,rudder,"
          "power,flags")

# JSBSim integrator codes (FGPropagate::eIntegrateType): 1 rect Euler, 2 trapezoidal, 3 AB2, 4 AB3, 5 AB4, 9 AB5.
# Order: rotational rate, translational rate, rotational position, translational position.
INTEGRATORS = {
    "default": (1, 3, 1, 4),   # JSBSim 1.3.3 defaults
    "ab4": (5, 5, 5, 5),
    "ab5": (9, 9, 9, 9),
}
INTEGRATOR_PROPS = ("simulation/integrator/rate/rotational", "simulation/integrator/rate/translational",
                    "simulation/integrator/position/rotational", "simulation/integrator/position/translational")


def load_scenario(path):
    """Scenario JSON (same schema as Scenario.cs); inputs sorted by t (stable). Only what JSBSim can run."""
    sc = json.loads(Path(path).read_text(encoding="utf-8"))
    if sc.get("atmosphere", "isa1976") != "isa1976":
        raise ValueError("f16_sl uses JSBSim's US Standard Atmosphere 1976: atmosphere must be isa1976")
    if abs(sc.get("xcg", 0.35) - MODEL_XCG) > 1e-12:
        raise ValueError(f"f16_sl has its cg fixed at xcg {MODEL_XCG} (f16_sl.xml): scenario xcg is {sc.get('xcg', 0.35)}")
    sc["inputs"] = sorted(sc.get("inputs", []), key=lambda e: e["t"])
    return sc


def command_schedule(sc, trim, steps, dt=f16.DT):
    """u_k for k = 0..steps: dicts with throttle and surface angles [rad] (trim + deltas, as ScenarioRunner)."""
    out, nxt = [], 0
    d = {"elevatorDeg": 0.0, "aileronDeg": 0.0, "rudderDeg": 0.0, "throttle": 0.0}
    inputs = sc["inputs"]
    for k in range(steps + 1):
        t = k * dt
        while nxt < len(inputs) and inputs[nxt]["t"] <= t + 1e-9:
            for key in d:
                if key in inputs[nxt]:
                    d[key] = float(inputs[nxt][key])
            nxt += 1
        out.append({
            "throttle": trim["throttle"] + d["throttle"],
            "elevator": trim["elevator_rad"] + math.radians(d["elevatorDeg"]),
            "aileron": math.radians(d["aileronDeg"]),
            "rudder": math.radians(d["rudderDeg"]),
            # deltas only: the trim elevator stays in fcs/pitch-trim-cmd-norm
            "d_elevator": math.radians(d["elevatorDeg"]),
        })
    return out


def set_surfaces(fdm, u):
    fdm["fcs/elevator-pos-rad"] = u["d_elevator"]
    fdm["fcs/aileron-pos-rad"] = u["aileron"]
    fdm["fcs/rudder-pos-rad"] = u["rudder"]


def wrap_pi(a):
    """To (-pi, pi], as the core's Quat.ToEuler (atan2)."""
    return math.atan2(math.sin(a), math.cos(a))


def row(fdm, k, u):
    """One CSV row at the current JSBSim state with command u (the surfaces in fdm must already be u's)."""
    r_ft = fdm["position/radius-to-vehicle-ft"]
    n = fdm["position/lat-gc-rad"] * r_ft * f16.FT
    e = fdm["position/long-gc-rad"] * r_ft * math.cos(fdm["position/lat-gc-rad"]) * f16.FT
    d = -fdm["position/h-sl-ft"] * f16.FT
    nz = -fdm["forces/fbz-total-lbs"] / (fdm["inertia/mass-slugs"] * G0_FTS2)   # non-gravity forces, as the core
    vals = [n, e, d,
            fdm["velocities/u-fps"] * f16.FT, fdm["velocities/v-fps"] * f16.FT, fdm["velocities/w-fps"] * f16.FT,
            fdm["velocities/p-rad_sec"], fdm["velocities/q-rad_sec"], fdm["velocities/r-rad_sec"],
            fdm["attitude/phi-rad"], fdm["attitude/theta-rad"], wrap_pi(fdm["attitude/psi-rad"]),
            fdm["velocities/vt-fps"] * f16.FT, fdm["velocities/mach"],
            fdm["aero/alpha-rad"], fdm["aero/beta-rad"], nz,
            fdm["forces/fbx-external-lbs"] * LBF_TO_N,
            u["throttle"], u["elevator"], u["aileron"], u["rudder"],
            fdm["propulsion/f16/power"]]
    return f"{k // 100}.{k % 100:02d}," + ",".join(repr(float(v)) for v in vals) + ",0"


def run(sc, integrator="ab4", dt=f16.DT, substeps=1):
    """Trim JSBSim at the scenario condition and fly the scenario; returns the CSV text.

    substeps > 1 runs JSBSim at dt / substeps and logs every substeps-th frame (investigation only: shows how
    much of the difference to the core is JSBSim's integration error). The rows stay at dt.
    """
    fdm = f16.make_fdm(dt / substeps)
    trim = f16.trim_steady_level(fdm, sc["trim"]["tasMps"], sc["trim"]["altitudeM"])
    if not trim["converged"]:
        raise RuntimeError(f"JSBSim trim did not converge at {sc['trim']}")
    for prop, code in zip(INTEGRATOR_PROPS, INTEGRATORS[integrator]):
        fdm[prop] = code
    steps = int(round(sc["durationS"] / dt))
    cmds = command_schedule(sc, trim, steps, dt)

    # The trim left the accelerations at x_0 evaluated with the trim surfaces, so u_0 must be the trim surfaces
    # (a surface input at t = 0 would act one step late).
    if any(cmds[0][s] != 0.0 for s in ("d_elevator", "aileron", "rudder")):
        raise ValueError("a surface input at t = 0 is not supported (inputs must start at t >= 0.01 s)")

    lines = [HEADER, row(fdm, 0, cmds[0])]
    for k in range(steps):
        fdm["fcs/throttle-cmd-norm"] = cmds[k]["throttle"]   # power lag over step k uses u_k
        for j in range(substeps):
            # the accelerations computed at the end of this frame drive the next frame
            set_surfaces(fdm, cmds[k + 1] if j == substeps - 1 else cmds[k])
            if not fdm.run():
                raise RuntimeError(f"JSBSim stopped at step {k}")
        lines.append(row(fdm, k + 1, cmds[k + 1]))
    return "\n".join(lines) + "\n"


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("scenario")
    ap.add_argument("out_csv")
    ap.add_argument("--integrator", choices=sorted(INTEGRATORS), default="ab4",
                    help="JSBSim integrators (default ab4: see docs/validation/jsbsim.md)")
    ap.add_argument("--substeps", type=int, default=1,
                    help="JSBSim frames per 0.01 s row (investigation only; the comparison uses 1)")
    args = ap.parse_args(argv)
    if args.substeps < 1:
        ap.error("--substeps must be >= 1")
    text = run(load_scenario(args.scenario), args.integrator, substeps=args.substeps)
    out = Path(args.out_csv)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_bytes(text.encode("utf-8"))
    print(f"wrote {out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
