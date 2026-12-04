using System;
using System.IO;
using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;
using Xunit;

namespace FlightCore.UnitTests
{
    /// <summary>
    /// The textbook variables of Stevens and Lewis: VT [ft/s], alpha, beta, phi, theta, psi [rad],
    /// P, Q, R [rad/s], h [ft], pow [0..100]. Index order follows the book's state vector (without pN, pE).
    /// </summary>
    public static class BookState
    {
        public const int Count = 11;
        public static readonly string[] Names = { "VT", "alpha", "beta", "phi", "theta", "psi", "P", "Q", "R", "h", "pow" };

        public static AircraftState ToState(double[] b)
        {
            double vt = b[0] * Units.FtToM, a = b[1], be = b[2];
            var s = new AircraftState();
            s.VelocityBody = new Vec3(vt * System.Math.Cos(a) * System.Math.Cos(be), vt * System.Math.Sin(be),
                                      vt * System.Math.Sin(a) * System.Math.Cos(be));
            s.Attitude = Quat.FromEuler(b[3], b[4], b[5]);
            s.OmegaBody = new Vec3(b[6], b[7], b[8]);
            s.PositionNed = new Vec3(0.0, 0.0, -b[9] * Units.FtToM);
            s.PowerLevel = b[10];
            return s;
        }

        public static double[] FromState(in AircraftState s)
        {
            Vec3 v = s.VelocityBody;
            double vt = v.Length;
            var e = s.Attitude.ToEuler();
            return new[]
            {
                vt / Units.FtToM, System.Math.Atan2(v.Z, v.X), System.Math.Asin(v.Y / vt),
                e.phi, e.theta, e.psi,
                s.OmegaBody.X, s.OmegaBody.Y, s.OmegaBody.Z,
                -s.PositionNed.Z / Units.FtToM, s.PowerLevel,
            };
        }

        /// <summary>
        /// Book-variable derivatives by a forward difference: take one Euler step of dt with Evaluate's
        /// derivative in our state variables (quaternion, body velocity) and convert both states back.
        /// </summary>
        public static double[] NumericDerivative(EquationsOfMotion eom, double[] book, in ControlInputs u, double dt)
        {
            AircraftState s0 = ToState(book);
            FlightFlags flags;
            StateDerivative d = eom.Evaluate(s0, u, out flags);
            AircraftState s1 = s0;
            s1.PositionNed = s0.PositionNed + d.PositionNedDot * dt;
            s1.VelocityBody = s0.VelocityBody + d.VelocityBodyDot * dt;
            s1.OmegaBody = s0.OmegaBody + d.OmegaBodyDot * dt;
            s1.PowerLevel = s0.PowerLevel + d.PowerLevelDot * dt;
            Quat q = s0.Attitude, qd = d.AttitudeDot;
            s1.Attitude = new Quat(q.W + qd.W * dt, q.X + qd.X * dt, q.Y + qd.Y * dt, q.Z + qd.Z * dt).Normalized();
            double[] b0 = FromState(s0), b1 = FromState(s1);
            var r = new double[Count];
            for (int i = 0; i < Count; i++) r[i] = (b1[i] - b0[i]) / dt;
            return r;
        }
    }

    public class StevensLewisCheckCase
    {
        internal static string FindDataDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string cand = Path.Combine(dir.FullName, "Assets", "StreamingAssets", "FlightData", "f16");
                if (Directory.Exists(cand)) return cand;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("f16 data dir not found");
        }

        internal static F16Data LoadData()
        {
            string d = FindDataDir();
            return F16Data.Load(name => File.ReadAllText(Path.Combine(d, name)));
        }

        // Expected values: Stevens and Lewis, Chapter 3, F-16 model check case (state-derivative table),
        // as quoted in the task brief / docs/notes/stevens-lewis-f16-model.md section 8.1. We do not have
        // the book at hand; edition and page are still to be confirmed against it.
        private static readonly double[] BookExpected =
        {
            -75.23724, -0.8813491, -0.4759990, 2.505734, 0.3250820, 2.145926,
            12.62679, 0.9649671, 0.5809759, 248.1241, -58.68999,
        };

        // Tolerances (relative). 1e-4 for all, except P' and R':
        // the book printed its result with c1..c9 rounded to ~4 digits (e.g. c1 = -.770, exact -0.770119).
        // We derive the moment equations from the exact inertias. An independent stdlib Python
        // re-computation (task-6 report, scratchpad/task6/checkcase.py) gives, vs the book values:
        //   with the book's rounded c1..c9 : P' 3.9e-7, Q' 1.9e-7, R' 1.3e-7 (so the model is the book's)
        //   with exact c1..c9 (our EOM)    : P' 2.0e-4, Q' 6.5e-5, R' 1.04e-4
        // so P' and R' get 3e-4; Q' stays at 1e-4. ModelExactInertia below pins our result to the
        // exact-inertia re-computation at 1e-6, which shows that the residual is only the c rounding.
        private static readonly double[] RelTol = { 1e-4, 1e-4, 1e-4, 1e-4, 1e-4, 1e-4, 3e-4, 1e-4, 3e-4, 1e-4, 1e-4 };

        // Same Python script, exact c1..c9 from Jx, Jy, Jz, Jxz, 1/m = 1.57e-3, g = 32.17 (book units).
        private static readonly double[] ModelExactInertia =
        {
            -75.2372319122857, -0.8813490800202292, -0.4759989941875055, 2.5057346157773357,
            0.3250820416325951, 2.145926179723922, 12.624265839554113, 0.9649046956027616,
            0.5809157109666995, 248.12411562961984, -58.69,
        };

        private static double[] Compute()
        {
            // The book's Fortran uses g = 32.17 ft/s^2 and 1/m = 1.57e-3 1/slug; use the same here.
            var mass = MassProperties.F16(0.4);
            mass.MassKg = (1.0 / 1.57e-3) * Units.SlugToKg;
            F16Data data = LoadData();
            var eom = new EquationsOfMotion(mass, new StevensLewisAtmosphere(), 32.17 * Units.FtToM,
                                            new F16Aero(data, mass), new F16Engine(data));
            double[] book = { 500.0, 0.5, -0.2, -1.0, 1.0, -1.0, 0.7, -0.8, 0.9, 10000.0, 90.0 };
            var u = new ControlInputs
            {
                Throttle = 0.9,
                ElevatorRad = 20.0 * Units.DegToRad,
                AileronRad = -15.0 * Units.DegToRad,
                RudderRad = -20.0 * Units.DegToRad,
            };
            return BookState.NumericDerivative(eom, book, u, 1e-7);
        }

        [Fact]
        public void Matches_Stevens_Lewis_check_case()
        {
            double[] got = Compute();
            string report = "";
            bool ok = true;
            for (int i = 0; i < BookState.Count; i++)
            {
                double rel = System.Math.Abs(got[i] - BookExpected[i]) / System.Math.Abs(BookExpected[i]);
                report += string.Format("{0}' book {1} ours {2:R} rel {3:E2} tol {4:E0}\n",
                                        BookState.Names[i], BookExpected[i], got[i], rel, RelTol[i]);
                if (!(rel <= RelTol[i])) ok = false;
            }
            Assert.True(ok, report);
        }

        [Fact]
        public void Matches_exact_inertia_recomputation()
        {
            double[] got = Compute();
            for (int i = 0; i < BookState.Count; i++)
            {
                double rel = System.Math.Abs(got[i] - ModelExactInertia[i]) / System.Math.Abs(ModelExactInertia[i]);
                Assert.True(rel <= 1e-6, BookState.Names[i] + "' rel " + rel.ToString("E2"));
            }
        }
    }
}
