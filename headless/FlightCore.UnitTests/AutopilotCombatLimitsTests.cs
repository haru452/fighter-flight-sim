using FlightCore.Atmosphere;
using FlightCore.Control;
using FlightCore.Dynamics;
using FlightCore.Session;
using Xunit;

namespace FlightCore.UnitTests
{
    /// <summary>
    /// Combat autopilot limits (stage 3 design 6.3): 9 G, 85 deg of bank and Mach 0.8, alpha still capped at 25 deg.
    /// Within Mach 0.6 the F-16 tables give only about 8 G at alpha 25 deg, so 9 G needs the higher speed.
    /// </summary>
    public class AutopilotCombatLimitsTests
    {
        private const double Deg = System.Math.PI / 180.0;

        private sealed class Run
        {
            public double MaxNz = double.MinValue, MaxAlphaDeg = double.MinValue, FirstAbove87 = -1.0;
            public bool AlphaLimited, NaN;
        }

        // Starts trimmed at tas/alt with the combat limits (SAS on underneath, as the autopilot was tuned), asks for
        // 9 G at 85 deg of bank and records 5 s.
        private static Run Fly(double tasMps, double altitudeM)
        {
            var s = new FlightSession(TestData.F16(), new Isa1976(), 0.30, tasMps, altitudeM);
            s.Sas.Enabled = true;
            s.Autopilot = new Autopilot(new AutopilotGains(), AutopilotLimits.Combat(), s.TrimControls);
            s.Command = AutopilotCommand.InnerLoop(9.0, 85.0 * Deg, tasMps);
            s.Reset();
            var r = new Run();
            int n = (int)System.Math.Round(5.0 / Simulation.Dt);
            for (int i = 1; i <= n; i++)
            {
                s.Advance(Simulation.Dt);
                FlightOutputs o = s.Sim.Outputs(s.Sas.Apply(s.Controls, s.Sim.State)); // with the SAS terms, as flown
                AircraftState st = s.Sim.State;
                double alphaDeg = System.Math.Atan2(st.VelocityBody.Z, st.VelocityBody.X) / Deg;
                if (double.IsNaN(o.LoadFactorG) || double.IsNaN(alphaDeg)) r.NaN = true;
                if (o.LoadFactorG > r.MaxNz) r.MaxNz = o.LoadFactorG;
                if (alphaDeg > r.MaxAlphaDeg) r.MaxAlphaDeg = alphaDeg;
                if (r.FirstAbove87 < 0.0 && o.LoadFactorG >= 8.7) r.FirstAbove87 = i * Simulation.Dt;
                if (s.Autopilot.Status.AlphaLimited) r.AlphaLimited = true;
            }
            return r;
        }

        [Fact]
        public void Combat_limits_reach_9g_low_and_fast()
        {
            Run r = Fly(250.0, 1000.0); // Mach 0.74
            Assert.False(r.NaN);
            Assert.True(r.FirstAbove87 > 0.0 && r.FirstAbove87 <= 2.0,
                        "first 8.7 G at " + r.FirstAbove87 + " s, max " + r.MaxNz);
            Assert.True(r.MaxNz <= 9.3, "max " + r.MaxNz);
        }

        [Fact]
        public void Combat_limits_stop_at_alpha_25_higher_up()
        {
            Run r = Fly(190.0, 3000.0);
            Assert.False(r.NaN);
            Assert.True(r.MaxAlphaDeg <= 25.5, "max alpha " + r.MaxAlphaDeg + ", max nz " + r.MaxNz);
            // The steady turn's pitch rate is not a coming alpha rise: the limiter must let alpha reach the limit.
            Assert.True(r.MaxAlphaDeg >= 23.5, "max alpha " + r.MaxAlphaDeg + ", max nz " + r.MaxNz);
            Assert.True(r.AlphaLimited);
        }

        [Fact]
        public void Default_limits_are_unchanged()
        {
            var d = new AutopilotLimits();
            Assert.Equal(7.0, d.MaxNz);
            Assert.Equal(60.0 * Deg, d.MaxBankRad, 12);
            Assert.Equal(0.6, d.MaxMach);
        }

        [Fact]
        public void Combat_limits_allow_mach_0_8()
        {
            AutopilotLimits c = AutopilotLimits.Combat();
            Assert.Equal(0.8, c.MaxMach);
            Assert.Equal(25.0 * Deg, c.MaxAlphaRad, 12);
        }
    }
}
