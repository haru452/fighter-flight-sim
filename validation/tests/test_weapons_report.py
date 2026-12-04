"""Weapons validation report: the CLI's --weapons-report CSVs and validation/weapons_plots.py (weapons test Task 6)."""
import subprocess
import sys

import pandas as pd
import pytest

from test_jsbsim_model import REPO, _dotnet

FILES = {
    "missile_straight_3000.csv": ["t", "x", "alt", "speed", "mach", "mass", "thrust"],
    "missile_straight_9000.csv": ["t", "x", "alt", "speed", "mach", "mass", "thrust"],
    "missile_turn_20g.csv": ["t", "speed_straight", "speed_turn", "g_turn"],
    "pn_example.csv": ["t", "accel_g", "range"],
    "flare_timing.csv": ["flare_tgo_s", "survive_rear", "survive_head", "survive_rear_break_only"],
}


@pytest.fixture(scope="module")
def report(tmp_path_factory):
    out = tmp_path_factory.mktemp("weapons")
    res = subprocess.run([_dotnet(), "run", "--project", str(REPO / "headless" / "FlightCore.Cli"), "--",
                          "--weapons-report", str(out)], capture_output=True, text=True, timeout=600)
    assert res.returncode == 0, res.stderr + res.stdout
    return out


def test_report_writes_the_csvs_with_their_columns(report):
    for name, cols in FILES.items():
        df = pd.read_csv(report / name)
        assert list(df.columns) == cols, name
        assert len(df) > 10, name


@pytest.mark.parametrize("alt", [3000, 9000])
def test_straight_flight_peaks_when_the_motor_steps_down(alt, report):
    df = pd.read_csv(report / f"missile_straight_{alt}.csv")
    t_peak = df.loc[df["mach"].idxmax(), "t"]
    drops = df["t"][df["thrust"].diff() < -1.0].to_numpy()  # first sample after each thrust step down
    assert min(abs(t_peak - d) for d in drops) <= 0.15, (t_peak, drops)
    assert df["mass"].iloc[-1] == pytest.approx(59.0)


def test_thinner_air_keeps_the_missile_faster(report):
    low = pd.read_csv(report / "missile_straight_3000.csv")
    high = pd.read_csv(report / "missile_straight_9000.csv")
    assert high["speed"].max() > low["speed"].max()
    assert high["x"].iloc[-1] > low["x"].iloc[-1]


def test_hard_turn_bleeds_speed(report):
    df = pd.read_csv(report / "missile_turn_20g.csv")
    end = df.iloc[-1]
    assert end["speed_turn"] < end["speed_straight"] - 50.0
    assert df["g_turn"].max() == pytest.approx(20.0, abs=0.5)


def test_pn_example_closes_to_a_hit(report):
    df = pd.read_csv(report / "pn_example.csv")
    assert df["range"].iloc[0] > 5000.0
    assert df["range"].min() < 1.0


def test_plots_write_pngs(report, tmp_path):
    res = subprocess.run([sys.executable, str(REPO / "validation" / "weapons_plots.py"), str(report),
                          str(tmp_path / "weapons")], capture_output=True, text=True, timeout=300)
    assert res.returncode == 0, res.stderr
    pngs = sorted(p.name for p in tmp_path.glob("weapons_*.png"))
    assert pngs == ["weapons_flares.png", "weapons_pn.png", "weapons_straight.png", "weapons_turn.png"]


def test_flare_timing_window_works_and_head_on_works_better(report):
    df = pd.read_csv(report / "flare_timing.csv")
    assert df["flare_tgo_s"].min() == pytest.approx(0.25)
    assert df["survive_rear"].between(0.0, 1.0).all() and df["survive_head"].between(0.0, 1.0).all()
    window = df[df["flare_tgo_s"].between(0.5, 1.0)]
    assert (window["survive_rear"] > window["survive_rear_break_only"] + 0.3).all()
    early = df[df["flare_tgo_s"] >= 2.5]
    assert (early["survive_rear"] <= 0.2).all() and (early["survive_head"] <= 0.2).all()
    assert df["survive_head"].mean() >= df["survive_rear"].mean()
