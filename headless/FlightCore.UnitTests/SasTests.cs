using FlightCore.Aircraft;
using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Math;
using FlightCore.Trim;
using Xunit;

namespace FlightCore.UnitTests
{
    public class SasTests
    {
        private const double RadToDeg = 180.0 / System.Math.PI;
        private static readonly F16Data Data = StevensLewisCheckCase.LoadData();
        private static readonly IAtmosphere Atm = new Isa1976();

        private static SimpleSas DefaultSas(TrimResult trim)
        {
            var sas = new SimpleSas(SimpleSas.DefaultKAlpha, SimpleSas.DefaultKq, SimpleSas.DefaultKp,
                                    SimpleSas.DefaultKr);
            sas.AlphaRefRad = Alpha(trim.State);
            return sas;
        }

        private static double Alpha(in AircraftState s)
        {
            return System.Math.Atan2(s.VelocityBody.Z, s.VelocityBody.X);
        }

        private static TrimResult Trim(double xcg)
        {
            TrimResult r = TrimSolver.SteadyLevel(SimulationFactory.CreateF16Model(Data, Atm, xcg), 150.0, 3000.0);
            Assert.True(r.Converged, "cost " + r.Cost);
            return r;
        }

        /// <summary>Flies hands-off from the trim state with a body-rate kick; sas may be null. Returns the sim.</summary>
        private static Simulation FlyHandsOff(double xcg, SimpleSas sas, Vec3 kick, double seconds,
                                              System.Action<Simulation> eachStep = null)
        {
            TrimResult trim = Trim(xcg);
            AircraftState s0 = trim.State;
            s0.OmegaBody = kick;
            Simulation sim = SimulationFactory.CreateF16(Data, Atm, xcg, s0);
            int n = (int)System.Math.Round(seconds / Simulation.Dt);
            for (int i = 0; i < n; i++)
            {
                sim.Step(sas == null ? trim.Controls : sas.Apply(trim.Controls, sim.State));
                eachStep?.Invoke(sim);
            }
            return sim;
        }

        [Fact]
        public void Sas_adds_nothing_in_the_trimmed_state()
        {
            TrimResult trim = Trim(0.35);
            ControlInputs u = DefaultSas(trim).Apply(trim.Controls, trim.State);
            Assert.Equal(trim.Controls.ElevatorRad, u.ElevatorRad, 12);
            Assert.Equal(trim.Controls.AileronRad, u.AileronRad, 12);
            Assert.Equal(trim.Controls.RudderRad, u.RudderRad, 12);
            Assert.Equal(trim.Controls.Throttle, u.Throttle, 12);
        }

        [Fact]
        public void Disabled_sas_passes_the_pilot_command_through()
        {
            TrimResult trim = Trim(0.35);
            SimpleSas sas = DefaultSas(trim);
            sas.Enabled = false;
            AircraftState s = trim.State;
            s.OmegaBody = new Vec3(0.3, 0.2, 0.1);
            ControlInputs u = sas.Apply(trim.Controls, s);
            Assert.Equal(trim.Controls.ElevatorRad, u.ElevatorRad, 12);
            Assert.Equal(trim.Controls.AileronRad, u.AileronRad, 12);
            Assert.Equal(trim.Controls.RudderRad, u.RudderRad, 12);
        }

        [Fact]
        public void Each_term_opposes_the_motion_in_book_signs()
        {
            var sas = new SimpleSas(kAlpha: 0.5, kq: 0.3, kp: 0.1, kr: 0.2);
            var s = new AircraftState { VelocityBody = new Vec3(100.0, 0.0, 0.0), OmegaBody = new Vec3(1.0, 1.0, 1.0) };
            ControlInputs u = sas.Apply(new ControlInputs(), s);
            Assert.Equal(0.3, u.ElevatorRad, 12); // nose-up rate -> positive (nose-down) elevator
            Assert.Equal(0.1, u.AileronRad, 12);  // right roll rate -> positive (roll-left) aileron
            Assert.Equal(0.2, u.RudderRad, 12);   // nose-right yaw rate -> positive (yaw-left) rudder

            s.OmegaBody = new Vec3(0.0, 0.0, 0.0);
            s.VelocityBody = new Vec3(100.0, 0.0, 100.0 * System.Math.Tan(0.1)); // alpha 0.1 rad above the ref 0
            Assert.Equal(0.05, sas.Apply(new ControlInputs(), s).ElevatorRad, 9);
        }

        [Fact]
        public void Sas_damps_pitch_rate_step()
        {
            var kick = new Vec3(0.0, 0.2, 0.0);
            double HalfTime(SimpleSas sas)
            {
                double t = -1.0;
                FlyHandsOff(0.35, sas, kick, 3.0, sim =>
                {
                    if (t < 0.0 && System.Math.Abs(sim.State.OmegaBody.Y) < 0.1) t = sim.Time;
                });
                return t;
            }
            double without = HalfTime(null);
            double with = HalfTime(DefaultSas(Trim(0.35)));
            Assert.True(with > 0.0 && without > 0.0, "q never halved: with " + with + " s, without " + without + " s");
            Assert.True(with < 0.5 * without, "with SAS " + with + " s, without " + without + " s");
        }

        [Fact]
        public void Sas_makes_unstable_xcg_035_hold_level_flight_hands_off()
        {
            // Without SAS a small pitch-rate kick departs within 60 s (unstable root +0.135 1/s); with it alpha stays
            // near the trim value for three minutes.
            var kick = new Vec3(0.0, 0.02, 0.0);
            double alphaTrim = Alpha(Trim(0.35).State);

            double maxWithout = 0.0;
            FlyHandsOff(0.35, null, kick, 60.0,
                        sim => maxWithout = System.Math.Max(maxWithout, System.Math.Abs(Alpha(sim.State) - alphaTrim)));
            Assert.True(maxWithout * RadToDeg > 10.0, "expected a departure without SAS, max dAlpha "
                                                      + maxWithout * RadToDeg + " deg");

            double maxWith = 0.0;
            FlyHandsOff(0.35, DefaultSas(Trim(0.35)), kick, 180.0,
                        sim => maxWith = System.Math.Max(maxWith, System.Math.Abs(Alpha(sim.State) - alphaTrim)));
            Assert.True(maxWith * RadToDeg < 0.5, "max dAlpha with SAS " + maxWith * RadToDeg + " deg");
        }

        [Fact]
        public void Sas_damps_roll_rate()
        {
            var kick = new Vec3(0.5, 0.0, 0.0);
            double PhiAfter(SimpleSas sas)
            {
                return FlyHandsOff(0.30, sas, kick, 5.0).Outputs().Phi;
            }
            double without = PhiAfter(null);
            double with = PhiAfter(DefaultSas(Trim(0.30)));
            Assert.True(System.Math.Abs(with) < 0.7 * System.Math.Abs(without),
                        "bank after 5 s: with SAS " + with * RadToDeg + " deg, without " + without * RadToDeg + " deg");
        }
    }
}
