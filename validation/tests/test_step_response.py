"""Step-response metrics (validation/step_response.py) and the stage 2 autopilot targets.

The targets are the stage 2 design's 5.7 guide values; where one was changed after seeing the results, the
reason is in docs/validation/autopilot.md.
"""
import math
import subprocess

import numpy as np
import pandas as pd
import pytest

import step_response as sr
from test_jsbsim_model import REPO, _dotnet

T = np.arange(0.0, 30.0, 0.01)


def _step_cmd(at=1.0, before=0.0, after=1.0):
    return np.where(T < at - 1e-9, before, after)


def test_first_order_lag_metrics():
    tau = 2.0
    y = np.where(T < 1.0, 0.0, 1.0 - np.exp(-(T - 1.0) / tau))
    m = sr.step_metrics(T, y, _step_cmd())
    assert m["overshoot_pct"] == 0.0
    assert m["rise_time_s"] == pytest.approx(tau * math.log(9.0), abs=0.02)
    assert m["settling_time_s"] == pytest.approx(tau * math.log(20.0), abs=0.02)


def test_damped_oscillation_overshoot():
    zeta = 0.456  # 20 % overshoot: exp(-zeta pi / sqrt(1 - zeta^2)) = 0.2
    wn = 2.0
    wd = wn * math.sqrt(1.0 - zeta ** 2)
    s = np.maximum(T - 1.0, 0.0)
    y = np.where(T < 1.0, 0.0,
                 1.0 - np.exp(-zeta * wn * s) * (np.cos(wd * s) + zeta / math.sqrt(1 - zeta ** 2) * np.sin(wd * s)))
    m = sr.step_metrics(T, y, _step_cmd())
    assert m["overshoot_pct"] == pytest.approx(20.0, abs=0.5)


def test_downward_step_and_unsettled_run():
    y = np.where(T < 1.0, 5.0, 4.0)  # jumps to 4 but the target is 3: never settles
    m = sr.step_metrics(T, y, _step_cmd(before=5.0, after=3.0))
    assert m["step"] == -2.0
    assert m["overshoot_abs"] == 0.0
    assert m["settling_time_s"] == math.inf


def test_no_step_is_an_error():
    with pytest.raises(ValueError):
        sr.step_metrics(T, T, np.zeros_like(T))


# Guide values per scenario: (max overshoot in CSV units, max settling time in s).
KT = 0.514444
TARGETS = {
    "altitude_step": (0.10 * 300.0, 30.0),
    "heading_step": (math.radians(5.0), 20.0),
    "speed_step": (5.0 * KT, 30.0),
    "nz_step": (None, 2.0),
    "bank_step": (None, None),
}


@pytest.fixture(scope="module")
def ap_csvs(tmp_path_factory):
    out = tmp_path_factory.mktemp("ap")
    paths = {}
    for f in sorted((REPO / "scenarios" / "autopilot").glob("*.json")):
        csv = out / (f.stem + ".csv")
        res = subprocess.run([_dotnet(), "run", "--project", str(REPO / "headless" / "FlightCore.Cli"), "--",
                              str(f), str(csv)], capture_output=True, text=True, cwd=REPO)
        assert res.returncode == 0, res.stderr + res.stdout
        paths[f.stem] = csv
    return paths


@pytest.mark.parametrize("name", list(sr.STEPS))
@pytest.mark.parametrize("xcg", ["030", "035"])
def test_autopilot_step_meets_targets(name, xcg, ap_csvs):
    signal, command, _, _ = sr.STEPS[name]
    m = sr.csv_metrics(ap_csvs[f"{name}_xcg{xcg}"], signal, command)
    max_over, max_settle = TARGETS[name]
    if max_over is not None:
        assert m["overshoot_abs"] <= max_over, m
    if max_settle is not None:
        assert m["settling_time_s"] <= max_settle, m
    assert m["max_alpha_deg"] <= 26.0, m
    assert -2.0 <= m["min_nz"] and m["max_nz"] <= 7.0, m


def test_plot_writes_png(ap_csvs, tmp_path):
    png = tmp_path / "steps.png"
    sr.plot(next(iter(ap_csvs.values())).parent, png)
    assert png.stat().st_size > 10_000
