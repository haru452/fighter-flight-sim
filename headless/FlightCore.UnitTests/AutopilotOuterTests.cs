using FlightCore.Control;
using FlightCore.Dynamics;
using Xunit;
using H = FlightCore.UnitTests.AutopilotHarness;

namespace FlightCore.UnitTests
{
    public class AutopilotOuterTests
    {
        private const double Deg = 1.0 / H.RadToDeg;
        private const double Kt = 0.514444;

        private static AutopilotCommand Start => AutopilotCommand.Hold(0.0, H.AltitudeM, H.TasMps);

        /// <summary>Signal record of one step run: settles-by time, overshoot past the target, and limit checks.</summary>
        private sealed class StepRecord
        {
            public double LastOutsideBand = 0.0, MaxOvershoot = 0.0, MaxNz = double.MinValue, MinNz = double.MaxValue;
            public double MaxAlpha = 0.0, MaxAltDev = 0.0;
        }

        private static StepRecord RunStep(double xcg, AutopilotCommand after, System.Func<FlightOutputs, double> signal,
                                          double target, double band, double seconds)
        {
            var r = new StepRecord();
            H.Fly(xcg, t => t < 5.0 ? Start : after, seconds, (sim, ap) =>
            {
                FlightOutputs o = sim.Outputs();
                r.MaxNz = System.Math.Max(r.MaxNz, o.LoadFactorG);
                r.MinNz = System.Math.Min(r.MinNz, o.LoadFactorG);
                r.MaxAlpha = System.Math.Max(r.MaxAlpha, o.AlphaRad);
                r.MaxAltDev = System.Math.Max(r.MaxAltDev, System.Math.Abs(o.AltitudeM - H.AltitudeM));
                if (sim.Time < 5.0) return;
                double e = signal(o) - target;
                if (System.Math.Abs(e) > band) r.LastOutsideBand = sim.Time - 5.0;
                r.MaxOvershoot = System.Math.Max(r.MaxOvershoot, e);
            });
            return r;
        }

        private static void AssertLimits(StepRecord r)
        {
            Assert.True(r.MaxNz <= 7.0 && r.MinNz >= -2.0, "nz " + r.MinNz + " .. " + r.MaxNz);
            Assert.True(r.MaxAlpha <= 26.0 * Deg, "max alpha " + r.MaxAlpha * H.RadToDeg + " deg");
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Holds_heading_altitude_speed_hands_off_for_180_s(double xcg)
        {
            double dh = 0.0, dpsi = 0.0, dv = 0.0;
            H.Fly(xcg, t => Start, 180.0, (sim, ap) =>
            {
                FlightOutputs o = sim.Outputs();
                dh = System.Math.Max(dh, System.Math.Abs(o.AltitudeM - H.AltitudeM));
                dpsi = System.Math.Max(dpsi, System.Math.Abs(Autopilot.HeadingError(0.0, o.Psi)));
                dv = System.Math.Max(dv, System.Math.Abs(o.Tas - H.TasMps));
            });
            Assert.True(dh < 5.0, "max |dh| " + dh + " m");
            Assert.True(dpsi < 0.5 * Deg, "max |dpsi| " + dpsi * H.RadToDeg + " deg");
            Assert.True(dv < 1.0, "max |dTAS| " + dv + " m/s");
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Altitude_step_300_m(double xcg)
        {
            StepRecord r = RunStep(xcg, AutopilotCommand.Hold(0.0, H.AltitudeM + 300.0, H.TasMps),
                                   o => o.AltitudeM, H.AltitudeM + 300.0, 15.0, 90.0);
            Assert.True(r.LastOutsideBand <= 60.0, "outside +-15 m until " + r.LastOutsideBand + " s after the step");
            Assert.True(r.MaxOvershoot <= 30.0, "overshoot " + r.MaxOvershoot + " m");
            AssertLimits(r);
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Heading_step_30_deg(double xcg)
        {
            StepRecord r = RunStep(xcg, AutopilotCommand.Hold(30.0 * Deg, H.AltitudeM, H.TasMps),
                                   o => o.Psi, 30.0 * Deg, 1.5 * Deg, 60.0);
            Assert.True(r.LastOutsideBand <= 40.0, "outside +-1.5 deg until " + r.LastOutsideBand + " s after the step");
            Assert.True(r.MaxOvershoot <= 5.0 * Deg, "overshoot " + r.MaxOvershoot * H.RadToDeg + " deg");
            Assert.True(r.MaxAltDev <= 30.0, "altitude change in the turn " + r.MaxAltDev + " m");
            AssertLimits(r);
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Speed_step_20_kt(double xcg)
        {
            double target = H.TasMps + 20.0 * Kt;
            StepRecord r = RunStep(xcg, AutopilotCommand.Hold(0.0, H.AltitudeM, target), o => o.Tas, target, 0.5, 90.0);
            Assert.True(r.LastOutsideBand <= 60.0, "outside +-0.5 m/s until " + r.LastOutsideBand + " s after the step");
            Assert.True(r.MaxOvershoot <= 5.0 * Kt, "overshoot " + r.MaxOvershoot / Kt + " kt");
            AssertLimits(r);
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Climb_at_the_lowest_allowed_speed_does_not_depart(double xcg)
        {
            // Slowest target (clamped to CAS 150 kt), then +1500 m: the climb must not bleed the speed away into a stall.
            double maxAlpha = 0.0, minAlt = double.MaxValue, minCas = double.MaxValue, endAlt = 0.0;
            H.Fly(xcg, t => t < 1.0 ? Start
                            : AutopilotCommand.Hold(0.0, t < 30.0 ? H.AltitudeM : H.AltitudeM + 1500.0, 80.0), 200.0,
                  (sim, ap) =>
                  {
                      FlightOutputs o = sim.Outputs();
                      maxAlpha = System.Math.Max(maxAlpha, o.AlphaRad);
                      minAlt = System.Math.Min(minAlt, o.AltitudeM);
                      minCas = System.Math.Min(minCas, o.Cas);
                      endAlt = o.AltitudeM;
                  });
            Assert.True(maxAlpha <= 26.0 * Deg, "max alpha " + maxAlpha * H.RadToDeg + " deg");
            Assert.True(minAlt >= 2900.0, "min altitude " + minAlt + " m");
            Assert.True(minCas >= 140.0 * Kt, "min CAS " + minCas / Kt + " kt");
            Assert.True(System.Math.Abs(endAlt - 4500.0) < 50.0, "altitude after 200 s " + endAlt + " m");
        }

        [Fact]
        public void Heading_error_wraps_the_short_way()
        {
            Assert.Equal(2.0, Autopilot.HeadingError(1.0 * Deg, 359.0 * Deg) * H.RadToDeg, 9);
            Assert.Equal(-2.0, Autopilot.HeadingError(359.0 * Deg, 1.0 * Deg) * H.RadToDeg, 9);
            Assert.Equal(180.0, Autopilot.HeadingError(180.0 * Deg, 0.0) * H.RadToDeg, 9);
            Assert.Equal(180.0, Autopilot.HeadingError(0.0, 180.0 * Deg) * H.RadToDeg, 9);
        }

        [Fact]
        public void Speed_target_is_clamped_to_the_limits()
        {
            var trim = H.Trim(0.30);
            Autopilot ap = H.NewAutopilot(trim);
            FlightOutputs o = H.Fly(0.30, t => Start, 0.01).Outputs(); // a real outputs record at 150 m/s, 3000 m
            ap.Update(AutopilotCommand.Hold(0.0, H.AltitudeM, 400.0), trim.State, o, Simulation.Dt);
            Assert.True(ap.Status.SpeedLimited);
            Assert.Equal(0.6, ap.Status.TasCommandMps * o.Mach / o.Tas, 9);
            ap.Update(AutopilotCommand.Hold(0.0, H.AltitudeM, 50.0), trim.State, o, Simulation.Dt);
            Assert.True(ap.Status.SpeedLimited);
            Assert.Equal(new AutopilotLimits().MinCasMps, ap.Status.TasCommandMps * o.Cas / o.Tas, 9);
        }

        [Fact]
        public void Hold_at_the_trim_state_commands_the_trim_controls()
        {
            // Level flight needs a body-axis load factor of cos(theta), not 1: at the trim attitude the first command
            // must already be the trim, with nothing left for the integrators to take up.
            var trim = H.Trim(0.30);
            Autopilot ap = H.NewAutopilot(trim);
            var sim = new Simulation(SimulationFactory.CreateF16Model(StevensLewisCheckCase.LoadData(),
                                                                       new FlightCore.Atmosphere.Isa1976(), 0.30), trim.State);
            ControlInputs u = ap.Update(Start, trim.State, sim.Outputs(trim.Controls), Simulation.Dt);
            Assert.Equal(trim.Controls.ElevatorRad, u.ElevatorRad, 6);
            Assert.Equal(trim.Controls.Throttle, u.Throttle, 6);
        }

        [Fact]
        public void Bank_compensation_is_capped()
        {
            var trim = H.Trim(0.30);
            Autopilot ap = H.NewAutopilot(trim);
            FlightOutputs o = H.Fly(0.30, t => Start, 0.01).Outputs();
            o.Phi = 85.0 * Deg;
            ap.Update(Start, trim.State, o, Simulation.Dt);
            Assert.False(double.IsNaN(ap.Status.NzCommand) || double.IsInfinity(ap.Status.NzCommand));
            Assert.True(ap.Status.NzCommand <= 7.0, "nz command " + ap.Status.NzCommand);
            Assert.True(ap.Status.NzCommand <= 2.0 + 1e-9, "bank compensation above 1/cos(60 deg): " + ap.Status.NzCommand);
        }
    }
}
