"""run_jsbsim.py: JSBSim f16_sl runs of the comparison scenarios in the core's CSV format (Task 11)."""
import io
import json
import math
import subprocess

import pandas as pd
import pytest

import compare
import run_jsbsim
from test_jsbsim_model import REPO, _dotnet

SCENARIOS = ["elevator_step", "elevator_doublet", "aileron_pulse", "rudder_doublet", "throttle_step"]
CORE_HEADER = "t,n,e,d,u,v,w,p,q,r,phi,theta,psi,tas,mach,alpha,beta,nz,thrust,throttle,elevator,aileron,rudder,power,flags"
PASS_PERCENT = 1.0   # docs/validation/jsbsim.md: response RMS error <= 1 % of the change range


def short(inputs, duration=0.3, xcg=0.30):
    return {"name": "t", "atmosphere": "isa1976", "xcg": xcg, "trim": {"tasMps": 150.0, "altitudeM": 3000.0},
            "durationS": duration, "inputs": sorted(inputs, key=lambda e: e["t"])}


def run_frame(sc):
    return pd.read_csv(io.StringIO(run_jsbsim.run(sc)))


def test_csv_has_the_core_columns_and_rows():
    text = run_jsbsim.run(short([]))
    lines = text.split("\n")
    assert lines[0] == CORE_HEADER
    assert text.endswith("\n") and lines[-1] == ""
    assert [l.split(",")[0] for l in lines[1:-1]] == [f"0.{k:02d}" for k in range(31)]
    df = pd.read_csv(io.StringIO(text))
    row0 = df.iloc[0]
    assert row0.d == pytest.approx(-3000.0, abs=1e-3)
    assert row0.tas == pytest.approx(150.0, abs=1e-6)
    assert row0.n == 0.0 and row0.e == 0.0
    assert row0.nz == pytest.approx(math.cos(row0.theta), abs=1e-4)   # level trim: lift ~ weight


def test_surface_step_moves_the_state_in_the_next_row_like_the_core():
    # core: row k carries u_k, applied over step k -> the first row after the input already has q != 0
    df = run_frame(short([{"t": 0.10, "elevatorDeg": -1.0}]))
    k = 10
    assert df.elevator[k] - df.elevator[k - 1] == pytest.approx(math.radians(-1.0), abs=1e-15)
    assert abs(df.q[k]) < 1e-6
    assert df.q[k + 1] > 1e-3   # 0.0013 rad/s after one step (core: 0.00129)


def test_throttle_step_moves_power_in_the_next_row():
    df = run_frame(short([{"t": 0.10, "throttle": 0.1}]))
    k = 10
    assert df.throttle[k] - df.throttle[k - 1] == pytest.approx(0.1, abs=1e-12)
    assert df.power[k] == df.power[0]
    target = 64.94 * df.throttle[k]   # TGEAR below 0.77; error < 25 -> rate 1/s
    assert df.power[k + 1] == pytest.approx(df.power[k] + (target - df.power[k]) * (1 - math.exp(-0.01)), rel=1e-9)


def test_rejects_scenarios_the_model_cannot_run(tmp_path):
    for bad in (short([], xcg=0.35), dict(short([]), atmosphere="stevensLewis")):
        path = tmp_path / "bad.json"
        path.write_text(json.dumps(bad), encoding="utf-8")
        with pytest.raises(ValueError):
            run_jsbsim.load_scenario(path)
    with pytest.raises(ValueError):
        run_jsbsim.run(short([{"t": 0.0, "rudderDeg": 1.0}]))


@pytest.fixture(scope="module")
def core_csvs(tmp_path_factory):
    out = tmp_path_factory.mktemp("core")
    data = REPO / "Assets" / "StreamingAssets" / "FlightData" / "f16"
    paths = {}
    for name in SCENARIOS:
        paths[name] = out / f"{name}_core.csv"
        res = subprocess.run([_dotnet(), "run", "--project", str(REPO / "headless" / "FlightCore.Cli"), "--",
                              "--data", str(data), str(REPO / "scenarios" / f"{name}.json"), str(paths[name])],
                             capture_output=True, text=True, timeout=600, cwd=REPO)
        assert res.returncode == 0, res.stdout + res.stderr
    return paths


@pytest.mark.parametrize("name", SCENARIOS)
def test_scenario_matches_core_within_pass_line(name, core_csvs):
    core = pd.read_csv(core_csvs[name])
    ref = pd.read_csv(io.StringIO(run_jsbsim.run(run_jsbsim.load_scenario(REPO / "scenarios" / f"{name}.json"))))
    table = compare.compare_frames(core, ref)
    excited = table[table.excited]
    worst = excited.loc[excited.resp_percent.idxmax()]
    print(f"\n{name}: worst response RMS {worst.resp_percent:.3f} % ({worst.variable})")
    assert (excited.resp_percent <= PASS_PERCENT).all(), excited[["variable", "resp_percent"]].to_string()
