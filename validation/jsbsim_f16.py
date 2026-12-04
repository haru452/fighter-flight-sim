"""Helpers to load and trim the JSBSim f16_sl cross-check aircraft (validation/jsbsim)."""
import math
from pathlib import Path

import jsbsim

ROOT = Path(__file__).resolve().parent / "jsbsim"
FT = 0.3048              # m per ft
DT = 1.0 / 100.0         # s, the core's Simulation.Dt


def make_fdm(dt=DT):
    """Load f16_sl with gravity model 'standard' (GM / r^2, no J2) and the given step."""
    fdm = jsbsim.FGFDMExec(str(ROOT), None)
    fdm.set_debug_level(0)
    if not fdm.load_model("f16_sl"):
        raise RuntimeError("could not load f16_sl from " + str(ROOT))
    fdm["simulation/gravity-model"] = 0
    fdm.set_dt(dt)
    return fdm


def set_level_ic(fdm, tas_mps, altitude_m):
    """Wings-level, beta 0, level flight path, heading north, at the given true airspeed and altitude."""
    fdm["ic/lat-geod-deg"] = 0.0
    fdm["ic/long-gc-deg"] = 0.0
    fdm["ic/h-sl-ft"] = altitude_m / FT
    fdm["ic/vt-fps"] = tas_mps / FT
    fdm["ic/gamma-deg"] = 0.0
    fdm["ic/beta-deg"] = 0.0
    fdm["ic/phi-deg"] = 0.0
    fdm["ic/psi-true-deg"] = 0.0
    fdm["ic/p-rad_sec"] = 0.0
    fdm["ic/q-rad_sec"] = 0.0
    fdm["ic/r-rad_sec"] = 0.0
    for prop in ("fcs/elevator-pos-rad", "fcs/aileron-pos-rad", "fcs/rudder-pos-rad",
                 "fcs/pitch-trim-cmd-norm", "fcs/roll-trim-cmd-norm", "fcs/yaw-trim-cmd-norm"):
        fdm[prop] = 0.0
    fdm["fcs/throttle-cmd-norm"] = 0.5
    fdm.run_ic()


def trim_steady_level(fdm, tas_mps, altitude_m):
    """JSBSim's own longitudinal trim (alpha, throttle, pitch trim -> elevator) at level flight.

    Returns alpha [rad], elevator [rad] (surface deflection used by the aero), throttle, power level and the
    residual accelerations (m/s^2, rad/s^2) at the trimmed point; converged is False if JSBSim's trim failed.
    """
    set_level_ic(fdm, tas_mps, altitude_m)
    converged = True
    try:
        fdm["simulation/do_simple_trim"] = 0   # 0 = longitudinal: wdot/alpha, udot/throttle, qdot/pitch trim
    except jsbsim.TrimFailureError:   # any other error is a real problem and propagates
        converged = False
    return {
        "converged": converged,
        "alpha_rad": fdm["aero/alpha-rad"],
        "elevator_rad": math.radians(fdm["aero/f16/elevator-deg"]),
        "throttle": fdm["fcs/throttle-cmd-norm"],
        "power": fdm["propulsion/f16/power"],
        "udot_mps2": fdm["accelerations/udot-ft_sec2"] * FT,
        "wdot_mps2": fdm["accelerations/wdot-ft_sec2"] * FT,
        "qdot_rps2": fdm["accelerations/qdot-rad_sec2"],
    }
