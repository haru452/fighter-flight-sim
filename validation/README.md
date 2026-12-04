# validation

Cross-check of the C# flight core against JSBSim, using an F-16 (`f16_sl`) built from the same Stevens & Lewis
tables, mass, inertia, cg and geometry as the core.

## Setup and run

```
python -m venv validation/.venv
validation/.venv/Scripts/python.exe -m pip install -r validation/requirements.txt
validation/.venv/Scripts/python.exe -m pytest validation/tests
```

`test_trim_matches_core` runs `dotnet run --project headless/FlightCore.Cli -- --trim-only scenarios/elevator_step.json`,
so the .NET SDK must be installed.

## Files

- `jsbsim/aircraft/f16_sl/f16_sl.xml`: aircraft (mass, geometry, planet, thrust as an external force)
- `jsbsim/aircraft/f16_sl/f16_sl_aero.xml`, `jsbsim/engine/f16_sl_engine.xml`: GENERATED from
  `Assets/StreamingAssets/FlightData/f16/*.csv` by `tools/make_jsbsim_tables.py`. Do not edit by hand; rerun the
  script after changing a CSV (a test fails if they are stale).
- `jsbsim/systems/power_lag.xml`: the book power-level lag (TGEAR, PDOT, RTAU)
- `jsbsim_f16.py`: load and trim helpers
- `run_jsbsim.py`: runs a `scenarios/*.json` on f16_sl and writes a CSV in the core's format (Task 11)
- `compare.py`: RMS error tables and plots of a core CSV vs a JSBSim CSV (Task 11)
- `reference_f16.py`, `reference/`: shape-only comparison with JSBSim's bundled `f16` (Task 11)

Results, pass line and the causes of the remaining differences: `docs/validation/jsbsim.md`.

The surfaces have no FCS: set `fcs/elevator-pos-rad`, `fcs/aileron-pos-rad`, `fcs/rudder-pos-rad` directly
(JSBSim's trim moves `fcs/pitch-trim-cmd-norm`, which is added to the elevator position).

## Known differences from the core (cannot be removed in JSBSim)

JSBSim always integrates over a round, possibly rotating earth. `f16_sl.xml` brings it as close to the core's flat,
non-rotating earth with constant g = 9.80665 m/s^2 as it can:

- The planet is a sphere of radius 1e10 ft that does not rotate (no Coriolis or centripetal terms), J2 = 0, and
  `simulation/gravity-model` is 0 (GM / r^2). GM is chosen so g = 9.80665 m/s^2 at sea level.
- Gravity still falls off with altitude: by 2 h / R = 2e-6 (relative) at 3000 m. The core's g is constant.
- The ground is still curved: after flying a distance d the local vertical has turned by d / R (4.9e-6 rad per
  15 km) and the horizon has dropped by d^2 / (2 R) (0.12 ft = 3.7 cm at 15 km).

These effects are far below the comparison tolerances. Other, model-side differences:

- Power lag: JSBSim steps the lag exactly once per frame with target and rate held over the frame; the core
  integrates the same ODE with RK4. They differ only when RTAU changes within a frame (power error between 25 and
  50) or the afterburner boundary is crossed. Trim is unaffected (the power level is held at TGEAR(throttle)).
- Integrators differ (JSBSim's default integrators vs the core's RK4), which matters only for time histories.
- Altitude definition: JSBSim takes the IC altitude (`ic/h-sl-ft`) as geometric and converts it to geopotential
  for the US Standard Atmosphere 1976; the core's `Isa1976` uses its input as geopotential with no conversion.
  At "3000 m" JSBSim's air density is 0.909261 kg/m^3 and the core's 0.909122 kg/m^3 (1.5e-4 relative). This
  causes almost all of the trim alpha difference below: trimming JSBSim at 3001.416 m geometric (= 3000 m
  geopotential) gives alpha 3.75532 deg, 0.00006 deg from the core instead of 0.00081 deg. The IC is not changed,
  so the published numbers stay as measured.

## Trim check (150 m/s, 3000 m, ISA, xcg 0.30)

| | JSBSim | core | difference | tolerance |
|---|---|---|---|---|
| alpha [deg] | 3.75456 | 3.75537 | -0.00081 | 0.05 |
| elevator [deg] | -2.28596 | -2.28615 | +0.00019 | 0.05 |
| throttle | 0.170805 | 0.170807 | -0.000002 | 0.005 |
