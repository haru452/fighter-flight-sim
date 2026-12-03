"""JSBSim f16_sl model: same F-16 tables, mass, inertia, cg and geometry as the C# core (Task 10)."""
import json
import math
import shutil
import subprocess
from pathlib import Path

import pytest

import jsbsim_f16 as f16
from tools import make_jsbsim_tables

REPO = Path(__file__).resolve().parents[2]
TAS_MPS, ALT_M, XCG = 150.0, 3000.0, 0.30
G0 = 9.80665


def _dotnet():
    for cand in (shutil.which("dotnet"), r"C:\Program Files\dotnet\dotnet.exe"):
        if cand and Path(cand).exists():
            return cand
    pytest.skip("dotnet not found")


SCENARIO = REPO / "scenarios" / "elevator_step.json"   # shipped comparison scenario: ISA, xcg 0.30, 150 m/s, 3000 m


def core_trim(scenario=SCENARIO):
    """Trim of the C# core (TrimSolver via the CLI's --trim-only) for a scenario file."""
    data = REPO / "Assets" / "StreamingAssets" / "FlightData" / "f16"
    out = subprocess.run([_dotnet(), "run", "--project", str(REPO / "headless" / "FlightCore.Cli"), "--",
                          "--data", str(data), "--trim-only", str(scenario)],
                         capture_output=True, text=True, timeout=600, cwd=REPO)
    assert out.returncode == 0, out.stdout + out.stderr
    line = [l for l in out.stdout.splitlines() if l.startswith("{")][-1]
    return json.loads(line)


def test_core_scenario_is_the_jsbsim_condition():
    sc = json.loads(SCENARIO.read_text(encoding="utf-8"))
    assert sc["atmosphere"] == "isa1976"
    assert sc["xcg"] == XCG
    assert sc["trim"] == {"tasMps": TAS_MPS, "altitudeM": ALT_M}


@pytest.fixture(scope="module")
def jsb_trim():
    fdm = f16.make_fdm()
    return fdm, f16.trim_steady_level(fdm, TAS_MPS, ALT_M)


def test_loads_and_trims(jsb_trim):
    fdm, t = jsb_trim
    assert fdm.get_model_name() == "f16_sl"
    assert t["converged"]
    # steady level: residual accelerations tiny, flight path level, wings level
    assert abs(t["udot_mps2"]) < 1e-3
    assert abs(t["wdot_mps2"]) < 1e-3
    assert abs(t["qdot_rps2"]) < 1e-4
    assert abs(fdm["flight-path/gamma-rad"]) < 1e-6
    assert abs(fdm["attitude/phi-rad"]) < 1e-9
    assert abs(fdm["velocities/vt-fps"] * f16.FT - TAS_MPS) < 1e-6
    assert abs(fdm["position/h-sl-ft"] * f16.FT - ALT_M) < 1e-3


def test_model_matches_core_mass_and_geometry(jsb_trim):
    fdm, _ = jsb_trim
    assert fdm["inertia/mass-slugs"] == pytest.approx(637.16, rel=1e-6)
    assert fdm["inertia/ixx-slugs_ft2"] == pytest.approx(9496.0, rel=1e-9)
    assert fdm["inertia/iyy-slugs_ft2"] == pytest.approx(55814.0, rel=1e-9)
    assert fdm["inertia/izz-slugs_ft2"] == pytest.approx(63100.0, rel=1e-9)
    # ixz: its sign convention is checked by behaviour in test_roll_yaw_coupling_uses_book_jxz
    assert fdm["metrics/Sw-sqft"] == pytest.approx(300.0)
    assert fdm["metrics/bw-ft"] == pytest.approx(30.0)
    assert fdm["metrics/cbarw-ft"] == pytest.approx(11.32)
    # aero reference point sits (xcgRef - xcg) cbar aft of the cg, so JSBSim's own moment transfer
    # reproduces the book correction Cm += CZ (xcgRef - xcg), Cn -= CY (xcgRef - xcg) cbar/b
    arm_in = (fdm["metrics/aero-rp-x-in"] - fdm["inertia/cg-x-in"])
    assert arm_in == pytest.approx((0.35 - XCG) * 11.32 * 12.0, abs=1e-9)
    assert fdm["metrics/aero-rp-z-in"] == pytest.approx(fdm["inertia/cg-z-in"], abs=1e-12)


def test_gravity_is_constant_standard_g_and_earth_does_not_rotate(jsb_trim):
    fdm, _ = jsb_trim
    # sphere of radius 1e10 ft with GM = g0 R^2: g falls off by 2 h / R = 2e-6 at 3000 m
    assert fdm["inertial/sea-level-radius_ft"] == pytest.approx(1e10)
    assert fdm["accelerations/gravity-ft_sec2"] * f16.FT == pytest.approx(G0, rel=3e-6)
    # body rates relative to inertial space equal those relative to the planet only if it does not rotate
    # (on the real earth, heading north at the equator, p_i - p = 7.3e-5 rad/s)
    for axis in "pqr":
        assert fdm[f"velocities/{axis}i-rad_sec"] == fdm[f"velocities/{axis}-rad_sec"]


def test_atmosphere_is_isa_at_geometric_altitude(jsb_trim):
    fdm, _ = jsb_trim
    # JSBSim reads the IC altitude as GEOMETRIC: US Standard Atmosphere 1976 at 3000 m geometric
    # (2998.6 m geopotential) is rho 0.90925 kg/m^3, T 268.66 K. This is NOT the core's air: the core's Isa1976
    # takes 3000 m as geopotential (rho 0.909122 kg/m^3, T 268.65 K). The 1.5e-4 density offset is documented in
    # validation/README.md (Known differences) and is the main cause of the trim alpha difference.
    assert fdm["atmosphere/rho-slugs_ft3"] * 515.378818 == pytest.approx(0.90925, rel=2e-5)
    assert fdm["atmosphere/T-R"] / 1.8 == pytest.approx(268.659, abs=2e-3)


def test_generated_tables_are_up_to_date():
    for path, text in make_jsbsim_tables.generate().items():
        assert path.read_text(encoding="utf-8") == text, f"{path} is stale: run validation/tools/make_jsbsim_tables.py"


def test_trim_matches_core(jsb_trim):
    _, j = jsb_trim
    c = core_trim()
    assert c["converged"]
    d_alpha = math.degrees(j["alpha_rad"] - c["alphaRad"])
    d_el = math.degrees(j["elevator_rad"] - c["elevatorRad"])
    d_thr = j["throttle"] - c["throttle"]
    print(f"\nalpha    JSBSim {math.degrees(j['alpha_rad']):.5f} deg  core {math.degrees(c['alphaRad']):.5f} deg  diff {d_alpha:+.5f} deg")
    print(f"elevator JSBSim {math.degrees(j['elevator_rad']):.5f} deg  core {math.degrees(c['elevatorRad']):.5f} deg  diff {d_el:+.5f} deg")
    print(f"throttle JSBSim {j['throttle']:.6f}      core {c['throttle']:.6f}      diff {d_thr:+.6f}")
    assert abs(d_alpha) <= 0.05
    assert abs(d_el) <= 0.05   # elevator: no tolerance in the brief, held to the same angle tolerance as alpha
    assert abs(d_thr) <= 0.005


def test_roll_yaw_coupling_uses_book_jxz():
    """With p = q = r = 0 the rate equations reduce to the book's (and the core's) inverse of
    J = [[Ix, 0, -Jxz], [0, Iy, 0], [-Jxz, 0, Iz]] with Jxz = +982 slug ft^2:
    pdot = (Iz L + Jxz N) / G, rdot = (Jxz L + Ix N) / G, G = Ix Iz - Jxz^2."""
    fdm = f16.make_fdm()
    assert f16.trim_steady_level(fdm, TAS_MPS, ALT_M)["converged"]
    fdm["fcs/aileron-pos-rad"] = 0.1
    fdm["fcs/rudder-pos-rad"] = 0.1
    fdm.run()   # one frame: moments and rate derivatives at the trimmed state (p = q = r = 0)
    L, N = fdm["moments/l-total-lbsft"], fdm["moments/n-total-lbsft"]
    assert abs(L) > 1e3 and abs(N) > 1e3
    ix, iz, jxz = 9496.0, 63100.0, 982.0
    g = ix * iz - jxz * jxz
    assert fdm["accelerations/pdot-rad_sec2"] == pytest.approx((iz * L + jxz * N) / g, rel=1e-6)
    assert fdm["accelerations/rdot-rad_sec2"] == pytest.approx((jxz * L + ix * N) / g, rel=1e-6)


def test_cg_vrp_thruster_and_thrust_force_share_one_x():
    """Moving xcg means moving all four; the thrust must act through the cg (no moment, as in the core)."""
    import xml.etree.ElementTree as ET
    root = ET.parse(f16.ROOT / "aircraft" / "f16_sl" / "f16_sl.xml").getroot()
    xs = {
        "CG": root.find("mass_balance/location[@name='CG']/x"),
        "VRP": root.find("metrics/location[@name='VRP']/x"),
        "thruster": root.find("propulsion/engine/thruster/location/x"),
        "thrust force": root.find("external_reactions/force[@name='thrust']/location/x"),
    }
    vals = {k: float(e.text) for k, e in xs.items()}
    assert vals["CG"] == pytest.approx(XCG * 11.32 * 12.0, abs=1e-9)
    assert all(v == vals["CG"] for v in vals.values()), vals


def test_untrimmable_condition_reports_not_converged():
    """40 m/s is far below the F-16's level-flight speed: JSBSim's TrimFailureError becomes converged=False."""
    assert not f16.trim_steady_level(f16.make_fdm(), 40.0, ALT_M)["converged"]
