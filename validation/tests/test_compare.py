"""compare.py: RMS error between the core and JSBSim time series, as a percentage of the change range (Task 11)."""
import math

import numpy as np
import pandas as pd
import pytest

import compare


def test_rms_percent_identical_is_zero():
    s = pd.Series(np.sin(np.linspace(0.0, 10.0, 1001)))
    assert compare.rms_percent(s, s.copy()) == 0.0


def test_rms_percent_known_offset():
    # change range 10 (0..10), constant difference 0.1 -> RMS 0.1 = 1 % of the range
    ref = pd.Series(np.linspace(0.0, 10.0, 501))
    assert compare.rms_percent(ref + 0.1, ref) == pytest.approx(1.0, rel=1e-12)


def test_rms_percent_uses_the_reference_range():
    # range taken from the reference (JSBSim) run: 2 here, so an RMS of 0.02 is 1 %
    ref = pd.Series([0.0, 2.0, 1.0, 0.0])
    core = ref + pd.Series([0.02, -0.02, 0.02, -0.02])
    assert compare.rms_percent(core, ref) == pytest.approx(1.0, rel=1e-12)


def test_rms_percent_flat_reference_is_nan():
    flat = pd.Series([3.0, 3.0, 3.0])
    assert math.isnan(compare.rms_percent(flat + 1.0, flat))


def test_compare_frames_rejects_mismatched_time():
    a = pd.DataFrame({"t": [0.0, 0.01], "q": [0.0, 1.0]})
    b = pd.DataFrame({"t": [0.0, 0.02], "q": [0.0, 1.0]})
    with pytest.raises(ValueError):
        compare.compare_frames(a, b)


def test_compare_frames_marks_unexcited_variables():
    t = np.arange(0.0, 1.0, 0.01)
    core = pd.DataFrame({"t": t, "q": np.sin(t), "p": np.full_like(t, 1e-12)})
    ref = pd.DataFrame({"t": t, "q": np.sin(t) + 0.001, "p": np.zeros_like(t)})
    table = compare.compare_frames(core, ref, variables=["q", "p"]).set_index("variable")
    assert table.loc["q", "rms"] == pytest.approx(0.001)
    assert table.loc["q", "excited"]
    assert not table.loc["p", "excited"]
