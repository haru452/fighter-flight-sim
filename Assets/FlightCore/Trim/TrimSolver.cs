using FlightCore.Aircraft;
using FlightCore.Dynamics;
using FlightCore.Math;

namespace FlightCore.Trim
{
    /// <summary>Result of a trim search. Cost is u'^2 + w'^2 + q'^2 (m/s^2, m/s^2, rad/s^2, squared) at the returned point.</summary>
    public struct TrimResult
    {
        public AircraftState State;
        public ControlInputs Controls;
        public double Cost;
        public bool Converged;
    }

    /// <summary>
    /// Steady level-flight trim: wings level, beta = 0, p = q = r = 0, flight-path angle 0 (theta = alpha, psi = 0),
    /// power level at its steady value for the throttle. Unknowns (alpha, elevator, throttle) are found by a
    /// Nelder-Mead minimisation of u'^2 + w'^2 + q'^2 (SI units, unscaled), restarted with a shrinking simplex.
    /// Unknowns are clamped to alpha in [-10, 45] deg (table range), the elevator limit and throttle 0..1 before
    /// every evaluation. The Nelder-Mead result is then refined by a few Newton steps on the three residuals
    /// (finite-difference Jacobian, a step is kept only if the cost decreases). The polish is needed because the
    /// airframe is open-loop unstable at xcg 0.35, so a residual of 1e-5 would grow visibly over 60 s.
    /// If no point reaches CostThreshold (e.g. the speed is too low to trim), the result has Converged = false;
    /// the solver never throws.
    /// </summary>
    public static class TrimSolver
    {
        public const double CostThreshold = 1e-10;
        private const double AlphaMin = -10.0 * Units.DegToRad;
        private const double AlphaMax = 45.0 * Units.DegToRad;
        private const int Restarts = 12;
        private const int IterationsPerRun = 2000;

        public static TrimResult SteadyLevel(EquationsOfMotion eom, double tasMps, double altitudeM)
        {
            double[] best = { 5.0 * Units.DegToRad, 0.0, 0.3 };
            double bestCost = Cost(eom, tasMps, altitudeM, best);
            double step = 1.0;
            for (int run = 0; run < Restarts && !(bestCost < CostThreshold); run++)
            {
                double c;
                double[] x = NelderMead(eom, tasMps, altitudeM, best, step, out c);
                if (c < bestCost) { best = x; bestCost = c; }
                step *= 0.3; // restart with a smaller simplex around the best point
            }

            best = Polish(eom, tasMps, altitudeM, best, ref bestCost);

            TrimResult r;
            r.Controls = Controls(best);
            r.State = State(tasMps, altitudeM, best);
            r.Cost = bestCost;
            r.Converged = bestCost < CostThreshold;
            return r;
        }

        private static double[] Residuals(EquationsOfMotion eom, double tas, double alt, double[] x)
        {
            FlightFlags flags;
            StateDerivative d = eom.Evaluate(State(tas, alt, x), Controls(x), out flags);
            return new[] { d.VelocityBodyDot.X, d.VelocityBodyDot.Z, d.OmegaBodyDot.Y };
        }

        private static double[] Polish(EquationsOfMotion eom, double tas, double alt, double[] x, ref double cost)
        {
            for (int it = 0; it < 30 && cost > 0.0; it++)
            {
                double[] r0 = Residuals(eom, tas, alt, x);
                var jac = new double[3, 3];
                for (int j = 0; j < 3; j++)
                {
                    double[] xp = (double[])x.Clone();
                    double h = 1e-7;
                    xp[j] += h;
                    double[] r1 = Residuals(eom, tas, alt, xp);
                    for (int i = 0; i < 3; i++) jac[i, j] = (r1[i] - r0[i]) / h;
                }
                double[] dx;
                if (!Solve3(jac, r0, out dx)) return x;
                double[] xn = { x[0] - dx[0], x[1] - dx[1], x[2] - dx[2] };
                double cn = Cost(eom, tas, alt, xn);
                if (!(cn < cost)) return x;
                x = xn;
                cost = cn;
            }
            return x;
        }

        // Cramer's rule for a 3x3 system a dx = b.
        private static bool Solve3(double[,] a, double[] b, out double[] dx)
        {
            dx = new double[3];
            double det = Det(a[0, 0], a[0, 1], a[0, 2], a[1, 0], a[1, 1], a[1, 2], a[2, 0], a[2, 1], a[2, 2]);
            if (!(System.Math.Abs(det) > 1e-30)) return false;
            dx[0] = Det(b[0], a[0, 1], a[0, 2], b[1], a[1, 1], a[1, 2], b[2], a[2, 1], a[2, 2]) / det;
            dx[1] = Det(a[0, 0], b[0], a[0, 2], a[1, 0], b[1], a[1, 2], a[2, 0], b[2], a[2, 2]) / det;
            dx[2] = Det(a[0, 0], a[0, 1], b[0], a[1, 0], a[1, 1], b[1], a[2, 0], a[2, 1], b[2]) / det;
            return true;
        }

        private static double Det(double a, double b, double c, double d, double e, double f, double g, double h, double i)
        {
            return a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (!(v > lo)) return lo; // NaN -> lo
            return v > hi ? hi : v;
        }

        private static ControlInputs Controls(double[] x)
        {
            var u = new ControlInputs
            {
                ElevatorRad = Clamp(x[1], -ControlInputs.MaxElevatorRad, ControlInputs.MaxElevatorRad),
                Throttle = Clamp(x[2], 0.0, 1.0),
            };
            return u;
        }

        private static AircraftState State(double tas, double alt, double[] x)
        {
            double alpha = Clamp(x[0], AlphaMin, AlphaMax);
            var s = new AircraftState();
            s.PositionNed = new Vec3(0.0, 0.0, -alt);
            s.Attitude = Quat.FromEuler(0.0, alpha, 0.0);
            s.VelocityBody = new Vec3(tas * System.Math.Cos(alpha), 0.0, tas * System.Math.Sin(alpha));
            s.OmegaBody = new Vec3(0.0, 0.0, 0.0);
            s.PowerLevel = F16Engine.CommandedPower(Controls(x).Throttle);
            return s;
        }

        private static double Cost(EquationsOfMotion eom, double tas, double alt, double[] x)
        {
            AircraftState s = State(tas, alt, x);
            ControlInputs u = Controls(x);
            FlightFlags flags;
            StateDerivative d = eom.Evaluate(s, u, out flags);
            double c = d.VelocityBodyDot.X * d.VelocityBodyDot.X
                     + d.VelocityBodyDot.Z * d.VelocityBodyDot.Z
                     + d.OmegaBodyDot.Y * d.OmegaBodyDot.Y;
            return double.IsNaN(c) || double.IsInfinity(c) ? double.MaxValue : c;
        }

        /// <summary>Standard Nelder-Mead (reflect 1, expand 2, contract 0.5, shrink 0.5); initial offsets step * 0.05 per unknown.</summary>
        private static double[] NelderMead(EquationsOfMotion eom, double tas, double alt, double[] x0, double step, out double bestCost)
        {
            const int n = 3;
            var p = new double[n + 1][];
            var f = new double[n + 1];
            p[0] = (double[])x0.Clone();
            for (int i = 0; i < n; i++)
            {
                p[i + 1] = (double[])x0.Clone();
                p[i + 1][i] += step * 0.05;
            }
            for (int i = 0; i <= n; i++) f[i] = Cost(eom, tas, alt, p[i]);

            for (int it = 0; it < IterationsPerRun; it++)
            {
                Sort(p, f);
                if (f[0] < CostThreshold * 1e-3) break;
                var c = new double[n];
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++) c[j] += p[i][j] / n;

                double[] xr = Combine(c, p[n], -1.0);
                double fr = Cost(eom, tas, alt, xr);
                if (fr < f[0])
                {
                    double[] xe = Combine(c, p[n], -2.0);
                    double fe = Cost(eom, tas, alt, xe);
                    if (fe < fr) { p[n] = xe; f[n] = fe; } else { p[n] = xr; f[n] = fr; }
                }
                else if (fr < f[n - 1])
                {
                    p[n] = xr; f[n] = fr;
                }
                else
                {
                    double[] xc = fr < f[n] ? Combine(c, p[n], -0.5) : Combine(c, p[n], 0.5);
                    double fc = Cost(eom, tas, alt, xc);
                    if (fc < System.Math.Min(fr, f[n])) { p[n] = xc; f[n] = fc; }
                    else
                    {
                        for (int i = 1; i <= n; i++)
                        {
                            p[i] = Combine(p[0], p[i], 0.5);
                            f[i] = Cost(eom, tas, alt, p[i]);
                        }
                    }
                }
            }
            Sort(p, f);
            bestCost = f[0];
            return p[0];
        }

        // c + t * (w - c)
        private static double[] Combine(double[] c, double[] w, double t)
        {
            var r = new double[c.Length];
            for (int i = 0; i < c.Length; i++) r[i] = c[i] + t * (w[i] - c[i]);
            return r;
        }

        private static void Sort(double[][] p, double[] f)
        {
            for (int i = 1; i < f.Length; i++)
            {
                double fi = f[i];
                double[] pi = p[i];
                int j = i - 1;
                while (j >= 0 && f[j] > fi) { f[j + 1] = f[j]; p[j + 1] = p[j]; j--; }
                f[j + 1] = fi;
                p[j + 1] = pi;
            }
        }
    }
}
