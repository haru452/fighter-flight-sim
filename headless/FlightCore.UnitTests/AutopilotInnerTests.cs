using FlightCore.Control;
using FlightCore.Dynamics;
using Xunit;
using H = FlightCore.UnitTests.AutopilotHarness;

namespace FlightCore.UnitTests
{
    public class AutopilotInnerTests
    {
        private const double Deg = 1.0 / H.RadToDeg;

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Holds_one_g_level_hands_off_for_180_s(double xcg)
        {
            double maxNzErr = 0.0, maxPhi = 0.0;
            H.Fly(xcg, t => AutopilotCommand.InnerLoop(1.0, 0.0, H.TasMps), 180.0, (sim, ap) =>
            {
                if (sim.Time < 2.0) return;
                FlightOutputs o = sim.Outputs();
                maxNzErr = System.Math.Max(maxNzErr, System.Math.Abs(o.LoadFactorG - 1.0));
                maxPhi = System.Math.Max(maxPhi, System.Math.Abs(o.Phi));
            });
            Assert.True(maxNzErr < 0.05, "max |nz - 1| " + maxNzErr);
            Assert.True(maxPhi < 1.0 * Deg, "max |phi| " + maxPhi * H.RadToDeg + " deg");
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Tracks_three_g_step_within_2_s(double xcg)
        {
            double maxErr = 0.0;
            H.Fly(xcg, t => AutopilotCommand.InnerLoop(t < 1.0 ? 1.0 : 3.0, 0.0, H.TasMps), 6.0, (sim, ap) =>
            {
                if (sim.Time >= 3.0) maxErr = System.Math.Max(maxErr, System.Math.Abs(sim.Outputs().LoadFactorG - 3.0));
            });
            Assert.True(maxErr < 0.15, "max |nz - 3| after 2 s " + maxErr);
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Tracks_45_deg_bank(double xcg)
        {
            double maxPhiErr = 0.0, maxBeta = 0.0;
            H.Fly(xcg, t => AutopilotCommand.InnerLoop(1.0, 45.0 * Deg, H.TasMps), 10.0, (sim, ap) =>
            {
                FlightOutputs o = sim.Outputs();
                maxBeta = System.Math.Max(maxBeta, System.Math.Abs(o.BetaRad));
                if (sim.Time >= 5.0) maxPhiErr = System.Math.Max(maxPhiErr, System.Math.Abs(o.Phi - 45.0 * Deg));
            });
            Assert.True(maxPhiErr < 2.0 * Deg, "max |phi - 45| after 5 s " + maxPhiErr * H.RadToDeg + " deg");
            Assert.True(maxBeta < 1.0 * Deg, "max |beta| " + maxBeta * H.RadToDeg + " deg");
        }

        [Theory]
        [InlineData(0.30)]
        [InlineData(0.35)]
        public void Alpha_protection_holds_below_limit_on_full_g_command(double xcg)
        {
            double maxAlpha = 0.0;
            bool limited = false;
            H.Fly(xcg, t => AutopilotCommand.InnerLoop(7.0, 0.0, H.TasMps), 10.0, (sim, ap) =>
            {
                maxAlpha = System.Math.Max(maxAlpha, H.Alpha(sim.State));
                limited |= ap.Status.AlphaLimited;
            });
            Assert.True(maxAlpha <= 26.0 * Deg, "max alpha " + maxAlpha * H.RadToDeg + " deg");
            Assert.True(limited, "AlphaLimited never set");
        }

        [Fact]
        public void Alpha_protection_does_not_command_below_min_nz()
        {
            var trim = H.Trim(0.30);
            Autopilot ap = H.NewAutopilot(trim);
            // Engaged far above the alpha limit (32 deg at 1 G): the alpha ceiling alone would ask for about -4 G.
            FlightOutputs high = Outputs(trim);
            high.AlphaRad = 32.0 * Deg;
            ap.Update(AutopilotCommand.InnerLoop(1.0, 0.0, H.TasMps), trim.State, high, Simulation.Dt);
            Assert.True(ap.Status.AlphaLimited);
            Assert.Equal(-2.0, ap.Status.NzCommand, 12);
        }

        [Fact]
        public void Nz_command_is_clamped()
        {
            var trim = H.Trim(0.30);
            Autopilot ap = H.NewAutopilot(trim);
            // A fast state (alpha 1 deg at 1 G) so the alpha protection allows more than 7 G and only the G limit acts.
            FlightOutputs fast = Outputs(trim);
            fast.AlphaRad = 1.0 * Deg;
            ap.Update(AutopilotCommand.InnerLoop(10.0, 0.0, H.TasMps), trim.State, fast, Simulation.Dt);
            Assert.Equal(7.0, ap.Status.NzCommand, 12);
            Assert.True(ap.Status.NzLimited);
            ap.Update(AutopilotCommand.InnerLoop(-5.0, 0.0, H.TasMps), trim.State, fast, Simulation.Dt);
            Assert.Equal(-2.0, ap.Status.NzCommand, 12);
            Assert.True(ap.Status.NzLimited);
        }

        [Fact]
        public void Reset_clears_integrators()
        {
            var trim = H.Trim(0.30);
            Autopilot ap = H.NewAutopilot(trim);
            H.Fly(0.30, t => AutopilotCommand.InnerLoop(3.0, 0.0, H.TasMps), 5.0, ap: ap);
            ap.Reset(trim.Controls);
            ControlInputs u = ap.Update(AutopilotCommand.InnerLoop(1.0, 0.0, H.TasMps), trim.State, Outputs(trim),
                                        Simulation.Dt);
            Assert.Equal(trim.Controls.ElevatorRad, u.ElevatorRad, 6);
            Assert.Equal(trim.Controls.AileronRad, u.AileronRad, 6);
            Assert.Equal(trim.Controls.RudderRad, u.RudderRad, 6);
            Assert.Equal(trim.Controls.Throttle, u.Throttle, 6);
        }

        // Outputs at the trim state: level 1 G, wings level.
        private static FlightOutputs Outputs(FlightCore.Trim.TrimResult trim)
        {
            return new FlightOutputs
            {
                Tas = H.TasMps, AltitudeM = H.AltitudeM, AlphaRad = H.Alpha(trim.State), LoadFactorG = 1.0,
                Cas = 140.0, Mach = 0.46, Theta = H.Alpha(trim.State)
            };
        }
    }
}
