# Steady level-flight trim vs the Stevens and Lewis table

Test: `headless/FlightCore.UnitTests/TrimTests.cs` (`Reproduces_book_trim_table`), solver: `Assets/FlightCore/Trim/TrimSolver.cs`.

## Conditions and constants
- Straight and level, wings level, beta = 0, p = q = r = 0, flight-path angle 0 (theta = alpha), power level at the steady value for the throttle.
- `StevensLewisAtmosphere`, sea level, xcg 0.35.
- Book constants as in the check-case test: g = 32.17 ft/s^2, 1/m = 1.57e-3 1/slug (without them: throttle 0.13858, elevator -0.7581 deg, alpha 2.1231 deg, still within tolerance).
- Tolerance: alpha and elevator +-0.01 deg, throttle +-0.001. Converged at cost < 1e-10 (the actual cost is about 1e-30).

## Book row (502 ft/s, sea level, xcg 0.35)

| Quantity | Book | Ours | Difference |
|---|---|---|---|
| Throttle | 0.1385 | 0.13855 | 0.00005 |
| Elevator [deg] | -0.7588 | -0.7582 | 0.0006 |
| Alpha [deg] | 2.1148 (0.03691 rad) | 2.1215 | 0.0067 |

Note on alpha: the task brief quotes 2.1215 deg as the book value. Public sources that cite the book give the book alpha as 0.03691 rad = 2.1148 deg; 2.1215 deg is the result of an independent implementation (SirPicklee/f16-flight-dynamics), which our model reproduces to the printed digits. The test uses 2.1148. Either value passes the 0.01 deg tolerance.

## Other rows
Only this one numeric row of the book table (Table 3.6-3, "Trimmed Flight Conditions for the F-16", nominal condition) could be confirmed in public sources. No further rows were found, so the test suite has one book-backed row. The following are our own results (not book values), kept as regression reference; the test only checks the Table 3.6-2 trend that alpha rises as speed falls.

| VT [ft/s] | xcg | throttle | elevator [deg] | alpha [deg] |
|---|---|---|---|---|
| 400 | 0.35 | 0.10812 | -0.5902 | 4.1701 |
| 600 | 0.35 | 0.20026 | -0.8458 | 1.0482 |
| 502 | 0.30 | 0.14850 | -1.9300 | 2.2625 |

## Sources
- Book: Stevens, Lewis, Johnson, Aircraft Control and Simulation (Table 3.6-3 nominal condition 502 ft/s, sea level, xcg 0.35c). We do not hold the book; values should be re-checked against it.
- https://github.com/SirPicklee/f16-flight-dynamics (trim table, "Reference" column: throttle 0.1385, elevator -0.7588 deg, alpha 2.1148 deg)
- https://github.com/baggepinnen/F16ModelWorkshop (test/f16_snl_validation.jl: "book 0.03691 rad", "book -0.7588 deg", Table 3.6-3 and 3.6-2 comments)

## 60 s hold
At 150 m/s, 3000 m, ISA 1976, xcg 0.35 the trim (throttle 0.1562, elevator -0.640 deg, alpha 3.558 deg) holds for 6000 RK4 steps with |dh| < 1 m and |dTAS| < 0.1 m/s (in practice about 1e-10). The airframe is open-loop unstable at this xcg, so the solver polishes the Nelder-Mead result with Newton steps; a 1e-5 residual alone drifted 2 m in 60 s.
