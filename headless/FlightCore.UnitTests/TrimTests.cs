using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;
using FlightCore.Trim;
using Xunit;

namespace FlightCore.UnitTests
{
    public class TrimTests
    {
        // Book trim rows (Stevens and Lewis, Aircraft Control and Simulation, Table 3.6-3, nominal condition:
        // 502 ft/s, sea level, xcg 0.35, straight and level). We do not have the book; the values are quoted
        // from the task brief and cross-checked with public sources that cite the book:
        //   throttle 0.1385, elevator -0.7588 deg: https://github.com/SirPicklee/f16-flight-dynamics (trim table, "Reference")
        //   alpha 0.03691 rad = 2.1148 deg:  https://github.com/baggepinnen/F16ModelWorkshop (test/f16_snl_validation.jl,
        //   "book 0.03691 rad"), and the same "Reference" column of SirPicklee. The brief says 2.1215 deg; that equals
        //   the SirPicklee model's own result, not the book (they differ by 0.0067 deg), so the test uses 2.1148.
        // No other numeric row of the book table was found in public sources (see docs/validation/trim.md).
        private const double RadToDeg = 180.0 / System.Math.PI;
        private const double BookThrottle = 0.1385;
        private const double BookElevatorDeg = -0.7588;
        private const double BookAlphaDeg = 2.1148;

        private static EquationsOfMotion BookEom(double xcg)
        {
            // Same as the check-case test: book g = 32.17 ft/s^2 and 1/m = 1.57e-3 1/slug.
            MassProperties mass = MassProperties.F16(xcg);
            mass.MassKg = (1.0 / 1.57e-3) * Units.SlugToKg;
            F16Data data = StevensLewisCheckCase.LoadData();
            return new EquationsOfMotion(mass, new StevensLewisAtmosphere(), 32.17 * Units.FtToM,
                                         new F16Aero(data, mass), new F16Engine(data));
        }

        private static TrimResult TrimBook(double vtFtS, double xcg)
        {
            return TrimSolver.SteadyLevel(BookEom(xcg), vtFtS * Units.FtToM, 0.0);
        }

        [Fact]
        public void Reproduces_book_trim_table()
        {
            TrimResult r = TrimBook(502.0, 0.35);
            Assert.True(r.Converged, "cost " + r.Cost);
            double alphaDeg = System.Math.Atan2(r.State.VelocityBody.Z, r.State.VelocityBody.X) * RadToDeg;
            Assert.InRange(alphaDeg, BookAlphaDeg - 0.01, BookAlphaDeg + 0.01);
            Assert.InRange(r.Controls.ElevatorRad * RadToDeg, BookElevatorDeg - 0.01, BookElevatorDeg + 0.01);
            Assert.InRange(r.Controls.Throttle, BookThrottle - 0.001, BookThrottle + 0.001);
        }

        [Fact]
        public void Trim_is_wings_level_steady_with_theta_equal_alpha()
        {
            TrimResult r = TrimBook(502.0, 0.35);
            Assert.True(r.Converged);
            var e = r.State.Attitude.ToEuler();
            double alpha = System.Math.Atan2(r.State.VelocityBody.Z, r.State.VelocityBody.X);
            Assert.Equal(0.0, e.phi, 12);
            Assert.Equal(0.0, e.psi, 12);
            Assert.Equal(alpha, e.theta, 12);
            Assert.Equal(0.0, r.State.VelocityBody.Y, 12);
            Assert.Equal(502.0 * Units.FtToM, r.State.VelocityBody.Length, 9);
            Assert.Equal(F16Engine.CommandedPower(r.Controls.Throttle), r.State.PowerLevel, 12);
            Assert.True(r.Cost < 1e-10);
        }

        [Fact]
        public void Alpha_rises_as_speed_falls_Table_3_6_2_trend()
        {
            // Qualitative trend only (baggepinnen/F16ModelWorkshop cites S&L Table 3.6-2: alpha rises as speed drops).
            double a600 = TrimBook(600.0, 0.35).State.VelocityBody.Z;
            double a400 = TrimBook(400.0, 0.35).State.VelocityBody.Z;
            Assert.True(TrimBook(400.0, 0.35).Converged && TrimBook(600.0, 0.35).Converged);
            Assert.True(a400 / 400.0 > a600 / 600.0 && a600 > 0.0);
        }

        [Fact]
        public void Unreachable_condition_reports_not_converged_without_throwing()
        {
            // 40 m/s at 15000 m is far below the stall speed: no trim exists.
            TrimResult r = TrimSolver.SteadyLevel(BookEom(0.35), 40.0, 15000.0);
            Assert.False(r.Converged);
            Assert.False(double.IsNaN(r.Cost));
        }

        [Fact]
        public void Trimmed_state_holds_for_60s()
        {
            // Scenario condition used later: 150 m/s, 3000 m, ISA 1976.
            F16Data data = StevensLewisCheckCase.LoadData();
            MassProperties mass = MassProperties.F16(0.35);
            var eom = new EquationsOfMotion(mass, new Isa1976(), new F16Aero(data, mass), new F16Engine(data));
            TrimResult r = TrimSolver.SteadyLevel(eom, 150.0, 3000.0);
            Assert.True(r.Converged, "cost " + r.Cost);

            var sim = new Simulation(eom, r.State);
            ControlInputs u = r.Controls;
            for (int i = 0; i < 6000; i++) sim.Step(u);
            FlightOutputs o = sim.Outputs();
            Assert.True(System.Math.Abs(o.AltitudeM - 3000.0) < 1.0, "dh " + (o.AltitudeM - 3000.0));
            Assert.True(System.Math.Abs(o.Tas - 150.0) < 0.1, "dTAS " + (o.Tas - 150.0));
        }
    }
}
