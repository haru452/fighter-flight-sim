using FlightCore.Atmosphere;
using FlightCore.Dynamics;
using FlightCore.Session;
using NUnit.Framework;

namespace FlightSim.Tests
{
    public class FlightSessionTests
    {
        private static FlightSession NewSession()
        {
            return new FlightSession(FlightDataLoader.LoadF16(), new Isa1976(), 0.30, 150.0, 3000.0);
        }

        [Test]
        public void Starts_trimmed_at_150_mps_and_3000_m()
        {
            FlightSession s = NewSession();
            FlightOutputs o = s.Sim.Outputs(s.TrimControls);
            Assert.That(o.Tas, Is.EqualTo(150.0).Within(1e-6));
            Assert.That(o.AltitudeM, Is.EqualTo(3000.0).Within(1e-6));
            Assert.That(s.StepCount, Is.EqualTo(0));
        }

        [Test]
        public void Advance_accumulates_frame_time_into_fixed_steps()
        {
            FlightSession s = NewSession();
            Assert.That(s.Advance(0.004), Is.EqualTo(0));
            Assert.That(s.Advance(0.004), Is.EqualTo(0));
            Assert.That(s.Advance(0.004), Is.EqualTo(1)); // 0.012 s accumulated
            Assert.That(s.Advance(0.025), Is.EqualTo(2)); // 0.002 + 0.025 = 0.027 s
            Assert.That(s.StepCount, Is.EqualTo(3));
            Assert.That(s.Sim.Time, Is.EqualTo(0.03).Within(1e-12));
        }

        [Test]
        public void Sas_is_off_at_the_start_and_damps_a_pitch_kick_when_on()
        {
            // Half a second of 5 deg nose-up elevator, then neutral stick; measure the pitch rate left 1.5 s later
            // (headless: about 0.013 rad/s with SAS, 0.057 rad/s without).
            double QAfterRelease(bool sasOn)
            {
                FlightSession s = NewSession();
                Assert.That(s.Sas.Enabled, Is.False);
                s.Sas.Enabled = sasOn;
                ControlInputs pull = s.TrimControls;
                pull.ElevatorRad -= 5.0 * System.Math.PI / 180.0;
                s.Controls = pull;
                for (int i = 0; i < 5; i++) s.Advance(0.1);
                s.Controls = s.TrimControls;
                for (int i = 0; i < 15; i++) s.Advance(0.1);
                return System.Math.Abs(s.Sim.State.OmegaBody.Y);
            }
            Assert.That(QAfterRelease(true), Is.LessThan(0.5 * QAfterRelease(false)));
        }

        [Test]
        public void Sas_gains_from_constructor_are_used()
        {
            // Same pull and release as above with the SAS on; without the pitch-rate term (kq 0) the pitch rate left
            // 1.5 s after the release differs from the default gains.
            double QAfterRelease(FlightSession s)
            {
                s.Sas.Enabled = true;
                ControlInputs pull = s.TrimControls;
                pull.ElevatorRad -= 5.0 * System.Math.PI / 180.0;
                s.Controls = pull;
                for (int i = 0; i < 5; i++) s.Advance(0.1);
                s.Controls = s.TrimControls;
                for (int i = 0; i < 15; i++) s.Advance(0.1);
                return s.Sim.State.OmegaBody.Y;
            }
            var noKq = new FlightSession(FlightDataLoader.LoadF16(), new Isa1976(), 0.30, 150.0, 3000.0,
                                         SimpleSas.DefaultKAlpha, 0.0, SimpleSas.DefaultKp, SimpleSas.DefaultKr);
            double withDefault = QAfterRelease(NewSession());
            double withoutKq = QAfterRelease(noKq);
            Assert.That(System.Math.Abs(withoutKq - withDefault), Is.GreaterThan(1e-3));
        }

        private static FlightSession NewAutopilotSession()
        {
            FlightSession s = NewSession();
            s.Sas.Enabled = true;
            s.Autopilot = new FlightCore.Control.Autopilot(new FlightCore.Control.AutopilotGains(),
                                                           new FlightCore.Control.AutopilotLimits(), s.TrimControls);
            s.Command = FlightCore.Control.AutopilotCommand.Hold(0.0, 3000.0, 150.0);
            return s;
        }

        [Test]
        public void Autopilot_session_holds_level_flight_for_60_s()
        {
            FlightSession s = NewAutopilotSession();
            double maxDh = 0.0;
            for (int i = 0; i < 600; i++)
            {
                s.Advance(0.1);
                maxDh = System.Math.Max(maxDh, System.Math.Abs(s.Sim.Outputs().AltitudeM - 3000.0));
            }
            Assert.That(maxDh, Is.LessThan(5.0));
        }

        [Test]
        public void Autopilot_session_climbs_to_a_new_altitude()
        {
            FlightSession s = NewAutopilotSession();
            s.Command = FlightCore.Control.AutopilotCommand.Hold(0.0, 3300.0, 150.0);
            for (int i = 0; i < 600; i++) s.Advance(0.1);
            Assert.That(s.Sim.Outputs().AltitudeM, Is.EqualTo(3300.0).Within(15.0));
        }

        [Test]
        public void Reset_also_resets_the_autopilot()
        {
            FlightSession s = NewAutopilotSession();
            s.Command = FlightCore.Control.AutopilotCommand.Hold(0.0, 3300.0, 150.0);
            for (int i = 0; i < 100; i++) s.Advance(0.1);
            s.Reset();
            s.Command = FlightCore.Control.AutopilotCommand.Hold(0.0, 3000.0, 150.0);
            s.Advance(0.01);
            // Back at the trim state with no integrator carried over: the first command is the trim.
            Assert.That(s.Controls.ElevatorRad, Is.EqualTo(s.TrimControls.ElevatorRad).Within(1e-6));
            Assert.That(s.Controls.Throttle, Is.EqualTo(s.TrimControls.Throttle).Within(1e-6));
        }

        [Test]
        public void Advance_runs_at_most_ten_steps_per_frame_and_drops_the_backlog()
        {
            FlightSession s = NewSession();
            Assert.That(s.Advance(1.0), Is.EqualTo(FlightSession.MaxStepsPerFrame));
            Assert.That(s.Advance(0.0), Is.EqualTo(0), "the remaining 0.9 s is dropped, not carried over");
        }
    }
}
